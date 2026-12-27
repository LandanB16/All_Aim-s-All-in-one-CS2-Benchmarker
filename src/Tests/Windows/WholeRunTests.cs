using System.IO;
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
        Assert.Contains("-applaunch 730 -condebug +map_workshop 3240880604 de_dust2", File.ReadAllText(pc.Folder["launches.txt"])); pc.AssertCleanedUp();
    }

    [Fact]
    public void Dust2_with_HWiNFO64()
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(TestKind.Dust2) with { HwInfoOnly = true, Width = 1920 }; pc.Folder.Write("behavior.txt", "wrong size does not matter");
        Assert.Equal(EngineExit.Failed, pc.Run(request)); Assert.Contains("CS2 ran at 1920x1080 instead of 1920x720", pc.Log); pc.AssertCleanedUp(); // another size than wanted is refused
        pc.Folder.Write("behavior.txt", ""); pc.Said.Clear(); request = request with { Width = 1280 };
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Contains("HWiNFO64 logged 2 values", pc.Log);
        CsvTable t = CsvTable.Read(Path.Combine(request.Folder, "hwinfo-summary.csv")); Assert.Equal(new[] { "Core Clocks (avg)", "GPU Core Load" }, t.Rows.Select(r => r["Sensor"])); Assert.False(File.Exists(request.Results)); pc.AssertCleanedUp();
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

    [Fact]
    public void Everything_that_is_missing_is_named_before_the_test()
    {
        using var pc = new StandIns(); File.Delete(pc.At.PresentMon); File.Delete(pc.At.LatencyMon); File.Delete(pc.At.MapData); File.AppendAllText(Path.Combine(pc.At.Csgo, "gameinfo.gi"), " csgo/csdm"); Directory.CreateDirectory(pc.Request(TestKind.Dust2).Folder);
        Assert.Equal(EngineExit.Failed, pc.Run(pc.Request(TestKind.Dust2) with { Details = true })); foreach (string part in new[] { "PresentMon.exe (it comes with CapFrameX)", "LatMon.exe", "The map is not installed", "plugin is still installed", "already used" }) Assert.Contains(part, pc.Log);
        Assert.False(File.Exists(pc.Folder["launches.txt"]));
    }
}
