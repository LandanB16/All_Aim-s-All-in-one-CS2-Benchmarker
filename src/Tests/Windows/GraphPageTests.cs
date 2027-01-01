using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

public class GraphPageTests
{
    static ShownRun Run(int seed, double seconds = 10) => new(new RunData(new SavedRun(TestKind.Dust2, "r" + seed, 1, new CsvTable.Row(), ""), Recordings.Dust2(seed, seconds: seconds, loading: 0.1).Skip(200).ToArray(), true), System.Windows.Media.Colors.Red);

    // ---------- what the graphs share ----------

    [Fact]
    public void Zooming_and_moving_stay_within_the_run()
    {
        var s = new GraphState(); int changed = 0; s.ViewChanged += () => changed++; s.Show(new[] { Run(1) }); double all = s.Length; Assert.True(s.ShowsAll); s.Zoom(5, 0.5); Assert.Equal(2.5, s.From, 6); Assert.Equal(5 + (all - 5) / 2, s.To, 6); Assert.Equal(1, changed);
        s.Move(1000); Assert.Equal(all, s.To, 6); s.Move(-1000); Assert.Equal(0, s.From, 6); for (int i = 0; i < 60; i++) s.Zoom(3, 0.5); Assert.InRange(s.To - s.From, 0.0199, 0.0201); Assert.InRange(3, s.From - 0.001, s.To + 0.001); s.Zoom(3, 1e9); Assert.True(s.ShowsAll); s.SetView(9, 4); Assert.True(s.To > s.From);
        s.SetView(2, 4); s.Show(new[] { Run(1), Run(2) }); Assert.Equal((2, 4), (s.From, s.To)); s.Show(Array.Empty<ShownRun>()); Assert.True(s.To > s.From); // other runs keep the part that is shown
    }

    /// <summary>At 100 FPS every frame takes 10 ms, and that is no stutter.</summary>
    [Fact]
    public void The_stutter_limit_follows_a_slow_PC_until_the_user_sets_one()
    {
        var slow = new ShownRun(new RunData(new SavedRun(TestKind.Dust2, "slow", 1, new CsvTable.Row(), ""), Recordings.Dust2(1, speed: 0.08, seconds: 10, loading: 0.1).Skip(20).ToArray(), true), System.Windows.Media.Colors.Red);
        var s = new GraphState(); Assert.Equal(5, s.StutterMs); s.Show(new[] { Run(1) }); Assert.Equal(5, s.StutterMs); Assert.Null(s.ChosenStutterMs); s.Show(new[] { Run(1), slow }); Assert.True(slow.Data.Median > 8); Assert.Equal(2.5 * slow.Data.Median, s.StutterMs, 0.26);
       
        s.SetLimits(3, null, true); Assert.Equal(3, s.StutterMs); s.Show(new[] { Run(1) }); s.SetLimits(null, 200, true); Assert.Equal(5, s.StutterMs);
    }

    [Fact]
    public void A_measured_part_is_what_the_numbers_are_about()
    {
        var s = new GraphState(); int parts = 0, marks = 0; s.PartChanged += () => parts++; s.SelectionChanged += () => marks++; s.Show(new[] { Run(1) }); double all = s.Length; Assert.Equal((0, all), s.Part); Assert.True(s.PartIsAll);
        s.SetView(2, 4); Assert.Equal((2, 4), s.Part); Assert.Equal((1, 0), (parts, marks)); Assert.False(s.PartIsAll);
        s.Select(5, 3); Assert.Equal((3, 5), s.Selection); Assert.Equal((3, 5), s.Part); Assert.Equal((2, 1), (parts, marks)); s.Select(3, 5); Assert.Equal((2, 1), (parts, marks)); // either way round, and the same part is no news
        s.SetView(1, 2); Assert.Equal((3, 5), s.Part); Assert.Equal(2, parts); /* what is shown does not matter while a part is marked */ s.ShowSelection(); Assert.Equal((3, 5), (s.From, s.To));
        s.Select(-5, 1e9); Assert.Equal((0, all), s.Selection); s.ShowAll(); Assert.False(s.PartIsAll); s.Select(3, 3); Assert.Null(s.Selection); Assert.True(s.PartIsAll); s.Select(3, null); Assert.Null(s.Selection);
        s.Select(3, 9); s.Show(new[] { Run(2, 5) }); Assert.Equal((3, s.Length), s.Selection); s.Select(7.5, 8); Assert.NotNull(s.Selection); s.Show(new[] { Run(3, 3) }); Assert.True(s.Length < 7.5); Assert.Null(s.Selection); // a shorter run has less of it, or nothing
    }

    [Fact]
    public void One_run_can_stand_out()
    {
        var s = new GraphState(); int changed = 0; s.HighlightChanged += () => changed++; ShownRun a = Run(1), b = Run(2); s.Show(new[] { a, b }); Assert.False(s.IsPale(a) || s.IsPale(b));
        s.Highlight(a.Data); s.Highlight(a.Data); Assert.Equal(1, changed); Assert.False(s.IsPale(a)); Assert.True(s.IsPale(b)); Assert.False(s.IsPale(a with { Color = System.Windows.Media.Colors.Blue })); // another color is still the same run
        s.Show(new[] { b }); Assert.Null(s.Highlighted); Assert.False(s.IsPale(b)); s.Highlight(b.Data); s.Highlight(null); Assert.Equal(3, changed); // a run that is gone cannot make the others pale
    }

    [Fact]
    public void A_run_keeps_its_shade_and_the_keyboard_its_place()
    {
        using var tmp = new TempFolder(); Samples.Make(tmp.Path);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(tmp.Path); w.NavGraphs.IsChecked = true; var g = (GraphsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await g.Loading; RunSet set = w.Model.Sets(TestKind.Dust2).First(s => s.Runs.Count(r => r.HasRecording) > 1); SavedRun[] runs = set.Runs.Where(r => r.HasRecording).Take(2).ToArray();
            g.Show(TestKind.Dust2, runs); await g.Loading; System.Windows.Media.Color second = g.State.Runs[1].Color; Assert.NotEqual(g.State.Runs[0].Color, second);
            Button Of(int chip, int part) => (Button)((StackPanel)((Border)g.Chips.Children[chip]).Child).Children[part]; Of(0, 2).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(400);
            Assert.Equal(second, Assert.Single(g.State.Runs).Color); Assert.Same(g.Chips.Children.OfType<Button>().Last(), System.Windows.Input.FocusManager.GetFocusedElement(w)); w.Close();
        });
    }

    [Fact]
    public void One_can_walk_from_stutter_to_stutter()
    {
        var s = new GraphState(); s.Show(new[] { Run(1), Run(2) }); s.SetLimits(2.4, null, true); IReadOnlyList<PickedFrame> all = s.Stutters(); Assert.True(all.Count > 5); double At(PickedFrame p) => p.Run.Data.Seconds[p.Index]; Assert.Equal(all.Select(At).OrderBy(t => t), all.Select(At));
        s.NextStutter(1); Assert.Equal(all[0], s.Picked); double before = At(s.Picked!); s.NextStutter(1); Assert.True(At(s.Picked!) > before); Assert.InRange(At(s.Picked!), s.From, s.To); s.NextStutter(-1); Assert.Equal(before, At(s.Picked!)); s.NextStutter(-1); Assert.Equal(At(all[^1]), At(s.Picked!)); // around the end
        s.Show(new[] { Run(3) }); Assert.Null(s.Picked); s.SetLimits(5000, null, true); s.NextStutter(1); Assert.Null(s.Picked);
    }

    /// <summary>The panel beside the graphs says how many stutters there are, and its arrows go through them.</summary>
    [Fact]
    public void The_chosen_frame_follows_the_limit_and_the_runs() => WindowHost.Run(() =>
    {
        var s = new GraphState(); var i = new Inspector(s); ShownRun run = Run(1); s.Show(new[] { run }); s.SetLimits(900, null, true); s.Pick(new PickedFrame(run, 100)); StackPanel Body() => (StackPanel)((ScrollViewer)i.Child).Content;
        void Says(int stutters) { DockPanel walk = Body().Children.OfType<DockPanel>().Last(); Assert.Equal(stutters, s.Stutters().Count); Assert.Equal((stutters == 0 ? "No stutters" : $"{stutters} stutters", stutters > 0), (walk.Children.OfType<TextBlock>().Single().Text, walk.Children.OfType<Button>().All(b => b.IsEnabled))); }
        Says(0); s.SetLimits(2.4, null, false); int few = s.Stutters().Count; Assert.True(few > 5); Says(few); s.Show(new[] { run with { Color = System.Windows.Media.Colors.Blue }, Run(2) }); Assert.True(s.Stutters().Count > few); Says(s.Stutters().Count);
        Assert.Equal(System.Windows.Media.Colors.Blue, ((System.Windows.Media.SolidColorBrush)Body().Children.OfType<DockPanel>().First().Children.OfType<StackPanel>().Single().Children.OfType<Border>().Single().Background).Color);
    });

    // ---------- the page ----------

    static void OnPage(Action<string>? prepare, Func<MainWindow, GraphsPage, string, Task> test)
    {
        using var tmp = new TempFolder(); Samples.Few(tmp.Path); prepare?.Invoke(tmp.Path);
        WindowHost.Run(async () => { MainWindow w = WindowHost.Open(tmp.Path, 1300, 1000); try { w.NavGraphs.IsChecked = true; var g = (GraphsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await g.Loading; await Task.Delay(300); await test(w, g, tmp.Path); } finally { w.Close(); Engine.Installation.InTests = null; } });
    }

    static AppSettings Saved(string root) => AppSettings.Load(root, out _);

    [Fact]
    public void It_begins_with_a_typical_run_of_the_two_newest_sets() => OnPage(null, (w, g, root) =>
    {
        Assert.Equal(new[] { "baseline, run 2", "tuned, run 1" }, g.State.Runs.Select(r => r.Name)); Assert.NotEqual(g.State.Runs[0].Color, g.State.Runs[1].Color); Assert.Null(g.EmptyHost.Child); Assert.Equal(GraphSetup.DefaultNumbers.Count, g.Tiles.Children.Count); Assert.Equal(GraphSetup.DefaultPanels, g.Panels.Panels.Select(p => p.Setting)); return Task.CompletedTask;
    });

    [Fact]
    public void Graphs_can_be_arranged_and_stay_that_way() => OnPage(null, async (w, g, root) =>
    {
        GraphPanel first = g.Panels.Panels.First(); g.Panels.Move(first, 2); await Task.Delay(300); Assert.Equal(PanelKind.FrameTime, g.Panels.Panels.ElementAt(2).Setting.Kind); Assert.Equal(PanelKind.FrameTime, Saved(root).Graphs.Panels[2].Kind); g.Panels.Move(first, -99); Assert.Same(first, g.Panels.Panels.First());
        g.UpdateLayout(); foreach (GraphPanel p in g.Panels.Panels) { Assert.True(p.ActualWidth > 100 && p.ActualHeight > 100); } GraphPanel[] half = g.Panels.Panels.Where(p => !p.Setting.Wide).ToArray(); Assert.Equal(half[0].TranslatePoint(default, g.Panels).Y, half[1].TranslatePoint(default, g.Panels).Y, 3); Assert.True(half[1].TranslatePoint(default, g.Panels).X > half[0].ActualWidth);
    });

    [Fact]
    public void A_hidden_run_stays_chosen_and_keeps_its_color() => OnPage(null, async (w, g, root) =>
    {
        (string first, string second) = (g.State.Runs[0].Name, g.State.Runs[1].Name); System.Windows.Media.Color color = g.State.Runs[1].Color; Button Name(int chip) => (Button)((StackPanel)((Border)g.Chips.Children[chip]).Child).Children[1];
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); string Said(Button b) => System.Windows.Automation.AutomationProperties.GetName(b);
        Assert.Equal($"Hide {first}", Said(Name(0))); Click(Name(0)); await Task.Delay(300); ShownRun left = Assert.Single(g.State.Runs); Assert.Equal((second, color), (left.Name, left.Color)); Assert.Equal(2, g.Chips.Children.OfType<Border>().Count()); Assert.Equal($"Show {first}", Said(Name(0)));
        Assert.NotNull(((TextBlock)Name(0).Content).TextDecorations); Assert.Single(g.Part!.Rows); Assert.Null(g.EmptyHost.Child); // not the color alone says that it is hidden
        Click(Name(1)); await Task.Delay(300); Assert.Empty(g.State.Runs); Assert.Null(g.EmptyHost.Child); /* nothing is drawn, but the runs are still there to be shown */ Click(Name(0)); Click(Name(1)); await Task.Delay(300); Assert.Equal(new[] { first, second }, g.State.Runs.Select(r => r.Name)); Assert.Equal(color, g.State.Runs[1].Color);
        Click(Name(0)); SavedRun other = RunCatalog.Load(root, TestKind.Dust2).First(s => s.Label == "baseline").Runs[0]; g.Show(TestKind.Dust2, new[] { other }); await g.Loading; Assert.Equal(new[] { other.Name }, g.State.Runs.Select(r => r.Name)); // other runs are not hidden because one was
    });

    [Fact]
    public void A_low_window_leaves_more_room_for_the_first_graph() => OnPage(null, async (w, g, root) =>
    {
        double Top() => g.BoardHost.TranslatePoint(new Point(), g.Scroll).Y; await Task.Delay(300); Assert.False(g.Short); Assert.False(g.Strip!.Slim || g.Part!.Slim); double high = Top(); List<string[]> numbers = g.Part!.Rows.ToList();
        w.Height = 700; await Task.Delay(400); Assert.True(g.Short); Assert.True(g.Strip!.Slim && g.Part!.Slim); Assert.Equal(Overview.Low, g.Strip.ActualHeight); Assert.InRange(high - Top(), 45, 120); Assert.Equal(numbers, g.Part.Rows); // closer together, and nothing is left out
        g.UseView(new SavedView("plain", new GraphSetup { Overview = false, PartNumbers = false }, TestKind.Dust2, new[] { "gone" })); await Task.Delay(300); Assert.Null(g.Strip); g.UseView(new SavedView("all", new GraphSetup(), TestKind.Dust2, new[] { "gone" })); await Task.Delay(400); Assert.True(g.Strip!.Slim && g.Part!.Slim); // new ones are low from the start
        w.Height = 1000; await Task.Delay(400); Assert.False(g.Short); Assert.False(g.Strip!.Slim || g.Part!.Slim); Assert.Equal(high, Top(), 1);
    });

    [Fact]
    public void The_numbers_the_spread_and_the_overview_follow_the_part() => OnPage(null, async (w, g, root) =>
    {
        GraphState s = g.State; ShownRun run = s.Runs[0]; PartView part = g.Part!; Overview strip = g.Strip!; var spread = (ShapeChart)g.Panels.Panels.First(p => p.Setting.Kind == PanelKind.Spread).Graph; var time = (TimeChart)g.Panels.Panels.First(p => p.Setting.Kind == PanelKind.FrameTime).Graph;
        string[] Of(double from, double to) { PartStats p = run.Data.Part(from, to, s.StutterMs); return new[] { Units.Fps(p.AvgFps), Units.Fps(p.Low1), Units.Fps(p.Low01), Units.Ms(p.MedianMs), Units.Ms(p.LongestMs), Numbers.Show(p.Stutters, "#,0") }; }
        Assert.Equal("Whole run", part.Title); Assert.Equal(2, part.Rows.Count); Assert.Equal(Of(0, s.Length), part.Rows[0]); Assert.Equal(PartView.Heads.Length, part.Rows[0].Length); Assert.False(part.CanStop); Assert.Equal("", spread.PartNote); Assert.Null(strip.Frame); Assert.False(time.ShowsMeasured);
        s.SetView(2, 4); await Task.Delay(500); Assert.StartsWith("Shown part: 2.00 s to 4.00 s", part.Title); Assert.Equal(Of(2, 4), part.Rows[0]); Assert.NotEqual(Of(0, s.Length), part.Rows[0]); Assert.Equal("Shown part: 2.00 s to 4.00 s", spread.PartNote);
        (double left, double right) = strip.Frame!.Value; Assert.Equal(2 / s.Length, (right - left) / (strip.ActualWidth - 64), 2); Assert.InRange(left, 48 + 2 / s.Length * (strip.ActualWidth - 64) - 2, 48 + 2 / s.Length * (strip.ActualWidth - 64) + 2); // the frame is around what the graphs show
        s.Select(2.5, 3); await Task.Delay(500); Assert.StartsWith("Measured part: 2.50 s to 3.00 s (0.50 s)", part.Title); Assert.Equal(Of(2.5, 3), part.Rows[0]); Assert.True(part.CanStop); Assert.Equal("Measured part: 2.50 s to 3.00 s", spread.PartNote); Assert.True(time.ShowsMeasured && strip.ShowsMeasured);
        s.SetView(6, 7); await Task.Delay(500); Assert.Equal(Of(2.5, 3), part.Rows[0]); Assert.False(time.ShowsMeasured); Assert.True(strip.ShowsMeasured); /* measured is measured, wherever the graphs are */ s.ShowSelection(); Assert.Equal((2.5, 3), (s.From, s.To)); Assert.True(time.ShowsMeasured);
        s.Select(null, null); s.ShowAll(); await Task.Delay(500); Assert.Equal("Whole run", part.Title); Assert.Equal(Of(0, s.Length), part.Rows[0]); Assert.Equal("", spread.PartNote); Assert.Null(strip.Frame); Assert.False(strip.ShowsMeasured);
    });

    [Fact]
    public void The_overview_and_the_numbers_of_the_part_can_be_left_out() => OnPage(null, async (w, g, root) =>
    {
        Assert.NotNull(g.Part); Assert.NotNull(g.Strip); Assert.Equal(Visibility.Visible, g.OverviewHost.Visibility); g.UseView(new SavedView("plain", new GraphSetup { Overview = false, PartNumbers = false }, TestKind.Dust2, new[] { "gone" })); await Task.Delay(300);
        Assert.Null(g.Part); Assert.Null(g.Strip); Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (g.PartHost.Visibility, g.OverviewHost.Visibility)); Assert.Equal((false, false), (Saved(root).Graphs.Overview, Saved(root).Graphs.PartNumbers));
        g.Panels.Move(g.Panels.Panels.First(), 1); await Task.Delay(300); Assert.False(Saved(root).Graphs.Overview); /* arranging the graphs does not bring them back */ g.UseView(new SavedView("all", new GraphSetup(), TestKind.Dust2, new[] { "gone" })); await Task.Delay(300); Assert.NotNull(g.Part); Assert.NotNull(g.Strip); Assert.Equal(2, g.Part!.Rows.Count);
    });

    [Fact]
    public void A_sensor_is_drawn_for_each_set_over_the_same_time() => OnPage(null, async (w, g, root) =>
    {
        const string Cpu = "CPU [#0]: AMD Ryzen 7", Gpu = "GPU [#0]: NVIDIA GeForce|GPU Temperature [\u00B0C]";
        g.UseView(new SavedView("sensors", new GraphSetup { Panels = new[] { new PanelSetting(PanelKind.FrameTime), new PanelSetting(PanelKind.Sensor), new PanelSetting(PanelKind.Sensor2, true, PanelHeight.Medium, Gpu), new PanelSetting(PanelKind.Events, true, PanelHeight.Small) } }, TestKind.Dust2, new[] { "gone" })); await Task.Delay(700);
        T Graph<T>(PanelKind kind) => (T)(object)g.Panels.Panels.First(p => p.Setting.Kind == kind).Graph; var first = Graph<SensorTimeChart>(PanelKind.Sensor); var second = Graph<SensorTimeChart>(PanelKind.Sensor2); await first.Reading; await second.Reading;
        Assert.Equal(new[] { "baseline", "tuned" }, first.Sets); Assert.Equal("Core Clocks (avg) (MHz)", first.Shown); /* the first of the values that most people look for */ Assert.Equal("GPU Temperature (\u00B0C)", second.Shown); Assert.Equal("", first.Said); Assert.Contains($"{Cpu}|CPU Package Power [W]", first.Choices);
        first.Choose($"{Cpu}|CPU Package Power [W]"); Assert.Equal("CPU Package Power (W)", first.Shown); Assert.Equal($"{Cpu}|CPU Package Power [W]", Saved(root).Graphs.Panels[1].Sensor); Assert.Equal(Gpu, Saved(root).Graphs.Panels[2].Sensor);
        first.Choose("Another PC|CPU Package Power [W]"); Assert.Equal("CPU Package Power (W)", first.Shown); /* the same value of a part with another name */ first.Choose("Another PC|Nothing [V]"); Assert.Equal("Core Clocks (avg) (MHz)", first.Shown); Assert.Equal("Another PC|Nothing [V]", Saved(root).Graphs.Panels[1].Sensor); // the wish stays for the sets that have it
        g.State.SetView(10, 30); g.State.Select(12, 20); await Task.Delay(200); Assert.True(first.ShowsMeasured && second.ShowsMeasured); g.State.Select(null, null); g.State.ShowAll();
        Assert.Contains("Only demo tests have events", Graph<EventsChart>(PanelKind.Events).Said);
        foreach (string label in new[] { "baseline", "tuned" }) File.Delete(Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, label), "hwinfo.csv"));
        g.Show(TestKind.Dust2, RunCatalog.Load(root, TestKind.Dust2).First(s => s.Label == "baseline").Runs); await g.Loading; await first.Reading; Assert.Empty(first.Sets); Assert.Contains("No sensors were logged", first.Said); Assert.Equal("", first.Shown);
    });

    [Fact]
    public void The_events_of_a_demo_are_shown_for_its_run() => WindowHost.Run(async () =>
    {
        ShownRun Demo(string demo) { var row = new CsvTable.Row(); row["Demo"] = demo; row["Round"] = "9"; return new ShownRun(new RunData(new SavedRun(TestKind.Demo, "pistol", 2, row, ""), Recordings.Dust2(1, seconds: 10, loading: 0.1).Skip(200).ToArray(), true), System.Windows.Media.Colors.Red); }
        var moments = new List<Moment> { new(MomentKind.Smoke, 1, 6), new(MomentKind.Kill, 3, 3), new(MomentKind.RoundEnd, 8, 8) }; var s = new GraphState(); var chart = new EventsChart(s, run => run.Row["Demo"] == "known.dem" ? moments : null);
        var window = new Window { Content = chart, Left = -20000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, Width = 700, Height = 260, ShowActivated = false, ShowInTaskbar = false }; window.Show(); await Task.Delay(300);
        try
        {
            s.Show(new[] { Run(1), Demo("gone.dem"), Demo("known.dem") }); await chart.Reading; Assert.Equal(moments, chart.Moments); Assert.StartsWith("pistol, run 2: round 9 of known.dem", chart.Which); Assert.Equal("", chart.Said);
            s.Show(new[] { Demo("gone.dem") }); await chart.Reading; Assert.Empty(chart.Moments); Assert.Contains("not known any more", chart.Said); Assert.Equal("", chart.Which);
            s.Show(new[] { Run(1) }); await chart.Reading; Assert.Contains("Only demo tests have events", chart.Said); s.Show(Array.Empty<ShownRun>()); await chart.Reading; Assert.Equal("", chart.Said);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void A_demo_is_found_again_by_the_name_that_its_test_saved()
    {
        using var tmp = new TempFolder(); var at = new Engine.Installation { StateFolder = tmp["state"] }; Directory.CreateDirectory(at.StateFolder);
        Json.Map Kept(string file, long changed, int last) => new() { ["File"] = file, ["Size"] = 1.0, ["Changed"] = changed.ToString(), ["Match"] = new DemoMatch { Map = "de_test", LastTick = last, Rounds = new[] { new MatchRound { Number = 1, From = 100, To = 400 } } }.ToJson() }; // a match without rounds is not kept
        File.WriteAllText(Path.Combine(at.StateFolder, "demos.json"), new Json.Map { ["Version"] = 4.0, ["Demos"] = new Json.List(new object?[] { Kept(@"C:\a\match.dem", 5, 1000), Kept(@"D:\b\MATCH.dem", 9, 500), Kept(@"C:\a\other.dem", 7, 0) }) }.ToText());
        var library = new Engine.DemoLibrary(at); Assert.Equal(500, library.Named("match.dem", 100)!.LastTick); /* the one that was changed last */ Assert.Equal(1000, library.Named("match.dem", 800)!.LastTick); // but not a demo that ends before the test began
        Assert.Null(library.Named("match.dem", 5000)); Assert.Null(library.Named("none.dem", 1)); Assert.Null(library.Named("", 1)); Assert.Equal(0, library.Named("other.dem", 99999)!.LastTick); // its length is not known, so it can be the one
    }

    [Fact]
    public void A_graph_gets_the_height_that_it_is_dragged_to() => OnPage(null, async (w, g, root) =>
    {
        GraphPanel first = g.Panels.Panels.First(), second = g.Panels.Panels.ElementAt(1); double before = second.TranslatePoint(default, g.Panels).Y; first.Resize(first.ActualHeight + 150); g.UpdateLayout();
        Assert.Equal(first.Setting.Pixels, first.ActualHeight, 1); Assert.Equal(before + 150, second.TranslatePoint(default, g.Panels).Y, 1); Assert.Equal(0, Saved(root).Graphs.Panels[0].Pixels); // the others make room while it is dragged, and nothing is saved yet
        first.Resize(5); Assert.Equal(PanelSetting.LeastPixels, first.Setting.Pixels); first.Resize(1e6); Assert.Equal(PanelSetting.MostPixels, first.Setting.Pixels); first.Resize(411.6); first.Resized(); await Task.Delay(300);
        Assert.Equal(412, Saved(root).Graphs.Panels[0].Pixels); g.UpdateLayout(); Assert.Equal(412, g.Panels.Panels.First().ActualHeight, 1); Assert.Equal(0, Saved(root).Graphs.Panels[1].Pixels);
    });

    [Fact]
    public void The_lines_are_as_thick_and_as_smooth_as_they_were_set() => OnPage(null, async (w, g, root) =>
    {
        Assert.Equal(new LineStyle(), g.State.Style); int changed = 0; g.State.StyleChanged += () => changed++;
        g.UseView(new SavedView("thick", new GraphSetup { LineWidth = 3, FpsSeconds = 2.5, Band = false }, TestKind.Dust2, new[] { "gone" })); await Task.Delay(400);
        Assert.Equal(new LineStyle(3, 2.5, false), g.State.Style); Assert.Equal(1, changed); Assert.Equal((3, 2.5, false), (Saved(root).Graphs.LineWidth, Saved(root).Graphs.FpsSeconds, Saved(root).Graphs.Band)); Assert.All(g.Panels.Panels, p => Assert.True(p.ActualHeight > 100));
    });

    [Fact]
    public void One_run_can_have_a_color_of_its_own() => OnPage(root => { AppSettings s = Saved(root); s.Colors["Dust2|tuned|1"] = "#ff00ff"; s.Colors["Dust2|baseline|9"] = "#00ffff"; s.Save(root); }, async (w, g, root) =>
    {
        var own = System.Windows.Media.Color.FromRgb(255, 0, 255); Assert.Equal("tuned, run 1", g.State.Runs[1].Name); Assert.Equal(own, g.State.Runs[1].Color); Assert.Equal(App.Theme.Look.Color("Set1"), g.State.Runs[0].Color); // the set of the other run is as it was
        g.Show(TestKind.Dust2, RunCatalog.Load(root, TestKind.Dust2).First(s => s.Label == "tuned").Runs); await g.Loading; Assert.Equal(own, g.State.Runs.Single(r => r.Name == "tuned, run 1").Color); Assert.Single(g.State.Runs, r => r.Color == own); // the other runs of its set keep the color of the set
    });

    [Fact]
    public void A_note_stays_with_its_frame() => OnPage(null, async (w, g, root) =>
    {
        GraphState s = g.State; ShownRun run = s.Runs[0]; var time = (TimeChart)g.Panels.Panels.First(p => p.Setting.Kind == PanelKind.FrameTime).Graph; var inspector = (Inspector)g.InspectorHost.Child; string file = Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "baseline"), MomentNotes.FileName);
        int at = run.Data.IndexAt(3); var frame = new PickedFrame(run, at); Assert.Empty(s.Notes); Assert.Equal(0, time.Flags); Assert.Null(inspector.NoteBox); double plain = time.Highest; s.Pick(frame); Assert.Equal("", inspector.NoteBox!.Text);
        TextBox box = inspector.NoteBox; box.Text = "alt-tabbed"; PinnedNote note = Assert.Single(s.Notes); Assert.Equal((at, "alt-tabbed", run.Data), (note.Index, note.Text, note.Run.Data)); Assert.Same(box, inspector.NoteBox); /* it is not taken away while it is written in */ Assert.True(File.Exists(file)); Assert.Equal(1, time.Flags); Assert.True(time.Highest > plain * 1.02); // the lines end below the flag, so it is not on the dot of a stutter
        Assert.Equal(new MomentNote(run.Data.Run.Number, run.Data.Seconds[at], "alt-tabbed"), Assert.Single(MomentNotes.Read(Path.GetDirectoryName(file)!))); s.SetView(5, 6); Assert.Equal(0, time.Flags); s.ShowAll(); Assert.Equal(1, time.Flags);
        s.Pick(null); s.Pick(new PickedFrame(run, at + 1)); Assert.Equal("", inspector.NoteBox!.Text); s.Pick(frame); Assert.Equal("alt-tabbed", inspector.NoteBox!.Text); // the next frame has none
        g.Show(TestKind.Dust2, RunCatalog.Load(root, TestKind.Dust2).First(x => x.Label == "baseline").Runs); await g.Loading; await Task.Delay(300); note = Assert.Single(s.Notes); Assert.Equal((at, "alt-tabbed", run.Name), (note.Index, note.Text, note.Run.Name)); Assert.Contains(note.Run, s.Runs); // it is read again with the runs, and only for its run
        s.Pick(new PickedFrame(note.Run, at)); inspector.NoteBox!.Text = " "; Assert.Empty(s.Notes); Assert.False(File.Exists(file)); Assert.Equal(0, time.Flags);
    });

    [Fact]
    public void A_saved_view_brings_everything_back() => OnPage(null, async (w, g, root) =>
    {
        SavedRun other = RunCatalog.Load(root, TestKind.Dust2).First(s => s.Label == "baseline").Runs[0]; var view = new SavedView("Undervolt check", new GraphSetup { Panels = new[] { new PanelSetting(PanelKind.Latency), new PanelSetting(PanelKind.Averages, false) }, Numbers = new[] { "Low1" }, FpsTarget = 400, StutterMs = 2.5 }, TestKind.Dust2, new[] { other.Key, "gone" });
        g.UseView(view); await g.Loading; await Task.Delay(300); Assert.Equal(new[] { other.Name }, g.State.Runs.Select(r => r.Name)); Assert.Equal((2.5, 400), (g.State.StutterMs, g.State.FpsTarget)); Assert.Equal(2, g.Panels.Panels.Count()); Assert.Single(g.Tiles.Children); Assert.Equal(view.Setup.StutterMs, Saved(root).Graphs.StutterMs);
        g.UseView(view with { Runs = new[] { "gone" } }); await g.Loading; Assert.Equal(new[] { other.Name }, g.State.Runs.Select(r => r.Name)); // the runs are gone, so the shown ones stay
    });

    [Fact]
    public void A_set_keeps_its_color() => OnPage(null, async (w, g, root) =>
    {
        ShownRun baseline = g.State.Runs[0], tuned = g.State.Runs[1]; System.Windows.Media.Color Of(ShownRun r) => g.State.Runs.Single(x => x.Name == r.Name).Color; List<RunSet> sets = RunCatalog.Load(root, TestKind.Dust2); System.Windows.Media.Color set = App.Theme.Look.Color("Set1"); Assert.Equal(set, baseline.Color); Assert.NotEqual(set, tuned.Color); /* alone it has the color of the set, as on every page */ g.Show(TestKind.Dust2, sets.First(s => s.Label == "tuned").Runs); await g.Loading; Assert.All(g.State.Runs, r => Assert.NotEqual(set, r.Color));
        g.Show(TestKind.Dust2, sets.First(s => s.Label == "baseline").Runs); await g.Loading; System.Windows.Media.Color second = Of(baseline); Assert.Equal(g.State.Runs.Count, g.State.Runs.Select(r => r.Color).Distinct().Count()); // its runs can be told apart
        g.Show(TestKind.Dust2, sets.First(s => s.Label == "baseline").Runs.Skip(1).ToList()); await g.Loading; if (g.State.Runs.Count > 1) Assert.Equal(second, Of(baseline)); // and keep their brightness when another one goes away
        System.Windows.Media.Color ink = App.Theme.Look.Color("Ink"); foreach (int i in Enumerable.Range(1, 6)) { System.Windows.Media.Color of = App.Theme.Look.Color($"Set{i}"); System.Windows.Media.Color[] all = GraphsPage.Shades.Select(a => GraphsPage.Shaded(of, a)).ToArray(); Assert.Equal(all.Length, all.Distinct().Count()); Assert.All(all, c => Assert.True(App.Theme.Look.Contrast(c, ink) >= 1.65)); } // no run of a set is as bright as the text
    });

    [Fact]
    public void A_damaged_or_missing_recording_does_not_stop_the_others() => OnPage(root => File.WriteAllText(Path.Combine(root, "dust2_tuned", "run1.csv"), "nonsense"), (w, g, root) =>
    {
        Assert.Equal(new[] { "baseline, run 2" }, g.State.Runs.Select(r => r.Name)); Assert.Equal(Visibility.Visible, g.NoteBox.Visibility); Assert.Contains("tuned, run 1 could not be read", g.Note.Text); return Task.CompletedTask;
    });

    [Fact]
    public void Without_recordings_the_page_says_why() => OnPage(root => { foreach (string d in Directory.GetDirectories(root)) Directory.Delete(d, true); }, (w, g, root) =>
    {
        Assert.Contains("recordings of these runs are gone", ((EmptyCard)g.EmptyHost.Child).Title); g.Which.SelectedIndex = 1; Assert.Contains("no Demo results", ((EmptyCard)g.EmptyHost.Child).Title); return Task.CompletedTask;
    });

    [Fact]
    public void Every_page_opens_without_any_results()
    {
        using var tmp = new TempFolder(); tmp.Write("results.csv", "\0\0\0"); tmp.Write("dust2_results.csv", "Label\n");
        WindowHost.Run(async () => { MainWindow w = WindowHost.Open(tmp.Path); foreach (RadioButton b in new[] { w.NavResults, w.NavGraphs, w.NavCompare, w.NavSensors, w.NavSettings, w.NavTest }) { b.IsChecked = true; await Task.Delay(120); } Assert.DoesNotContain("Problem", w.Test.Log.Text); w.Close(); });
    }

    [Fact]
    public void Compare_shows_both_sets_and_opens_their_runs() => OnPage(null, async (w, g, root) =>
    {
        w.NavCompare.IsChecked = true; var c = (ComparePage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(400); Assert.Equal(("baseline", "tuned"), (c.Before.SelectedItem, c.After.SelectedItem)); Assert.Equal(13, c.Table.Items.Count); Assert.StartsWith("tuned is faster", c.Headline.Text);
        foreach (string view in Comparison.AllViews) { c.Look.SelectedItem = view; await Task.Delay(250); Assert.DoesNotContain("could not be compared", c.Note.Text); } c.Look.SelectedIndex = 0; await Task.Delay(200); g.State.Show(Array.Empty<ShownRun>()); c.Table.UpdateLayout(); var row = (UIElement)c.Table.ItemContainerGenerator.ContainerFromIndex(0); void Mouse(RoutedEvent e) => row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = e });
        Mouse(System.Windows.Input.Mouse.PreviewMouseUpEvent); Assert.True(w.NavCompare.IsChecked); /* the click only closed an open list, which took the press for itself */ Mouse(System.Windows.Input.Mouse.PreviewMouseDownEvent); Mouse(System.Windows.Input.Mouse.PreviewMouseUpEvent); await g.Loading; Assert.True(w.NavGraphs.IsChecked); Assert.Equal(5, g.State.Runs.Count); // all runs behind the number
    });

    [Fact]
    public void Compare_names_what_changed_on_the_PC_and_a_run_that_stands_out() => OnPage(root =>
    {
        foreach ((string label, string plan) in new[] { ("baseline", "Balanced"), ("tuned", "High performance") }) { var s = new PcState(); s.Add("power plan", plan); s.Save(BenchPlan.Folder(root, TestKind.Dust2, label)); }
        string file = BenchPlan.ResultsFile(root, TestKind.Dust2); CsvTable t = CsvTable.Read(file); CsvTable.Row row = t.Rows.First(r => r["Label"] == "baseline" && r["Run"] == "2"); row["AvgFps"] = Numbers.Write(row.Number("AvgFps")!.Value * 0.9); t.Write(file);
    }, async (w, g, root) =>
    {
        w.NavCompare.IsChecked = true; var c = (ComparePage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(500);
        Assert.Contains("The power plan (Balanced, then High performance) changed too.", c.Suggestions.Children.OfType<TextBlock>().Select(b => b.Text)); Assert.Contains("Run 2 of baseline stands out", c.Note.Text); Assert.Contains("Without it the answer for the average FPS", c.Note.Text); Assert.DoesNotContain("were not saved with", c.Note.Text);
        w.NavResults.IsChecked = true; await Task.Delay(300); var r = (ResultsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; Assert.StartsWith("Run 2 of baseline stands out", r.Odd.Text); Assert.True(r.Copy.IsEnabled);
    });

    /// <summary>The views of HWiNFO64 and LatencyMon list the folders of the tests, whose names have no spaces.</summary>
    [Fact]
    public void Compare_keeps_the_chosen_sets_in_every_view() => OnPage(root =>
    {
        string file = BenchPlan.ResultsFile(root, TestKind.Dust2), from = BenchPlan.Folder(root, TestKind.Dust2, "tuned"), to = BenchPlan.Folder(root, TestKind.Dust2, "next try"); File.AppendAllLines(file, File.ReadAllLines(file).Where(l => l.Contains("tuned")).Select(l => l.Replace("tuned", "next try").Replace("2026-12-26T", "2026-12-27T")).ToList()); Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from).Where(f => !Path.GetFileName(f).StartsWith("run"))) { File.Copy(f, Path.Combine(to, Path.GetFileName(f))); File.SetLastWriteTime(Path.Combine(to, Path.GetFileName(f)), DateTime.Now.AddHours(1)); }
    }, async (w, g, root) =>
    {
        w.NavCompare.IsChecked = true; var c = (ComparePage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(300); (object, object) Pair(string view) { c.Look.SelectedItem = view; return (c.Before.SelectedItem, c.After.SelectedItem); } Assert.Equal(("baseline", "next try"), Pair(Comparison.OverviewView));
        c.After.SelectedItem = "tuned"; Assert.Equal(("baseline", "tuned"), Pair(Comparison.DpcView)); Assert.Equal(("baseline", "tuned"), Pair(Comparison.OverviewView));
        c.Before.SelectedItem = "next try"; Assert.Equal(("next_try", "tuned"), Pair(Comparison.SensorView)); Assert.Equal(("next try", "tuned"), Pair(Comparison.OverviewView));
        string later = Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "later"), "hwinfo.csv"); Directory.CreateDirectory(Path.GetDirectoryName(later)!); File.Copy(Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "tuned"), "hwinfo.csv"), later); File.SetLastWriteTime(later, DateTime.Now.AddHours(2)); Assert.Equal(("baseline", "later"), Pair(Comparison.StretchView)); // a newer set is what the user wants to see
    });

    [Fact]
    public void The_latency_monitor_that_is_used_is_named_everywhere() => OnPage(null, async (w, g, root) =>
    {
        T Page<T>(RadioButton nav) where T : UserControl { nav.IsChecked = true; return (T)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; } SettingsPage s = Page<SettingsPage>(w.NavSettings); Assert.False(s.OwnLatency.IsChecked); Assert.Equal(("LatencyMon run after them", new OwnTools()), (w.Test.Details.Content, w.Test.Chosen.Tools));
        ComparePage c = Page<ComparePage>(w.NavCompare); c.Look.SelectedItem = Comparison.DpcView; await Task.Delay(300); Assert.StartsWith("One LatencyMon run each", c.Note.Text); c.Before.SelectedItem = "tuned"; await Task.Delay(300); Assert.Contains("Run the LatencyMon test again", c.Note.Text);
        s.OwnLatency.IsChecked = true; await Task.Delay(300); Assert.Equal(new OwnTools { Latency = true }, Saved(root).Tools); Assert.Equal(("cs2-latency run after them", Saved(root).Tools), (w.Test.Details.Content, w.Test.Chosen.Tools)); Assert.Contains("Run the cs2-latency test again", c.Note.Text);
        string file = Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "tuned"), "details-latencymon-report.txt"); File.WriteAllText(file, "CS2 Benchmark latency report\r\n" + File.ReadAllText(file)); c.Before.SelectedItem = "baseline"; await Task.Delay(300); Assert.StartsWith("The numbers cannot be compared, because LatencyMon measured before and cs2-latency after", c.Note.Text);
        s.OwnLatency.IsChecked = false; Assert.Equal(new OwnTools(), Saved(root).Tools); Assert.Equal("LatencyMon run after them", w.Test.Details.Content);
    });

    [Fact]
    public void The_sensor_log_that_is_used_is_named_everywhere() => OnPage(null, async (w, g, root) =>
    {
        T Page<T>(RadioButton nav) where T : UserControl { nav.IsChecked = true; return (T)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; } string OnTest() => $"{w.Test.HwEnd.Content}|{w.Test.HwOnly.Content}|{w.Test.HwNote.Text}"; const string Theirs = "HWiNFO64 run at the very end|Only the HWiNFO64 tests|HWiNFO64 costs some FPS, so its runs never count.";
        SettingsPage s = Page<SettingsPage>(w.NavSettings); Assert.False(s.OwnSensors.IsChecked); Assert.Equal((Theirs, new OwnTools()), (OnTest(), w.Test.Chosen.Tools));
        ComparePage c = Page<ComparePage>(w.NavCompare); async Task<string> Note(string view) { c.Look.SelectedItem = view; await Task.Delay(400); return c.Note.Text; } Assert.StartsWith("Averages of one HWiNFO64 run each", await Note(Comparison.SensorView)); int all = c.Table.Items.Count; Assert.StartsWith("How much of its reported clock", await Note(Comparison.StretchView)); Assert.Contains(c.Table.Items.Cast<ComparePage.Line>(), l => l.Result.Length > 0);
        c.Before.SelectedItem = "tuned"; Assert.Contains("Run the HWiNFO64 test again", await Note(Comparison.StretchView)); s.OwnSensors.IsChecked = true; await Task.Delay(300); Assert.Equal(new OwnTools { Sensors = true }, Saved(root).Tools); Assert.Equal((Theirs.Replace("HWiNFO64", "cs2-sensors"), Saved(root).Tools), (OnTest(), w.Test.Chosen.Tools)); Assert.Contains("Run the cs2-sensors test again", c.Note.Text);
        string log = Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "tuned"), "hwinfo"); DateTime[] times = HwLog.Read(log + ".csv").Times; HwSummary.Save(log, times[0], times[^1], HwSummary.Own); c.Before.SelectedItem = "baseline"; string mixed = HwSummary.Mixed("HWiNFO64", "cs2-sensors");
        Assert.StartsWith(mixed + " How much of its reported clock", await Note(Comparison.StretchView)); Assert.All(c.Table.Items.Cast<ComparePage.Line>(), l => Assert.Equal("", l.Result)); /* nothing is better or worse then */ Assert.StartsWith(mixed + " Averages of one run each", await Note(Comparison.SensorView)); Assert.Equal(all, c.Table.Items.Count);
        s.OwnSensors.IsChecked = false; Assert.Equal((new OwnTools(), Theirs), (Saved(root).Tools, OnTest()));
    });

    /// <summary>Two of the programs are not built by .NET, and a virus scanner can take any of them away.</summary>
    [Fact]
    public void Our_own_programs_can_only_be_switched_on_when_they_are_there()
    {
        string tools = ""; void Put(string name) => File.WriteAllText(Path.Combine(tools, name), "");
        OnPage(root =>
        {
            tools = Path.Combine(root, "tools"); Directory.CreateDirectory(tools); Put("cs2-latency.exe"); Put("cs2-demo.exe"); string At(string name) => Path.Combine(tools, name); Assert.True(new AppSettings { Tools = new OwnTools { Frames = true } }.Save(root));
            Engine.Installation.InTests = new() { StateFolder = Path.Combine(root, "bin"), OwnLatency = At("cs2-latency.exe"), OwnSensors = At("cs2-sensors.exe"), OwnFrames = At("cs2-frames.exe"), OwnDemo = At("cs2-demo.exe") };
        }, async (w, g, root) =>
        {
            w.NavSettings.IsChecked = true; var s = (SettingsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(200); string Missing(string name) => $"{name} is missing in the folder bin\\tools, so this cannot be used. Download CS2 Benchmark again.";
            Assert.Equal((true, false, true, true), (s.OwnLatency.IsEnabled, s.OwnSensors.IsEnabled, s.OwnFrames.IsEnabled, s.OwnDemos.IsEnabled)); Assert.Equal((false, false, true, false), (s.OwnLatency.IsChecked, s.OwnSensors.IsChecked, s.OwnFrames.IsChecked, s.OwnDemos.IsChecked));
            Assert.Equal((Missing("cs2-sensors.exe"), Missing("cs2-frames.exe")), (s.OwnSensorsNote.Text, s.OwnFramesNote.Text)); Assert.StartsWith("It replaces LatencyMon", s.OwnLatencyNote.Text); Assert.Equal("It replaces CS Demo Manager for reading and testing demos. Do not compare its scores with those from before. Videos still need CS Demo Manager.", s.OwnDemosNote.Text);
            s.OwnFrames.IsChecked = false; Assert.False(s.OwnFrames.IsEnabled); /* it was on, and could be switched off */ s.OwnDemos.IsChecked = true; Assert.Equal(new OwnTools { Demos = true }, Saved(root).Tools);
            w.NavTest.IsChecked = true; await Task.Delay(100); Put("cs2-frames.exe"); File.Delete(Path.Combine(tools, "cs2-latency.exe")); w.NavSettings.IsChecked = true; await Task.Delay(200); Assert.Equal((false, true), (s.OwnLatency.IsEnabled, s.OwnFrames.IsEnabled)); Assert.Equal(Missing("cs2-latency.exe"), s.OwnLatencyNote.Text); Assert.StartsWith("It replaces the PresentMon of CapFrameX", s.OwnFramesNote.Text);
            s.OwnDemos.IsChecked = false; Assert.Equal(new OwnTools(), Saved(root).Tools);

            // so can everything else that is not a test
            s.ShowCPU.IsChecked = s.ShowFPS.IsChecked = false; s.UseLeetify.IsChecked = false; Assert.Equal((new WatchChoice { Without = "CPU,FPS" }, false), (Saved(root).Watching, Saved(root).UseLeetify)); var above = new Overlay(Saved(root).Watching); above.Say(new(8, 500, 40, 90)); Assert.Equal("Latency 8.0 ms, GPU 90 %", above.Shown); above.Close();
            s.WatchOffered.IsChecked = false; Assert.False(s.WatchOverlay.IsEnabled || s.OverlayValues.IsEnabled); Assert.False(Saved(root).Watching.Offered); w.NavRecord.IsChecked = true; Assert.Equal(Visibility.Collapsed, ((RecordPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child).WatchRow.Visibility);
        });
    }

    [Fact]
    public void The_empty_sensors_page_names_the_program_that_is_used() => OnPage(root => { foreach (string f in Directory.GetFiles(root, "hwinfo-summary.csv", SearchOption.AllDirectories)) File.Delete(f); }, (w, g, root) =>
    {
        w.NavSensors.IsChecked = true; var p = (SensorsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; string Says() => ((StackPanel)((EmptyCard)p.EmptyHost.Child).Child).Children.OfType<TextBlock>().Last().Text;
        Assert.StartsWith("Tick the HWiNFO64 run on the Test page.", Says()); w.Model.Use(new OwnTools { Sensors = true }); Assert.StartsWith("Tick the cs2-sensors run on the Test page.", Says()); return Task.CompletedTask;
    });

    [Fact]
    public void Results_can_be_searched_and_have_notes() => OnPage(null, async (w, g, root) =>
    {
        w.NavResults.IsChecked = true; var p = (ResultsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; p.Which.SelectedIndex = 0; await Task.Delay(300); List<string> Shown() => p.Table.Items.OfType<ResultsPage.Line>().Select(l => l.Label).Distinct().OrderBy(l => l).ToList();
        Assert.False(p.Note.IsEnabled); Assert.Equal(new[] { "baseline", "tuned" }, Shown()); p.Table.SelectedItem = p.Table.Items.OfType<ResultsPage.Line>().First(l => l.Label == "tuned"); Assert.True(p.Note.IsEnabled); p.Note.Text = "new BIOS";
        p.Table.SelectedItem = p.Table.Items.OfType<ResultsPage.Line>().First(l => l.Label == "baseline"); Assert.Equal("", p.Note.Text); Assert.Equal("new BIOS", SetNote.Read(root, TestKind.Dust2, "tuned")); // changing the choice saves it
        p.Search.Text = "bios"; Assert.Equal(new[] { "tuned" }, Shown()); p.Search.Text = "nothing like it"; Assert.Empty(Shown()); Assert.Equal(System.Windows.Visibility.Visible, p.Odd.Visibility); Assert.Null(p.EmptyHost.Child); p.Search.Text = ""; Assert.Equal(2, Shown().Count);
    });

    [Fact]
    public void A_deleted_set_is_gone_from_the_results_and_its_folder_from_the_disk() => OnPage(root => SetNote.Write(root, TestKind.Dust2, "tuned", "new BIOS"), async (w, g, root) =>
    {
        T Page<T>() => (T)(object)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; w.NavResults.IsChecked = true; ResultsPage p = Page<ResultsPage>(); p.Which.SelectedIndex = 0; await Task.Delay(300); Assert.False(p.Delete.IsEnabled);
        p.Table.SelectedItem = p.Table.Items.OfType<ResultsPage.Line>().First(l => l.Label == "tuned"); Assert.True(p.Delete.IsEnabled); string folder = BenchPlan.Folder(root, TestKind.Dust2, "tuned"); Assert.True(Directory.Exists(folder));
        Assert.Null(p.DeleteSet()); Assert.False(Directory.Exists(folder)); Assert.DoesNotContain(p.Table.Items.OfType<ResultsPage.Line>(), l => l.Label == "tuned"); Assert.Contains(p.Table.Items.OfType<ResultsPage.Line>(), l => l.Label == "baseline");
        Assert.DoesNotContain(CsvTable.Read(BenchPlan.ResultsFile(root, TestKind.Dust2)).Rows, r => r["Label"] == "tuned"); Assert.False(p.Delete.IsEnabled);
    });

    [Fact]
    public void A_set_is_renamed_on_every_page_and_a_comparison_is_text() => OnPage(root => SetNote.Write(root, TestKind.Dust2, "tuned", "new BIOS"), async (w, g, root) =>
    {
        T Page<T>() => (T)(object)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; w.NavResults.IsChecked = true; ResultsPage p = Page<ResultsPage>(); p.Which.SelectedIndex = 0; await Task.Delay(300); Assert.False(p.Rename.IsEnabled); string color = Saved(root).Colors["Dust2|tuned"];
        p.Table.SelectedItem = p.Table.Items.OfType<ResultsPage.Line>().First(l => l.Label == "tuned"); Assert.True(p.Rename.IsEnabled); Assert.Contains("already used", p.RenameTo("baseline")); Assert.StartsWith("The name must", p.RenameTo("BIOS 1.2")); Assert.Null(p.RenameTo("BIOS 12"));
        Assert.Contains(p.Table.Items.OfType<ResultsPage.Line>(), l => l.Label == "BIOS 12" && l.Run.HasRecording); Assert.DoesNotContain(p.Table.Items.OfType<ResultsPage.Line>(), l => l.Label == "tuned"); Assert.Equal(color, Saved(root).Colors["Dust2|BIOS 12"]);
        w.NavCompare.IsChecked = true; ComparePage c = Page<ComparePage>(); await Task.Delay(800); Assert.Equal("BIOS 12: new BIOS", c.Written.Text); Assert.True(c.Copy.IsEnabled); foreach (string part in new[] { "Dust2, Overview: baseline, then BIOS 12", c.Headline.Text, "new BIOS", "Average FPS" }) Assert.Contains(part, c.AsText);
    });

    [Fact]
    public void Settings_say_what_the_tests_need() => OnPage(root =>
    {
        File.WriteAllText(Path.Combine(root, "PresentMon.exe"), ""); Engine.Installation.InTests = new() { StateFolder = Path.Combine(root, "bin"), SteamFolder = Path.Combine(root, "no steam"), PresentMon = Path.Combine(root, "PresentMon.exe"), LatencyMon = Path.Combine(root, "no.exe") };
    }, async (w, g, root) =>
    {
        w.NavSettings.IsChecked = true; var p = (SettingsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(300); string Lines() => string.Join("\n", p.Needed.Children.OfType<TextBlock>().Select(t => t.Text)); Assert.Contains("Missing: Steam, for every test", Lines()); Assert.Contains("Missing: LatencyMon", Lines()); Assert.Matches("Found: .*PresentMon", Lines()); Assert.EndsWith("are missing", p.NeededHead.Text);
        p.OwnLatency.IsEnabled = true; p.OwnLatency.IsChecked = true; Assert.DoesNotContain("LatencyMon", Lines()); Assert.Contains("cs2-latency", Lines());
    });

    [Fact]
    public void Apps_begin_as_they_were_chosen_the_last_time() => OnPage(null, (w, g, root) =>
    {
        Engine.RunningApp[] apps = { new() { Name = "Discord", Title = "Discord", Path = "a" }, new() { Name = "chrome", Title = "Chrome", Path = "b", HasWindow = true } };
        var first = new App.Dialogs.CloseAppsDialog(w, apps); Assert.Equal("Discord", Assert.Single(first.Chosen).Name); Assert.False(first.HideOthers); first.Close();
        var again = new App.Dialogs.CloseAppsDialog(w, apps, first.Choice.With(true, new Dictionary<string, bool> { ["Discord"] = false, ["chrome"] = true })); Assert.Equal("chrome", Assert.Single(again.Chosen).Name); Assert.True(again.HideOthers); again.Close(); return Task.CompletedTask;
    });

    [Fact]
    public void Sensors_begin_with_what_most_people_look_for() => OnPage(root => Directory.Move(BenchPlan.Folder(root, TestKind.Dust2, "tuned"), Path.Combine(root, "gone")), async (w, g, root) =>
    {
        w.NavSensors.IsChecked = true; var p = (SensorsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(300);
        Assert.Equal(new[] { "baseline (Dust2)", "gone" }, p.Tests.Items.Cast<object>().Select(i => i.ToString()).OrderBy(n => n)); List<string> names = p.Table.Items.OfType<SensorsPage.Line>().Select(l => l.Sensor).ToList();
        Assert.True(names.Count > 20); int main = names.Count(Comparison.IsMainSensor); Assert.InRange(main, 5, 11); Assert.All(names.Take(main), n => Assert.True(Comparison.IsMainSensor(n))); Assert.Equal(new[] { "Core 0, clock really reached", "Core 0 Clock" }, new[] { names[main], names[main + 8] });
    });

    [Fact]
    public void A_second_sensor_is_laid_over_the_first_and_high_values_are_marked() => OnPage(root => { string log = Path.Combine(BenchPlan.Folder(root, TestKind.Dust2, "tuned"), "hwinfo-summary.csv"); CsvTable t = CsvTable.Read(log); t.Rows.First(r => r["Sensor"] == "CPU (Tctl/Tdie)")["Max"] = "96.1"; t.Write(log); File.SetLastWriteTime(log, DateTime.Now.AddHours(1)); }, async (w, g, root) =>
    {
        w.NavSensors.IsChecked = true; var p = (SensorsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(500); SensorsPage.Line Of(string sensor) => p.Table.Items.OfType<SensorsPage.Line>().First(l => l.Sensor == sensor);
        Assert.StartsWith("! 96.1", Of("CPU (Tctl/Tdie)").Highest); Assert.StartsWith("Marked with \"!\": CPU (Tctl/Tdie) reached 96.1", p.High.Text); Assert.Equal(System.Windows.Visibility.Collapsed, p.OtherTitle.Visibility); Assert.InRange(Of("Core 5, clock really reached").Average!.Value, 80, 95);
        p.Table.SelectedItem = Of("Core 5, clock really reached"); p.Other.SelectedItem = p.Other.Items.OfType<SensorsPage.Second>().First(s => s.Value?.Sensor == "CPU Package Power"); await Task.Delay(400); Assert.StartsWith("CPU Package Power, ", p.OtherTitle.Text); Assert.EndsWith("W, with its own scale", p.OtherTitle.Text); Assert.True(p.OtherTitle.IsVisible);
        p.Other.SelectedItem = p.Other.Items.OfType<SensorsPage.Second>().First(s => s.Value?.Sensor == "Core 0, clock really reached"); await Task.Delay(300); Assert.EndsWith("%", p.OtherTitle.Text); p.Search.Text = "GPU"; await Task.Delay(300); Assert.StartsWith("GPU", p.PlotTitle.Text); Assert.True(p.OtherTitle.IsVisible); p.Other.SelectedIndex = 0; await Task.Delay(300); Assert.False(p.OtherTitle.IsVisible);
    });

    [Fact]
    public void Settings_and_results_can_be_moved_from_the_page() => OnPage(null, async (w, g, root) =>
    {
        w.NavSettings.IsChecked = true; var s = (SettingsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Task.Delay(300); int restarts = 0; w.Model.RestartWanted += () => restarts++; AppSettings Now() => AppSettings.Load(root, out _);
        s.Forgiven.SelectedIndex = 2; s.EndSound.IsChecked = false; Assert.Equal((3, false), (Now().Forgiven, Now().EndSound)); string file = Path.Combine(root, "mine.json"); s.Export(w.Model, file); Assert.StartsWith("Saved: ", s.FileNote.Text); s.Forgiven.SelectedIndex = 0; Assert.Equal(0, Now().Forgiven);
        File.WriteAllText(file + ".bad", "{}"); s.Import(w.Model, file + ".bad", (_, _, _) => true); Assert.StartsWith("Nothing was changed", s.FileNote.Text); s.Import(w.Model, file, (_, _, _) => false); Assert.Equal((0, 0), (Now().Forgiven, restarts));
        string to = Path.Combine(root, "elsewhere"); await s.MoveTo(w.Model, w, to, (_, _, _) => true); Assert.StartsWith("Nothing can be saved", s.Where.Text); Directory.CreateDirectory(to); await s.MoveTo(w.Model, w, to, (_, _, _) => false); Assert.False(File.Exists(ResultsHome.File(root))); Assert.Equal(0, restarts);
        await s.MoveTo(w.Model, w, to, (_, text, yes) => { Assert.Contains("The old ones stay", text); return yes == "Copy and use it"; }); Assert.Equal(1, restarts); Assert.Equal(to, ResultsHome.Of(root, out _)); Assert.Equal(File.ReadAllText(BenchPlan.ResultsFile(root, TestKind.Dust2)), File.ReadAllText(BenchPlan.ResultsFile(to, TestKind.Dust2))); Assert.True(w.IsEnabled);
        s.Import(w.Model, file, (_, _, _) => true); Assert.Equal((3, 2), (Now().Forgiven, restarts)); w.Model.Settings.Forgiven = 1; w.Model.SaveSettings(); Assert.Equal(3, Now().Forgiven); // the window that closes does not write over it
    });

    [Fact]
    public void Compare_begins_with_a_test_that_has_two_sets() => OnPage(root => File.WriteAllLines(BenchPlan.ResultsFile(root, TestKind.Demo), new[] { "Label,Run,Date,AvgFps", "one,1,2030-01-01T10:00:00,300" }), async (w, g, root) =>
    {
        Assert.Equal("Demo", w.Model.Newest!.Test); w.NavCompare.IsChecked = true; await Task.Delay(300); var c = (ComparePage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; Assert.Equal(0, c.Which.SelectedIndex); Assert.True(c.Table.Items.Count > 5);
    });

    [Fact]
    public void Results_that_disappear_do_not_break_the_graphs() => OnPage(null, async (w, g, root) =>
    {
        string file = BenchPlan.ResultsFile(root, TestKind.Dust2); string[] lines = File.ReadAllLines(file); File.WriteAllLines(file, lines.Where(l => !l.Contains("tuned"))); w.Model.Reload(); await g.Loading;
        Assert.Equal(new[] { "baseline, run 2" }, g.State.Runs.Select(r => r.Name)); Assert.Equal(GraphSetup.DefaultNumbers.Count, g.Tiles.Children.Count);
        File.WriteAllLines(file, lines.Take(1)); w.Model.Reload(); await g.Loading; Assert.Empty(g.State.Runs); Assert.NotNull(g.EmptyHost.Child);
    });

    [Fact]
    public void Messages_are_seen_on_every_page() => OnPage(null, async (w, g, root) =>
    {
        w.Model.Say("The disk is full"); Assert.Equal((Visibility.Visible, "The disk is full"), (w.Notice.Visibility, w.NoticeText.Text)); Assert.Contains("The disk is full", w.Test.Log.Text); w.NavResults.IsChecked = true; Assert.True(w.Notice.IsVisible);
        w.CloseNotice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Assert.False(w.Notice.IsVisible); w.Model.Say("again"); w.NavTest.IsChecked = true; Assert.False(w.Notice.IsVisible); w.Model.Say("only in the log"); Assert.False(w.Notice.IsVisible); await Task.Yield();
    });

    [Fact]
    public void A_long_history_makes_only_the_rows_that_are_seen() => WindowHost.Run(async () =>
    {
        int made = 0; var row = new CsvTable.Row(); row["AvgFps"] = "400"; RunSet[] sets = Enumerable.Range(0, 3000).Select(i => new RunSet(TestKind.Dust2, $"set {i}", new[] { new SavedRun(TestKind.Dust2, $"set {i}", 1, row, "") })).ToArray();
        var view = new AveragesView(); var w = new Window { Content = view, Width = 700, Height = 500, Left = -20000, ShowActivated = false, ShowInTaskbar = false }; w.Show(); view.Show(sets, _ => { made++; return System.Windows.Media.Colors.Red; }); await Task.Delay(300); Assert.InRange(made, 5, 60); w.Close();
    });

    [Fact]
    public void Closing_the_window_during_a_test_asks_first() => OnPage(null, async (w, g, root) =>
    {
        w.Test.Session = new TestSession(Array.Empty<PlanStep>(), w.Dispatcher); w.Hide(); w.Close(); await Task.Delay(500);
        Window question = Assert.Single(w.OwnedWindows.Cast<Window>()); Assert.True(w.IsVisible); question.Close(); await Task.Delay(200); Assert.False(w.IsVisible); Assert.False(w.Test.Session.IsStopping); // the test goes on, and nothing is drawn
        w.Test.Session = null; w.Show(); await Task.Delay(50);
    });

    /// <summary>A window that is maximized or minimized still knows the size that it had before. From the taskbar it can also be closed while it is minimized. The size here also fits on the small screen of the checks on GitHub.</summary>
    [Theory]
    [InlineData(WindowState.Normal, false)]
    [InlineData(WindowState.Maximized, true)]
    [InlineData(WindowState.Minimized, true)]
    public void The_size_and_the_state_of_the_window_are_kept(WindowState last, bool maximized)
    {
        using var tmp = new TempFolder(); WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(tmp.Path, 1001, 701); await Task.Delay(300); if (maximized) { w.WindowState = WindowState.Maximized; await Task.Delay(50); w.WindowState = last; await Task.Delay(50); } w.Close(); for (int i = 0; i < 100 && w.IsVisible; i++) await Task.Delay(50); // it closes only when it has looked after an earlier test
        });
        AppSettings s = Saved(tmp.Path); Assert.Equal((maximized, 1001.0, 701.0), (s.Maximized, s.WindowWidth, s.WindowHeight));
    }

    [Fact]
    public void A_test_that_cannot_start_says_everything_that_is_missing() => OnPage(null, async (w, g, root) =>
    {
        Engine.Installation.InTests = new() { StateFolder = Path.Combine(root, "bin"), PresentMon = Path.Combine(root, "PresentMon.exe") }; // on the PC of a player nothing is missing, and the question before a real test would open
        w.NavTest.IsChecked = true; w.Test.Label.Text = "baseline"; w.Test.Start.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(200); Assert.Contains("already used", w.Test.Problem.Text); w.Test.Label.Text = "fresh";
        w.Test.Start.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); for (int i = 0; i < 40 && !w.Test.Problem.Text.Contains("Not found"); i++) await Task.Delay(200); Assert.Contains("PresentMon", w.Test.Problem.Text); Assert.True(w.Test.Start.IsEnabled); Assert.False(Directory.Exists(Path.Combine(root, "dust2_fresh")));
    });

    /// <summary>The window starts its own program again as the engine. It has to answer in the way the window reads.</summary>
    [Fact]
    public void The_program_runs_as_the_engine()
    {
        using var tmp = new TempFolder(); Directory.CreateDirectory(BenchPlan.Folder(tmp.Path, TestKind.Dust2, "x")); // the name is used, so nothing can start. The engine looks at the real programs here, and on the PC of a player nothing else is missing: it would open CS2
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CS2 Benchmark.exe"), request = tmp.Write("request.json", new EngineRequest { Root = tmp.Path, Label = "x", Details = true, Tools = new OwnTools { Latency = true } }.ToText()); using var self = System.Diagnostics.Process.GetCurrentProcess();
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, $"--engine \"{request}\" test{Guid.NewGuid():N} {self.Id}") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = new System.Text.UTF8Encoding(false) })!; string said = p.StandardOutput.ReadToEnd(), problem = p.StandardError.ReadToEnd(); Assert.True(p.WaitForExit(20000)); Assert.True(problem.Length == 0, problem);
        EngineMessage m = EngineMessage.Parse(said.TrimEnd().Split('\n').Last().TrimEnd('\r')); Assert.Equal((MessageKind.Error, (int)EngineExit.Failed), (m.Kind, p.ExitCode)); Assert.Contains("The name 'x' was already used", m.Text); Assert.Contains($"Not found: {Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"bin\tools\cs2-latency.exe")}", m.Text); /* it looks there, and only the finished app has it */ Assert.DoesNotContain("PresentationFramework", said);
    }
}
