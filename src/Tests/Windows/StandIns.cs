using System.Diagnostics;
using System.IO;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Power plans that are only remembered. The PC of the tests keeps its own.</summary>
sealed class PretendPower : PowerPlans
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e"); public Guid Now = Balanced; public bool HasHigh = true; public List<Guid> Used { get; } = new();
    public override Guid Active() => Now;
    public override void Use(Guid plan) { Now = plan; Used.Add(plan); }
    public override bool Has(Guid plan) => plan != PowerPlan.High || HasHigh;
    public override string Name(Guid plan) => plan == Balanced ? "Balanced" : plan == PowerPlan.High ? "High performance" : "other";
}

/// <summary>A PC with stand-ins for all programs, in a folder of its own.</summary>
sealed class StandIns : IDisposable
{
    public static string Program => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "StandIn.exe");
    public TempFolder Folder { get; } = new(); public PretendPower Power { get; } = new(); public Installation At { get; } public List<EngineMessage> Said { get; } = new(); readonly Process steam; readonly string stopName = "standin" + Guid.NewGuid().ToString("N");
    public const string Info = "SearchPaths\n\t\t{\n\t\t\tGame_LowViolence\tcsgo_lv\n\t\t\tGame\tcsgo\n\t\t\tGame\tcsgo_core\n\t\t}\n"; public const string Video = "\"setting.defaultres\" \"1280\"\n\"setting.defaultresheight\" \"720\"\n", HwSettings = "[Settings]\r\nTheme=1\r\n", ManagerSettings = "{ \"playback\": { \"width\": 800, \"height\": 600, \"displayMode\": \"windowed\" } }";
    public string VideoFile => Folder[@"userdata\1\730\local\cfg\cs2_video.txt"]; public string LimitFile => Folder[@"userdata\1\730\local\cfg\cs2_machine_convars.vcfg"]; const string Limit = "\"fps_max\" \"400\""; public string HwKey { get; } = @"SOFTWARE\CS2BenchStandIn" + Guid.NewGuid().ToString("N");

    public bool NoCookies { get; set; }

    /// <param name="web">Where the public pages are. Nobody answers there unless a test wants it.</param>
    public StandIns(string behavior = "", string web = "http://127.0.0.1:9")
    {
        foreach (string name in new[] { "steam.exe", "cs2.exe", "PresentMon.exe", "cs2-frames.exe", "LatMon.exe", "cs2-latency.exe", "HWiNFO64.exe", "cs2-sensors.exe", "csda.exe", "csdmvideo.exe", "cs2-demo.exe" }) File.Copy(Program, Folder[name]);
        Directory.CreateDirectory(Folder[@"ffmpeg\bin"]); File.Copy(Program, Folder[@"ffmpeg\bin\ffmpeg.exe"]);
        const string Game = @"steamapps\common\Counter-Strike Global Offensive\game\csgo\"; string own = Folder[Game + @"..\bin\win64\cs2.exe"]; Directory.CreateDirectory(Path.GetDirectoryName(own)!); File.Copy(Program, own); // our own player starts the game there
        Folder.Write(Game + "steam.inf", "PatchVersion=1.42.0.2\n"); Folder.Write(Game + "gameinfo.gi", Info); Folder.Write(@"steamapps\workshop\content\730\" + Installation.MapId + @"\publish_data.txt", "\"publish_time\" \"1796867693\"");
        File.WriteAllText(VideoFileFolder(), Video); File.WriteAllText(LimitFile, Limit); Folder.Write("HWiNFO64.INI", HwSettings); Folder.Write("settings.json", ManagerSettings); Folder.Write("behavior.txt", behavior); Folder.Write("my demo.dem", "x");
        Folder.Write("csdm.cmd", "@echo off\r\nif \"%1\"==\"analyze\" exit /b 0\r\nif \"%1\"==\"video\" goto video\r\necho %* >> \"%~dp0watched.txt\"\r\n\"%~dp0cs2.exe\" demo 6\r\necho Counter-Strike closed\r\nexit /b 0\r\n"
            + ":video\r\n\"%~dp0csdmvideo.exe\" %3\r\nexit /b %errorlevel%\r\n");
        At = new Installation
        {
            SteamFolder = Folder.Path, PresentMon = Folder["PresentMon.exe"], OwnFrames = Folder["cs2-frames.exe"], LatencyMon = Folder["LatMon.exe"], OwnLatency = Folder["cs2-latency.exe"], HwInfo = Folder["HWiNFO64.exe"], HwInfoSettings = Folder["HWiNFO64.INI"], HwInfoKey = HwKey, OwnSensors = Folder["cs2-sensors.exe"], SensorDriver = @"SOFTWARE\Microsoft\Windows" /* is on every PC */, DemoManager = Folder["csdm.cmd"], DemoAnalyzer = Folder["csda.exe"], OwnDemo = Folder["cs2-demo.exe"],
            DemoManagerSettings = Folder["settings.json"], StateFolder = Folder["state"], ProDemos = Folder["Pro"], Downloads = Folder["downloads"], Hltv = web, FaceitSite = web, AdDns = web + "/resolve", CookiesBlocked = () => NoCookies, Session = stopName, Power = Power,
            Times = new Timing { Dust2Measured = 2.5, Dust2Load = 20, Dust2Finish = 12, DemoWarmUp = 1, DemoMeasured = 2, DemoTail = 1, DemoLoad = 20, FocusGrace = 1.5, BetweenRuns = 0.1, ShowGame = 0.5, Frozen = 4, CloseGame = 5, VideoStuck = 2, FilmHeld = 0.5 }
        };
        using (Process self = Process.GetCurrentProcess()) self.PriorityClass = ProcessPriorityClass.Normal; // a test program can run below normal, and its children would inherit that. What counts is that the engine does not lower it
        steam = Start(Folder["steam.exe"], "", Folder.Path);
    }

    /// <summary>CS Demo Manager is not installed. Nothing may make its files again.</summary>
    public StandIns WithoutManager() { foreach (string f in ManagerFiles) File.Delete(f); return this; }
    string[] ManagerFiles => new[] { At.DemoManager, At.DemoAnalyzer, At.DemoManagerSettings };

    string VideoFileFolder() { Directory.CreateDirectory(Path.GetDirectoryName(VideoFile)!); return VideoFile; }

    public static Process Start(string file, string arguments, string home)
    {
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", home); return Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false })!;
    }

    public EngineRequest Request(TestKind test) => new() { Root = Folder["results"], Test = test, Label = "a test", Runs = 1, Width = 1280, Height = 720, DemoFile = Folder["my demo.dem"], OwnResolution = true };

    /// <param name="stopAfter">Stops the test when this many milliseconds have passed since the game was started.</param>
    public EngineExit Run(EngineRequest request, int? stopAfter = null, bool byInput = false)
    {
        Directory.CreateDirectory(request.Root); Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", Folder.Path); using var stop = new StopSignal(stopName);
        if (stopAfter is int wait) ThreadPool.QueueUserWorkItem(_ => { while (!Programs.IsRunning("cs2")) Thread.Sleep(50); Thread.Sleep(wait); using var window = new StopSignal(stopName); window.Stop(byInput); });
        EngineExit exit = EngineExit.Failed; var engine = new Thread(() => { Efficiency.Quiet(true); exit = EngineMain.Run(request, stop, new Reporter(m => { lock (Said) Said.Add(m); }), At); }); engine.Start(); engine.Join(); // quiet as in the real engine
        if (File.Exists(Folder["priority.txt"])) Assert.Equal("Normal", File.ReadAllText(Folder["priority.txt"])); // the game must never inherit the low priority
        return exit;
    }

    public string Log => string.Join("\n", Said.Select(m => $"{m.Kind}: {m.Text}")) + (File.Exists(Folder["standin-errors.txt"]) ? "\n" + File.ReadAllText(Folder["standin-errors.txt"]) : "");
    public string Result(string name) => Path.Combine(Folder["results"], name);

    /// <summary>Whatever happened, everything has to be as it was before.</summary>
    public void AssertCleanedUp(int problems = 0)
    {
        foreach (string name in new[] { "cs2", "PresentMon", "cs2-frames", "LatMon", "cs2-latency", "HWiNFO64", "cs2-sensors", "cs2-demo" }) Assert.False(Programs.IsRunning(name), $"{name} still runs\n{Log}");
        Assert.Equal(PretendPower.Balanced, Power.Now); Assert.False(File.Exists(At.PowerState));
        Assert.Equal(Video, File.ReadAllText(VideoFile)); Assert.DoesNotContain("-1", File.ReadAllText(LimitFile)); /* CS2 has saved that it had no limit */ Assert.False(File.Exists(At.StartCommands)); Assert.Equal(HwSettings, File.ReadAllText(Folder["HWiNFO64.INI"])); if (ManagerFiles.Any(File.Exists)) Assert.Equal(ManagerSettings, File.ReadAllText(Folder["settings.json"])); Assert.Empty(Directory.Exists(At.StateFolder) ? Directory.GetFileSystemEntries(At.StateFolder, "demo-cs2*") : Array.Empty<string>()); Assert.False(File.Exists(At.DemoProfile));
        Assert.False(File.Exists(At.DemoManagerBackup)); Assert.False(Directory.Exists(At.HwInfoBackup)); Assert.False(Directory.Exists(At.VideoBackup)); Assert.False(Directory.Exists(At.RecordingBackup)); Assert.False(Directory.Exists(At.OwnBackup)); Assert.False(File.Exists(At.RecordingState)); Assert.Empty(Directory.Exists(At.RecordingFolder) ? Directory.GetFileSystemEntries(At.RecordingFolder) : Array.Empty<string>()); Assert.False(Directory.Exists(Path.Combine(At.Csgo, "movie"))); Assert.False(Directory.Exists(Path.Combine(At.Csgo, "csdm", "movie"))); Assert.False(File.Exists(At.ConsoleLog)); Assert.Equal(Info, File.ReadAllText(Path.Combine(At.Csgo, "gameinfo.gi"))); Assert.False(Directory.Exists(Path.Combine(At.Csgo, "csdm", "bin"))); Assert.False(File.Exists(Path.Combine(At.Csgo, "gameinfo.gi.backup"))); Assert.Equal(problems, Said.Count(m => m.Kind == MessageKind.Problem));
    }

    public void Dispose()
    {
        Programs.Kill(steam); foreach (string name in new[] { "cs2-demo", "cs2", "LatMon", "cs2-latency", "HWiNFO64", "cs2-sensors", "PresentMon", "cs2-frames" }) Programs.KillAll(name); steam.WaitForExit(3000);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(HwKey, false); Thread.Sleep(200); Folder.Dispose();
    }
}
