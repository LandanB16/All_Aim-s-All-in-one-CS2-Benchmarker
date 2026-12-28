using System.IO;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Runs that are added to a set, with stand-in programs.</summary>
public class MoreRunsEngineTests
{
    static List<CsvTable.Row> Rows(StandIns pc, TestKind test) => CsvTable.Read(pc.Result(test == TestKind.Dust2 ? "dust2_results.csv" : "results.csv")).Rows;
    static string Of(IEnumerable<CsvTable.Row> rows, string column) => string.Join(" ", rows.Select(r => r[column]));

    [Theory]
    [InlineData(TestKind.Dust2, "details")]
    [InlineData(TestKind.Demo, "latencymon")]
    public void More_runs_follow_the_last_one_and_change_no_older_file(TestKind test, string extra)
    {
        using var pc = new StandIns(); EngineRequest request = pc.Request(test) with { Details = true, Tools = new OwnTools { Latency = true } }; Assert.True(pc.Run(request) == EngineExit.Done, pc.Log);
        Dictionary<string, byte[]> old = Directory.GetFiles(request.Folder).ToDictionary(f => f, File.ReadAllBytes); Assert.Contains(BenchTest.Problems(pc.At, request), p => p.Contains("already used")); Assert.Empty(BenchTest.Problems(pc.At, request with { Append = true }));
        File.WriteAllText(Path.Combine(pc.At.Csgo, "steam.inf"), "PatchVersion=1.42.0.9\n"); pc.Said.Clear(); Assert.True(pc.Run(request with { Append = true, Runs = 2, WarmUp = test == TestKind.Dust2 }) == EngineExit.Done, pc.Log);
        List<CsvTable.Row> rows = Rows(pc, test); Assert.Equal("1 2 3", Of(rows, "Run")); Assert.Equal("1.42.0.2 1.42.0.9 1.42.0.9", Of(rows, "Game")); Assert.Single(pc.Said, m => m.Text.Contains("CS2 version (1.42.0.2, now 1.42.0.9)")); Assert.Contains("They are numbered from 2 on", pc.Log);
        foreach (KeyValuePair<string, byte[]> f in old) Assert.True(f.Value.SequenceEqual(File.ReadAllBytes(f.Key)), $"{f.Key} was changed\n{pc.Log}");
        RunSet set = Assert.Single(RunCatalog.Load(request.Root, test)); Assert.All(set.Runs, r => Assert.True(RunData.Load(r).Certain)); foreach (string file in new[] { $"{extra}.csv", "extra2.csv", "extra2-latencymon-report.txt" }) Assert.True(File.Exists(Path.Combine(request.Folder, file)), $"{file} is missing"); pc.AssertCleanedUp();
    }

    [Fact]
    public void What_would_not_measure_the_same_is_refused_before_anything_starts()
    {
        using var pc = new StandIns(); EngineRequest dust2 = pc.Request(TestKind.Dust2), demo = pc.Request(TestKind.Demo); Directory.CreateDirectory(dust2.Root); Assert.Contains(BenchTest.Problems(pc.At, dust2 with { Append = true }), p => p.Contains("There is no test named 'a test'"));
        File.WriteAllText(dust2.Results, "Label,Run,Resolution\r\na test,1,1920x1080\r\n"); Assert.Contains(BenchTest.Problems(pc.At, dust2 with { Append = true }), p => p.Contains("its resolution is 1920x1080 and this test has 1280x720"));
        File.WriteAllText(demo.Results, "Label,Run,Demo,StartTick,Round,Player\r\na test,1,my demo.dem,5,3,me\r\n"); Assert.Equal(EngineExit.Failed, pc.Run(demo with { Append = true })); Assert.Contains("its start of the demo part is 5 and this test has", pc.Log); // only known after the demo was read
        Assert.Single(Rows(pc, TestKind.Demo)); Assert.False(File.Exists(pc.Folder["watched.txt"])); pc.AssertCleanedUp();
    }

    /// <summary>The second new run is spoiled once and repeated, and the third is stopped. What was finished stays, and the next runs go on behind it.</summary>
    [Fact]
    public void A_stop_keeps_the_new_runs_and_the_next_ones_go_on_behind_them()
    {
        using var pc = new StandIns("pause menu"); EngineRequest request = pc.Request(TestKind.Dust2) with { Append = true }; Directory.CreateDirectory(request.Folder); File.WriteAllText(request.Results, "Label,Run,Resolution\r\na test,1,1280x720\r\na test,4,1280x720\r\n"); // its recordings are gone, and it has a gap
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Contains("Trying once more", pc.Log); Assert.Equal("1 4 5", Of(Rows(pc, TestKind.Dust2), "Run")); Assert.True(File.Exists(Path.Combine(request.Folder, "run5.csv"))); Assert.False(File.Exists(Path.Combine(request.Folder, "pc.json"))); Assert.True(File.Exists(Path.Combine(request.Folder, "pc5.json")));
        Assert.True(pc.Run(request, 1500) == EngineExit.Stopped, pc.Log); Assert.Equal("1 4 5", Of(Rows(pc, TestKind.Dust2), "Run")); int left = Directory.GetFiles(request.Folder, "run6.csv").Length;
        Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Equal($"1 4 5 {6 + left}", Of(Rows(pc, TestKind.Dust2), "Run")); pc.AssertCleanedUp();
    }

    /// <summary>All four steps of a change that is measured in turns. The second one is stopped, as before a restart of the app.</summary>
    [Fact]
    public void A_change_is_measured_in_turns()
    {
        using var pc = new StandIns(); string root = pc.Request(TestKind.Dust2).Root; Turns t = Turns.Begin(new BenchOptions { Dust2 = true, Label = "tuned", Runs = 1, Width = "1280", Height = "720", HwInfoAtEnd = true, Tools = new() { Sensors = true } }, root, 2);
        EngineExit Step(int? stopAfter = null)
        {
            EngineExit exit = EngineExit.Done; Assert.Empty(BenchPlan.Problems(t.NextOptions, root)); foreach (PlanStep s in BenchPlan.Make(t.NextOptions, root)) { Assert.Empty(BenchTest.Problems(pc.At, s.Request)); exit = pc.Run(s.Request, stopAfter); }
            t = AppSettings.Parse(new AppSettings { Turns = t.Advanced(root) }.ToText()).Turns!; return exit;
        }
        Assert.True(Step() == EngineExit.Done, pc.Log); Assert.Equal((1, "tuned"), (t.Done, t.NextLabel)); Assert.Equal(EngineExit.Stopped, Step(500)); Assert.Equal(1, t.Done); Assert.True(Step() == EngineExit.Done, pc.Log); Assert.Equal((2, "tuned before"), (t.Done, t.NextLabel));
        Assert.True(Step() == EngineExit.Done, pc.Log); Assert.True(Step() == EngineExit.Done, pc.Log); Assert.True(t.Finished); List<CsvTable.Row> rows = Rows(pc, TestKind.Dust2); Assert.Equal("tuned before,tuned,tuned before,tuned", string.Join(",", rows.Select(r => r["Label"])));
        foreach (string label in new[] { t.Before, t.After }) Assert.True(File.Exists(Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, label), "hwinfo-summary.csv"))); PairAnswer a = PairAnswer.Of(CsvTable.Read(pc.Result("dust2_results.csv")), t.Before, t.After, root, TestKind.Dust2)!; Assert.True(a.InTurns); Assert.False(a.Certain); Assert.Equal("", a.NotRecorded.Replace("Not recorded, so a change there would not be shown: graphics driver.", "")); pc.AssertCleanedUp();
        PcState today = BenchTest.Today(pc.At, TestKind.Dust2); Assert.Equal("1.42.0.2", today.Of(PcState.Game)); Assert.NotNull(today.Of(PcState.Windows)); Assert.Null(BaselineAge.Of(RunCatalog.Load(root, TestKind.Dust2)[0], DateTime.Now, PcState.Read(BenchPlan.Folder(root, TestKind.Dust2, t.Before)), today).Weaker);
    }
}
