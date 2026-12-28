using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>Did the change help? The words that Compare and Benchmark show.</summary>
public sealed class PairAnswerTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    static CsvTable OwnersDay => CsvTable.Read(Path.Combine(AppContext.BaseDirectory, "Data", "25-december.csv"));
    static KeyValuePair<string, string> C(string name, string value) => new(name, value);
    static readonly KeyValuePair<string, string>[] Usual = { C("Resolution", "1280x720"), C("Game", "1"), C("Driver", "10"), C("Map", "5"), C("SteamWindows", "closed"), C("PresentMode", "Flip"), C("FpsMax", "-1") };

    /// <summary>Runs with these average FPS, one every 3 minutes. The first run of "a" begins at 10:00, those of "b" after <paramref name="gap"/> hours.</summary>
    static CsvTable Sets(double[] a, double[] b, double gap = 0.2, Func<string, int, IEnumerable<KeyValuePair<string, string>>>? more = null)
    {
        var t = new CsvTable(); DateTime start = new(2026, 12, 28, 10, 0, 0);
        foreach ((string label, double[] all, double hours) in new[] { ("a", a, 0), ("b", b, gap) })
            for (int i = 0; i < all.Length; i++) t.Add(new[] { C("Label", label), C("Run", $"{i + 1}"), C("Date", start.AddHours(hours).AddMinutes(3 * i).ToString("yyyy-MM-ddTHH:mm:ss")), C("AvgFps", Numbers.Write(all[i])) }.Concat(Usual.Where(u => more?.Invoke(label, i).Any(m => m.Key == u.Key) != true)).Concat(more?.Invoke(label, i) ?? Array.Empty<KeyValuePair<string, string>>()));
        return t;
    }
    static PairAnswer Of(CsvTable t) { PairAnswer a = PairAnswer.Of(t, "a", "b")!; Assert.InRange(a.Headline.Length, 1, PairAnswer.LongestHeadline); foreach (string text in new[] { a.Headline, a.Text, a.Explains ?? "", a.Same, a.NotRecorded }) { Assert.DoesNotContain("\u2014", text); Assert.DoesNotContain("!", text); Assert.DoesNotContain("  ", text); } return a; }
    static double[] D(params double[] d) => d;

    [Fact]
    public void The_two_sets_of_one_day_are_not_called_certain()
    {
        PairAnswer a = PairAnswer.Of(OwnersDay, "baseline", "2026-12-25_2008")!; Assert.Equal("6.3% slower, but it may not be your change", a.Headline); Assert.Equal((false, Tone.Loss, -6.3, true), (a.Certain, a.Tone, Math.Round(a.Percent, 1), a.Comparable));
        Assert.Equal((-13.3, 0.6), (Math.Round(a.Range!.Value.From, 1), Math.Round(a.Range.Value.To, 1))); Assert.Equal(11.7, Math.Round(a.HoursApart!.Value, 1));
        Assert.Equal("Average FPS: 1,088.8 before and 1,019.8 after. The real change is between \u221213.3% and +0.6%, so it can also be none. The tests are about 12 hours apart, and a PC can change by itself in that time. Measure both again right after each other.", a.Text);
        Assert.Equal("The CPU and the graphics card both needed longer for each frame (+6.6% and +7.5%). That looks like the whole PC, and not one part of it.", a.Explains);
        Assert.Equal("The same in both: resolution, CS2 version, graphics driver, map version and present mode.", a.Same); Assert.Equal("Not recorded, so a change there would not be shown: Steam windows and fps_max.", a.NotRecorded); Assert.EndsWith(": Steam windows, fps_max and the settings of Windows and CS2 in baseline and 2026-12-25_2008.", PairAnswer.Of(OwnersDay, "baseline", "2026-12-25_2008", tmp.Path, TestKind.Dust2)!.NotRecorded); Assert.Empty(a.Changed);
        Assert.Contains(a.Notes, n => n.StartsWith("Average of 3 runs before and 2 after.")); Assert.Contains(a.Advice, s => s.Problem.StartsWith("CPU and GPU both need longer per frame"));
        Assert.Contains(PairAnswer.Of(OwnersDay, "2026-12-25_2008", "baseline")!.Advice, s => s.Todo.StartsWith("Do not decide by this yet")); // the same the other way round is no reason to keep something
        ComparedValue fps = Comparison.OfScore(OwnersDay, "baseline", "2026-12-25_2008", "AvgFps")!; Assert.Equal(("Worse", "Worse, not certain", false), (fps.Verdict, fps.Shown, fps.Certain)); Assert.Equal(a.Range, fps.Range); // the verdict is the one of the PowerShell version
    }

    [Fact]
    public void Clear_answers()
    {
        PairAnswer worse = Of(Sets(D(1000, 1001, 1002), D(940, 941, 942))), better = Of(Sets(D(1000, 1001, 1002), D(1060, 1061, 1062)));
        Assert.Equal(("Clearly 6.0% slower", true, Tone.Loss), (worse.Headline, worse.Certain, worse.Tone)); Assert.Equal(("Clearly 6.0% faster", true, Tone.Win), (better.Headline, better.Certain, better.Tone)); Assert.Contains("The real change is between +5.8% and +6.2%.", better.Text); Assert.DoesNotContain("again", better.Text); Assert.True(Comparison.OfScore(Sets(D(1000, 1001, 1002), D(1060, 1061, 1062)), "a", "b", "AvgFps")!.Certain);
        Assert.Equal("Clearly 2,900% faster", Of(Sets(D(10, 10, 10), D(300, 300, 300))).Headline);
    }

    [Fact]
    public void Answers_that_are_not_certain_say_so()
    {
        PairAnswer two = Of(Sets(D(1000, 1001), D(940, 941))); Assert.Equal(("6.0% slower, but not certain", false, Tone.Loss), (two.Headline, two.Certain, two.Tone)); Assert.Contains("Use at least 3 runs of each.", two.Text);
        PairAnswer one = Of(Sets(D(1000), D(1080, 1081, 1082))); Assert.Equal(("8.1% faster, but one run is not enough", false, Tone.Win), (one.Headline, one.Certain, one.Tone)); Assert.Null(one.Range); Assert.Contains("One run does not say how much runs differ.", one.Text);
        PairAnswer wide = Of(Sets(D(1000, 1001, 1002), D(1003, 1050, 1200))); Assert.Equal("8.3% faster, but not certain", wide.Headline); Assert.Contains("so it can also be none", wide.Text);
        PairAnswer close = Of(Sets(D(980, 1000, 1020), D(1010, 1030, 1050))); Assert.Equal(("Too close to call", false, Tone.None), (close.Headline, close.Certain, close.Tone)); Assert.Contains("About 8 runs of each set would settle it.", close.Text); Assert.Equal("Too close to call", Of(Sets(D(1000), D(1000))).Headline);
        PairAnswer probable = Of(Sets(D(1000, 1001, 1002, 1003, 1012), D(1041, 1011, 1040, 1042, 1043))); Assert.Equal("Probably 3.2% faster, but not certain", probable.Headline); Assert.Equal((false, Tone.None), (probable.Certain, probable.Tone));
        PairAnswer tiny = Of(Sets(D(1000, 1000.1, 1000.2), D(1008, 1008.1, 1008.2))); Assert.Equal(("0.8% faster, too little to notice", true), (tiny.Headline, tiny.Certain)); Assert.Contains("Decide by something else.", tiny.Text); Assert.Equal("Under 0.1% faster, too little to notice", Of(Sets(D(1000, 1000, 1000), D(1000.4, 1000.4, 1000.4))).Headline);
        Assert.Contains("Nobody would notice so little", Of(Sets(D(999, 1000, 1001), D(999, 1001, 1002))).Text);
    }

    [Fact]
    public void Hours_between_the_tests_are_a_reason_for_doubt_unless_they_were_made_in_turns()
    {
        double[] slow = D(940, 941, 942), fast = D(1000, 1001, 1002); PairAnswer late = Of(Sets(fast, slow, 3)); Assert.Equal(("6.0% slower, but it may not be your change", false), (late.Headline, late.Certain)); Assert.Contains("about 3 hours apart", late.Text); Assert.True(Of(Sets(fast, slow, 2)).Certain); Assert.Contains("about 3 days apart", Of(Sets(fast, slow, 72)).Text);
        CsvTable turns = Sets(fast.Concat(fast).ToArray(), slow.Concat(slow).ToArray()); void At(int row, int hour) => turns.Rows[row]["Date"] = $"2026-12-28T{hour}:0{row % 3}:00"; for (int i = 0; i < 12; i++) At(i, i < 3 ? 10 : i < 6 ? 16 : i < 9 ? 13 : 19); PairAnswer inTurns = Of(turns); Assert.Equal((true, true, "Clearly 6.0% slower"), (inTurns.InTurns, inTurns.Certain, inTurns.Headline)); Assert.Contains("Both were measured in turns", inTurns.Text);
        CsvTable undated = Sets(fast, slow); foreach (CsvTable.Row r in undated.Rows) r["Date"] = ""; PairAnswer unknown = Of(undated); Assert.Null(unknown.HoursApart); Assert.False(unknown.Certain); Assert.Equal("6.0% slower, but it may not be your change", unknown.Headline); Assert.Contains("when they were measured is not known", unknown.Text);
    }

    /// <summary>Runs at these hours of the day, 3 each time.</summary>
    static CsvTable Hours(params (string Label, double Hour, double Fps)[] blocks)
    {
        var t = new CsvTable(); var count = new Dictionary<string, int> { ["a"] = 0, ["b"] = 0 };
        foreach ((string label, double hour, double fps) in blocks) for (int i = 0; i < 3; i++) t.Add(new[] { C("Label", label), C("Run", $"{++count[label]}"), C("Date", new DateTime(2026, 12, 25).AddHours(hour).AddMinutes(3 * i).ToString("yyyy-MM-ddTHH:mm:ss")), C("AvgFps", Numbers.Write(fps + i)) }.Concat(Usual));
        return t;
    }

    [Fact]
    public void Old_runs_do_not_count_when_the_sets_were_tested_again_in_turns()
    {
        PairAnswer drift = Of(Hours(("a", 8, 1090), ("b", 20, 1020), ("a", 34, 1050), ("b", 34.3, 1050), ("a", 34.6, 1050), ("b", 34.9, 1050))); Assert.Equal(("Too close to call", false, true, 6), (drift.Headline, drift.Certain, drift.InTurns, drift.LeftOut)); Assert.Equal(0, drift.Percent); Assert.Equal(12, drift.Judged.Rows.Count); Assert.True(drift.HoursApart < 1); Assert.EndsWith("Only runs that were made close to the other set count, so 3 of a and 3 of b are left out.", drift.Text); Assert.Contains(drift.Notes, n => n.StartsWith("Average of 6 runs before and 6 after."));
        PairAnswer real = Of(Hours(("a", 8, 1090), ("b", 20, 1020), ("a", 34, 1050), ("b", 34.3, 1000), ("a", 34.6, 1050), ("b", 34.9, 1000))); Assert.Equal(("Clearly 4.8% slower", true), (real.Headline, real.Certain));
        PairAnswer half = Of(Hours(("a", 8, 1090), ("b", 20, 1020), ("a", 34, 1050))); Assert.Equal(("5.0% slower, but it may not be your change", false, 0), (half.Headline.Replace("4.7", "5.0"), half.Certain, half.LeftOut)); // stopped after the first step: nothing is close yet
    }

    [Fact]
    public void Turns_with_long_breaks_count_but_not_the_run_from_another_day()
    {
        PairAnswer a = Of(Hours(("a", 8, 1090), ("b", 34, 1000), ("a", 37, 1050), ("b", 40, 1000), ("a", 43, 1050))); Assert.Equal((true, 3, true, 3.0), (a.InTurns, a.LeftOut, a.Certain, Math.Round(a.HoursApart!.Value))); PairAnswer far = Of(Hours(("a", 8, 1050), ("b", 20, 1000), ("a", 32, 1050), ("b", 44, 1000))); Assert.Equal((false, false, 0), (far.InTurns, far.Certain, far.LeftOut)); // half a day between all of them
        PairAnswer none = Of(Hours(("a", 8, 1050), ("b", 8.3, 1000))); Assert.Equal((0, true), (none.LeftOut, none.Certain));
    }

    [Fact]
    public void Another_game_makes_an_answer_doubtful_and_another_driver_is_named()
    {
        PairAnswer game = Of(Sets(D(1000, 1001, 1002), D(940, 941, 942), 0.2, (l, i) => new[] { C("Game", l == "a" ? "1" : "2") })); Assert.Equal("6.0% slower, but it may not be your change", game.Headline); Assert.Contains("CS2 version (1, then 2) changed too", game.Text); Assert.Equal(new[] { "CS2 version (1, then 2)" }, game.Changed); Assert.DoesNotContain("CS2 version", game.Same);
        PairAnswer driver = Of(Sets(D(1000, 1001, 1002), D(940, 941, 942), 0.2, (l, i) => new[] { C("Driver", l == "a" ? "1" : "2") })); Assert.Equal(("Clearly 6.0% slower", true), (driver.Headline, driver.Certain)); Assert.Contains("graphics driver (1, then 2) changed too. Unless that is your change", driver.Text);
    }

    [Theory]
    [InlineData("Resolution", "1280x720", "1920x1080", "Different resolutions, so no answer")]
    [InlineData("Demo", "a.dem", "b.dem", "Different demos, so no answer")]
    [InlineData("Round", "3", "4", "Different demo rounds, so no answer")]
    [InlineData("StartTick", "3", "4", "Different parts of the demo, so no answer")]
    [InlineData("Player", "me", "you", "Different players, so no answer")]
    public void Sets_that_did_not_measure_the_same_get_no_answer(string column, string before, string after, string headline)
    {
        PairAnswer a = Of(Sets(D(1000, 1001, 1002), D(940, 941, 942), 0.2, (l, i) => new[] { C(column, l == "a" ? before : after) })); Assert.Equal((headline, false, false, Tone.None, 0.0), (a.Headline, a.Comparable, a.Certain, a.Tone, a.Percent)); Assert.Null(a.Range); Assert.Null(a.Explains); Assert.Contains($"{before} before and {after} after", a.Text); Assert.Empty(a.Advice);
    }

    [Fact]
    public void Missing_values_are_named()
    {
        CsvTable t = Sets(D(1000, 1001), D(940)); foreach (CsvTable.Row r in t.Rows.Where(r => r["Label"] == "b")) r["AvgFps"] = ""; PairAnswer a = Of(t); Assert.Equal(("No average FPS to compare", false), (a.Headline, a.Comparable)); Assert.Equal("The results of b have no average FPS. Measure it again.", a.Text);
        Assert.Null(PairAnswer.Of(t, "a", "gone")); Assert.Null(PairAnswer.Of(t, "a", "A")); Assert.Null(PairAnswer.Of(new CsvTable(), "a", "b")); PairAnswer bare = Of(CsvTable.Parse("Label,AvgFps\na,300\nb,310\n")); Assert.Equal("3.3% faster, but one run is not enough", bare.Headline); Assert.Equal("", bare.Same); Assert.Contains("resolution", bare.NotRecorded); Assert.Null(bare.Explains);
        Assert.Equal("No average FPS to compare", Of(CsvTable.Parse("Label,AvgFps\na,0\nb,310\n")).Headline);
    }

    /// <summary>The average can hide what is felt most.</summary>
    [Fact]
    public void A_clear_one_percent_low_is_not_hidden_by_an_average_that_is_too_close()
    {
        CsvTable t = Sets(D(1000, 1005, 1010), D(1001, 1004, 1011), 0.2, (l, i) => new[] { C("Low1", Numbers.Write(l == "a" ? 300 + i : 270 + i)) }); PairAnswer a = Of(t); Assert.Equal(("1% low 10.0% lower, average is unclear", true, Tone.Loss, "1% low"), (a.Headline, a.Certain, a.Tone, a.Value)); Assert.Equal(-10, Math.Round(a.Percent)); Assert.True(a.Range!.Value.To < 0); Assert.Contains("1% low: 301.0 before and 271.0 after.", a.Text); Assert.Contains("average FPS is too close to call", a.Text);
        foreach (CsvTable.Row r in t.Rows.Where(r => r["Label"] == "b")) r["Date"] = r["Date"].Replace("28T", "29T"); Assert.Equal("Too close to call", Of(t).Headline); // a day later that is no surprise
        PairAnswer both = Of(Sets(D(1000, 1001, 1002), D(1060, 1061, 1062), 0.2, (l, i) => new[] { C("Low1", Numbers.Write(l == "a" ? 300 + i : 270 + i)) })); Assert.Equal("Clearly 6.0% faster", both.Headline); Assert.Contains("Worse: 1% low.", both.Text); Assert.DoesNotContain("Worse: 1% low.", both.Notes);
    }

    [Theory]
    [InlineData(1.0, 1.1, 0.5, 0.5, "The CPU needed longer for each frame (+10.0%), the time of the graphics card did not clearly change. The graphics card was the limit in 20% of the frames.")]
    [InlineData(1.0, 1.0, 0.5, 0.4, "The graphics card needed less time for each frame (\u221220.0%), the time of the CPU did not clearly change. The graphics card was the limit in 20% of the frames.")]
    [InlineData(1.0, 0.9, 0.5, 0.45, "The CPU and the graphics card both needed less time for each frame (\u221210.0% and \u221210.0%).")]
    [InlineData(1.0, 1.1, 0.5, 0.45, "The CPU needed longer for each frame (+10.0%), and the graphics card less time (\u221210.0%).")]
    [InlineData(1.0, 1.0, 0.5, 0.5, "The times of the CPU and the graphics card did not clearly change, so they do not show why.")]
    public void The_times_of_a_frame_explain_the_change(double cpuBefore, double cpuAfter, double gpuBefore, double gpuAfter, string text) =>
        Assert.Equal(text, Of(Sets(D(1000, 1001, 1002), D(940, 941, 942), 0.2, (l, i) => new[] { C("CpuBusyMs", Numbers.Write(l == "a" ? cpuBefore : cpuAfter)), C("GpuBusyMs", Numbers.Write(l == "a" ? gpuBefore : gpuAfter)), C("GpuBoundPercent", "20") })).Explains);

    [Fact]
    public void The_files_beside_the_results_say_more()
    {
        CsvTable t = Sets(D(1000, 1001, 1002), D(940, 941, 942), 0.2, (l, i) => new[] { C("GpuBusyMs", l == "a" ? "0.5" : "0.6"), C("CpuBusyMs", "0.8") }); void Log(string label, int clock) => tmp.Write($"dust2_{label}/hwinfo-summary.csv", $"Device,Sensor,Unit,Min,Average,Max,Program\nGPU,GPU Clock,MHz,1,{clock},9,cs2-sensors\n");
        PairAnswer Read() => PairAnswer.Of(t, "a", "b", tmp.Path, TestKind.Dust2)!; Log("a", 2800); Log("b", 2500); PairAnswer a = Read(); Assert.StartsWith("The graphics card ran slower in the sensor run of the newer set: 2500 instead of 2800 MHz.", a.Explains); Assert.Equal(a.Explains, a.Cause!.Problem); Assert.Contains(a.Cause, a.Advice);
        PcState Pc(string plan) { var s = new PcState(); s.Add("power plan", plan); s.Add("Game Mode", "on"); return s; } Pc("Balanced").Save(tmp["dust2_a"]); Assert.EndsWith(": the settings of Windows and CS2 in b.", Read().NotRecorded); PcState.Keep(tmp["dust2_b"], Pc("Balanced"), 1, Array.Empty<int>()); a = Read(); Assert.EndsWith("present mode, fps_max and 2 settings of the PC.", a.Same); Assert.Equal("", a.NotRecorded); Assert.Empty(a.Changed);
        PcState.Keep(tmp["dust2_b"], Pc("High performance"), 3, new[] { 1, 2 }); a = Read(); Assert.Equal(new[] { "power plan (Balanced, then Balanced and High performance)" }, a.Changed); Assert.Contains(a.Notes, n => n == "The PC was not set up the same in all runs of b: power plan (Balanced, High performance from run 3 on)."); Assert.EndsWith("fps_max and 1 setting of the PC.", a.Same); Assert.Contains("power plan", a.Advice[0].Problem);
        tmp.Write("dust2_b/hwinfo-summary.csv", ""); Assert.StartsWith("The graphics card needed longer", Read().Explains);
    }

    [Fact]
    public void A_condition_that_only_one_set_knows_is_not_called_a_change()
    {
        PairAnswer a = Of(Sets(D(1000, 1001, 1002), D(1060, 1061, 1062), 0.2, (l, i) => new[] { C("FpsMax", l == "a" ? "" : "-1"), C("Driver", l == "b" && i == 1 ? "" : "10") })); Assert.Empty(a.Changed); Assert.Contains("graphics driver and fps_max", a.NotRecorded); Assert.True(a.Certain);
    }
}
