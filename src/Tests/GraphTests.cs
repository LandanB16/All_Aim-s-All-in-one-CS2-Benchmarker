using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

public class GraphTests
{
    static RunData Run(params (double Ms, double Cpu, double Gpu)[] frames)
    {
        double t = 1000; var list = new List<Frame>();
        foreach (var f in frames) { t += f.Ms; list.Add(new Frame { Time = t, FrameTime = f.Ms, CpuBusy = f.Cpu, GpuBusy = f.Gpu, Latency = f.Ms + 1, Chain = "A", Mode = "F" }); }
        return new RunData(new SavedRun(TestKind.Dust2, "x", 1, new CsvTable.Row(), ""), list.ToArray(), true);
    }
    static IEnumerable<(double, double, double)> Many(int n, double ms) => Enumerable.Repeat((ms, ms * 0.9, ms * 0.5), n);

    [Fact]
    public void Fps_over_time_is_frames_divided_by_their_time()
    {
        RunData r = Run(Many(3000, 1).Concat(Many(1000, 2)).ToArray()); Curve c = GraphMath.Fps(r, 1);
        Assert.Equal(0.5, c.X[0], 6); Assert.All(c.Y.Take(20), y => Assert.Equal(1000, y, 6)); Assert.Equal(500, c.Y[^1], 6); Assert.True(c.X[^1] <= r.Length - 0.5 + 1e-6);
        Assert.Empty(GraphMath.Fps(Run(Many(10, 1).ToArray()), 1).X); // shorter than the window
    }

    /// <summary>A second of short frames with one stutter in it, then a second of frames that take twice as long.</summary>
    [Fact]
    public void The_numbers_of_a_part_are_those_of_its_frames()
    {
        RunData r = Run(Many(500, 1).Append((30, 27, 15)).Concat(Many(499, 1)).Concat(Many(500, 2)).ToArray()); const double Between = 1.0295; // after the last short frame and before the first long one
        PartStats first = r.Part(0, Between, 5), second = r.Part(Between, 99, 5), all = r.Part(0, r.Length, 5), none = r.Part(50, 60, 5);
        Assert.Equal((1000, 1), (first.Frames, first.Stutters)); Assert.Equal(1.029, first.Seconds, 9); Assert.Equal(1000 * 1000 / 1029.0, first.AvgFps, 9); Assert.Equal(1000 * 10 / 39.0, first.Low1, 9); Assert.Equal(1000 / 30.0, first.Low01, 9); Assert.Equal((1, 30), (first.MedianMs, first.LongestMs));
        Assert.Equal((500, 0), (second.Frames, second.Stutters)); Assert.Equal(1, second.Seconds, 9); Assert.Equal(500, second.AvgFps, 9); Assert.Equal(500, second.Low1, 9); Assert.Equal((2, 2), (second.MedianMs, second.LongestMs));
        Assert.Equal((r.Count, 1), (all.Frames, all.Stutters)); Assert.Equal(first.Frames + second.Frames, all.Frames); Assert.Same(r.Sorted, r.SortedBetween(0, r.Length)); Assert.Equal(r.Median, all.MedianMs); // every frame is in exactly one of the two parts
        Assert.Equal(0, none.Frames); Assert.True(double.IsNaN(none.AvgFps) && double.IsNaN(none.LongestMs)); Assert.Empty(r.SortedBetween(50, 60));
        Assert.Equal(new[] { 1.0, 1, 30 }, r.SortedBetween(r.Seconds[499], r.Seconds[501])); // both ends belong to the part
        Assert.Equal(0, r.Part(0, r.Length, 40).Stutters);
    }

    /// <summary>The playback begins at tick 360 and the measuring 10 s later, at tick 1000 of a demo with 64 ticks a second.</summary>
    [Fact]
    public void The_moments_of_a_demo_are_those_of_the_measured_part()
    {
        var round = new MatchRound { Number = 3, From = 1000, To = 5000, Kills = new[] { ("a", 2000.0), ("b", 9000.0) }, Effects = new[] { new Effect(Grenade.Smoke, 1500, 2908), new Effect(Grenade.Fire, 100, 900), new Effect(Grenade.He, 4000, 4096), new Effect(Grenade.Decoy, 2000, 2500), new Effect(Grenade.Smoke, 600, 1320) } };
        List<Moment> all = DemoMoments.Of(new DemoMatch { TickRate = 64, Rounds = new[] { round } }, 360, 10, 60);
        Assert.Equal(new[] { new Moment(MomentKind.Smoke, 0, 5), new Moment(MomentKind.RoundStart, 0, 0), new Moment(MomentKind.Smoke, 7.8125, 29.8125), new Moment(MomentKind.Kill, 15.625, 15.625), new Moment(MomentKind.He, 46.875, 48.375) }, all); // the fire was over, the decoy is nothing to see, the other kill and the end of the round come later
        Assert.Equal(new[] { MomentKind.Smoke, MomentKind.Kill }, DemoMoments.At(all, 15.7, 0.1).Select(m => m.Kind)); Assert.Equal(new[] { MomentKind.Smoke }, DemoMoments.At(all, 16, 0.1).Select(m => m.Kind)); Assert.Empty(DemoMoments.At(all, 40, 0.1));
        List<Moment> later = DemoMoments.Of(new DemoMatch { TickRate = 64, Rounds = new[] { round } }, 1860, 10, 60); Assert.Equal(new[] { MomentKind.Smoke, MomentKind.He, MomentKind.RoundEnd }, later.Select(m => m.Kind)); Assert.Equal(new Moment(MomentKind.Smoke, 0, 6.375), later[0]); // a later part of the same round: the smoke is cut where the measuring begins
        Assert.Empty(DemoMoments.Of(new DemoMatch(), 360, 10, 60)); Assert.True(all[1].IsInstant && !all[0].IsInstant);
    }

    [Fact]
    public void Averages_leave_out_what_is_missing()
    {
        Curve c = GraphMath.Average(new[] { 0.01, 0.02, 0.11, 0.35 }, new[] { 1, 3, double.NaN, 7 }, 0.1);
        Assert.Equal(new[] { 2.0, 7 }, c.Y); Assert.Equal(0.05, c.X[0], 6); Assert.Equal(0.35, c.X[1], 6);
    }

    /// <summary>Rounding once put a frame exactly between two steps, and this never ended.</summary>
    [Fact]
    public void Averages_always_end_and_count_every_frame_once()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            Frame[] all = Recordings.Dust2(seed); double[] seconds = Array.ConvertAll(all, f => (f.Time - all[0].Time) / 1000), ones = Array.ConvertAll(all, _ => 1.0);
            foreach (double step in new[] { 0.1, 0.05, 0.01, 0.001, 1.0 / 3 }) { Curve c = GraphMath.Average(seconds, ones, step); Assert.All(c.Y, y => Assert.Equal(1, y)); Assert.InRange(c.X.Length, 1, seconds[^1] / step + 2); }
        }
        Assert.Single(GraphMath.Average(new[] { 4.3 }, new[] { 1.0 }, 0.1).X);
        Assert.Throws<ArgumentOutOfRangeException>(() => GraphMath.Average(new[] { 1.0 }, new[] { 1.0 }, 0));
    }

    [Fact]
    public void A_stutter_is_never_lost_between_pixels()
    {
        double[] x = Enumerable.Range(0, 100000).Select(i => i / 1000.0).ToArray(), y = x.Select(_ => 1.0).ToArray(); y[77777] = 50; y[5] = double.NaN;
        (double[] low, double[] high, double[] mean) = GraphMath.Columns(x, y, 0, 100, 700); Assert.Equal(50, high.Max()); Assert.Equal(1, low.Min()); Assert.Equal(1, mean[0]); Assert.InRange(mean.Max(), 1.3, 1.4); Assert.DoesNotContain(double.NaN, mean);
        (low, high, _) = GraphMath.Columns(x, y, 10, 10.01, 40); Assert.Equal(11, high.Count(v => v == 1)); Assert.Equal(29, low.Count(double.IsNaN)); Assert.All(GraphMath.Columns(x, y, 5, 5, 10).High, v => Assert.True(double.IsNaN(v))); Assert.Empty(GraphMath.Columns(x, y, 0, 1, 0).Low);
    }

    [Fact]
    public void The_spread_has_every_frame()
    {
        Curve c = GraphMath.Spread(new[] { 0.1, 0.5, 0.6, 1.2, 99 }, 0.5, 2);
        Assert.Equal(new[] { 0.25, 0.75, 1.25, 1.75 }, c.X); Assert.Equal(new[] { 20.0, 40, 20, 20 }, c.Y); Assert.Equal(100, c.Y.Sum(), 6);
        Assert.Equal(0.05, GraphMath.NiceStep(2.6, 60), 6); Assert.Equal(1, GraphMath.NiceStep(10, 10), 6); Assert.Equal(0.1, GraphMath.NiceStep(0, 60));
    }

    [Fact]
    public void Percentiles_give_the_slowest_frames_room()
    {
        double[] sorted = Enumerable.Range(0, 10001).Select(i => i / 100.0).ToArray(); Curve c = GraphMath.Percentiles(sorted, 5);
        Assert.Equal(0, c.X[0]); Assert.Equal(4, c.X[^1], 2); Assert.Equal(0, c.Y[0]); Assert.Equal(90, c.Y[1], 1); Assert.Equal(99, c.Y[2], 1); Assert.Equal(99.9, c.Y[3], 1);
        Assert.Equal(0.99, GraphMath.FromNines(GraphMath.Nines(0.99)), 9); Assert.Equal(new[] { 1.0, 2, 3, 4 }, GraphMath.NinesTicks.Skip(1).Select(t => Math.Round(t.Position, 9))); Assert.Empty(GraphMath.Percentiles(Array.Empty<double>()).X);
    }

    [Fact]
    public void Stutters_that_follow_each_other_are_one()
    {
        RunData r = Run(Many(100, 1).Concat(new[] { (6.0, 5.0, 1.0), (9, 1, 1), (7, 1, 6) }).Concat(Many(100, 1)).Append((20, 1, 19)).Concat(Many(5, 1)).ToArray());
        Assert.Equal(new[] { 20.0, 9 }, r.Stutters(5, 10).Select(i => r.FrameMs[i])); Assert.Single(r.Stutters(5, 1)); Assert.Empty(r.Stutters(100, 5));
        Assert.Single(Run(Many(50, 1).Concat(Many(41, 6)).Concat(Many(50, 1)).ToArray()).Stutters(5, 99)); Assert.Single(Run((80, 1, 1), (70, 1, 1)).Stutters(5, 99));
        foreach (double[] close in new[] { new[] { 80.0, 6 }, new[] { 300.0, 20, 9 }, new[] { 6.0, 80 } }) // PresentMon gives the time at which a frame begins
        {
            double t = 0; Frame[] f = close.Select(ms => { var x = new Frame { Time = t, FrameTime = ms, Chain = "A", Mode = "F" }; t += ms; return x; }).ToArray();
            Assert.Single(new RunData(new SavedRun(TestKind.Dust2, "x", 1, new CsvTable.Row(), ""), f, true).Stutters(5, 99));
        }
        FrameDetails d = r.Details(r.Stutters(5, 10)[1]); Assert.Equal((1, 9, FrameLimit.Waiting), (d.UsualMs, d.Times, d.Limit));
        Assert.Equal(FrameLimit.Gpu, r.Details(r.Stutters(5, 1)[0]).Limit); Assert.Equal(FrameLimit.Cpu, r.Details(100).Limit); Assert.Equal(FrameLimit.Unknown, new FrameDetails(0, 0, 1, double.NaN, 1, 1, 1).Limit);
    }

    [Fact]
    public void A_click_finds_the_nearest_and_the_longest_frame()
    {
        RunData r = Run(Many(10, 100).Append((300, 1, 1)).Concat(Many(3, 100)).ToArray());
        Assert.Equal(new[] { 0, 0, 3, 13 }, new[] { -5, 0.04, 0.31, 99 }.Select(r.IndexAt)); Assert.Equal(10, r.LongestBetween(0.5, 1.3)); Assert.Equal(-1, r.LongestBetween(50, 60)); Assert.Equal(-1, Run().IndexAt(1));
        Assert.Equal((167, 300, 3), r.Between(r.FrameMs, 0.79, 1.29) is var b ? (Math.Round(b.Mean), b.Highest, b.Count) : default); Assert.Equal(0, r.Between(r.FrameMs, 50, 60).Count); Assert.Equal(10, r.HighestBetween(r.LatencyMs, 0.5, 1.3));
    }

    [Fact]
    public void A_whole_run_is_loaded_from_its_files()
    {
        using var tmp = new TempFolder(); Recordings.Save(tmp["dust2_a/run1.csv"], Recordings.Dust2(5)); Frame[] all = FrameLog.Read(tmp["dust2_a/run1.csv"]);
        MeasuredPart.AfterStartFrame(MeasuredPart.StartFrame(all, 5_012_200)).Save(tmp["dust2_a/run1.csv"]);
        RunData r = RunData.Load(new SavedRun(TestKind.Dust2, "a", 1, new CsvTable.Row(), tmp["dust2_a/run1.csv"]));
        Assert.True(r.Certain); Assert.Equal(110, r.Length, 1); Assert.InRange(r.Count, 90000, 160000); Assert.True(r.FrameMs.Max() < 20); // without the start frame
    }

    // ---------- settings ----------

    [Fact]
    public void Settings_come_back_as_they_were()
    {
        using var tmp = new TempFolder();
        var s = new AppSettings { AnimatedSky = false, WindowWidth = 1300.5, Maximized = true, Graphs = new GraphSetup { Panels = new[] { new PanelSetting(PanelKind.Slowest, false, PanelHeight.Large), new PanelSetting(PanelKind.Sensor2, true, PanelHeight.Small, "GPU [#0]: \"X\"|GPU Power [W]") }, Numbers = new[] { "Low1" }, FpsTarget = 240, StutterMs = 3.5, Overview = false, LineWidth = 2.5, FpsSeconds = 0.5, Band = false } };
        s.Graphs = s.Graphs with { Panels = s.Graphs.Panels.Append(new PanelSetting(PanelKind.Fps, true, PanelHeight.Medium, "", 412)).ToArray() };
        s.Colors["Dust2|a \"b\""] = "#3987e5"; s.Views.Add(new SavedView("Undervolt check", new GraphSetup(), TestKind.Demo, new[] { "Demo|x|1" })); s.Save(tmp.Path); s.Save(tmp.Path);
        AppSettings b = AppSettings.Load(tmp.Path, out string? problem);
        Assert.Null(problem); Assert.Equal(s.ToText(), b.ToText()); Assert.Equal(240, b.Graphs.FpsTarget); Assert.Equal("#3987e5", b.Colors["Dust2|a \"b\""]); Assert.Equal(PanelKind.FrameTime, b.Views[0].Setup.Panels[0].Kind); Assert.Equal("Demo|x|1", b.Views[0].Runs[0]);
        Assert.Equal(s.Graphs.Panels, b.Graphs.Panels); Assert.Equal("", b.Views[0].Setup.Panels[0].Sensor);
        Assert.Equal((false, true), (b.Graphs.Overview, b.Graphs.PartNumbers)); GraphSetup old = AppSettings.Parse("{\"Graphs\":{\"FpsTarget\":240}}").Graphs; Assert.Equal((true, true, 240), (old.Overview, old.PartNumbers, old.FpsTarget)); // settings of an older version have neither
        Assert.Equal((2.5, 0.5, false, 412), (b.Graphs.LineWidth, b.Graphs.FpsSeconds, b.Graphs.Band, b.Graphs.Panels[2].Pixels)); Assert.Equal((GraphSetup.NormalLineWidth, 1, true, 0), (old.LineWidth, old.FpsSeconds, old.Band, old.Panels[0].Pixels));
        GraphSetup wild = AppSettings.Parse("{\"Graphs\":{\"LineWidth\":90,\"FpsSeconds\":0,\"Panels\":[{\"Kind\":\"Fps\",\"Pixels\":5}]}}").Graphs; Assert.Equal((GraphSetup.NormalLineWidth, 1, 0), (wild.LineWidth, wild.FpsSeconds, wild.Panels[0].Pixels)); // what nobody could have set is not used
    }

    [Fact]
    public void A_color_of_one_run_follows_its_set_to_a_new_name()
    {
        var run = new SavedRun(TestKind.Dust2, "old", 2, new CsvTable.Row(), ""); var s = new AppSettings(); s.Colors[AppSettings.ColorKey(run)] = "#ff00ff"; s.Colors[AppSettings.ColorKey(TestKind.Dust2, "old")] = "#00ff00"; s.Colors[AppSettings.ColorKey(run with { Label = "older" })] = "#111111";
        Assert.NotEqual(AppSettings.ColorKey(run), AppSettings.ColorKey(run with { Number = 3 })); s.Renamed(TestKind.Dust2, "old", "new");
        Assert.Equal("#ff00ff", s.Colors[AppSettings.ColorKey(run with { Label = "new" })]); Assert.Equal("#00ff00", s.Colors[AppSettings.ColorKey(TestKind.Dust2, "new")]); Assert.Equal("#111111", s.Colors[AppSettings.ColorKey(run with { Label = "older" })]); Assert.Equal(3, s.Colors.Count);
    }

    [Fact]
    public void Notes_about_moments_stay_in_the_folder_of_the_set()
    {
        using var tmp = new TempFolder(); string folder = tmp["dust2_a"]; Assert.Empty(MomentNotes.Read(folder));
        List<MomentNote> all = MomentNotes.With(MomentNotes.With(MomentNotes.With(new List<MomentNote>(), 1, 12.5, "  alt-tabbed\nhere "), 2, 12.5, "smoke \"B\""), 1, 3, "first"); MomentNotes.Write(folder, all);
        List<MomentNote> back = MomentNotes.Read(folder); Assert.Equal(new[] { new MomentNote(1, 3, "first"), new MomentNote(1, 12.5, "alt-tabbed here"), new MomentNote(2, 12.5, "smoke \"B\"") }, back); // one line, in the order of the runs
        Assert.Equal("alt-tabbed here", MomentNotes.Of(back, 1, 12.5001)); Assert.Equal("", MomentNotes.Of(back, 1, 12.6)); Assert.Equal("", MomentNotes.Of(back, 3, 12.5));
        back = MomentNotes.With(back, 1, 12.5, "changed"); Assert.Equal(3, back.Count); Assert.Equal("changed", MomentNotes.Of(back, 1, 12.5)); Assert.Equal(MomentNotes.Longest, MomentNotes.With(back, 1, 12.5, new string('x', 999)).Single(n => n.Second == 12.5 && n.Run == 1).Text.Length);
        back = MomentNotes.With(MomentNotes.With(MomentNotes.With(back, 1, 12.5, " "), 1, 3, ""), 2, 12.5, ""); Assert.Empty(back); MomentNotes.Write(folder, back); Assert.False(File.Exists(Path.Combine(folder, MomentNotes.FileName))); // nothing is left behind
        Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, MomentNotes.FileName), "{ broken"); Assert.Empty(MomentNotes.Read(folder));
    }

    [Fact]
    public void Settings_of_a_version_with_the_Pro_events_page_still_load()
    {
        using var tmp = new TempFolder(); tmp.Write(AppSettings.FileName, "{\"LeetifyKey\":\"mine\",\"PandaScoreKey\":\"abc\",\"FaceitKey\":\"def\",\"FaceitPage\":\"https://www.faceit.com/en/cs2/rankings\",\"Pro\":{\"Shown\":true,\"Web\":false,\"BlockAds\":true,\"AnswerCookies\":true,\"Tables\":true}}");
        AppSettings s = AppSettings.Load(tmp.Path, out string? problem); Assert.Null(problem); Assert.Equal("mine", s.LeetifyKey);
        Assert.True(s.Save(tmp.Path)); string saved = File.ReadAllText(tmp[AppSettings.FileName]); Assert.Contains("\"LeetifyKey\": \"mine\"", saved); Assert.DoesNotContain("PandaScoreKey", saved); Assert.DoesNotContain("FaceitKey", saved); // the keys of the removed page are not kept
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"Graphs\":")]
    [InlineData("\0\0\0\0")]
    [InlineData("[]")]
    public void Damaged_settings_do_no_harm(string text)
    {
        using var tmp = new TempFolder(); tmp.Write(AppSettings.FileName, text);
        AppSettings s = AppSettings.Load(tmp.Path, out string? problem);
        Assert.Contains("could not be read", problem); Assert.Equal(GraphSetup.DefaultPanels, s.Graphs.Panels); Assert.Equal(text, File.ReadAllText(tmp[AppSettings.FileName + ".damaged"]));
    }

    [Fact]
    public void Damaged_settings_that_cannot_be_copied_stay()
    {
        using var tmp = new TempFolder(); tmp.Write(AppSettings.FileName, "{\"Views\":"); System.IO.Directory.CreateDirectory(tmp[AppSettings.FileName + ".damaged"]);
        AppSettings s = AppSettings.Load(tmp.Path, out string? problem); Assert.Contains("could not be copied", problem); Assert.False(s.Save(tmp.Path)); Assert.Equal("{\"Views\":", File.ReadAllText(tmp[AppSettings.FileName]));
    }

    [Fact]
    public void Settings_that_cannot_be_opened_are_left_alone()
    {
        using var tmp = new TempFolder(); var good = new AppSettings(); good.Colors["a"] = "#123456"; good.Save(tmp.Path); string text = File.ReadAllText(tmp[AppSettings.FileName]);
        AppSettings s; string? problem;
        using (new FileStream(tmp[AppSettings.FileName], FileMode.Open, FileAccess.ReadWrite, FileShare.None)) s = AppSettings.Load(tmp.Path, out problem);
        Assert.Contains("not saved this time", problem); s.Save(tmp.Path);
        Assert.Equal(text, File.ReadAllText(tmp[AppSettings.FileName])); Assert.False(File.Exists(tmp[AppSettings.FileName + ".damaged"]));
    }

    [Fact]
    public void Settings_that_make_no_sense_are_replaced()
    {
        AppSettings s = AppSettings.Parse("{\"Graphs\":{\"Panels\":[{\"Kind\":\"Hologram\"},{\"Kind\":\"7\"},{\"Kind\":\"99\"},{\"Kind\":\"Fps\",\"Height\":5}],\"Numbers\":[\"Low1\",\"Nope\",\"Low1\"],\"StutterMs\":-1,\"FpsTarget\":\"x\"},\"Colors\":{\"a\":\"red\"},\"WindowWidth\":-9}");
        Assert.Equal(new[] { PanelKind.Slowest, PanelKind.Fps }, s.Graphs.Panels.Select(p => p.Kind)); Assert.Equal(new[] { "Low1" }, s.Graphs.Numbers); Assert.Equal((null, null, null), (s.Graphs.StutterMs, s.Graphs.FpsTarget, s.WindowWidth)); Assert.Empty(s.Colors);
        Assert.Empty(AppSettings.Parse("{\"Graphs\":{\"Panels\":[]}}").Graphs.Panels); // somebody may want none
    }

    [Fact]
    public void Json_is_read_and_written()
    {
        var m = (Json.Map)Json.Parse("\uFEFF {\"a\" : [1, -2.5e1, true, null, \"x\\u00e9\\n\\\\\"], \"b\":{}, \"one\":{\"c\":1}}")!;
        Assert.Equal(new object?[] { 1.0, -25.0, true, null, "x\u00E9\n\\" }, m.Items("a")); Assert.Single(m.Items("one").Maps); Assert.Empty(m.Items("none")); Assert.Equal(m.ToText(), ((Json.Map)Json.Parse(m.ToText())!).ToText());
        foreach (string bad in new[] { "{", "[1,]", "{\"a\" 1}", "tru", "\"x", "1 2", "{\"a\":\"\\q\"}", new string('[', 5000) }) Assert.Throws<FormatException>(() => Json.Parse(bad));
    }
}
