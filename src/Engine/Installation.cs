using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Where all the programs and files are, and how long things take. The tests use their own places and times, so that a whole test can run
/// with stand-in programs.
/// </summary>
public sealed record Installation
{
    public const string MapId = "3240880604";

    public string SteamFolder { get; init; } = FindSteam();
    public string PresentMon { get; init; } = @"C:\Program Files\CapFrameX\PresentMon\CX-PresentMon-2.6.1-x64.exe";
    public string LatencyMon { get; init; } = @"C:\Program Files\LatencyMon\LatMon.exe";
    public string HwInfo { get; init; } = @"C:\Program Files\HWiNFO64\HWiNFO64.EXE";
    public string HwInfoSettings { get; init; } = @"C:\Program Files\HWiNFO64\HWiNFO64.INI";
    /// <summary>Below HKEY_CURRENT_USER.</summary>
    public string HwInfoKey { get; init; } = @"SOFTWARE\HWiNFO64";
    public string TrayKey { get; init; } = @"Control Panel\NotifyIconSettings";
    public string DemoManager { get; init; } = Path.Combine(Local, "Programs", "cs-demo-manager", "csdm.cmd");
    public string DemoAnalyzer { get; init; } = Path.Combine(Local, "Programs", "cs-demo-manager", "resources", "static", "csda.exe");
    public string DemoManagerSettings { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".csdm", "settings.json");
    /// <summary>The name of the recording session. Another one keeps the tests away from a real recording.</summary>
    public string Session { get; init; } = "XosCs2Bench";
    /// <summary>What has to be put back after a test or a crash is kept here.</summary>
    public string StateFolder { get; init; } = "";
    public Timing Times { get; init; } = new();

    static string FindSteam()
    {
        const string Usual = @"C:\Program Files (x86)\Steam"; if (File.Exists(Path.Combine(Usual, "steam.exe"))) return Usual;
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); return k?.GetValue("SteamPath") is string own && File.Exists(Path.Combine(own, "steam.exe")) ? Path.GetFullPath(own) : Usual;
    }

    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>
    /// The PowerShell version keeps its copies in the folder "lib". When it is there, the same folder is used, so that each version can put back
    /// what the other one left behind.
    /// </summary>
    public static Installation For(string root) => InTests ?? new() { StateFolder = Path.Combine(root, Directory.Exists(Path.Combine(root, "lib")) ? "lib" : "bin") };

    /// <summary>A PC with stand-ins, for the tests of the window.</summary>
    internal static Installation? InTests { get; set; }

    public string Steam => Path.Combine(SteamFolder, "steam.exe");
    /// <summary>CS2 can be in any library of Steam, also on another drive. When it is nowhere, this is the usual place.</summary>
    string Library
    {
        get
        {
            static bool HasGame(string library) => Directory.Exists(GameIn(library)); if (HasGame(SteamFolder)) return SteamFolder;
            try { return Regex.Matches(File.ReadAllText(Path.Combine(SteamFolder, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).FirstOrDefault(HasGame) ?? SteamFolder; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return SteamFolder; }
        }
    }
    static string GameIn(string library) => Path.Combine(library, "steamapps", "common", "Counter-Strike Global Offensive", "game", "csgo");
    public string Csgo => GameIn(Library);
    public string ConsoleLog => Path.Combine(Csgo, "console.log");
    public string MapData => Path.Combine(Library, "steamapps", "workshop", "content", "730", MapId, "publish_data.txt");
    public string HwInfoBackup => Path.Combine(StateFolder, "hwinfo-backup");
    public string VideoBackup => Path.Combine(StateFolder, "video-backup");
    public string RecordingBackup => Path.Combine(StateFolder, "recording-backup");
    /// <summary>An unfinished recording: where its files are, and where its video belongs.</summary>
    public string RecordingState => Path.Combine(StateFolder, "recording.json");
    /// <summary>CS Demo Manager starts CS2 with this folder for the settings of the game. It may not exist.</summary>
    public string RecordingFolder => Path.Combine(Path.GetDirectoryName(DemoManagerSettings)!, "cfg", "cfg");
    public string AppState => Path.Combine(StateFolder, "apps-to-bring-back.json");
    public string DemoManagerBackup => DemoManagerSettings + ".bench-backup";

    /// <summary>CS2's video settings of the account that is signed in to Steam, or else of the one that played last. Null when CS2 was never started.</summary>
    public string? VideoSettings()
    {
        string users = Path.Combine(SteamFolder, "userdata"); if (!Directory.Exists(users)) return null;
        string own = long.TryParse(Engine.DemoManager.OwnSteamId(this), out long id) ? ((uint)id).ToString(Core.Numbers.Invariant) : ""; // Steam names the folders after the lower half of the number
        return Directory.GetDirectories(users).Select(u => (Own: Path.GetFileName(u) == own, File: Path.Combine(u, "730", "local", "cfg", "cs2_video.txt")))
            .Where(u => File.Exists(u.File)).OrderByDescending(u => u.Own).ThenByDescending(u => File.GetLastWriteTimeUtc(u.File)).Select(u => u.File).FirstOrDefault();
    }
}

/// <summary>All in seconds.</summary>
public sealed record Timing
{
    public double Dust2Measured { get; init; } = Core.MeasuredPart.Dust2Seconds;
    public double Dust2Load { get; init; } = 120;
    public double Dust2Finish { get; init; } = 150;
    public double DemoWarmUp { get; init; } = 10;
    public double DemoMeasured { get; init; } = 60;
    public double DemoTail { get; init; } = Core.MeasuredPart.DemoTailSeconds;
    public double DemoLoad { get; init; } = 240;
    /// <summary>So long after its start CS2 may lose the focus without harm, because it still loads.</summary>
    public double FocusGrace { get; init; } = 15;
    public double BetweenRuns { get; init; } = 5;
    /// <summary>CS2 gets this long to come to the front by itself.</summary>
    public double ShowGame { get; init; } = 4;
    public double Frozen { get; init; } = 30;
    public double CloseGame { get; init; } = 15;
    /// <summary>When nothing at all is written for so long, a recording is stuck.</summary>
    public double VideoStuck { get; init; } = 300;
    /// <summary>So long another program may hold a finished video, such as a virus scanner.</summary>
    public double FilmHeld { get; init; } = 10;
}
