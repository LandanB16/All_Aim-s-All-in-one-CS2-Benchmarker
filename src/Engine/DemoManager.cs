using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>CS Demo Manager: it plays demos in CS2, and its analyzer finds the rounds in them. Our own program can read them too.</summary>
sealed class DemoManager
{
    readonly Installation at;
    public DemoManager(Installation at) => this.at = at;

    /// <summary>The newest demo on the desktop or in the downloads, or nothing.</summary>
    public static string NewestDemo()
    {
        return UserFolders().Where(Directory.Exists).SelectMany(f =>
        {
            try { return Directory.GetFiles(f, "*.dem"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); } // only a suggestion, the user can choose any file
        }).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? "";
    }

    /// <summary>The desktop and the downloads.</summary>
    internal static IEnumerable<string> UserFolders()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Path.Combine(user, "Desktop"), Path.Combine(user, "Downloads") }.Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The Steam IDs of all accounts that were used on this PC. The one that is signed in comes first, then the ones that were used last.</summary>
    public IReadOnlyList<string> Accounts()
    {
        string own = OwnSteamId(), file = Path.Combine(at.SteamFolder, "config", "loginusers.vdf"), text = "";
        try { if (File.Exists(file)) text = File.ReadAllText(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Steam is writing it. The account that is signed in is known anyway
        return new[] { own }.Concat(UsersByTime(text)).Where(id => id.Length > 0).Distinct().ToList();
    }

    /// <summary>An account in Steam's list, with everything that belongs to it. The name of an account can have a } in it, so what is in quotes is read as a whole.</summary>
    static readonly Regex Account = new("\"(7656\\d{13})\"\\s*\\{((?:[^\"}]|\"(?:\\\\.|[^\"\\\\])*\")*)\\}");

    internal static IEnumerable<string> UsersByTime(string text) => Account.Matches(text).Cast<Match>()
        .OrderByDescending(m => long.TryParse(Regex.Match(m.Groups[2].Value, "\"Timestamp\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase).Groups[1].Value, out long t) ? t : 0).Select(m => m.Groups[1].Value);

    /// <summary>The Steam ID of the account that is signed in, or the last one that was. Empty if Steam does not say.</summary>
    public string OwnSteamId() => OwnSteamId(at);

    internal static string OwnSteamId(Installation at)
    {
        using (RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
            if (k?.GetValue("ActiveUser") is int user && user != 0) return (76561197960265728L + (uint)user).ToString(Numbers.Invariant);
        string file = Path.Combine(at.SteamFolder, "config", "loginusers.vdf");
        try { return File.Exists(file) ? LastUser(File.ReadAllText(file)) : ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } // Steam is writing it
    }

    internal static string LastUser(string text)
    {
        Match[] all = Account.Matches(text).Cast<Match>().ToArray();
        Match? last = all.FirstOrDefault(m => Regex.IsMatch(m.Groups[2].Value, "\"MostRecent\"\\s+\"1\"", RegexOptions.IgnoreCase)) ?? (all.Length == 1 ? all[0] : null);
        return last?.Groups[1].Value ?? "";
    }

    /// <summary>Why CS2 cannot play a demo from this place, or null.</summary>
    public static string? PathProblem(string demo)
    {
        if (!demo.Any(c => c > 126)) return null; bool folder = (Path.GetDirectoryName(demo) ?? "").Any(c => c > 126), name = NameIsWrong(demo);
        return $"CS2 can only play a demo when its {(name && folder ? "name and its folder have" : name ? "name has" : "folder has")} nothing but plain Latin letters, digits and signs. {(name ? "Rename" : "Move")} the demo{(name && folder ? " and move it" : "")}{(folder ? $", for example to {SafeFolder}" : "")}";
    }
    /// <summary>Another folder does not help such a demo.</summary>
    public static bool NameIsWrong(string demo) => Path.GetFileName(demo).Any(c => c > 126);
    /// <summary>A place that works on every PC. Demos are looked for there too.</summary>
    internal const string SafeFolder = @"C:\Demos";

    /// <summary>Everything the analyzer of CS Demo Manager or our own program finds in a demo. It takes a few seconds and needs no database.</summary>
    public Json.Map Analyze(string demo, OwnTools tools, StopSignal stop, ProcessPriorityClass priority = ProcessPriorityClass.Normal)
    {
        string reader = at.DemoReader(tools); if (!File.Exists(reader)) throw new FileNotFoundException($"Not found: {reader}. Update {tools.DemoSource}");
        string folder = Path.Combine(Path.GetTempPath(), "cs2bench_demo_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            string output = Path.Combine(folder, "out.txt"), errors = Path.Combine(folder, "err.txt");
            using Process p = Programs.StartHidden(reader, tools.Demos ? $"read --demo \"{demo}\" --output \"{Path.Combine(folder, "demo.json")}\"" : $"-demo-path \"{demo}\" -output \"{folder}\" -format json -minify", output, errors);
            if (priority != ProcessPriorityClass.Normal) try { p.PriorityClass = priority; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // it was faster than this
            for (var t = Stopwatch.StartNew(); !p.WaitForExit(250);)
            {
                if (stop.IsStopped || t.Elapsed.TotalMinutes >= 2) { Programs.Kill(p); p.WaitForExit(5000); stop.Check(); throw new TimeoutException("The demo could not be analyzed within 2 minutes"); }
            }
            string? file = Directory.GetFiles(folder, "*.json").FirstOrDefault();
            if (p.ExitCode != 0 || file == null) {
                string why = ReadText(errors).Trim(); if (why.Length == 0) why = ReadText(output).Trim(); // its notes about the demo are in the output, and what went wrong is in the errors
                throw new InvalidDataException($"The demo could not be analyzed: {(why.Length > 300 ? why.Substring(0, 300) + " ..." : why)}"); // the analyzer can say very much
            }
            return Json.Parse(File.ReadAllText(file)) as Json.Map ?? throw new InvalidDataException("The demo could not be analyzed: the result is empty");
        }
        finally { TryDelete(folder); }
    }

    static void TryDelete(string folder) { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // only temporary files stay

    public static string ReadText(string file)
    {
        if (!File.Exists(file)) return "";
        using var s = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return Regex.Replace(s.ReadToEnd(), @"\s+", " ").Trim();
    }

    /// <summary>CS Demo Manager can only follow a player of a demo that is in its own database. A demo that is already there is skipped.</summary>
    public void AddDemo(string demo, StopSignal stop)
    {
        string folder = Path.Combine(Path.GetTempPath(), "cs2bench_demo_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            string output = Path.Combine(folder, "out.txt"), errors = Path.Combine(folder, "err.txt");
            using Process p = Programs.StartHidden(at.DemoManager, $"analyze \"{demo}\"", output, errors);
            try { for (var t = Stopwatch.StartNew(); !p.WaitForExit(250);) { stop.Check(); if (t.Elapsed.TotalMinutes >= 10) throw new TimeoutException("CS Demo Manager could not analyze the demo within 10 minutes"); } }
            catch (Exception e) when (e is StoppedException or TimeoutException) { Programs.KillChildren(p); Programs.Kill(p); throw; }
            if (p.ExitCode != 0) throw new InvalidOperationException($"CS Demo Manager could not analyze the demo, which it needs to follow a player: {ReadText(output)} {ReadText(errors)}");
        }
        finally { TryDelete(folder); }
    }

    /// <summary>Why no test can start while the plugin of CS Demo Manager is in CS2, or null when it is not.</summary>
    public string? PluginProblem => PluginIsInstalled() ? "The CS Demo Manager plugin is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it" : null;

    /// <summary>CS Demo Manager adds a plugin to CS2 for each playback and removes it when the game has closed.</summary>
    public bool PluginIsInstalled()
    {
        return new[] { at.Csgo, at.DemoCsgo }.Distinct(StringComparer.OrdinalIgnoreCase).Select(f => Path.Combine(f, "gameinfo.gi")).Any(f => File.Exists(f) && File.ReadAllText(f).IndexOf("csgo/csdm", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// <summary>
    /// Takes the plugin out in the way in which CS Demo Manager does it. It cannot do that itself when CS2 was still open or the PC went off. Only the line that it adds is
    /// removed, so an update of CS2 since then stays. Returns whether the plugin is gone.
    /// </summary>
    /// <param name="seconds">So long it is tried again, because CS2 may still be closing.</param>
    public bool RemovePlugin(double seconds = 0)
    {
        for (var t = Stopwatch.StartNew(); ; Thread.Sleep(500))
            try { if (TakeOut()) return true; if (t.Elapsed.TotalSeconds >= seconds) return false; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && t.Elapsed.TotalSeconds < seconds) { }
    }

    /// <summary>
    /// For the start of the window: the plugin of a playback that did not end normally. When it was only added a moment ago, the user works with CS Demo Manager
    /// itself, and CS2 is about to start. Then it is left alone. Returns a message, or null when there was nothing to do.
    /// </summary>
    /// <param name="boot">When Windows was started. Nobody works with a playback from before that.</param>
    public string? RepairPlugin() => RepairPlugin(Programs.BootTime());

    internal string? RepairPlugin(DateTime boot)
    {
        if (!PluginIsInstalled() || Programs.IsRunning("cs2")) return null;
        DateTime added = File.GetLastWriteTimeUtc(Path.Combine(at.DemoCsgo, "gameinfo.gi"));
        return (DateTime.UtcNow - added > TimeSpan.FromMinutes(5) || added < boot.ToUniversalTime()) && RemovePlugin() ? "The plugin of CS Demo Manager was still in CS2. It was removed" : null;
    }

    bool TakeOut()
    {
        string file = Path.Combine(at.DemoCsgo, "gameinfo.gi"), plugin = Path.Combine(at.DemoCsgo, "csdm"), program = Path.Combine(plugin, "bin"); if (!PluginIsInstalled()) return true; if (!File.Exists(file) || Programs.IsRunning("cs2")) return false;
        var signs = System.Text.Encoding.GetEncoding(28591); string text = signs.GetString(File.ReadAllBytes(file)), without = Regex.Replace(text, "Game\tcsgo/csdm\r?\n\t*", ""); /* each byte stays as it is */ if (without == text) return false;
        SafeFile.Swap(file, signs.GetBytes(without)); SafeFile.Delete(file + ".backup");
        try { if (Directory.Exists(program)) Directory.Delete(program, true); if (Directory.Exists(plugin) && !Directory.EnumerateFileSystemEntries(plugin).Any()) Directory.Delete(plugin); } // there can be pictures of a video beside it
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // CS2 does not look into it any more
        return !PluginIsInstalled();
    }

    // ---------- its playback settings ----------

    static readonly Regex Playback = new(@"(""playback"":\s*\{\s*""width"":\s*)\d+(,\s*""height"":\s*)\d+(,\s*""displayMode"":\s*)""[^""]*""");

    /// <summary>The settings with another playback size in fullscreen, or null when they look different than expected.</summary>
    internal static string? WithSize(string settings, string width, string height)
    {
        if (Playback.Matches(settings).Count != 1) return null;
        string changed = Playback.Replace(settings, m => $"{m.Groups[1].Value}{width}{m.Groups[2].Value}{height}{m.Groups[3].Value}\"fullscreen\"");
        try { Json.Parse(changed); return changed; } catch (FormatException) { return null; }
    }

    /// <summary>The size of the playback that is set in CS Demo Manager. Null when it is not installed or has none.</summary>
    public (int Width, int Height)? PlaybackSize()
    {
        try { return File.Exists(at.DemoManagerSettings) && (Json.Parse(File.ReadAllText(at.DemoManagerSettings)) as Json.Map)?.Child("playback") is Json.Map p && p.Number("width") is >= 1 and double w && p.Number("height") is >= 1 and double h ? ((int)w, (int)h) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return null; }
    }

    public void UseSettings(string changed) 
    {
        string fresh = at.DemoManagerBackup + ".new"; SafeFile.Copy(at.DemoManagerSettings, fresh); SafeFile.Move(fresh, at.DemoManagerBackup); // the copy only gets its name when it is complete
        SafeFile.Write(at.DemoManagerSettings, new System.Text.UTF8Encoding(false).GetBytes(changed));
    }

    public void RestoreSettings()
    {
        SafeFile.Copy(at.DemoManagerBackup, at.DemoManagerSettings);
        if (!File.ReadAllBytes(at.DemoManagerSettings).SequenceEqual(File.ReadAllBytes(at.DemoManagerBackup))) throw new IOException("the file is different from the copy");
        SafeFile.Delete(at.DemoManagerBackup);
    }

    /// <summary>
    /// Puts the settings back when an earlier test was interrupted. The settings written since then are kept in a dated folder. Returns a message,
    /// or null when there was nothing to do.
    /// </summary>
    public string? Repair()
    {
        if (!File.Exists(at.DemoManagerBackup)) return null;
        if (SafeFile.IsNewer(at.DemoManagerSettings, at.DemoManagerBackup)) { string aside = $"{at.DemoManagerBackup}-{DateTime.Now:yyyy-MM-dd_HHmmss}"; SafeFile.Move(at.DemoManagerBackup, aside); return $"An earlier test was interrupted. Your CS Demo Manager settings were changed long after it, so they stay as they are. Look at the size of its playback. The settings from before the test are in {aside}"; }
        string kept = Path.Combine(Path.GetDirectoryName(at.DemoManagerSettings)!, $"bench-replaced-{DateTime.Now:yyyy-MM-dd_HHmmss}"); Directory.CreateDirectory(kept);
        if (File.Exists(at.DemoManagerSettings)) SafeFile.Copy(at.DemoManagerSettings, Path.Combine(kept, "settings.json"));
        RestoreSettings();
        return $"An earlier test was interrupted. Your CS Demo Manager settings from before it were put back. The ones they replaced are in {kept}";
    }
}
