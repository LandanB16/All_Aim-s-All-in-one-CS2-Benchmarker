using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The way through the app: measure before and after a change, see the answer, and look at the same two tests everywhere.</summary>
public class BenchmarkPageTests
{
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static void With(Func<MainWindow, TestPage, Task> test, Action<string>? seed = null, double width = 1320, double height = 880)
    {
        using var tmp = new TempFolder(); (seed ?? Samples.Few)(tmp.Path); WindowHost.Run(async () => { MainWindow w = WindowHost.Open(tmp.Path, width, height); await Task.Delay(1200); await test(w, w.Test); await WindowHost.Shut(w); });
    }

    [Fact]
    public void The_first_test_measures_the_PC_as_it_is() => With((w, t) =>
    {
        Assert.Equal(("First, measure your PC as it is", "baseline"), (t.Ask.Text, t.Label.Text)); Assert.False(t.Baseline.IsVisible); Assert.True(t.Start.IsEnabled); (BenchOptions o, Turns? turns) = t.Planned; Assert.Null(turns); Assert.Equal(("baseline", 3), (o.Label, o.Runs)); return Task.CompletedTask;
    }, _ => { });

    [Fact]
    public void A_change_is_measured_before_and_after_unless_it_was_made_already() => With((w, t) =>
    {
        t.Label.Text = "undervolt -20"; (BenchOptions first, Turns? turns) = t.Planned; Assert.Equal(("undervolt -20 before", "undervolt -20"), (turns!.Before, turns.After)); Assert.Equal("undervolt -20 before", first.Label); Assert.Contains("3 runs before your change and 3 after it", t.Estimate.Text); string both = $"{t.Start.Content}";
        t.Already.IsChecked = true; (BenchOptions once, turns) = t.Planned; Assert.Null(turns); Assert.Equal("undervolt -20", once.Label); Assert.Contains("3 scored runs", t.Estimate.Text); int Minutes(string s) => int.Parse(System.Text.RegularExpressions.Regex.Match(s, @"\d+").Value); Assert.True(Minutes(both) > 1.7 * Minutes($"{t.Start.Content}"), $"{both}, {t.Start.Content}");
        t.Label.Text = ""; Assert.Matches(@"^\d{4}-\d\d-\d\d_\d{4}$", t.Planned.Options.Label); /* no name is no reason to keep anybody from testing */ return Task.CompletedTask;
    });

    [Fact]
    public void A_name_that_is_used_is_refused_before_anything_is_measured() => With(async (w, t) =>
    {
        t.Label.Text = "tuned"; Click(t.Start); await Task.Delay(300); Assert.Contains("'tuned' was already used", t.Problem.Text); Assert.Null(w.Model.Settings.Turns); Assert.Null(t.Session);
    });

    /// <summary>Windows can be started again for the change.</summary>
    [Fact]
    public void What_was_begun_goes_on_after_a_restart()
    {
        using var tmp = new TempFolder(); Samples.Few(tmp.Path); AppSettings s = AppSettings.Load(tmp.Path, out _); s.Turns = Turns.Begin(new BenchOptions { Dust2 = true, Label = "XMP on", Runs = 3, Width = "1280", Height = "720" }, tmp.Path, 1).Next(); s.Save(tmp.Path);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(tmp.Path); await Task.Delay(1200); TestPage t = w.Test; Assert.Equal("Now make your change", t.Ask.Text); Assert.Contains("XMP on", t.Lead.Text); Assert.False(t.Choices.IsVisible); Assert.True(t.Steps.IsVisible); Assert.StartsWith("I made it, measure", $"{t.Start.Content}"); Assert.Equal("XMP on", t.Planned.Options.Label);
            Click(t.GiveUp); Assert.Null(w.Model.Settings.Turns); Assert.Equal("What are you changing?", t.Ask.Text); Assert.True(t.Choices.IsVisible); await WindowHost.Shut(w); Assert.Null(AppSettings.Load(tmp.Path, out _).Turns);
        });
    }

    /// <summary>At 150 % a screen of 1920 x 1080 leaves this much.</summary>
    [Fact]
    public void Start_can_be_seen_in_the_smallest_window() => With((w, t) =>
    {
        var content = (FrameworkElement)w.Content; foreach (FrameworkElement e in new FrameworkElement[] { t.Start, t.MoreOptions, t.Rows }) { Point end = e.TranslatePoint(new Point(e.ActualWidth, e.ActualHeight), content); Assert.True(e.ActualHeight > 10 && end.Y <= content.ActualHeight && end.X <= content.ActualWidth, $"{e.Name} ends at {end}"); } return Task.CompletedTask;
    }, null, 1000, 640);

    [Fact]
    public void Compare_and_Graphs_show_the_same_two_tests() => With(async (w, t) =>
    {
        w.NavCompare.IsChecked = true; var c = (ComparePage)w.Page; await Task.Delay(500); Assert.Equal(("baseline", "tuned"), w.Model.Pair); GraphsPage g = w.OpenGraphs(); await g.Loading; Assert.Equal(new[] { "baseline", "tuned" }, g.State.Runs.Select(r => r.Name.Split(',')[0]).ToArray());
        c.Before.SelectedItem = "tuned"; await g.Loading; await Task.Delay(300); Assert.Equal(("tuned", "tuned"), w.Model.Pair); Assert.Equal(new[] { "tuned" }, g.State.Runs.Select(r => r.Name.Split(',')[0]).Distinct().ToArray());
        w.Model.ShowPair(TestKind.Dust2, "baseline", "tuned"); Assert.IsType<ComparePage>(w.Page); Assert.Equal(("baseline", "tuned"), (c.Before.SelectedItem, c.After.SelectedItem));
    });

    [Fact]
    public void An_uncertain_answer_offers_to_test_both_in_turns() => With(async (w, t) =>
    {
        w.NavCompare.IsChecked = true; var c = (ComparePage)w.Page; await Task.Delay(800); PairAnswer a = PairAnswer.Of(w.Model.Table(TestKind.Dust2), "baseline", "tuned", w.Model.Root, TestKind.Dust2)!; Assert.Equal(a.Headline, c.Headline.Text); Assert.False(a.Certain); Assert.Equal("Test both in turns", c.Next.Content);
        Click(c.Next); Assert.Same(t, w.Page); Turns turns = w.Model.Settings.Turns!; Assert.Equal(("baseline", "tuned", 4), (turns.Before, turns.After, turns.Steps)); Assert.Equal("Set your PC back first", t.Ask.Text); Click(t.GiveUp);
    });

    [Fact]
    public void Results_starts_what_a_set_is_missing() => With(async (w, t) =>
    {
        foreach (string f in Directory.GetFiles(w.Model.Root, "hwinfo*", SearchOption.AllDirectories)) File.Delete(f); w.NavResults.IsChecked = true; var r = (ResultsPage)w.Page; await Task.Delay(300); Assert.Equal("tuned", r.ChosenName.Text); Assert.True(r.AddSensors.IsVisible);
        Click(r.AddSensors); Assert.Same(t, w.Page); Assert.Equal((true, "tuned"), (t.Chosen.HwInfoOnly, t.Chosen.Label)); w.NavResults.IsChecked = true; Click(r.CompareIt); Assert.IsType<ComparePage>(w.Page); Assert.Equal(("baseline", "tuned"), w.Model.Pair);
    });

    // ---------- the dots ----------

    [Theory]
    [InlineData(20, 14.1)]
    [InlineData(2, 0.4)]
    [InlineData(5, 3.9)]
    [InlineData(10, -4.9)]
    [InlineData(50, 90)]
    public void The_scale_is_one_of_a_few(double span, double change) => Assert.Equal(span, RunDots.SpanFor(new[] { 0.1, change }));

    [Fact]
    public void Better_is_always_at_the_right()
    {
        Assert.Equal(new[] { 10.0, -5 }, RunDots.InPercent(new[] { 110.0, 95 }, 100, true)); Assert.Equal(new[] { -10.0, 5 }, RunDots.InPercent(new[] { 110.0, 95 }, 100, false)); Assert.Empty(RunDots.InPercent(new[] { 1.0 }, 0, true));
        WindowHost.Run(() => { var d = new RunDots(); d.Show(new[] { 0.0, 0.4 }, new[] { -6.3 }, (-13.3, 0.6), 20); string said = UIElementAutomationPeer.CreatePeerForElement(d).GetName(); Assert.Contains("Before: 0.0%, +0.4%", said); Assert.Contains("After: \u22126.3%", said); Assert.Contains("between \u221213.3% and +0.6%", said); });
    }

    [Fact]
    public void The_light_of_the_eclipse_says_better_or_worse() => WindowHost.Run(() =>
    {
        byte[] Rim(RimLight light) { var p = new byte[4]; var b = SkyPainter.Eclipse(300, 76, 1, 1, light); b.CopyPixels(new Int32Rect(150 + 79, 150, 1, 1), p, 4, 0); return p; } byte[] fire = Rim(RimLight.Fire), moon = Rim(RimLight.Moon); Assert.True(fire[2] > fire[0] + 40, "fire is not warm"); Assert.True(moon[0] >= moon[2], "moonlight is not cold");
    });

    /// <summary>Writes finished runs for the tests of a plan, as the engine does, but nothing is played.</summary>
    static Task<SessionResult> Finish(string root, IReadOnlyList<PlanStep> plan, double speed)
    {
        foreach (PlanStep s in plan.Where(s => !s.Request.HwInfoOnly))
        {
            List<CsvTable.Row> like = CsvTable.Read(s.Request.Results).Rows.Where(r => r["Label"] == "baseline").ToList(); int first = s.Request.Append ? CsvTable.Read(s.Request.Results).Rows.Count(r => r["Label"] == s.Request.Label) : 0; Directory.CreateDirectory(s.Request.Folder);
            for (int i = 0; i < s.Request.Runs; i++) ResultFile.AddRow(s.Request.Results, like[i % like.Count].Keys.Select(k => new KeyValuePair<string, string>(k, k switch { "Label" => s.Request.Label, "Run" => $"{first + i + 1}", "Date" => DateTime.Now.AddMinutes(i - 10).ToString("s"), "AvgFps" => Numbers.Write(Math.Round(like[i % like.Count].Number("AvgFps")!.Value * speed, 1)), _ => like[i % like.Count][k] })));
        }
        return Task.FromResult(new SessionResult(false, null, false, Array.Empty<string>(), Array.Empty<string>()));
    }

    [Fact]
    public void Measuring_waits_for_the_change_and_then_answers() => With(async (w, t) =>
    {
        t.Pretend = plan => Finish(w.Model.Root, plan, t.Pending!.NextIsAfter ? 1.08 : 1); t.Label.Text = "XMP on"; (BenchOptions o, Turns? turns) = t.Planned; await t.RunTests(BenchPlan.Make(o, w.Model.Root), o, turns);
        Assert.Equal(("Now make your change", true, true), (t.Ask.Text, t.Steps.IsVisible, t.GiveUp.IsVisible)); Assert.StartsWith("I made it, measure", $"{t.Start.Content}"); Assert.True(w.Model.Settings.Turns!.NextIsAfter); Assert.True(AppSettings.Load(w.Model.Root, out _).Turns!.NextIsAfter); /* a restart of Windows does not lose it */ Assert.False(t.Problem.IsVisible, t.Problem.Text);
        // nothing was measured the second time, so this step is still the next one
        t.Pretend = _ => Task.FromResult(new SessionResult(false, null, false, new[] { "Dust2" }, Array.Empty<string>())); (o, turns) = t.Planned; Assert.Equal("XMP on", o.Label); await t.RunTests(BenchPlan.Make(o, w.Model.Root), o, turns); Assert.Equal("Now make your change", t.Ask.Text); Assert.Contains("Press the button to do this step again", t.Problem.Text);
        t.Pretend = plan => Finish(w.Model.Root, plan, 1.08); (o, turns) = t.Planned; await t.RunTests(BenchPlan.Make(o, w.Model.Root), o, turns); await Task.Delay(500);
        Assert.Null(w.Model.Settings.Turns); var c = Assert.IsType<ComparePage>(w.Page); Assert.Equal(("XMP on before", "XMP on"), w.Model.Pair); Assert.Contains("8.0% faster", c.Headline.Text); w.NavBenchmark.IsChecked = true; Assert.Equal(("What are you changing?", ""), (t.Ask.Text, t.Label.Text));
    });

    [Fact]
    public void A_test_that_measured_nothing_leaves_nothing_behind() => With(async (w, t) =>
    {
        t.Pretend = _ => Task.FromResult(new SessionResult(false, null, false, new[] { "Dust2" }, Array.Empty<string>())); t.Label.Text = "XMP on"; (BenchOptions o, Turns? turns) = t.Planned; await t.RunTests(BenchPlan.Make(o, w.Model.Root), o, turns); Assert.Null(w.Model.Settings.Turns); Assert.Equal(("What are you changing?", "XMP on"), (t.Ask.Text, t.Label.Text)); Assert.StartsWith("Finished, but this did not work", t.Problem.Text);
    });
}
