using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Engine;

/// <summary>An app of the signed-in user with all of its processes.</summary>
public sealed class RunningApp
{
    public string Name { get; internal init; } = "";
    public string Title { get; internal init; } = "";
    public string Path { get; internal init; } = "";
    /// <summary>The arguments of each separately started copy.</summary>
    public IReadOnlyList<string> Starts { get; internal init; } = Array.Empty<string>();
    /// <summary>Why it always stays open, or null when it may be closed.</summary>
    public string? Keep { get; internal init; }
    public IReadOnlyList<Process> Processes { get; internal set; } = Array.Empty<Process>();
    public long Megabytes { get; internal init; }
    /// <summary>Whether it is open on the screen.</summary>
    public bool HasWindow { get; internal set; }

    internal IEnumerable<Process> Alive => Processes.Where(p => !Programs.HasEnded(p));
}

/// <summary>Finds the apps that run beside Windows, and knows which ones must stay open.</summary>
public static class AppFinder
{
    public const string PartOfWindows = "Windows", Protected = "protected";

    static readonly (string Reason, Regex Name)[] Kept =
    {
        ("Steam", Names(@"steam|steamwebhelper|steamservice|steamerrorreporter.*|cs2")),
        ("anti-cheat", Names(@"faceit.*|EasyAntiCheat.*|BEService.*|vgtray|vgc|vgm")),
        ("Start menu", Names(@"StartMenu|StartMenuHelper.*|StartAllBack.*|Start11.*|ExplorerPatcher.*")),
        ("GPU overclock tool", Names(@"MSIAfterburner|RTSS.*|EncoderServer.*|DesktopOverlayHost.*|GPU ?Tweak.*|PrecisionX.*|FireStorm.*|ThunderMaster.*|EXPERTool.*|VelocityX.*|TuneIT.*|TriXX.*|Xtreme ?Tuner.*|AORUS.*|GCC|OverdriveNTool|MorePowerTool|nvidiaInspector|nvidiaProfileInspector|NVIDIA App|NVIDIA Overlay|nvcontainer|NVDisplay.*|nvcplui|RadeonSoftware|AMDRS.*|cncmd")),
        ("fan control", Names(@"FanControl|SpeedFan|ArgusMonitor.*|iCUE.*|Corsair.*|NZXT CAM.*|ArmouryCrate.*|MSI ?Center.*|L-?Connect.*|SignalRgb.*"))
    };
    static readonly Regex KeptFolder = new(@"\\(MSI Afterburner|RivaTuner Statistics Server|GPU ?Tweak ?III?|Precision X1?)\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Security = new(@"\\(Windows Defender|Windows Security)[^\\]*\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static Regex Names(string names) => new($"^({names})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Why a program stays open, or null if it may be closed.</summary>
    internal static string? KeepReason(string name, string path)
    {
        if (path.Length == 0) return Protected;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\";
        if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || Security.IsMatch(path)) return PartOfWindows;
        foreach ((string reason, Regex names) in Kept) if (names.IsMatch(name)) return reason;
        if (KeptFolder.IsMatch(path)) return "GPU overclock tool";
        return IsConsoleProgram(path) ? "runs in a terminal" : null;
    }

    /// <summary>A program for the terminal may be working on something, and nobody would see that. The type is in the file's header.</summary>
    internal static bool IsConsoleProgram(string path)
    {
        try
        {
            using var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            r.BaseStream.Position = 0x3C; r.BaseStream.Position = r.ReadInt32() + 0x5C;
            return r.ReadUInt16() == 3;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; } // cannot be read, so it is treated like every other app
    }

    /// <summary>The part of a command line after the program.</summary>
    internal static string Arguments(string commandLine)
    {
        Match m = Regex.Match(commandLine, @"^\s*(?:""[^""]*""|[^""\s]\S*)\s+(.*\S)\s*$", RegexOptions.Singleline);
        return m.Success ? m.Groups[1].Value : "";
    }

    static readonly Regex[] InstallFolders = new[]
    {
        @"^(.+\\steamapps\\common\\[^\\]+)\\", @"^(\w:\\Program Files(?: \(x86\))?\\WindowsApps\\[^\\]+)\\", @"^(\w:\\Program Files(?: \(x86\))?\\[^\\]+)\\",
        @"^(.+\\AppData\\Local\\Programs\\[^\\]+)\\", @"^(.+\\AppData\\(?:Local|Roaming)\\(?!Temp\\)[^\\]+)\\"
    }.Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();

    /// <summary>The folder an app was installed in. Its helper programs are often in other folders below it.</summary>
    internal static string InstallFolder(string path) =>
        InstallFolders.Select(r => r.Match(path)).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? Path.GetDirectoryName(path) ?? "";

    sealed class Seen
    {
        public Process Process = null!; public int Parent; public string Path = ""; public DateTime Started; public long Memory;
    }

    static Seen? Look(Process p, int parent)
    {
        try
        {
            var s = new Seen { Process = p, Parent = parent, Memory = p.WorkingSet64 };
            try { s.Path = p.MainModule?.FileName ?? ""; s.Started = p.StartTime; }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { } // protected by Windows: it has no path, so it is never closed
            return s;
        }
        catch (InvalidOperationException) { return null; } // it has just ended
    }

    /// <summary>One entry per app. Processes of other users and Windows services are left out.</summary>
    public static List<RunningApp> Find()
    {
        using Process self = Process.GetCurrentProcess(); int session = self.SessionId; Dictionary<int, int> parents = Programs.Parents();
        var all = new Dictionary<int, Seen>();
        foreach (Process p in Process.GetProcesses())
        {
            if (p.SessionId == session && p.Id != self.Id && parents.TryGetValue(p.Id, out int parent) && Look(p, parent) is Seen s) all[p.Id] = s; else p.Dispose();
        }

        var groups = new Dictionary<string, (Seen Owner, List<Seen> List, Dictionary<int, string> Starts)>(StringComparer.OrdinalIgnoreCase); var order = new List<string>();
        foreach (Seen s in all.Values.OrderBy(s => s.Process.ProcessName, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Process.Id))
        {
            Seen owner = OwnerOf(s, all); string key = owner.Path.Length > 0 ? owner.Path : owner.Process.ProcessName;
            if (!groups.TryGetValue(key, out var g)) { groups[key] = g = (owner, new(), new()); order.Add(key); }
            g.List.Add(s);
            if (!g.Starts.ContainsKey(owner.Process.Id)) g.Starts[owner.Process.Id] = Arguments(Programs.CommandLine(owner.Process));
        }
        return order.Select(key =>
        {
            (Seen owner, List<Seen> list, Dictionary<int, string> starts) = groups[key]; string name = owner.Process.ProcessName; string? keep = KeepReason(name, owner.Path);
            if (keep == null) foreach (Seen s in list) Programs.Hold(s.Process); // keeps the number of the process from being used for another program
            string title = Title(owner.Path);
            return new RunningApp
            {
                Name = name, Title = title.Length > 0 ? title : name, Path = owner.Path, Starts = starts.Values.ToList(), Keep = keep, Processes = list.Select(s => s.Process).ToList(),
                Megabytes = (long)Math.Round(list.Sum(s => (double)s.Memory) / (1 << 20)), HasWindow = list.Any(s => WindowTools.HasAppWindow(s.Process.Id))
            };
        }).ToList();
    }

    /// <summary>A helper belongs to the app that started it: the web view of another app, or a program from the same install folder.</summary>
    static Seen OwnerOf(Seen s, Dictionary<int, Seen> all)
    {
        Seen owner = s;
        for (int i = 0; i < 8; i++)
        {
            if (!all.TryGetValue(owner.Parent, out Seen? up) || up.Path.Length == 0 || owner.Path.Length == 0 || up.Started > owner.Started || KeepReason(up.Process.ProcessName, up.Path) == PartOfWindows) break;
            if (!owner.Process.ProcessName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) && !InstallFolder(owner.Path).Equals(InstallFolder(up.Path), StringComparison.OrdinalIgnoreCase)) break;
            owner = up;
        }
        return owner;
    }

    static string Title(string path)
    {
        if (path.Length == 0) return "";
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; } catch (FileNotFoundException) { return ""; } // an update may have replaced it while it runs
    }
}
