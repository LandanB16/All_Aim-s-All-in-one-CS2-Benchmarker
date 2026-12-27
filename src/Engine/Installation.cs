using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;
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
    /// <summary>Our own build of PresentMon, which knows the same commands and writes the same columns.</summary>
    public string OwnFrames { get; init; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "tools", "cs2-frames.exe");
    /// <summary>The program that records the frames of a test.</summary>
    public string Recorder(OwnTools tools) => tools.Frames ? OwnFrames : PresentMon;
    public string LatencyMon { get; init; } = @"C:\Program Files\LatencyMon\LatMon.exe";
    /// <summary>Our own program for the same. It comes with the app.</summary>
    public string OwnLatency { get; init; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "tools", "cs2-latency.exe");
    public string HwInfo { get; init; } = @"C:\Program Files\HWiNFO64\HWiNFO64.EXE";
    public string HwInfoSettings { get; init; } = @"C:\Program Files\HWiNFO64\HWiNFO64.INI";
    /// <summary>Below HKEY_CURRENT_USER.</summary>
    public string HwInfoKey { get; init; } = @"SOFTWARE\HWiNFO64";
    /// <summary>Our own program for the same.</summary>
    public string OwnSensors { get; init; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "tools", "cs2-sensors.exe");
    /// <summary>Below HKEY_LOCAL_MACHINE. The driver through which our own program reads the CPU and the board writes there that it is installed.</summary>
    public string SensorDriver { get; init; } = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
    public string TrayKey { get; init; } = @"Control Panel\NotifyIconSettings";
    public string DemoManager { get; init; } = Path.Combine(Local, "Programs", "cs-demo-manager", "csdm.cmd");
    public string DemoAnalyzer { get; init; } = Path.Combine(Local, "Programs", "cs-demo-manager", "resources", "static", "csda.exe");
    /// <summary>Our own program that reads and plays demos.</summary>
    public string OwnDemo { get; init; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "tools", "cs2-demo.exe");
    /// <summary>The program that reads a demo.</summary>
    public string DemoReader(OwnTools tools) => tools.Demos ? OwnDemo : DemoAnalyzer;
    public string DemoManagerSettings { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".csdm", "settings.json");
    /// <summary>Where the demos of professional matches are. CS2 can only play a demo from a folder with a plain name.</summary>
    public string ProDemos { get; init; } = Path.Combine(Engine.DemoManager.SafeFolder, "Pro");
    /// <summary>Where the browser puts its files. Empty for the usual places.</summary>
    public string Downloads { get; init; } = "";
    /// <summary>The public pages that the user can look at in the app.</summary>
    public string Hltv { get; init; } = "https://www.hltv.org";
    public string FaceitSite { get; init; } = "https://www.faceit.com";
    /// <summary>The DNS that says which computers only have ads.</summary>
    public string AdDns { get; init; } = "https://dns.adguard-dns.com/resolve";
    /// <summary>Whether the user does not want cookies.</summary>
    public Func<bool> CookiesBlocked { get; init; } = CookieChoice.Blocked;
    /// <summary>The cookies of those pages.</summary>
    public string WebData => Path.Combine(StateFolder, "web");
    /// <summary>Windows' own program that unpacks files, and another one that knows more kinds of them.</summary>
    public string Tar { get; init; } = Path.Combine(Environment.SystemDirectory, "tar.exe");
    public string SevenZip { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
    /// <summary>The name of the recording session. Another one keeps the tests away from a real recording.</summary>
    public string Session { get; init; } = "XosCs2Bench";
    /// <summary>What has to be put back after a test or a crash is kept here.</summary>
    public string StateFolder { get; init; } = "";
    public Timing Times { get; init; } = new();
    internal PowerPlans Power { get; init; } = new();

    static string FindSteam()
    {
        const string Usual = @"C:\Program Files (x86)\Steam"; using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); // Steam writes there where it is. An old folder can be left at the usual place
        return k?.GetValue("SteamPath") is string own && File.Exists(Path.Combine(own, "steam.exe")) && Path.GetFullPath(own) is string full && !full.Equals(Usual, StringComparison.OrdinalIgnoreCase) ? full : Usual;
    }

    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>
    /// The PowerShell version keeps its copies in the folder "lib". When it is there, the same folder is used, so that each version can put back
    /// what the other one left behind.
    /// </summary>
    public static Installation For(string root) { string home = Home ?? root; return InTests ?? new() { StateFolder = Path.Combine(home, Directory.Exists(Path.Combine(home, "lib")) ? "lib" : "bin") }; }

    /// <summary>The folder of the app. The copies of the settings stay there when the results are somewhere else. Null when the results are there too, or in tests.</summary>
    public static string? Home { get; set; }

    /// <summary>A PC with stand-ins, for the tests of the window.</summary>
    internal static Installation? InTests { get; set; }

    public string Steam => Path.Combine(SteamFolder, "steam.exe");
    /// <summary>
    /// CS2 can be in any library of Steam, also on another drive. Steam writes down in which one it is. After CS2 was moved, its old folder can still be there with the
    /// cfg files of the user, so a folder alone does not count when Steam names another one. When CS2 is nowhere, this is the usual place.
    /// </summary>
    string Library
    {
        get
        {
            static bool HasGame(string library) => Directory.Exists(GameIn(library)); string text = ""; try { text = File.ReadAllText(Path.Combine(SteamFolder, "steamapps", "libraryfolders.vdf")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            var all = Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\"((?:(?!\"path\")[\\s\\S])*)").Cast<Match>().Select(m => (Folder: m.Groups[1].Value.Replace(@"\\", @"\"), Listed: Regex.IsMatch(m.Groups[2].Value, "\"apps\"\\s*\\{\\s*(?:\"\\d+\"\\s+\"\\d*\"\\s*)*?\"730\"\\s"))).ToList();
            try { return all.Where(l => l.Listed).Select(l => l.Folder).FirstOrDefault(HasGame) ?? all.Select(l => l.Folder).Prepend(SteamFolder).FirstOrDefault(HasGame) ?? SteamFolder; } catch (ArgumentException) { return SteamFolder; } // no path at all
        }
    }
    static string GameIn(string library) => Path.Combine(library, "steamapps", "common", "Counter-Strike Global Offensive", "game", "csgo");
    public string Csgo => GameIn(Library);
    /// <summary>The program of the game itself. Only our own player of demos starts it directly.</summary>
    public string Game => Path.GetFullPath(Path.Combine(Csgo, "..", "bin", "win64", "cs2.exe"));
    /// <summary>CS2 writes it at the end of a part of a demo.</summary>
    public string DemoProfile => Path.Combine(Csgo, "timedemo_profile.csv");
    /// <summary>The CS2 that CS Demo Manager starts. The user can have chosen another one there than that of Steam.</summary>
    public string DemoCsgo
    {
        get
        {
            try
            {
                if (File.Exists(DemoManagerSettings) && (Json.Parse(File.ReadAllText(DemoManagerSettings)) as Json.Map)?.Child("playback") is Json.Map p && p.Flag("customCs2LocationEnabled") == true && p.Text("cs2ExecutablePath") is { Length: > 0 } exe)
                    return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!, "..", "..", "csgo")); // from game\bin\win64\cs2.exe
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException) { }
            return Csgo;
        }
    }
    /// <summary>What CS2 runs when it starts in a Dust2 test. It is only there during the test.</summary>
    public string StartCommands => Path.Combine(Csgo, "cfg", "cs2bench_start.cfg");
    public string ConsoleLog => Path.Combine(Csgo, "console.log");
    public string MapData => Path.Combine(Library, "steamapps", "workshop", "content", "730", MapId, "publish_data.txt");
    public string HwInfoBackup => Path.Combine(StateFolder, "hwinfo-backup");
    public string VideoBackup => Path.Combine(StateFolder, "video-backup");
    /// <summary>Names the power plan of the user while a test uses another one.</summary>
    public string PowerState => Path.Combine(StateFolder, "power-plan.json");
    public string RecordingBackup => Path.Combine(StateFolder, "recording-backup");
    /// <summary>The settings of the user themselves, during a recording.</summary>
    public string OwnBackup => Path.Combine(StateFolder, "settings-backup");
    /// <summary>An unfinished recording: where its files are, and where its video belongs.</summary>
    public string RecordingState => Path.Combine(StateFolder, "recording.json");
    /// <summary>CS Demo Manager starts CS2 with this folder for the settings of the game. It may not exist.</summary>
    public string RecordingFolder => Path.Combine(Path.GetDirectoryName(DemoManagerSettings)!, "cfg", "cfg");
    /// <summary>Our own player of demos starts CS2 with this folder for the settings of the game. It only exists during a test.</summary>
    public string DemoSettings => Path.Combine(StateFolder, "demo-cs2");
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
    /// <summary>So long CS2 and the programs that look at its files get to let go of the plugin of CS Demo Manager.</summary>
    public double PluginHeld { get; init; } = 20;
}
