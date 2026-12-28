using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>Runs that are added to a set that exists.</summary>
public sealed class MoreRunsTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    BenchOptions Dust2 => new() { Dust2 = true, Label = "a b", Runs = 3, Width = "1280", Height = "720" };
    BenchOptions Demo => new() { Demo = true, Label = "a b", Runs = 3, DemoFile = tmp.Write("my.dem", "x"), DemoChoice = new() { Round = 7, Decided = true }, Tools = new() { Demos = true } };
    void Dust2Rows(params string[] rows) => tmp.Lines("dust2_results.csv", rows.Prepend("Label,Run,Date,Resolution,AvgFps,Game").ToArray());
    void DemoRows(params string[] rows) => tmp.Lines("results.csv", rows.Prepend("Label,Run,Demo,StartTick,Seconds,Resolution,Round,Player,Playback").ToArray());
    int Next => MoreRuns.Next(tmp.Path, TestKind.Dust2, "a b");
    string? Refused(BenchOptions o) => BenchPlan.Problems(o with { Append = true }, tmp.Path).SingleOrDefault();

    [Fact]
    public void New_runs_are_numbered_after_the_last_one_and_never_replace_a_recording()
    {
        Assert.Equal(1, Next); Dust2Rows("a b,1,,1280x720,300,1", "A B,2,,1280x720,300,1", "other,9,,1280x720,300,1"); Assert.Equal(3, Next);
        Dust2Rows("a b,1,,1280x720,300,1", "a b,5,,1280x720,300,1"); Assert.Equal(6, Next); // a gap, and the csv files are gone
        tmp.Write("dust2_a_b/run7.csv", "x"); tmp.Write("dust2_a_b/run12-console.txt", "x"); tmp.Write("dust2_a_b/run8.csv.out.txt", "x"); Assert.Equal(8, Next); // a run that was stopped, or whose row somebody deleted
        Dust2Rows("a b,,,1280x720,300,1", "a b,x,,1280x720,300,1", "a b,-4,,1280x720,300,1", "a b,99999999999,,1280x720,300,1"); File.Delete(tmp["dust2_a_b/run7.csv"]); Assert.Equal(3, Next); // the catalog takes the place in the file when there is no number
        File.Delete(tmp["dust2_results.csv"]); tmp.Lines("dust2_results.csv.new", "Label,Run,Date", "a b,4,d"); Assert.Equal(5, Next); // the file was open for too long, and the row waits beside it
    }

    [Fact]
    public void A_used_name_stays_a_problem_unless_runs_are_added()
    {
        Dust2Rows("a b,1,,1280x720,300,1"); Assert.Contains("already used for Dust2", Assert.Single(BenchPlan.Problems(Dust2, tmp.Path))); Assert.Null(Refused(Dust2));
        Assert.Contains("no results named 'new' for Dust2", Refused(Dust2 with { Label = "new" })); Assert.Contains("'a b' has the same folder", Refused(Dust2 with { Label = "a_b" })); Assert.Null(Refused(Dust2 with { Label = "A B" }));
        Assert.Contains("no results named 'a b' for Demo", Refused(Demo with { Dust2 = true, Width = "1280", Height = "720" })); // only one of both tests has it
        tmp.Write("dust2_a b_/x.txt", ""); tmp.Write("dust2_a_b/hwinfo.csv", "x"); Assert.Contains("already has", Refused(Dust2 with { HwInfoAtEnd = true })); // files of the sensors that are there stay
        using (new FileStream(tmp["dust2_results.csv"], FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Null(Refused(Dust2)); // the engine names that
    }

    [Theory]
    [InlineData("a b,1,,1920x1080,300,1", "its resolution is 1920x1080 and this test has 1280x720")]
    [InlineData("a b,1,,,300,1", "its resolution is not recorded")]
    [InlineData("a b,2,,1280x720,300,other game", null)]
    public void Dust2_gets_more_runs_only_at_the_same_resolution(string row, string? reason)
    {
        Dust2Rows("a b,1,,1280x720,300,1", row); if (reason == null) Assert.Null(Refused(Dust2)); else Assert.Contains(reason, Refused(Dust2));
    }

    [Theory]
    [InlineData("a b,1,MY.dem,100,60,1280x720,7,me,cs2-demo", null)]
    [InlineData("a b,1,other.dem,100,60,1280x720,7,me,cs2-demo", "its demo is other.dem and this test has my.dem")]
    [InlineData("a b,1,my.dem,100,60,1280x720,8,me,cs2-demo", "its demo round is 8 and this test has 7")]
    [InlineData("a b,1,my.dem,100,60,1280x720,7,me,", "its demo player is CS Demo Manager and this test has cs2-demo")]
    public void A_demo_gets_more_runs_only_of_the_same_part(string row, string? reason)
    {
        DemoRows(row); if (reason == null) Assert.Null(Refused(Demo)); else Assert.Contains(reason, Refused(Demo));
    }

    /// <summary>The engine knows the tick and the name of the player, after it has read the demo.</summary>
    [Fact]
    public void The_engine_compares_what_only_it_knows()
    {
        DemoRows("a b,1,my.dem,100,60,1280x720,7,me,cs2-demo", "a b,2,my.dem,100,60.0,1280x720,7,me,cs2-demo"); string? Of(string tick, string player, string size) => MoreRuns.Problem(tmp.Path, TestKind.Demo, "a b", new KeyValuePair<string, string>[] { new("StartTick", tick), new("Player", player), new("Resolution", size), new("Seconds", "60") });
        Assert.Null(Of("100", "me", "1280x720")); Assert.Contains("start of the demo part is 100 and this test has 228", Of("228", "me", "1280x720")); Assert.Contains("watched player is me and this test has you", Of("100", "you", "1280x720")); Assert.Contains("resolution is 1280x720 and this test has 800x600", Of("100", "me", "800x600"));
        KeyValuePair<string, string>[] Size(string own, string size) => new KeyValuePair<string, string>[] { new("OwnResolution", own), new("Resolution", size), new("Pov", "own") }; tmp.Lines("results.csv", "Label,Run,Demo,OwnResolution,Resolution", "m,1,my.dem,False,"); Assert.Null(MoreRuns.Problem(tmp.Path, TestKind.Demo, "m", Size("False", ""))); Assert.Contains("resolution is that of CS Demo Manager and this test has 1280x720", MoreRuns.Problem(tmp.Path, TestKind.Demo, "m", Size("True", "1280x720"))); DemoRows("a b,1,my.dem,100,60,1280x720,7,me,cs2-demo");
        Assert.EndsWith("The runs would not measure the same", Of("228", "me", "1280x720"));
    }

    [Fact]
    public void What_else_is_different_is_said()
    {
        CsvTable t = CsvTable.Parse("Label,Run,Resolution,Game,Driver,FpsMax\nx,1,1280x720,1,10,\nx,2,1280x720,1,11,\nx,3,1280x720,2,11,-1\n"); Assert.Equal(new[] { "CS2 version (1, now 2)" }, MoreRuns.Different(t.Rows.Take(2).ToList(), t.Rows[2])); Assert.Empty(MoreRuns.Different(t.Rows, t.Rows[2]));
    }

    [Fact]
    public void A_step_that_was_interrupted_only_makes_the_missing_runs()
    {
        BenchOptions all = Dust2 with { Demo = true, DemoFile = Demo.DemoFile, DemoChoice = Demo.DemoChoice, Tools = Demo.Tools, HwInfoAtEnd = true, RunsInAll = 3 }; string Plan(BenchOptions o) => string.Join(", ", BenchPlan.Make(o, tmp.Path).Select(s => $"{s.Test} {(s.HwInfo ? "sensors" : $"{s.Request.Runs}{(s.Request.Append ? " more" : "")}")}"));
        Assert.Equal("Dust2 3, Demo 3, Dust2 sensors, Demo sensors", Plan(all)); Dust2Rows("a b,1,,1280x720,300,1", "a b,2,,1280x720,300,1"); Assert.Equal("Dust2 1 more, Demo 3, Dust2 sensors, Demo sensors", Plan(all)); Assert.Empty(BenchPlan.Problems(all, tmp.Path));
        Dust2Rows("a b,1,,1280x720,300,1", "a b,2,,1280x720,300,1", "a b,3,,1280x720,300,1"); tmp.Write("dust2_a_b/hwinfo.csv", "x"); tmp.Write("a_b/run1.csv", "stopped before the first one was saved"); Assert.Equal("Demo 3 more, Demo sensors", Plan(all)); Assert.Empty(BenchPlan.Problems(all, tmp.Path));
        Assert.Equal("Dust2 3 more, Demo 6 more, Demo sensors", Plan(all with { Append = true, RunsInAll = 6 })); Assert.Contains("no results named 'a b' for Demo", Assert.Single(BenchPlan.Problems(all with { Append = true, RunsInAll = 6 }, tmp.Path))); // somebody deleted them
    }

    [Fact]
    public void The_request_carries_it_to_the_engine_and_an_older_one_does_not()
    {
        Dust2Rows("a b,1,,1280x720,300,1"); EngineRequest r = Assert.Single(BenchPlan.Make(Dust2 with { Append = true }, tmp.Path)).Request; Assert.True(r.Append); Assert.Equal(r, EngineRequest.Parse(r.ToText())); var old = (Json.Map)Json.Parse(r.ToText())!; old.Remove("Append"); Assert.False(EngineRequest.Parse(old.ToText()).Append); Assert.Equal(3, r.Runs);
    }

    [Fact]
    public void Extra_runs_never_replace_older_ones()
    {
        Assert.Equal(1, MoreRuns.FreeLatencyRun(tmp.Path, "details")); tmp.Write("details-latencymon-report.txt", ""); Assert.Equal(2, MoreRuns.FreeLatencyRun(tmp.Path, "details")); tmp.Write("extra2.csv", ""); Assert.Equal(3, MoreRuns.FreeLatencyRun(tmp.Path, "details")); Assert.Equal(1, MoreRuns.FreeLatencyRun(tmp["none"], "details"));
    }

    // ---------- the state of the PC ----------

    static PcState Pc(string plan, string msaa = "4") { var s = new PcState(); s.Add("power plan", plan); s.Add("MSAA", msaa); return s; }

    [Fact]
    public void The_PC_of_later_runs_is_kept_beside_the_first()
    {
        string f = tmp["set"]; Directory.CreateDirectory(f); Assert.Null(PcState.Keep(f, Pc("Balanced"), 1, Array.Empty<int>())); Assert.Null(PcState.Keep(f, Pc("Balanced"), 4, new[] { 1, 2, 3 })); Assert.Single(PcState.ReadAll(f)); Assert.Equal("power plan (Balanced, now High performance)", PcState.Keep(f, Pc("High performance"), 4, new[] { 1, 2, 3 }));
        Assert.Equal(new[] { 1, 4 }, PcState.ReadAll(f, new[] { 1, 2, 3, 4 }).Select(s => s.From)); Assert.Equal("Balanced", PcState.Read(f)!.Values[0].Value); Assert.Single(PcState.ReadAll(f, new[] { 1, 2, 3 })); // stopped before the first new run: nothing was measured like that
        Assert.Null(PcState.Keep(f, Pc("Balanced"), 5, new[] { 1, 2, 3 })); Assert.Single(PcState.ReadAll(f)); // and it goes away with the next ones
        PcState.Keep(f, Pc("High performance"), 4, new[] { 1, 2, 3 }); PcState.Keep(f, Pc("Balanced", "8"), 7, new[] { 1, 2, 3, 4, 5, 6 }); Assert.Equal("The PC was not set up the same in all runs of set: power plan (Balanced, High performance from run 4 on, Balanced from run 7 on); MSAA (4, 8 from run 7 on).", PcState.Within("set", PcState.ReadAll(f)));
        Assert.Null(PcState.Within("set", PcState.ReadAll(f, new[] { 1, 2 })));
    }

    [Fact]
    public void A_set_from_before_these_were_saved_only_knows_its_later_runs()
    {
        string f = tmp["old"]; Directory.CreateDirectory(f); Assert.Null(PcState.Keep(f, Pc("Balanced"), 4, new[] { 1, 2, 3 })); Assert.Null(PcState.Read(f)); Assert.Equal(4, Assert.Single(PcState.ReadAll(f, new[] { 1, 4 })).From);
        string g = tmp["stopped"]; Directory.CreateDirectory(g); Pc("Balanced").Save(g); Assert.Null(PcState.Keep(g, Pc("High performance"), 2, Array.Empty<int>())); Assert.Equal("High performance", PcState.Read(g)!.Values[0].Value); // no run was finished with the first one
    }

    [Fact]
    public void Sets_with_several_states_are_compared_by_all_of_them()
    {
        PcState a = Pc("Balanced"), b = Pc("High performance"); Assert.Empty(PcState.Changes(new[] { a, b }, new[] { b, a })); Assert.Equal(new[] { "power plan (Balanced, then Balanced and High performance)" }, PcState.Changes(new[] { a }, new[] { a, b })); Assert.Empty(PcState.Changes(new[] { a }, Array.Empty<PcState>()));
    }
}
