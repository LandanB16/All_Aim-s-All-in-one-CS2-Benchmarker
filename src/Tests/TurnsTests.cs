using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>Measuring before and after a change.</summary>
public sealed class TurnsTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    static readonly BenchOptions Options = new() { Dust2 = true, Label = "vsync off", Runs = 3, Width = "1280", Height = "720", HwInfoAtEnd = true, Details = true, LatencyRuns = 2, WarmUp = true, HighPower = true, Tools = new() { Sensors = true }, DemoFile = @"C:\a.dem", DemoChoice = new() { Part = DemoPart.FullBuy, Round = 4, Player = "765", Why = "x", Decided = true } };
    static Turns Begin(int rounds, params string[] used) => Turns.Begin(Options, used, rounds);
    void Rows(params (string Label, int Runs)[] sets) => tmp.Lines("dust2_results.csv", sets.SelectMany(s => Enumerable.Range(1, s.Runs).Select(i => $"{s.Label},{i},2026-12-28T10:00:00,1280x720,300")).Prepend("Label,Run,Date,Resolution,AvgFps").ToArray());
    string Plan(Turns t) => string.Join(", ", BenchPlan.Make(t.NextOptions, tmp.Path).Select(s => s.HwInfo ? $"{s.Request.Label} sensors" : $"{s.Request.Label} {s.Request.Runs}{(s.Request.Append ? " more" : "")}{(s.Request.Details ? " and latency" : "")}"));

    [Fact]
    public void Before_comes_first_and_then_the_change()
    {
        Turns t = Begin(1); Assert.Equal(("vsync off before", "vsync off", 2, false, "vsync off before", false), (t.Before, t.After, t.Steps, t.NextIsAfter, t.NextLabel, t.Finished)); Assert.Equal("vsync off before 3 and latency, vsync off before sensors", Plan(t)); Assert.Empty(BenchPlan.Problems(t.NextOptions with { DemoFile = "" }, tmp.Path));
        t = t.Next(); Assert.Equal((true, "vsync off", false), (t.NextIsAfter, t.NextLabel, t.Finished)); Assert.Equal("vsync off 3 and latency, vsync off sensors", Plan(t)); t = t.Next(); Assert.True(t.Finished); Assert.Equal(t, t.Next()); Assert.Equal(0, t.SecondsLeft(tmp.Path));
    }

    [Fact]
    public void The_second_round_appends_and_the_extra_runs_come_only_at_the_end_of_each_side()
    {
        Turns t = Begin(2); Assert.Equal("vsync off before 3", Plan(t)); Assert.False(t.NextOptions.Append); t = t.Next(); Assert.Equal("vsync off 3", Plan(t)); t = t.Next();
        Assert.True(t.NextOptions.Append); Assert.Contains("no results named 'vsync off before'", Assert.Single(BenchPlan.Problems(t.NextOptions, tmp.Path))); // the first round was deleted. Its runs are not quietly made again
        Rows(("vsync off before", 3), ("vsync off", 3)); Assert.Equal("vsync off before 3 more and latency, vsync off before sensors", Plan(t)); Assert.Empty(BenchPlan.Problems(t.NextOptions, tmp.Path)); t = t.Next(); Assert.Equal("vsync off 3 more and latency, vsync off sensors", Plan(t)); Assert.False(t.Finished);
    }

    [Fact]
    public void The_name_before_gets_a_number_when_it_is_used_and_the_name_of_the_user_is_never_changed()
    {
        Assert.Equal("vsync off before 3", Begin(1, "VSYNC off before", "vsync_off_before 2").Before); Assert.Throws<ArgumentException>(() => Begin(1, "Vsync_OFF")); Assert.Throws<ArgumentOutOfRangeException>(() => Begin(0));
        Turns longest = Turns.Begin(Options with { Label = new string('x', 60) }, Array.Empty<string>(), 1); Assert.Null(BenchPlan.NameProblem(longest.Before, true)); Assert.EndsWith(" before", longest.Before); Assert.Equal(60, longest.Before.Length);
        tmp.Write("dust2_vsync_off_before/run1.csv", "a folder without results"); Assert.Equal("vsync off before 2", Turns.Begin(Options, tmp.Path, 1).Before); Assert.Equal("vsync off before", Turns.Begin(Options with { Dust2 = false, Demo = true }, tmp.Path, 1).Before); Assert.Equal(("free", "vsync off before 2"), (BenchPlan.FreeName("free", Options, tmp.Path), BenchPlan.FreeName("vsync off before", Options, tmp.Path)));
    }

    [Fact]
    public void They_survive_a_restart_at_every_step()
    {
        for (Turns t = Begin(2); ; t = t.Next())
        {
            Turns read = AppSettings.Parse(new AppSettings { Turns = t }.ToText()).Turns!; Assert.Equal(t, read); Assert.Equal(t.NextOptions, read.NextOptions); if (t.Finished) break;
        }
        Assert.Null(AppSettings.Parse("{}").Turns); Assert.Null(AppSettings.Parse(new AppSettings().ToText()).Turns); Json.Map good = Begin(2).ToMap(); Assert.NotNull(Turns.From(good));
        foreach ((string key, object? bad) in new (string, object?)[] { ("Done", 5), ("Done", -1), ("Done", 0.5), ("Done", null), ("Before", ""), ("After", null), ("After", "vsync off before"), ("Rounds", 0), ("Runs", 0), ("Runs", 11), ("Options", "x") }) { var m = (Json.Map)Json.Parse(good.ToText())!; m[key] = bad; Assert.Null(Turns.From(m)); } // rather none than a wrong side
        Assert.DoesNotContain("vsync", SettingsFile.Export(new AppSettings { Turns = Begin(1) })); // another PC has not measured anything
    }

    /// <summary>The app or the PC can crash after the runs were saved and before the step was. Then the change is probably made already, and it must not be measured as the baseline.</summary>
    [Fact]
    public void What_was_measured_decides_which_step_is_next()
    {
        Turns t = Begin(1); Assert.Equal(0, t.Advanced(tmp.Path).Done); Rows(("vsync off before", 2)); Assert.Equal(0, t.Advanced(tmp.Path).Done); Assert.Equal("vsync off before 1 more and latency, vsync off before sensors", Plan(t)); // stopped in the middle
        Rows(("vsync off before", 3)); Assert.Equal(0, t.Advanced(tmp.Path).Done); Assert.Equal("vsync off before sensors", Plan(t)); /* only the sensors are missing */ Assert.Equal(1, t.Advanced(tmp.Path, false).Done); // they were tried and did not work, so the change can be made
        tmp.Write("dust2_vsync_off_before/hwinfo.csv", "x"); Assert.Equal(1, t.Advanced(tmp.Path).Done); Assert.True(t.Advanced(tmp.Path).NextIsAfter);
        Rows(("vsync off before", 3), ("vsync off", 3)); Assert.Equal(1, t.Advanced(tmp.Path).Done); tmp.Write("dust2_vsync_off/hwinfo.csv", "x"); Assert.True(t.Advanced(tmp.Path).Finished);
    }

    [Fact]
    public void Both_tests_have_to_be_complete()
    {
        Turns t = Turns.Begin(Options with { Demo = true, HwInfoAtEnd = false }, Array.Empty<string>(), 1); Rows(("vsync off before", 3)); Assert.Equal(0, t.Advanced(tmp.Path).Done); PlanStep left = Assert.Single(BenchPlan.Make(t.NextOptions, tmp.Path)); Assert.Equal((TestKind.Demo, 3, false), (left.Test, left.Request.Runs, left.Request.Append));
        tmp.Lines("results.csv", "Label,Run", "vsync off before,1", "vsync off before,2", "vsync off before,3"); Assert.Equal(1, t.Advanced(tmp.Path).Done);
    }

    [Fact]
    public void How_long_it_takes_counts_all_steps_that_are_left()
    {
        Turns t = Turns.Begin(Options with { HwInfoAtEnd = false, Details = false, WarmUp = false }, Array.Empty<string>(), 2); Assert.Equal(12 * 165, t.SecondsLeft(tmp.Path)); Rows(("vsync off before", 1)); Assert.Equal(11 * 165, t.SecondsLeft(tmp.Path)); Assert.Equal(9 * 165, t.Next().SecondsLeft(tmp.Path)); Assert.Equal((9 + 2 * 3) * 165, (Begin(2) with { Options = Options with { WarmUp = false } }).Next().SecondsLeft(tmp.Path));
    }

    [Fact]
    public void What_the_user_has_to_do_is_said()
    {
        Turns t = Begin(2); Assert.Equal("Measure your PC as it is, without the change.", t.Todo); t = t.Next(); Assert.Equal("Now make your change: vsync off.", t.Todo); t = t.Next(); Assert.Equal("Now undo your change: vsync off.", t.Todo); t = t.Next(); Assert.Equal("Now make your change: vsync off.", t.Todo); Assert.Equal("", t.Next().Todo);
    }

    /// <summary>In the second round the PC is known with and without the change. When it still is as in the other side, somebody forgot to switch it.</summary>
    [Fact]
    public void A_forgotten_switch_is_noticed()
    {
        PcState Pc(string plan, string msaa) { var s = new PcState(); s.Add("power plan", plan); s.Add("MSAA", msaa); return s; } void Save(string label, PcState s) { Directory.CreateDirectory(tmp["dust2_" + label]); s.Save(tmp["dust2_" + label]); }
        Turns t = Begin(2); PcState off = Pc("Balanced", "4"), on = Pc("High performance", "4"); Assert.Null(t.Doubt(tmp.Path, off)); Rows(("vsync off before", 3)); Save("vsync_off_before", off); Assert.Null(t.Next().Doubt(tmp.Path, off)); // not every change can be seen
        Rows(("vsync off before", 3), ("vsync off", 3)); Save("vsync_off", on); t = t.Next().Next(); Assert.Equal("The change seems to be on still: power plan is High performance, as in vsync off.", t.Doubt(tmp.Path, on)); Assert.Null(t.Doubt(tmp.Path, off)); Assert.Null(t.Doubt(tmp.Path, Pc("Power saver", "4"))); Assert.StartsWith("The change does not seem to be on: power plan is Balanced", t.Next().Doubt(tmp.Path, off)); Assert.Null(t.Next().Doubt(tmp.Path, on)); Assert.Null(t.Doubt(tmp.Path, new PcState()));
    }

    [Fact]
    public void A_set_that_is_renamed_meanwhile_keeps_its_place()
    {
        var s = new AppSettings { Turns = Begin(2).Next() }; s.Renamed(TestKind.Demo, "vsync off before", "x"); Assert.Equal("vsync off before", s.Turns!.Before); s.Renamed(TestKind.Dust2, "Vsync off before", "x"); Assert.Equal(("x", "vsync off", 1), (s.Turns!.Before, s.Turns.After, s.Turns.Done)); s.Renamed(TestKind.Dust2, "vsync off", "y"); Assert.Equal("y", s.Turns!.NextLabel);
    }

    [Fact]
    public void Both_sides_are_the_first_pair_of_Compare()
    {
        Assert.Equal(("x before", "x"), Comparison.DefaultPair(new[] { "x", "x before", "baseline" })); Assert.Equal(("x before 2", "x"), Comparison.DefaultPair(new[] { "x before 2", "x", "baseline" })); Assert.Equal(("baseline", "x before"), Comparison.DefaultPair(new[] { "x before", "baseline" }));
    }

    // ---------- two sets that exist ----------

    static void Bigger(TempFolder tmp, int a, int b, string size = "1920x1080", string sizeB = "1920x1080") => tmp.Lines("dust2_results.csv", new[] { ("old", a, size), ("new", b, sizeB) }.SelectMany(s => Enumerable.Range(1, s.Item2).Select(i => $"{s.Item1},{i},2026-12-28T10:00:00,{s.Item3},300")).Prepend("Label,Run,Date,Resolution,AvgFps").ToArray());

    [Fact]
    public void Two_sets_that_exist_get_more_runs_in_turns()
    {
        Bigger(tmp, 9, 2); Turns t = Turns.Again(Options with { Runs = 4, Demo = true }, tmp.Path, TestKind.Dust2, "OLD", "new"); Assert.Equal(("old", "new", 9, 2, 4, true, "Set up your PC as it was for old."), (t.Before, t.After, t.HadBefore, t.HadAfter, t.Steps, t.Extends, t.Todo)); Assert.Equal(("1920", "1080", false), (t.Options.Width, t.Options.Height, t.Options.Demo));
        Assert.Empty(t.Problems(tmp.Path)); Assert.Equal(t, t.Advanced(tmp.Path)); Assert.Equal("old 4 more", Plan(t)); Turns read = AppSettings.Parse(new AppSettings { Turns = t }.ToText()).Turns!; Assert.Equal(t, read);
        Bigger(tmp, 11, 2); Assert.Equal("old 2 more", Plan(t)); Assert.Equal(0, t.Advanced(tmp.Path).Done); Bigger(tmp, 13, 2); t = t.Advanced(tmp.Path); Assert.Equal((1, "new 4 more", "Now make your change: new."), (t.Done, Plan(t), t.Todo)); // more runs than one test can have
        Bigger(tmp, 13, 6); t = t.Advanced(tmp.Path); Assert.Equal("old 4 more and latency, old sensors", Plan(t)); tmp.Write("dust2_new/hwinfo.csv", "x"); tmp.Write("dust2_new/details-latencymon-report.txt", "x"); Bigger(tmp, 17, 6); tmp.Write("dust2_old/hwinfo.csv", "x"); t = t.Advanced(tmp.Path); Assert.Equal((3, "new 4 more"), (t.Done, Plan(t))); // this set has the extra runs already
        Bigger(tmp, 17, 10); Assert.True(t.Advanced(tmp.Path).Finished);
    }

    [Fact]
    public void More_runs_for_two_sets_need_two_sets_that_measured_the_same()
    {
        Turns Again(string a, string b) => Turns.Again(Options, tmp.Path, TestKind.Dust2, a, b); Bigger(tmp, 3, 3); foreach ((string a, string b) in new[] { ("old", "gone"), ("gone", "new"), ("old", "Old") }) Assert.Throws<ArgumentException>(() => Again(a, b)); Assert.Throws<ArgumentOutOfRangeException>(() => Turns.Again(Options, tmp.Path, TestKind.Dust2, "old", "new", 6));
        Bigger(tmp, 3, 3, "1920x1080", "1280x720"); Assert.StartsWith("Resolution: 1920x1080 before and 1280x720 after.", Assert.Single(Again("old", "new").Problems(tmp.Path))); Bigger(tmp, 3, 3, "1280x720", ""); Assert.Contains("'new' for Dust2, because its resolution is not recorded", Assert.Single(Again("old", "new").Problems(tmp.Path))); // known before the first step and not after it
        string demo = tmp.Write("a.dem", "x"); tmp.Lines("results.csv", "Label,Run,Demo,Round,OwnResolution,Playback", "old,1,a.dem,4,False,cs2-demo", "new,1,a.dem,4,False,cs2-demo"); BenchOptions o = Options with { DemoFile = demo, OwnResolution = true, DemoChoice = new() { Round = 4 } }; Turns t = Turns.Again(o, tmp.Path, TestKind.Demo, "old", "new"); Assert.Equal((true, true, false, true), (t.Options.Demo, t.Options.Tools.Demos, t.Options.OwnResolution, t.Options.Tools.Sensors)); Assert.Empty(t.Problems(tmp.Path));
        Assert.Contains(Turns.Again(o with { DemoChoice = new() { Round = 5 } }, tmp.Path, TestKind.Demo, "old", "new").Problems(tmp.Path), p => p.Contains("demo round is 4 and this test has 5"));
    }

    [Fact]
    public void Turns_from_before_there_were_two_existing_sets_can_be_read()
    {
        Json.Map m = Begin(2).ToMap(); m.Remove("HadBefore"); m.Remove("HadAfter"); Turns t = Turns.From(m)!; Assert.False(t.Extends); foreach ((object? a, object? b) in new (object?, object?)[] { (3, 0), (0, 3), (-1, -1), ("x", 3) }) { m["HadBefore"] = a; m["HadAfter"] = b; Assert.Null(Turns.From(m)); }
    }

    [Fact]
    public void The_side_is_known_at_once_when_both_sets_exist_and_an_update_of_Windows_is_no_sign()
    {
        PcState Pc(string plan, string windows) { var s = new PcState(); s.Add("power plan", plan); s.Add(PcState.Windows, windows); return s; } Bigger(tmp, 3, 3); Directory.CreateDirectory(tmp["dust2_old"]); Directory.CreateDirectory(tmp["dust2_new"]); Pc("Balanced", "1").Save(tmp["dust2_old"]); Pc("High performance", "2").Save(tmp["dust2_new"]);
        Turns t = Turns.Again(Options, tmp.Path, TestKind.Dust2, "old", "new"); Assert.Equal("The change seems to be on still: power plan is High performance, as in new.", t.Doubt(tmp.Path, Pc("High performance", "3"))); Assert.Null(t.Doubt(tmp.Path, Pc("Balanced", "2")));
    }

    // ---------- the age of a baseline ----------

    static RunSet Set(string date, string driver = "10", string game = "1") => new(TestKind.Dust2, "baseline", new[] { "2026-12-01T00:00:00", date }.Select((d, i) => { CsvTable.Row r = new CsvTable().Add(new KeyValuePair<string, string>[] { new("Date", d), new("Driver", driver), new("Game", game) }); return new SavedRun(TestKind.Dust2, "baseline", i + 1, r, ""); }).ToList());
    static PcState Today(string windows, string driver = "10", string game = "1") { var s = new PcState(); s.Add(PcState.Windows, windows); s.Add(PcState.Driver, driver); s.Add(PcState.Game, game); return s; }

    [Theory]
    [InlineData("2026-12-28T11:59:40", "less than a minute old", null)]
    [InlineData("2026-12-28T11:58:20", "1 minute old", null)]
    [InlineData("2026-12-28T10:00:00", "2 hours old", null)]
    [InlineData("2026-12-28T09:30:00", "2 hours old", "It is over 2 hours old.")]
    [InlineData("2026-12-27T13:00:00", "23 hours old", "It is from another day.")]
    [InlineData("2026-12-25T12:00:00", "3 days old", "It is from another day.")]
    [InlineData("2026-12-28T15:00:00", "from the future", "Its date is after now, so its age is not known.")]
    [InlineData("12/28/2026", "of unknown age", "Its age is not known.")]
    [InlineData("", "of unknown age", "Its age is not known.")]
    public void An_old_baseline_gives_a_weaker_answer(string date, string age, string? weaker)
    {
        (string said, string? why) = BaselineAge.Of(Set(date) with { Runs = Set(date).Runs.Skip(1).ToList() }, new DateTime(2026, 12, 28, 12, 0, 0), null, null); Assert.Equal(age, said); if (weaker == null) Assert.Null(why); else Assert.StartsWith(weaker, why);
    }

    [Fact]
    public void An_update_since_the_baseline_gives_a_weaker_answer()
    {
        DateTime now = new(2026, 12, 28, 12, 0, 0); string? Why(PcState? then, PcState? today) => BaselineAge.Of(Set("2026-12-28T11:50:00"), now, then, today).Weaker; PcState then = Today("26100.1"); Assert.Null(Why(then, Today("26100.1"))); Assert.Null(Why(null, null)); Assert.Null(Why(null, Today("26100.9")));
        Assert.Equal("Since then this changed: Windows build (26100.1, now 26100.9). Unless that is your change, the answer is weaker.", Why(then, Today("26100.9"))); Assert.Equal("Since then this changed: graphics driver (10, now 11), CS2 version (1, now 2). Unless that is your change, the answer is weaker.", Why(null, Today("26100.9", "11", "2")));
        Assert.Equal("It is over 2 hours old. A PC can change by itself in that time, so the answer is weaker. Since then this changed: graphics driver (10, now 11).", BaselineAge.Of(Set("2026-12-28T09:00:00"), now, null, Today("1", "11")).Weaker);
    }

    /// <summary>A pro demo that is confirmed loses "-unverified" in its name, also between the measuring before and after a change.</summary>
    [Fact]
    public void A_step_that_waits_follows_a_demo_with_a_new_name()
    {
        var s = new AppSettings { Turns = Turns.Begin(new BenchOptions { Demo = true, Label = "XMP on", DemoFile = @"C:\Demos\Pro\a-unverified.dem", DemoChoice = new() { AsRanked = false } }, Array.Empty<string>(), 1).Next() };
        Assert.True(s.DemoMoved(@"c:\demos\pro\A-unverified.dem", @"C:\Demos\Pro\a.dem")); Assert.Equal(@"C:\Demos\Pro\a.dem", s.Turns!.NextOptions.DemoFile); Assert.True(s.Turns.NextIsAfter); Assert.False(BenchOptions.From(s.Turns.Options.ToMap()).DemoChoice.AsRanked); Assert.False(s.DemoMoved(@"C:\other.dem", @"C:\new.dem"));
        s.Marked.Set(@"C:\clips.dem", new[] { new DemoClip(100, 900, "Ace") }); Assert.True(s.DemoMoved(@"C:\CLIPS.dem", @"C:\ace.dem")); Assert.Empty(s.Marked.Of(@"C:\clips.dem")); Assert.Equal("Ace", Assert.Single(s.Marked.Of(@"C:\ace.dem")).Name);
    }

    /// <summary>More runs of a set play what the set played, whatever is chosen on the page.</summary>
    [Fact]
    public void More_runs_play_the_same_part_of_the_same_demo()
    {
        using var t = new TempFolder(); const string head = "Label,Run,Demo,StartTick,Seconds,OwnResolution,Resolution,Round,Pov,Player,Playback"; string own = new OwnTools { Demos = true }.DemoPlayer;
        t.Lines("results.csv", head, $"a,1,x-unverified.dem,5000,60,False,1280x720,7,own,me,{own}", $"b,1,x.dem,5000,60,False,1280x720,7,own,me,{own}"); var state = new PcState(); state.Add(PcState.DemoSettings, "those of the measured rounds"); foreach (string l in new[] { "a", "b" }) { Directory.CreateDirectory(BenchPlan.Folder(t.Path, TestKind.Demo, l)); state.Save(BenchPlan.Folder(t.Path, TestKind.Demo, l)); }
        var match = new DemoMatch { Players = new Dictionary<string, string> { ["11"] = "me", ["12"] = "other" } }; var page = new BenchOptions { Dust2 = true, DemoFile = t.Write("x.dem", "demo"), FormerNames = "x-unverified.dem", DemoChoice = new() { Round = 3, Start = 900, Player = "12", Decided = true } };
        Turns turns = Turns.Again(page, t.Path, TestKind.Demo, "a", "b", 1, match); DemoChoice c = turns.Options.DemoChoice; Assert.Equal((7, 5000, "11", true, true), (c.Round, c.Start, c.Player, c.AsRanked, c.Decided)); Assert.NotEmpty(c.Why); Assert.False(turns.Options.Dust2); Assert.Empty(turns.Problems(t.Path)); // also with the name from before the match was confirmed
        Assert.Contains("x-unverified.dem before and x.dem after", Assert.Single((turns with { Options = turns.Options with { FormerNames = "" } }).Problems(t.Path))); Assert.Contains(BenchPlan.Problems(page with { Dust2 = false, Demo = true, Label = "b", Append = true, Tools = new OwnTools { Demos = true } }, t.Path), p => p.Contains("7 and this test has 3"));
    }
}
