using System.IO;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Whole tests against stand-in programs. They show that the engine starts, follows, records, saves and puts everything back, not that the real programs still look the same.</summary>
public class WholeRunTests
{
    [Fact]
    public void Dust2_with_LatencyMon()
    {
        using var pc = new StandIns("changes video"); EngineRequest request = pc.Request(TestKind.Dust2) with { Details = true, Runs = 2 };
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        List<CsvTable.Row> rows = CsvTable.Read(pc.Result("dust2_results.csv")).Rows; Assert.Equal(new[] { "1", "2" }, rows.Select(r => r["Run"])); CsvTable.Row row = rows[0];
        Assert.Equal(("a test", "1280x720", "22.5", "1.42.0.2", "1796867693", "closed"), (row["Label"], row["Resolution"], row["StartFrameMs"], row["Game"], row["Map"], row["SteamWindows"])); Assert.InRange(row.Number("AvgFps")!.Value, 400, 600);
        RunData data = RunData.Load(RunCatalog.Load(request.Root, TestKind.Dust2)[0].Runs[0]); Assert.True(data.Certain); Assert.Equal(row["Frames"], data.Count.ToString()); Assert.Equal(2.5, data.Length, 1);
        Assert.Equal(4, pc.Said.Count(m => m.Kind == MessageKind.Unit || m.Kind == MessageKind.Scored) - 1); Assert.Equal(2, pc.Said.Count(m => m.Text.Contains("CS2 had changed your video settings")) + 1);
        foreach (string file in new[] { "run1-console.txt", "run1-vprof.csv", "run1-part.json", "details-latencymon-report.txt", "details-latencymon-5-cpus.png" }) Assert.True(File.Exists(Path.Combine(request.Folder, file)), $"{file} is missing\n{pc.Log}");
        Assert.InRange(DpcReport.Read(Path.Combine(request.Folder, "details-latencymon-report.txt")).Seconds, 2, 5); Assert.DoesNotContain(pc.Said, m => m.Kind == MessageKind.Problem); Assert.Empty(Directory.GetFiles(request.Folder, "*.csv.*.txt"));
        PcState state = PcState.Read(request.Folder)!; foreach (string known in new[] { "processor", "Windows build", "Game Mode" }) Assert.Contains(state.Values, v => v.Key == known); Assert.DoesNotContain(state.Values, v => v.Value.Contains(Environment.UserName) || v.Value.Contains(Environment.MachineName));
        Assert.Contains("-applaunch 730 -condebug +exec cs2bench_start +map_workshop 3240880604 de_dust2", File.ReadAllText(pc.Folder["launches.txt"])); Assert.StartsWith("fps_max -1", File.ReadAllText(pc.Folder["start-commands.txt"])); Assert.Equal("-1", row["FpsMax"]); Assert.Contains("CS2 runs with fps_max -1", pc.Log); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_warm_up_run_of_a_demo_is_played_first_and_never_counts(bool ownPlayer)
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(TestKind.Demo) with { Runs = 1, WarmUp = true, Tools = new OwnTools { Demos = ownPlayer } }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        Assert.Equal("1", Assert.Single(CsvTable.Read(pc.Result("results.csv")).Rows)["Run"]); Assert.Equal(new[] { "Warm-up run (not scored) ...", "Run 1 of 1 ..." }, pc.Said.Where(m => m.Kind == MessageKind.Unit).Select(m => m.Text)); Assert.Contains("FPS average while the PC warms up", pc.Log);
        Assert.Equal(2, File.ReadAllLines(pc.Folder["watched.txt"]).Length); Assert.True(File.Exists(Path.Combine(request.Folder, "warmup.csv"))); Assert.Single(RunCatalog.Load(request.Root, TestKind.Demo)[0].Runs); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_warm_up_run_of_Dust2_is_played_first_and_never_counts()
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(TestKind.Dust2) with { Runs = 1, WarmUp = true }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        Assert.Equal("1", Assert.Single(CsvTable.Read(pc.Result("dust2_results.csv")).Rows)["Run"]); Assert.Equal(new[] { "Warm-up run (not scored) ...", "Run 1 of 1 ..." }, pc.Said.Where(m => m.Kind == MessageKind.Unit).Select(m => m.Text));
        Assert.Equal(2, File.ReadAllLines(pc.Folder["launches.txt"]).Length); Assert.True(File.Exists(Path.Combine(request.Folder, "warmup.csv"))); Assert.Single(RunCatalog.Load(request.Root, TestKind.Dust2)[0].Runs); pc.AssertCleanedUp();
    }

    static string Told(StandIns pc) => string.Join(" ", File.ReadAllLines(pc.Folder["monitor.txt"]));

    [Theory]
    [InlineData(TestKind.Dust2, "details-latencymon-report.txt")]
    [InlineData(TestKind.Demo, "latencymon-report.txt")]
    public void Our_own_latency_monitor_takes_the_place_of_LatencyMon(TestKind test, string name)
    {
        using var pc = new StandIns(); File.Delete(pc.At.LatencyMon); EngineRequest request = pc.Request(test) with { Details = true, Tools = new OwnTools { Latency = true } }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        DpcReport r = DpcReport.Read(Path.Combine(request.Folder, name)); Assert.Equal((DpcReport.Own, 90.5), (r.Program, r.LongestDpc)); Assert.InRange(r.Seconds, 2, 5); Assert.Equal("open start stop save close", Told(pc)); Assert.Empty(Directory.GetFiles(request.Folder, "*latencymon*.png"));
        Assert.DoesNotContain("LatencyMon", pc.Log); if (test == TestKind.Demo) Assert.Contains("Unit: cs2-latency run ...", pc.Log); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData(TestKind.Dust2, "details", "details-latencymon")]
    [InlineData(TestKind.Demo, "latencymon", "latencymon")]
    public void The_latency_monitor_can_measure_several_times(TestKind test, string frames, string first)
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(test) with { Details = true, LatencyRuns = 2, Tools = new OwnTools { Latency = true } }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        foreach (string file in new[] { $"{frames}.csv", $"{first}-report.txt", "extra2.csv", "extra2-latencymon-report.txt" }) Assert.True(File.Exists(Path.Combine(request.Folder, file)), $"{file} is missing\n{pc.Log}"); Assert.Equal("open start stop save close open start stop save close", Told(pc)); Assert.Contains("run 2 of 2", pc.Log); pc.AssertCleanedUp();
    }

    /// <summary>The scored runs are saved before, so nothing happens to them.</summary>
    [Theory]
    [InlineData(TestKind.Dust2, "dust2_results.csv")]
    [InlineData(TestKind.Demo, "results.csv")]
    public void Our_own_latency_monitor_can_die_without_harm(TestKind test, string results)
    {
        using var pc = new StandIns("monitor dies"); EngineRequest request = pc.Request(test) with { Details = true, Tools = new OwnTools { Latency = true } }; Assert.True(pc.Run(request) == EngineExit.ExtraRunFailed, pc.Log);
        Assert.Contains("This run failed: The latency monitor ended by itself. The trace could not be read completely", pc.Log); Assert.Single(CsvTable.Read(pc.Result(results)).Rows); Assert.Empty(Directory.GetFiles(request.Folder, "*latencymon-report.txt")); pc.AssertCleanedUp();
    }

    /// <summary>It has to end by itself then. By force its trace would stay behind and cost FPS.</summary>
    [Theory]
    [InlineData(TestKind.Dust2, "dust2_results.csv")]
    [InlineData(TestKind.Demo, "results.csv")]
    public void A_test_can_be_stopped_while_our_own_latency_monitor_measures(TestKind test, string results)
    {
        using var pc = new StandIns(); ThreadPool.QueueUserWorkItem(_ => { while (!File.Exists(pc.Folder["measuring.txt"])) Thread.Sleep(20); using var window = new StopSignal(pc.At.Session); window.Stop(true); });
        Assert.True(pc.Run(pc.Request(test) with { Details = true, Tools = new OwnTools { Latency = true } }) == EngineExit.Stopped, pc.Log); Assert.Equal("open start close", Told(pc)); Assert.Single(CsvTable.Read(pc.Result(results)).Rows); pc.AssertCleanedUp();
    }

    /// <summary>Our own program measures only once, so the second try needs a new one. Otherwise the report would be about the run that was spoiled.</summary>
    [Theory]
    [InlineData(false, "LatencyMon")]
    [InlineData(true, "cs2-latency")]
    public void A_spoiled_demo_is_measured_again(bool own, string program)
    {
        using var pc = new StandIns("hides in the second demo"); EngineRequest request = pc.Request(TestKind.Demo) with { Details = true, Tools = new OwnTools { Latency = own } }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Contains($"Unit: {program} run ...", pc.Log);
        Assert.Contains("Another window took over during the test. Trying once more", pc.Log); if (own) Assert.Equal("open start stop close open start stop save close", Told(pc)); DpcReport r = DpcReport.Read(Path.Combine(request.Folder, "latencymon-report.txt")); Assert.Equal(program, r.Program); Assert.InRange(r.Seconds, 2, 5); pc.AssertCleanedUp();
    }

    [Fact]
    public void Dust2_with_HWiNFO64()
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(TestKind.Dust2) with { HwInfoOnly = true, Width = 1920 }; pc.Folder.Write("behavior.txt", "wrong size does not matter");
        Assert.Equal(EngineExit.Failed, pc.Run(request)); Assert.Contains("CS2 ran at 1920x1080 instead of 1920x720", pc.Log); pc.AssertCleanedUp(); // another size than wanted is refused
        pc.Folder.Write("behavior.txt", ""); pc.Said.Clear(); request = request with { Width = 1280 };
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Contains("HWiNFO64 logged 2 values", pc.Log);
        CsvTable t = CsvTable.Read(Path.Combine(request.Folder, "hwinfo-summary.csv")); Assert.Equal(new[] { "Core Clocks (avg)", "GPU Core Load" }, t.Rows.Select(r => r["Sensor"])); Assert.Equal("HWiNFO64", t.Rows[0]["Program"]); Assert.False(File.Exists(request.Results)); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData(TestKind.Dust2)]
    [InlineData(TestKind.Demo)]
    public void High_performance_is_used_only_during_the_test(TestKind test)
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(test); Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Empty(pc.Power.Used); // off until the user wants it
        request = request with { HighPower = true, Label = "fast" }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Equal(new[] { PowerPlan.High, PretendPower.Balanced }, pc.Power.Used); Assert.Contains("Power plan: High performance until this test ends, then Balanced again", pc.Log); pc.AssertCleanedUp();
        Assert.True(pc.Run(request with { Label = "stopped" }, 300) == EngineExit.Stopped, pc.Log); Assert.Equal(4, pc.Power.Used.Count); pc.AssertCleanedUp();
        pc.Power.HasHigh = false; Assert.Contains(BenchTest.Problems(pc.At, request with { Label = "b" }), p => p.Contains("no power plan \"High performance\"")); Assert.DoesNotContain(BenchTest.Problems(pc.At, request with { Label = "b", HighPower = false }), p => p.Contains("power plan"));
    }

    static string ToldSensors(StandIns pc) => string.Join(" ", File.ReadAllLines(pc.Folder["sensors.txt"]));
    /// <summary>CapFrameX is not installed, so only our own recorder can have made the recording.</summary>
    [Theory]
    [InlineData(TestKind.Dust2)]
    [InlineData(TestKind.Demo)]
    public void Our_own_recorder_takes_the_place_of_PresentMon(TestKind test)
    {
        using var pc = new StandIns("loses frames"); File.Delete(pc.At.PresentMon); EngineRequest request = pc.Request(test) with { Tools = new OwnTools { Frames = true } };
        Assert.Contains(BenchTest.Problems(pc.At, request with { Tools = new() }), p => p.Contains("PresentMon.exe (it comes with CapFrameX)")); Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); pc.AssertCleanedUp(1);
        Assert.Contains(pc.Said, m => m.Kind == MessageKind.Problem && m.Text.StartsWith("cs2-frames missed some frames in run 1")); Assert.Single(CsvTable.Read(pc.Result(test == TestKind.Dust2 ? "dust2_results.csv" : "results.csv")).Rows); File.Delete(pc.At.OwnFrames); Assert.Contains(BenchTest.Problems(pc.At, request with { Label = "b" }), p => p == $"Not found: {pc.At.OwnFrames}");
    }

    static EngineRequest OwnSensorRun(StandIns pc, TestKind test) => pc.Request(test) with { HwInfoOnly = true, Tools = new OwnTools { Sensors = true } };

    /// <summary>The files have the same names, so the pages find old and new results in the same way.</summary>
    [Theory]
    [InlineData(TestKind.Dust2, "sensors warn", 1)]
    [InlineData(TestKind.Demo, "", 0)]
    public void Our_own_sensor_log_takes_the_place_of_HWiNFO64(TestKind test, string behavior, int problems)
    {
        using var pc = new StandIns(behavior); File.Delete(pc.At.HwInfo); EngineRequest request = OwnSensorRun(pc, test); Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Equal("open stop", ToldSensors(pc)); Assert.DoesNotContain("HWiNFO64", pc.Log);
        foreach (string said in new[] { "Unit: cs2-sensors run (not scored) ...", "cs2-sensors logged 3 values", "FPS average while cs2-sensors was running" }) Assert.Contains(said, pc.Log); if (problems > 0) Assert.Contains("Problem: cs2-sensors says: The driver PawnIO is not installed, so some values are missing.", pc.Log);
        CsvTable t = CsvTable.Read(Path.Combine(request.Folder, "hwinfo-summary.csv")); Assert.Equal(("cs2-sensors", "Core Clocks (avg)", "CPU", "\u00B0C", ""), (t.Rows[0]["Program"], t.Rows[0]["Sensor"], t.Rows[0]["Device"], t.Rows[2]["Unit"], t.Rows[2]["Average"])); Assert.True(HwLog.Read(Path.Combine(request.Folder, "hwinfo.csv")).Times.Length >= 10); Assert.False(File.Exists(request.Results)); pc.AssertCleanedUp(problems);
    }

    [Theory]
    [InlineData(TestKind.Dust2, "sensor log dies", EngineExit.Done, "Text:   cs2-sensors ended during the test. The disk is full. Trying once more", "open open stop")]
    [InlineData(TestKind.Demo, "sensor log dies", EngineExit.Done, "Text:   cs2-sensors ended during the test. The disk is full. Trying once more", "open open stop")]
    [InlineData(TestKind.Dust2, "sensor log always dies", EngineExit.Failed, "Error: cs2-sensors ended during the test. The disk is full", "open open")]
    public void A_run_without_its_whole_sensor_log_does_not_count(TestKind test, string behavior, EngineExit exit, string message, string told)
    {
        using var pc = new StandIns(behavior); EngineRequest request = OwnSensorRun(pc, test); Assert.True(pc.Run(request) == exit, pc.Log); Assert.Contains(message, pc.Log); Assert.Equal(told, ToldSensors(pc)); Assert.Equal(exit == EngineExit.Done, File.Exists(Path.Combine(request.Folder, "hwinfo-summary.csv"))); pc.AssertCleanedUp();
    }

    [Fact]
    public void CS2_is_not_started_without_the_sensor_log()
    {
        using var pc = new StandIns("no sensors at all"); Assert.True(pc.Run(OwnSensorRun(pc, TestKind.Dust2)) == EngineExit.Failed, pc.Log); Assert.Contains("cs2-sensors ended by itself. Access to the hardware was denied", pc.Log); Assert.False(File.Exists(pc.Folder["launches.txt"])); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData(TestKind.Dust2, true)]
    [InlineData(TestKind.Demo, false)]
    public void A_test_can_be_stopped_while_our_own_sensor_log_runs(TestKind test, bool byInput)
    {
        using var pc = new StandIns("changes video"); Assert.True(pc.Run(OwnSensorRun(pc, test), 2000, byInput) == EngineExit.Stopped, pc.Log); Assert.True(File.Exists(pc.Folder["logging.txt"])); Assert.Equal("open stop", ToldSensors(pc)); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_demo()
    {
        using var pc = new StandIns("changes own"); EngineRequest request = pc.Request(TestKind.Demo); string cloud = pc.Folder[@"userdata\1\730\remote\cs2_user_convars_0_slot0.vcfg"]; SafeFile.WriteNew(cloud, new byte[] { 1 });
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(cloud)); // CS2 has written to it
        CsvTable.Row row = Assert.Single(CsvTable.Read(pc.Result("results.csv")).Rows); Assert.Equal(("my demo.dem", "1280x720", "3", "2", "True"), (row["Demo"], row["Resolution"], row["Round"], row["Seconds"], row["OwnResolution"]));
        Assert.Contains("--focus-player 76561198000000011", File.ReadAllText(pc.Folder["watched.txt"])); Assert.Contains($"--tick {row["StartTick"]} ", File.ReadAllText(pc.Folder["watched.txt"]));
        Assert.True(RunData.Load(RunCatalog.Load(request.Root, TestKind.Demo)[0].Runs[0]).Certain); pc.AssertCleanedUp();
    }

    [Fact]
    public void Another_window_spoils_a_run_and_it_is_repeated()
    {
        using var pc = new StandIns("pause menu, loses frames"); Assert.True(pc.Run(pc.Request(TestKind.Dust2)) == EngineExit.Done, pc.Log);
        Assert.Contains("opened its pause menu. Trying once more", pc.Log); Assert.Single(CsvTable.Read(pc.Result("dust2_results.csv")).Rows); Assert.Equal(2, File.ReadAllLines(pc.Folder["launches.txt"]).Length); Assert.Contains("PresentMon missed some frames in run 1, so do not trust its numbers: warning: 7 ETW events were lost.", pc.Log); pc.AssertCleanedUp(problems: 1); // said once, not for the run that was thrown away
    }

    [Theory]
    [InlineData("crash", "CS2 closed before the benchmark finished")]
    [InlineData("never ends", "did not finish within 12 s")]
    [InlineData("short", "s were recorded")]
    public void A_failed_run_is_named_and_cleaned_up(string behavior, string message)
    {
        using var pc = new StandIns(behavior + ", changes video"); Assert.Equal(EngineExit.Failed, pc.Run(pc.Request(TestKind.Dust2)));
        Assert.Contains(message, pc.Log); Assert.False(File.Exists(pc.Result("dust2_results.csv"))); Assert.Contains("   at ", File.ReadAllText(Path.Combine(pc.Request(TestKind.Dust2).Folder, "error.txt"))); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData(TestKind.Dust2, false, 200)]
    [InlineData(TestKind.Dust2, true, 2500)]
    [InlineData(TestKind.Demo, false, 1500)]
    public void A_test_can_be_stopped_at_any_moment(TestKind test, bool hwinfo, int after)
    {
        using var pc = new StandIns("changes video"); Assert.True(pc.Run(pc.Request(test) with { HwInfoOnly = hwinfo }, after, byInput: hwinfo) == EngineExit.Stopped, pc.Log); pc.AssertCleanedUp();
    }

    /// <summary>Steam can take longer than the test waits, for example with an update of CS2. The CS2 that opens then has the size of the test and can save it. This takes a minute.</summary>
    [Fact]
    public void A_CS2_that_opens_after_the_test_does_not_cost_the_own_resolution()
    {
        using var pc = new StandIns(); File.Delete(pc.Folder["cs2.exe"]); /* Steam is told to start it, and nothing opens */ ThreadPool.QueueUserWorkItem(_ => { while (!File.Exists(pc.Folder["launches.txt"])) Thread.Sleep(50); using var window = new StopSignal(pc.At.Session); window.Stop(false); });
        Assert.True(pc.Run(pc.Request(TestKind.Dust2) with { Width = 1920, Height = 1080 }) == EngineExit.Stopped, pc.Log); Assert.Contains("-w 1920 -h 1080", File.ReadAllText(pc.Folder["launches.txt"])); Assert.Contains("has not opened within a minute", pc.Log);
        Assert.True(Directory.Exists(pc.At.VideoBackup), pc.Log); Assert.Contains("CS2 can still change them", pc.Log); File.WriteAllText(pc.VideoFile, "\"setting.defaultres\" \"1920\""); // the late CS2 has closed
        List<string> said = new(); var start = new Thread(() => said = EngineChecks.Repair(pc.At, 1)); start.Start(); start.Join(); Assert.Contains("video settings from before it were put back", Assert.Single(said)); pc.AssertCleanedUp(problems: 2);
    }

    /// <summary>With an update that is still open, Steam installs it first and then starts the new version.</summary>
    [Theory]
    [InlineData(TestKind.Dust2, "launches.txt", "dust2_results.csv")]
    [InlineData(TestKind.Demo, "watched.txt", "results.csv")]
    public void The_version_that_ran_is_saved(TestKind test, string started, string results)
    {
        using var pc = new StandIns(); ThreadPool.QueueUserWorkItem(_ => { while (!File.Exists(pc.Folder[started])) Thread.Sleep(20); File.WriteAllText(Path.Combine(pc.At.Csgo, "steam.inf"), "PatchVersion=1.42.0.3\n"); File.WriteAllText(pc.At.MapData, "\"publish_time\" \"1796867694\""); });
        Assert.True(pc.Run(pc.Request(test)) == EngineExit.Done, pc.Log); CsvTable.Row row = Assert.Single(CsvTable.Read(pc.Result(results)).Rows); Assert.Equal("1.42.0.3", row["Game"]); if (test == TestKind.Dust2) Assert.Equal("1796867694", row["Map"]); pc.AssertCleanedUp();
    }

    /// <summary>CS Demo Manager cannot remove its plugin while another program looks at it, such as a virus scanner, and it says nothing about that.</summary>
    [Fact]
    public void The_plugin_is_gone_after_a_demo_that_went_well()
    {
        using var pc = new StandIns(); string info = Path.Combine(pc.At.Csgo, "gameinfo.gi"), command = pc.Folder["csdm.cmd"]; SafeFile.WriteNew(Path.Combine(pc.At.Csgo, @"csdm\bin\server.dll"), new byte[] { 1 }); pc.Folder.Write("changed.gi", StandIns.Info.Replace("Game\tcsgo\n", "Game\tcsgo/csdm\n\t\t\tGame\tcsgo\n"));
        File.WriteAllText(command, File.ReadAllText(command).Replace("echo Counter-Strike closed", $"copy /y \"%~dp0changed.gi\" \"{info}\" >nul\r\necho Counter-Strike closed")); Assert.True(pc.Run(pc.Request(TestKind.Demo)) == EngineExit.Done, pc.Log); pc.AssertCleanedUp();
    }

    // ---------- our own player of demos. CS Demo Manager is not installed in any of these ----------

    static EngineRequest OwnDemo(StandIns pc) => pc.Request(TestKind.Demo) with { Tools = new OwnTools { Demos = true } };
    static string[] Watched(StandIns pc) => File.ReadAllLines(pc.Folder["watched.txt"]);

    [Fact]
    public void Our_own_player_takes_the_place_of_CS_Demo_Manager()
    {
        using StandIns pc = new StandIns("changes own").WithoutManager(); EngineRequest request = OwnDemo(pc) with { Runs = 2 }; string cloud = pc.Folder[@"userdata\1\730\remote\cs2_user_convars_0_slot0.vcfg"], keys = Path.Combine(Path.GetDirectoryName(pc.VideoFile)!, "cs2_user_keys_0_slot0.vcfg"); SafeFile.WriteNew(cloud, new byte[] { 1 }); File.WriteAllText(keys, "my keys");
        SafeFile.WriteNew(Path.Combine(pc.At.DemoSettings, "cfg", "old.txt"), new byte[] { 1 }); /* an earlier test has left it */ Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(cloud)); Assert.Equal("my keys", File.ReadAllText(keys));
        List<CsvTable.Row> rows = CsvTable.Read(pc.Result("results.csv")).Rows; Assert.Equal(2, rows.Count); CsvTable.Row row = rows[0]; Assert.Equal(("my demo.dem", "1280x720", "3", "2", "True", "me"), (row["Demo"], row["Resolution"], row["Round"], row["Seconds"], row["OwnResolution"], row["Player"]));
        string told = $"play --demo {request.DemoFile} --from {row["StartTick"]} --to {row.Number("StartTick") + 4 * 64} --rate 64 --game {pc.At.Game} --settings {pc.At.DemoSettings} --width 1280 --height 720 --player 4"; Assert.Equal(2, Watched(pc).Length); Assert.All(Watched(pc), l => Assert.StartsWith(told, l));
        Assert.Contains($"cs2_user_keys_0_slot0.vcfg: my keys\ncs2_video.txt: {StandIns.Video}", File.ReadAllText(pc.Folder["settings-in-use.txt"])); Assert.Contains("Playback: 1280x720 fullscreen", pc.Log); Assert.DoesNotContain("CS Demo Manager", pc.Log); Assert.True(RunData.Load(RunCatalog.Load(request.Root, TestKind.Demo)[0].Runs[0]).Certain); pc.AssertCleanedUp();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(pc.Log, "CS2 runs with fps_max -1")); // said once, not for every run
    }

    [Fact]
    public void A_demo_test_says_when_CS2_made_another_limit_of_the_FPS()
    {
        using StandIns pc = new StandIns("other limit").WithoutManager(); Assert.True(pc.Run(OwnDemo(pc)) == EngineExit.Done, pc.Log);
        Assert.Contains("CS2 was told fps_max -1 and made it fps_max 0", pc.Log); pc.AssertCleanedUp();
    }

    [Fact]
    public void Another_window_spoils_a_demo_of_our_own_player_and_it_is_repeated()
    {
        using StandIns pc = new StandIns("hides in a demo").WithoutManager(); Assert.True(pc.Run(OwnDemo(pc)) == EngineExit.Done, pc.Log); Assert.Contains("Another window took over during the test. Trying once more", pc.Log); Assert.Equal(2, Watched(pc).Length); Assert.Single(CsvTable.Read(pc.Result("results.csv")).Rows); pc.AssertCleanedUp();
    }

    /// <summary>When the game is closed, it ends by itself and puts everything back. Only one that hangs is ended by force, which takes half a minute.</summary>
    [Theory]
    [InlineData("changes video", false)]
    [InlineData("changes video, player hangs", true)]
    public void A_demo_of_our_own_player_can_be_stopped(string behavior, bool byInput)
    {
        using StandIns pc = new StandIns(behavior).WithoutManager(); Assert.True(pc.Run(OwnDemo(pc), 1500, byInput) == EngineExit.Stopped, pc.Log); Assert.Single(Watched(pc)); Assert.False(File.Exists(pc.Result("results.csv"))); pc.AssertCleanedUp();
    }

    [Fact]
    public void What_our_own_player_says_is_told_when_it_fails()
    {
        using StandIns pc = new StandIns("player fails").WithoutManager(); Assert.True(pc.Run(OwnDemo(pc)) == EngineExit.Failed, pc.Log); Assert.Contains($"Error: cs2-demo did not finish the playback: The demo plays from tick {Watched(pc)[0].Split(' ').SkipWhile(a => a != "--from").ElementAt(1)} CS2 answered: fps_max = -1 CS2 did not play the part to its end: Host_Error", pc.Log); Assert.Single(Watched(pc)); Assert.False(File.Exists(pc.Result("results.csv"))); pc.AssertCleanedUp();
    }

    /// <summary>CS2 goes on without it then, and nobody has put away what CS2 has written into its folder.</summary>
    [Fact]
    public void Nothing_is_left_when_our_own_player_is_ended_by_force()
    {
        using StandIns pc = new StandIns("changes video").WithoutManager(); bool left = false; ThreadPool.QueueUserWorkItem(_ => { while (!Programs.IsRunning("cs2")) Thread.Sleep(50); Thread.Sleep(1500); left = File.Exists(pc.At.DemoProfile); Programs.KillAll("cs2-demo"); });
        Assert.True(pc.Run(OwnDemo(pc)) == EngineExit.Failed, pc.Log); Assert.True(left); Assert.Contains("Error: cs2-demo did not finish the playback: The demo plays from tick", pc.Log); pc.AssertCleanedUp();
    }

    [Fact]
    public void Our_own_player_needs_nothing_of_CS_Demo_Manager()
    {
        using StandIns pc = new StandIns().WithoutManager(); EngineRequest own = OwnDemo(pc); foreach (bool size in new[] { true, false }) Assert.Empty(BenchTest.Problems(pc.At, own with { OwnResolution = size })); Assert.Equal(new[] { pc.At.DemoManager, pc.At.DemoAnalyzer, pc.At.DemoManagerSettings }.Select(f => $"Not found: {f}"), BenchTest.Problems(pc.At, own with { Tools = new() }));
        string wrong = pc.Folder["d\u00e9mo.dem"]; Assert.Equal(new[] { $"Not found: {wrong}", DemoManager.PathProblem(wrong) }, BenchTest.Problems(pc.At, own with { DemoFile = wrong })); string info = Path.Combine(pc.At.Csgo, "gameinfo.gi"); File.AppendAllText(info, " csgo/csdm"); Assert.StartsWith("The CS Demo Manager plugin is still installed in CS2", Assert.Single(BenchTest.Problems(pc.At, own))); File.WriteAllText(info, StandIns.Info);
        File.WriteAllText(pc.VideoFile, "nothing"); Assert.Equal("Could not read the resolution in cs2_video.txt", Assert.Single(BenchTest.Problems(pc.At, own))); File.Delete(pc.VideoFile); Assert.Equal("cs2_video.txt was not found. Start CS2 once", Assert.Single(BenchTest.Problems(pc.At, own with { OwnResolution = false }))); File.WriteAllText(pc.VideoFile, StandIns.Video);
        File.Delete(pc.At.OwnDemo); Assert.Equal($"Not found: {pc.At.OwnDemo}", Assert.Single(BenchTest.Problems(pc.At, own)));
    }

    [Fact]
    public void Everything_that_is_missing_is_named_before_the_test()
    {
        using var pc = new StandIns(); File.Delete(pc.At.PresentMon); File.Delete(pc.At.LatencyMon); File.Delete(pc.At.MapData); File.AppendAllText(Path.Combine(pc.At.Csgo, "gameinfo.gi"), " csgo/csdm"); Directory.CreateDirectory(pc.Request(TestKind.Dust2).Folder);
        Assert.Equal(EngineExit.Failed, pc.Run(pc.Request(TestKind.Dust2) with { Details = true })); foreach (string part in new[] { "PresentMon.exe (it comes with CapFrameX)", "LatMon.exe", "The map is not installed", "plugin is still installed", "already used" }) Assert.Contains(part, pc.Log);
        Assert.False(File.Exists(pc.Folder["launches.txt"]));
        EngineRequest own = pc.Request(TestKind.Dust2) with { Details = true, Tools = new OwnTools { Latency = true } }; Assert.DoesNotContain(BenchTest.Problems(pc.At, own), p => p.Contains("LatMon") || p.Contains("cs2-latency")); // only the one that is used has to be there
        File.Delete(pc.At.OwnLatency); Assert.Contains($"Not found: {pc.At.OwnLatency}", BenchTest.Problems(pc.At, own)); Assert.DoesNotContain(BenchTest.Problems(pc.At, own with { Details = false }), p => p.Contains("cs2-latency"));
        EngineRequest sensors = OwnSensorRun(pc, TestKind.Dust2); File.Delete(pc.At.HwInfo); Assert.DoesNotContain(BenchTest.Problems(pc.At, sensors), p => p.Contains("HWiNFO64") || p.Contains("cs2-sensors") || p.Contains("PawnIO")); Assert.Contains($"Not found: {pc.At.HwInfo}", BenchTest.Problems(pc.At, sensors with { Tools = new() }));
        File.Delete(pc.At.OwnSensors); List<string> without = BenchTest.Problems(pc.At with { SensorDriver = pc.HwKey }, sensors); Assert.Contains($"Not found: {pc.At.OwnSensors}", without); Assert.Contains(without, p => p.Contains("https://pawnio.eu")); Assert.DoesNotContain(BenchTest.Problems(pc.At with { SensorDriver = pc.HwKey }, own), p => p.Contains("cs2-sensors") || p.Contains("PawnIO")); // it is only needed for its own run
    }

    /// <summary>It would measure too, and slow the test down.</summary>
    [Fact]
    public void An_open_LatencyMon_is_a_problem_for_our_own_one_too()
    {
        using var pc = new StandIns(); using System.Diagnostics.Process open = StandIns.Start(pc.At.LatencyMon, "", pc.Folder.Path); Assert.True(Programs.IsRunning("LatMon"));
        foreach (bool own in new[] { false, true }) Assert.Contains("LatencyMon is already open. Close it first", BenchTest.Problems(pc.At, pc.Request(TestKind.Dust2) with { Details = true, Tools = new OwnTools { Latency = own } })); Programs.Kill(open); Assert.True(open.WaitForExit(5000));
    }

    [Fact]
    public void An_open_HWiNFO64_is_a_problem_for_our_own_sensor_log_too()
    {
        using var pc = new StandIns(); pc.Folder.Write("HWiNFO64.INI", "SensorInterval=250"); using System.Diagnostics.Process open = StandIns.Start(pc.At.HwInfo, "", pc.Folder.Path); Assert.True(Programs.IsRunning("HWiNFO64"));
        foreach (bool own in new[] { false, true }) Assert.Contains("HWiNFO64 is already open and would slow the test down. Close it first", BenchTest.Problems(pc.At, pc.Request(TestKind.Dust2) with { HwInfoOnly = true, Tools = new OwnTools { Sensors = own } })); Programs.Kill(open); Assert.True(open.WaitForExit(5000));
    }
}
