using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Choosing, comparing and recording demos in the real window, with stand-ins for the other programs. The demos are variants of one real match.</summary>
[Collection("Windows")]
public sealed class DemoPageTests : IDisposable
{
    static readonly string? Folder = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES");
    readonly StandIns pc = new(); readonly string root, demos; readonly string pictures;

    public DemoPageTests()
    {
        root = pc.Folder["samples"]; pictures = Folder ?? pc.Folder["pictures"]; Samples.Make(root); File.Delete(Path.Combine(root, AppSettings.FileName)); demos = pc.Folder["matches"]; Directory.CreateDirectory(demos);
        Directory.CreateDirectory(pc.Folder["config"]); File.WriteAllText(pc.Folder[@"config\loginusers.vdf"], "\"users\" { \"76561190000000001\" { \"AccountName\" \"a\" \"MostRecent\" \"1\" \"Timestamp\" \"5\" } }"); // Player 1
        string cfg = Path.Combine(pc.At.Csgo, "cfg"); Directory.CreateDirectory(cfg); foreach (string n in new[] { "autoexec.cfg", "practice.cfg" }) File.WriteAllText(Path.Combine(cfg, n), "");
        File.WriteAllText(pc.At.DemoManagerSettings, new Json.Map { ["folders"] = new Json.List { new Json.Map { ["path"] = demos, ["includeSubFolders"] = false } } }.ToText());
        // the same match with fewer rounds or grenades, so that the demos differ
        Make("premier-mirage.dem", "de_mirage", 9, 1, 1); Make("faceit-inferno.dem", "de_inferno", 5, 1, 3); Make("mm-nuke.dem", "de_nuke", 9, 3, 6); Make("premier-ancient.dem", "de_ancient", 3, 1, 12); File.WriteAllText(Path.Combine(demos, "broken.dem"), "x"); File.WriteAllText(Path.Combine(demos, "broken.json"), "{ no"); File.SetLastWriteTime(Path.Combine(demos, "broken.dem"), new DateTime(2026, 12, 1));
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Installation.InTests = pc.At;
    }

    public void Dispose() { Installation.InTests = null; pc.Dispose(); }

    /// <param name="every">Only every n-th grenade is kept.</param>
    void Make(string name, string map, int rounds, int every, int daysAgo)
    {
        var m = (Json.Map)Json.Parse(File.ReadAllText(DemoTests.RealMatch))!; m["mapName"] = map; m["rounds"] = new Json.List(m.Items("rounds").Maps.Where(r => r.Number("number") <= rounds));
        foreach (string kind in new[] { "smokesStart", "heGrenadesExplode", "grenadeProjectilesDestroy" }) m[kind] = new Json.List(m.Items(kind).Maps.Where((_, i) => i % every == 0));
        string file = Path.Combine(demos, name); File.WriteAllText(file, name); File.WriteAllText(Path.ChangeExtension(file, ".json"), m.ToText()); File.SetLastWriteTime(file, new DateTime(2026, 12, 20).AddDays(-daysAgo));
    }

    static IEnumerable<T> Below<T>(DependencyObject of) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++) { DependencyObject c = VisualTreeHelper.GetChild(of, i); if (c is T t) yield return t; foreach (T deeper in Below<T>(c)) yield return deeper; }
    }

    static async Task Until(Func<bool> done, string what) { for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what}"); }
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static readonly Dictionary<string, string> Readme = new() { ["1-test-rounds-measured"] = "demo-test", ["8-demos"] = "demo-suggest", ["6-record"] = "record" }; // these are in the README too, see ReadmePictures
    void Save(FrameworkElement part, string name)
    {
        WindowHost.Picture(part, Path.Combine(pictures, name + ".png"));
        if (Environment.GetEnvironmentVariable("CS2BENCH_README") is string folder && Readme.TryGetValue(name, out string as1)) WindowHost.Picture(part, Path.Combine(folder, as1 + ".png"), 2000 / part.ActualWidth);
    }

    [Fact]
    public void A_demo_test_shows_the_own_view_and_the_hardest_moment()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); DemoPicker p = w.Test.Picker; p.File = Path.Combine(demos, "premier-mirage.dem"); await Task.Delay(800); Assert.Null(p.Match); // the demo options are hidden, so nothing is read
            w.Test.Demo.IsChecked = true; w.Test.Dust2.IsChecked = false; await Until(() => p.Match != null, "the demo to be read");
            Assert.Equal("Player 1 (you)", p.Views.Text); Assert.Equal("This is you: last Steam login on this PC", p.Views.ToolTip); Assert.False(p.ViewNote.IsVisible); Assert.Equal("Predicted: 5 smokes, 1 fire and 1 HE at once, 28 s into round 3. Round 9 is predicted to be heavier, but you die 34 s into it.", p.PartNote.Text); Assert.Contains("Predicted, not measured", (string)p.PartNote.ToolTip);
            Assert.Equal(new DemoChoice { Round = 3, Start = p.Measures!.StartTick, Player = "76561190000000001", Why = "last Steam login on this PC", Decided = true }, p.Choice); // the test takes what is shown here
            Assert.Equal(3, p.Chosen!.Round.Number); Assert.Equal(10, p.Views.Items.Count); p.ChooseRound(9); Assert.Equal(("Round 9, predicted number 1", "Predicted: 5 smokes, 2 fires and 2 HE at once, 21 s into round 9. You die 34 s into the test."), (p.Parts.Text, p.PartNote.Text)); p.Parts.SelectedIndex = 0;
            await Task.Delay(300); p.PartNote.BringIntoView(); await Task.Delay(200); Save((FrameworkElement)w.Content, "1-test-demo"); w.Width = 1000; w.Height = 640; await Task.Delay(300); p.PartNote.BringIntoView(); await Task.Delay(200); Save((FrameworkElement)w.Content, "7-smallest-test-demo");
            Assert.Equal("Hardest round", p.Parts.Text); p.ChooseRound(5); p.Views.SelectedIndex = 3; Assert.Equal(5, p.Chosen!.Round.Number); Assert.Equal((DemoPart.Utility, 5, p.Player, "", true), (p.Choice.Part, p.Choice.Round, p.Choice.Player, p.Choice.Why, p.Choice.Decided)); Assert.NotEqual("76561190000000001", p.Player);
            p.Parts.SelectedIndex = 1; Assert.Equal(DemoPart.FullBuy, p.Choice.Part); Assert.Null(p.Chosen); p.File = Path.Combine(demos, "broken.dem"); await Until(() => p.Problem.Length > 0, "the damaged demo"); Assert.Contains("could not be read", p.PartNote.Text); Assert.Equal((false, "This demo cannot be tested. Choose another one."), (w.Test.Start.IsEnabled, w.Test.Estimate.Text));
            p.File = "nothing.dem"; await Task.Delay(700); Assert.Contains("does not exist", p.PartNote.Text); Assert.Equal((false, "The demo file does not exist."), (w.Test.Start.IsEnabled, w.Test.Estimate.Text)); p.File = ""; Assert.Equal((false, "Choose a demo first."), (w.Test.Start.IsEnabled, w.Test.Estimate.Text));
            // a problem belongs to the demo with which Start was pressed. Dust2 can be tested without a demo
            p.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => p.Match != null, "the demo to be read"); Assert.True(w.Test.Start.IsEnabled); w.Test.Label.Text = "a/b"; Click(w.Test.Start); await Until(() => w.Test.Problem.IsVisible, "the check before a test"); p.ChooseRound(5); Assert.True(w.Test.Problem.IsVisible); p.File = Path.Combine(demos, "mm-nuke.dem"); Assert.False(w.Test.Problem.IsVisible);
            p.File = ""; w.Test.Dust2.IsChecked = true; w.Test.Demo.IsChecked = false; Assert.True(w.Test.Start.IsEnabled); w.Test.Dust2.IsChecked = false; Assert.Equal((false, "Choose at least one test."), (w.Test.Start.IsEnabled, w.Test.Estimate.Text)); w.Close();
        });
    }

    /// <summary>A driver is changed and the PC starts again between two tests. The second one has to measure the same demo, round and player.</summary>
    [Fact]
    public void The_next_demo_test_measures_the_same_as_the_last_one()
    {
        string file = Path.Combine(demos, "premier-mirage.dem"); var last = new LastTest { Dust2 = false, Demo = true, File = file, Round = 3, Player = "76561190000000004", PlayerName = "Player 4", OwnResolution = false, Width = 1920, Height = 1080, Runs = 5 }; void Set(LastTest t) { AppSettings s = AppSettings.Load(root, out _); s.Testing = t; s.Save(root); }
        Set(last); WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); TestPage t = w.Test; DemoPicker p = t.Picker; for (int i = 0; i < 200 && p.Match == null; i++) await Task.Delay(50); Assert.True(p.Match != null, $"{p.State}, {p.File}, {p.Problem}, {p.PartNote.Text}, wanted {p.Wanted}, page {t.IsVisible}, demo {t.Demo.IsChecked}, reading {p.Done.Status}, {p.Steps}"); Assert.Equal("premier-mirage, round 3", t.DemoWhat.Text); Click(t.ChangeDemo); await Task.Delay(200); Assert.Equal((true, false, false), (t.Demo.IsChecked == true, t.Dust2.IsChecked == true, t.OwnRes.IsChecked == true)); Assert.Equal(("1920", "1080", 5), (t.Wide.Text, t.High.Text, (int)t.Runs.SelectedItem));
            Assert.Equal((3, "76561190000000004"), (p.Measures!.Round, p.Measures.Player)); Assert.StartsWith("Round 3", p.Parts.Text); Assert.True(t.LastUsed.IsVisible); Assert.StartsWith("This is what your last demo test measured", t.LastUsedText.Text); Assert.False(t.UseLast.IsVisible);
            p.Views.SelectedIndex = 0; Assert.StartsWith("Your last demo test: premier-mirage.dem, round 3, Player 4, the resolution of CS Demo Manager.", t.LastUsedText.Text); w.Model.Use(new OwnTools { Demos = true }); Assert.Contains(", the resolution of CS Demo Manager or your own.", t.LastUsedText.Text); w.Model.Use(new()); /* our own player needs none of its settings */ Assert.True(t.UseLast.IsVisible); await Task.Delay(200); t.LastUsed.BringIntoView(); await Task.Delay(200); Save((FrameworkElement)w.Content, "1-test-demo-another"); Click(t.UseLast); Assert.Equal((3, "76561190000000004", false), (p.Measures!.Round, p.Measures.Player, t.UseLast.IsVisible));
            p.File = Path.Combine(demos, "mm-nuke.dem"); await Until(() => p.Match?.Map == "de_nuke", "another demo"); Assert.True(t.UseLast.IsVisible); Click(t.UseLast); await Until(() => p.Match?.Map == "de_mirage", "the demo of the last test"); Assert.Equal((3, false), (p.Measures!.Round, t.UseLast.IsVisible));
            // a test that was stopped before its first run was finished leaves nothing to compare with
            p.Views.SelectedIndex = 0; t.Runs.SelectedItem = 4; t.Remember(t.Chosen, false); Assert.Equal(("76561190000000004", 4), (w.Model.Settings.Testing.Player, w.Model.Settings.Testing.Runs)); Assert.True(t.UseLast.IsVisible); t.Remember(t.Chosen, true); Assert.Equal(("76561190000000001", 3), (w.Model.Settings.Testing.Player, w.Model.Settings.Testing.Round)); Assert.False(t.UseLast.IsVisible); await WindowHost.Shut(w);
        });
        // the hardest round of the user was measured, so it shows as that
        Set(last with { Round = 3, Player = "76561190000000001" }); WindowHost.Run(async () => { MainWindow w = WindowHost.Open(root); DemoPicker p = w.Test.Picker; await Until(() => p.Match != null, "the demo"); Assert.Equal(("Hardest round", "Player 1 (you)", 3), (p.Parts.Text, p.Views.Text, p.Measures!.Round)); Assert.False(w.Test.UseLast.IsVisible); await WindowHost.Shut(w); });
        Set(last with { File = Path.Combine(demos, "deleted.dem") }); WindowHost.Run(async () => { MainWindow w = WindowHost.Open(root); w.Test.Picker.File = file; await Until(() => w.Test.Picker.Match != null, "the demo"); Assert.EndsWith("This file is not there any more.", w.Test.LastUsedText.Text); Assert.False(w.Test.UseLast.IsVisible); await WindowHost.Shut(w); });
    }

    /// <summary>The rounds of this demo were measured. Round 6 was the heaviest, which the prediction does not say.</summary>
    [Fact]
    public void Measured_rounds_take_the_place_of_the_prediction()
    {
        string file = Path.Combine(demos, "premier-mirage.dem"); DemoMatch m = DemoMatch.From((Json.Map)Json.Parse(File.ReadAllText(DemoTests.RealMatch))!); const string Player = "76561190000000001"; int order = 0; int[] numbers = m.Rounds.Select(r => r.Number).ToArray();
        void Save(string game) => new RoundRanking(RoundTest.RecipeNow(pc.At, file, Player, "Player 1", _ => { })! with { Game = game }, "2026-12-28T10:00:00", true, numbers, 1, numbers.SelectMany(n => Enumerable.Range(0, 2).Select(_ => new RoundPass(n, ++order, RoundRole.Repeat, order, Enumerable.Range(0, 60).Select(s => new RoundSecond(s, 400, 2 + 0.1 * n % 0.65 + (s is >= 20 and < 30 ? 1 : 0), 4, 1, 0)).ToList()))).ToList()).Save(root);
        string now = RoundTest.RecipeNow(pc.At, file, Player, "", _ => { })!.Game; Save(now); WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); DemoPicker p = w.Test.Picker; w.Test.Demo.IsChecked = true; w.Test.Dust2.IsChecked = false; p.File = file; await Until(() => p.Match != null, "the demo to be read"); if (p.Player != Player) p.Views.SelectedItem = p.Views.Items.Cast<DemoPicker.PlayerItem>().Single(v => v.Text.StartsWith("Player 1") && !v.Text.StartsWith("Player 10"));
            Assert.Equal(("Hardest round", 6, RoundBasis.Measured), (p.Parts.Text, p.Chosen!.Round.Number, p.Rounds!.Basis)); Assert.StartsWith("Round 6 is number 1 of 9 measured rounds: 3.60 ms of CPU time for a frame in its heaviest 10 s, which begin 20 s into it.", p.PartNote.Text); Assert.Contains("Measured on 28 December 2026.", (string)p.PartNote.ToolTip); Assert.Contains("Round 6, number 1, 3.60 ms", p.Parts.Items.Cast<DemoPicker.PartItem>().Select(i => i.Text)); Assert.Equal(0, p.Measures!.Into);
            // CS2 was updated while the app was open. The round stays, and the page says so
            Save("1.0"); p.Pause(); p.Resume(); await p.Done; Assert.Equal((6, RoundBasis.Old), (p.Chosen!.Round.Number, p.Rounds!.Basis)); Assert.Contains("This was measured before something changed.", p.PartNote.Text); Assert.Contains($"CS2 (1.0, now {now})", p.Rounds.Headline);
            w.OpenRecord(); await Task.Delay(200); RecordPage r = Page(w); r.Picker.File = file; await Until(() => r.Picker.Match != null, "the demo on the Record page"); r.Picker.Views.SelectedItem = r.Picker.Views.Items.Cast<DemoPicker.PlayerItem>().First(v => v.Text.StartsWith("Player 1") && !v.Text.StartsWith("Player 10")); await Task.Delay(300); Assert.Equal((6, "3.60 ms", "1"), (((RoundLine)r.Rounds.SelectedItem).Number, ((RoundLine)r.Rounds.SelectedItem).Value, ((RoundLine)r.Rounds.SelectedItem).RankText)); await WindowHost.TablesFit(w); w.Close();
        });
    }

    /// <summary>The part can already be chosen while the demo is read. That is newer than what the last test measured.</summary>
    [Fact]
    public void What_is_chosen_while_the_demo_is_read_stays()
    {
        AppSettings s = AppSettings.Load(root, out _); s.Testing = new LastTest { Dust2 = false, Demo = true, File = Path.Combine(demos, "premier-mirage.dem"), Round = 3, Player = "76561190000000004", PlayerName = "Player 4" }; s.Save(root);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); DemoPicker p = w.Test.Picker; await Until(() => p.Match != null && p.Parts.IsEnabled, "the demo of the last test"); p.File = Path.Combine(demos, "mm-nuke.dem"); await Until(() => p.Match?.Map == "de_nuke", "another demo");
            Click(w.Test.UseLast); Assert.Equal((DemoState.Reading, true, null), (p.State, p.Parts.IsEnabled, p.Match)); p.Parts.SelectedIndex = 1; Assert.Equal(DemoPart.FullBuy, p.Choice.Part);
            await Until(() => p.Match != null, "the demo to be read"); Assert.Equal(("de_mirage", DemoPart.FullBuy, "76561190000000004"), (p.Match!.Map, p.Choice.Part, p.Choice.Player)); w.Close();
        });
    }

    /// <summary>Who only sets everything up, or cannot record yet, finds it again at the next start.</summary>
    [Fact]
    public void What_is_chosen_for_a_video_is_kept_without_a_recording()
    {
        WindowHost.Run(async () =>
        {
            async Task<(MainWindow, RecordPage)> Open() { MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(200); return (w, Page(w)); } static async Task Close(MainWindow w) { w.Close(); await Until(() => !w.IsVisible, "the window to close"); }
            (MainWindow w, RecordPage r) = await Open(); await Close(w); Assert.Null(AppSettings.Load(root, out _).Recording); // nothing was chosen, so the size still follows the one of CS2
            (w, r) = await Open(); r.Sound.IsChecked = false; await Close(w); (w, r) = await Open(); Assert.Equal((false, "1280"), (r.Sound.IsChecked == true, r.Wide.Text));
            r.Commands.Text = "cl_drawhud 0"; r.Wide.Text = "2560"; r.High.Text = ""; r.Folder.Text = @"C:\clips"; r.Fps.SelectedIndex = 2; await Close(w); (w, r) = await Open(); Assert.Equal(("cl_drawhud 0", "2560", "720", @"C:\clips", 2, false), (r.Commands.Text, r.Wide.Text, r.High.Text, r.Folder.Text, r.Fps.SelectedIndex, r.Sound.IsChecked == true)); await Close(w); // an empty height is no choice
        });
    }

    /// <summary>With such a name of the Windows user, CS2 cannot play a demo from the desktop or the downloads.</summary>
    [Fact]
    public void A_demo_that_CS2_cannot_play_is_never_suggested()
    {
        string folder = Path.Combine(demos, "J\u00fcrgen"), file = Path.Combine(folder, "heavy.dem"); Directory.CreateDirectory(folder); File.WriteAllText(file, "heavy"); File.Copy(Path.Combine(demos, "premier-mirage.json"), Path.Combine(folder, "heavy.json")); foreach (string f in Directory.GetFiles(demos, "*.dem")) File.Delete(f);
        File.WriteAllText(pc.At.DemoManagerSettings, new Json.Map { ["folders"] = new Json.List { new Json.Map { ["path"] = folder, ["includeSubFolders"] = false } } }.ToText());
        WindowHost.Run(async () =>
        {
            var model = new AppModel(root, new DemoLibrary(pc.At), new Leetify("http://127.0.0.1:9")); MainWindow w = WindowHost.Open(root); DemosDialog Open() { var d = new DemosDialog(w, model, false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); return d; }
            DemosDialog d = Open(); await Task.Delay(100); await d.Reading; await Task.Delay(200); DemosDialog.DemoLine l = d.Lines.Single(l => l.Name == "heavy.dem"); Assert.Equal(("Move this demo first", true), (l.AtOnce, l.Match == null)); Assert.Contains(@"Move the demo, for example to C:\Demos.", l.Problem); d.Demos.SelectedItem = l; Assert.Equal((false, true), (d.Use.IsEnabled, d.ShowFile.IsVisible)); Save((FrameworkElement)d.Content, "8-demos-misplaced");
            string better = Path.Combine(pc.At.Csgo, "heavy.dem"); File.Move(file, better); File.Copy(Path.Combine(folder, "heavy.json"), Path.ChangeExtension(better, ".json")); await d.MovedTo("heavy.dem"); Assert.Equal((better, true, false), (d.Chosen, d.Use.IsEnabled, d.ShowFile.IsVisible)); File.Move(better, file); d.Close(); // the user came back from the folder
            w.NavBenchmark.IsChecked = true; w.Test.Demo.IsChecked = true; w.Test.Picker.File = $"\"{file}\""; await Until(() => w.Test.Picker.State == DemoState.WrongPlace, "the check of the folder"); Assert.Equal((file, true, "Move this demo first."), (w.Test.Picker.File, w.Test.Picker.ShowPlace.IsVisible, w.Test.Estimate.Text)); // copied as a path, with its quotes
            string named = Path.Combine(demos, "J\u00fcrgen.dem"); File.WriteAllText(named, "x"); w.Test.Picker.File = named; await Until(() => w.Test.Estimate.Text == "Rename this demo first.", "the check of the name"); Assert.EndsWith("Rename the demo.", w.Test.Picker.PartNote.Text); File.Delete(named);
            w.OpenRecord(); await Task.Delay(200); RecordPage r = Page(w); r.Picker.File = file; await Until(() => r.Picker.State == DemoState.WrongPlace, "the check of the folder"); Assert.Equal(("Move this demo first", "Show in folder", "Move this demo first.", false), (r.EmptyTitle.Text, r.EmptyHelp.Content, r.Estimate.Text, r.Start.IsEnabled));
            // no demo at all
            File.Delete(file); d = Open(); await Task.Delay(100); await d.Reading; await Task.Delay(200); if (d.Lines.Count == 0) { Assert.Equal((true, "Look again", false), (d.Use.IsEnabled, d.Use.Content, d.Demos.IsVisible)); Save((FrameworkElement)d.Content, "8-demos-none"); File.WriteAllText(Path.Combine(pc.At.Csgo, "found.dem"), "x"); Click(d.Use); await d.Reading; Assert.Equal((1, true, "Use this demo"), (d.Lines.Count, d.Demos.IsVisible, d.Use.Content)); } // a PC with demos on its desktop has some
            d.Close(); w.Close();
        });
    }

    /// <summary>Nobody reads demos before CS Demo Manager is there. It can be installed while the window is open, and a demo can be replaced.</summary>
    [Fact]
    public void What_changed_meanwhile_is_seen_when_the_user_comes_back()
    {
        string analyzer = pc.At.DemoAnalyzer, away = analyzer + ".away", file = Path.Combine(demos, "mm-nuke.dem"); File.Move(analyzer, away); File.Delete(pc.At.OwnDemo); /* our own program could read it too */
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(300); RecordPage r = Page(w); DemoPicker p = r.Picker; p.File = file; await Task.Delay(800); Assert.Equal(DemoState.NoManager, p.State); Assert.Equal(("Get CS Demo Manager", "CS Demo Manager is missing"), (p.Suggest.Content, r.EmptyTitle.Text)); Assert.False(r.Start.IsEnabled); Save((FrameworkElement)w.Content, "6-record-no-manager");
            void Back() => typeof(Window).GetMethod("OnActivated", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(w, new object[] { EventArgs.Empty });
            Back(); await Task.Delay(300); Assert.Equal(DemoState.NoManager, p.State); File.Move(away, analyzer); Back(); await Until(() => p.Match != null, "the demo to be read"); Assert.Equal(("Suggest a demo", "de_nuke"), (p.Suggest.Content, p.Match!.Map));
            DemoMatch before = p.Match; Back(); Assert.Same(before, p.Match); File.Copy(Path.Combine(demos, "premier-ancient.json"), Path.ChangeExtension(file, ".json"), true); File.WriteAllText(file, "another one"); Back(); await Until(() => p.Match != null && p.Match != before, "the new demo to be read"); Assert.Equal("de_ancient", p.Match!.Map); w.Close();
        });
    }

    /// <summary>CS Demo Manager is not installed, and our own program is switched on while a demo waits for somebody who can read it. A video still needs CS Demo Manager.</summary>
    [Fact]
    public void The_chosen_program_reads_the_demos_at_once()
    {
        foreach (string f in new[] { pc.At.DemoAnalyzer, pc.At.DemoManager }) File.Delete(f); var own = new OwnTools { Demos = true }; string mine = pc.At.OwnDemo, away = mine + ".away";
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); TestPage t = w.Test; DemoPicker p = t.Picker; p.File = Path.Combine(demos, "mm-nuke.dem"); t.Dust2.IsChecked = false; t.Demo.IsChecked = true; await Until(() => p.State == DemoState.NoManager, "the look for CS Demo Manager");
            Assert.Equal(("Get CS Demo Manager", "CS Demo Manager is needed to read demos. It was not found. Install it in its default folder and open it once.", "The demo test needs CS Demo Manager.", "Off: the resolution set in CS Demo Manager."), (p.Suggest.Content, p.PartNote.Text, t.Estimate.Text, t.SizeNote.Text)); Assert.False(t.Start.IsEnabled);
            w.Model.Use(own); await Until(() => p.Match != null, "our own program to read the demo"); Assert.Equal(("de_nuke", "Suggest a demo", true, own, "Off: the resolution set in CS Demo Manager, or your own when there is none."), (p.Match!.Map, p.Suggest.Content, t.Start.IsEnabled, t.Chosen.Tools, t.SizeNote.Text)); Save((FrameworkElement)w.Content, "1-test-demo-own-player");
            p.File = Path.Combine(demos, "broken.dem"); await Until(() => p.State == DemoState.Broken, "the damaged demo"); Assert.Equal("This demo could not be read. Download it again, or update CS2 Benchmark, which brings cs2-demo. Details: the demo is damaged", p.PartNote.Text);
            // the Record page can show and watch it too. Only a video needs CS Demo Manager
            w.OpenRecord(); RecordPage r = Page(w); r.Picker.File = Path.Combine(demos, "faceit-inferno.dem"); await Until(() => r.Picker.Match != null, "our own program again"); Assert.Equal(("Get CS Demo Manager", "A video needs CS Demo Manager, which was not found. You can already watch the demo and mark parts.", true, true), (r.Start.Content, r.Estimate.Text, r.Start.IsEnabled, r.Watch.IsEnabled)); w.NavBenchmark.IsChecked = true; await Until(() => p.Match?.Map == "de_inferno", "the same demo on the Benchmark page");
            // the dialog
            DemosDialog Open(bool forVideo) { var d = new DemosDialog(w, w.Model, forVideo) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); return d; } bool Says(DemosDialog d, string text) => Below<TextBlock>((FrameworkElement)d.Content).Any(b => b.Text == text);
            DemosDialog d = Open(true); await Task.Delay(100); await d.Reading; string[] names = { "premier-mirage.dem", "faceit-inferno.dem", "mm-nuke.dem", "premier-ancient.dem" }; Assert.All(d.Lines.Where(l => names.Contains(l.Name)), l => Assert.NotNull(l.Match)); d.Close();
            d = Open(false); await Task.Delay(100); await d.Reading; Assert.All(d.Lines.Where(l => names.Contains(l.Name)), l => Assert.NotNull(l.Match)); Assert.StartsWith("This demo could not be read. Download it again, or update CS2 Benchmark, which brings cs2-demo. Details: ", d.Lines.Single(l => l.Name == "broken.dem").About); d.Close();
            // our own program is not there, for example because a virus scanner has taken it away
            File.Move(mine, away); File.WriteAllText(Path.Combine(demos, "new.dem"), "new"); p.File = Path.Combine(demos, "new.dem"); await Until(() => p.State == DemoState.NoManager, "the look for our own program"); await Task.Delay(700); Assert.Equal(("Suggest a demo", "cs2-demo is needed to read demos. It was not found. It comes with CS2 Benchmark, so download that again.", "The demo test needs cs2-demo."), (p.Suggest.Content, p.PartNote.Text, t.Estimate.Text));
            d = Open(false); await Task.Delay(100); await d.Reading; Assert.True(Says(d, "cs2-demo is needed to read demos. It was not found.")); d.Close(); d = Open(true); await Task.Delay(100); await d.Reading; Assert.True(Says(d, "CS Demo Manager is needed to read demos. It was not found.")); d.Close();
            w.OpenRecord(); r.Picker.File = Path.Combine(demos, "new.dem"); await Until(() => r.Picker.State == DemoState.NoManager, "nobody who can read it"); Assert.Equal(("CS Demo Manager is missing", "Get CS Demo Manager", "CS Demo Manager is missing.", false), (r.EmptyTitle.Text, r.Picker.Suggest.Content, r.Estimate.Text, r.Start.IsEnabled)); w.NavBenchmark.IsChecked = true; File.Move(away, mine); w.Model.Use(new()); Assert.Equal(("Get CS Demo Manager", "The demo test needs CS Demo Manager."), (p.Suggest.Content, t.Estimate.Text)); w.Close();
        });
    }

    [Fact]
    public void The_demo_with_the_heaviest_moment_is_suggested()
    {
        File.WriteAllText(Path.Combine(root, "results.csv"), "Label,Date,Demo,AvgFps,Low1\na,2026-12-01 10:00:00,mm-nuke.dem,400,240\na,2026-12-01 10:05:00,mm-nuke.dem,400,200\n");
        using var server = new HttpListener(); int port = 21000 + Process.GetCurrentProcess().Id % 20000; server.Prefixes.Add($"http://127.0.0.1:{port}/"); server.Start();
        _ = Task.Run(async () => { try { HttpListenerContext c = await server.GetContextAsync(); byte[] text = Encoding.UTF8.GetBytes("[{\"id\":\"m\",\"finished_at\":\"2026-12-18T20:00:00.000Z\",\"map_name\":\"de_ancient\",\"team_scores\":[{\"score\":13},{\"score\":5}],\"stats\":[{\"smoke_thrown\":190,\"flashbang_thrown\":85}]}]"); c.Response.OutputStream.Write(text, 0, text.Length); c.Response.Close(); } catch (HttpListenerException) { } });
        WindowHost.Run(async () =>
        {
            var model = new AppModel(root, new DemoLibrary(pc.At), new Leetify($"http://127.0.0.1:{port}")); model.Settings.LeetifyKey = Leetify.Hide("akey"); MainWindow w = WindowHost.Open(root);
            var d = new DemosDialog(w, model, false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); await Task.Delay(100); await d.Reading; await Task.Delay(300); Save((FrameworkElement)d.Content, "8-demos"); await WindowHost.TablesFit(d);
            d.Width = 900; d.Height = 560; await Task.Delay(300); Save((FrameworkElement)d.Content, "7-smallest-demos"); await WindowHost.TablesFit(d); // a small laptop with large letters
            string[] order = d.Lines.OrderByDescending(l => l.Peak).Select(l => l.Name).ToArray(); Assert.Equal(new[] { "premier-mirage.dem", "faceit-inferno.dem" }, order.Take(2)); Assert.Equal("broken.dem", order.Last()); Assert.EndsWith("premier-mirage.dem", d.Chosen); Assert.Equal("Player 1", d.Lines[0].You); Assert.Contains("Ancient on", new System.Windows.Documents.TextRange(d.LeetifyText.ContentStart, d.LeetifyText.ContentEnd).Text);
            Assert.Equal(("Could not be read", true), (d.Lines.Single(l => l.Name == "broken.dem").AtOnce, d.Lines.Single(l => l.Name == "broken.dem").About.StartsWith("This demo could not be read. Download it again, or update CS Demo Manager. Details: ", StringComparison.Ordinal)));
            // the round that a test takes is chosen, and another one can be taken. A demo that could not be read cannot
            string Head() => Below<TextBlock>((FrameworkElement)d.Content).Single(t => t.Text.StartsWith("Rounds of ", StringComparison.Ordinal) || t.Text.StartsWith("This demo could not be read", StringComparison.Ordinal)).Text; Assert.True(Head().EndsWith("The one that is predicted to be the heaviest is chosen, and you can choose another.") || Head().EndsWith("is chosen. Round 9 is predicted to be heavier, but you die 34 s into it."), Head()); object first = d.Demos.SelectedItem;
            d.Demos.SelectedItem = d.Lines.Single(l => l.Name == "broken.dem"); Assert.False(d.Use.IsEnabled); Assert.Equal("This demo could not be read. Download it again, or update CS Demo Manager.", Head()); await Task.Delay(200); Save((FrameworkElement)d.Content, "8-demos-broken"); d.Demos.SelectedItem = first; Assert.True(d.Use.IsEnabled);
            Assert.Equal((((DemosDialog.DemoLine)first).Best!.Round.Number, "Use this demo", 0), (((RoundLine)d.Rounds.SelectedItem).Number, d.Use.Content, d.ChosenRound)); d.Rounds.SelectedItem = d.Rounds.Items.Cast<RoundLine>().Single(r => r.Number == 5); Assert.Equal(("Use round 5", 5), (d.Use.Content, d.ChosenRound)); Assert.EndsWith("Round 5 is chosen.", Head());
            d.Demos.SelectedItem = d.Lines.Single(l => l.Name == "faceit-inferno.dem"); Assert.Equal(("Use this demo", 0), (d.Use.Content, d.ChosenRound)); Assert.Equal(d.Lines.Single(l => l.Name == "faceit-inferno.dem").Round, ((RoundLine)d.Rounds.SelectedItem).Number);
            Assert.Contains("premier-mirage.dem", d.Lines.First(l => l.Name == "premier-mirage.dem").ToString()); Assert.All(new[] { d.Demos, d.Rounds }, t => Assert.Equal(KeyboardNavigationMode.Once, KeyboardNavigation.GetTabNavigation(t)));
            Assert.Equal(45, d.Lines.Single(l => l.Name == "mm-nuke.dem").Drop!.Value, 6); d.Close();
            var again = new DemosDialog(w, model, false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; again.Show(); await Task.Delay(400); Assert.Equal(4, again.Lines.Count(l => l.Match != null)); again.Close(); w.Close(); // what was read is remembered
        });
        server.Stop();
    }

    /// <summary>While demos are read, the list is filled again and again. What the user did in it stays.</summary>
    [Fact]
    public void Reading_more_demos_does_not_disturb_the_user()
    {
        WindowHost.Run(async () =>
        {
            Make("newest.dem", "de_anubis", 3, 3, 0); var model = new AppModel(root, new DemoLibrary(pc.At), new Leetify("http://127.0.0.1:9")); MainWindow w = WindowHost.Open(root); File.WriteAllText(pc.Folder["behavior.txt"], "slow reading");
            var d = new DemosDialog(w, model, false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); await Until(() => d.Lines.Count(l => l.Match != null) == 1, "the first demo");
            Sort(d.Demos, "Date"); Sort(d.Rounds, "Rank"); DemosDialog.DemoLine first = (DemosDialog.DemoLine)d.Demos.SelectedItem; Press(Row(d.Demos, first)); // it was chosen already, so no selection changes
            var head = Below<DataGridColumnHeader>(d.Demos).First(h => h.Content is "Demo"); DoubleClick(head); Assert.True(d.IsVisible); // sorting twice is no choice
            object[] order = d.Rounds.Items.Cast<object>().ToArray(), rows = d.Demos.Items.Cast<object>().ToArray(); await Until(() => d.Lines.Count(l => l.Match != null) > 2, "more demos"); Assert.Equal(rows, d.Demos.Items.Cast<object>()); /* no row moves under the mouse */ await d.Reading; await Task.Delay(100); Assert.Same(first, d.Demos.SelectedItem); Assert.NotEqual(first.Name, d.Lines.OrderByDescending(l => l.Peak).First().Name);
            Assert.Equal("Date", Sorted(d.Demos)); Assert.Equal("Rank", Sorted(d.Rounds)); Assert.Equal(order, d.Rounds.Items.Cast<object>()); Assert.Throws<InvalidOperationException>(() => DoubleClick(Row(d.Demos, first))); // only a real dialog can be answered
            d.Close(); w.Close();
        });
        static string? Sorted(DataGrid t) => t.Columns.SingleOrDefault(c => c.SortDirection != null)?.Header as string;
        static void Sort(DataGrid t, string head) { DataGridColumn c = t.Columns.First(c => c.Header is string h && h == head); c.SortDirection = System.ComponentModel.ListSortDirection.Ascending; t.Items.SortDescriptions.Clear(); t.Items.SortDescriptions.Add(new(c.SortMemberPath, System.ComponentModel.ListSortDirection.Ascending)); }
        static DataGridRow Row(DataGrid t, object item) { t.UpdateLayout(); return (DataGridRow)t.ItemContainerGenerator.ContainerFromItem(item); }
        static MouseButtonEventArgs Left(RoutedEvent e, object source) => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = e, Source = source };
        static void Press(DataGridRow r) => r.RaiseEvent(Left(Mouse.PreviewMouseDownEvent, r));
        static void DoubleClick(Control c) { for (DependencyObject? o = c; o != null; o = VisualTreeHelper.GetParent(o)) if (o is DataGrid t) { t.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = c }); return; } }
    }

    [Fact]
    public void The_picker_never_shows_a_demo_that_is_not_in_its_box()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(200); RecordPage r = Page(w); DemoPicker p = r.Picker; File.WriteAllText(pc.Folder["behavior.txt"], "slow reading");
            p.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => p.State == DemoState.Reading, "reading"); p.File = ""; Assert.Equal(DemoState.None, p.State); await Task.Delay(1500); Assert.Null(p.Match); Assert.Equal((Visibility.Collapsed, "Choose a demo first."), (p.PartNote.Visibility, r.Estimate.Text));
            p.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => p.State == DemoState.Reading, "reading"); p.File = Path.Combine(demos, "mm-nuke.dem"); await Until(() => p.Match != null, "the second demo"); Assert.Equal("de_nuke", p.Match!.Map); w.Close();
        });
        Assert.Equal(("0:45", "74:28", "1:00"), (RecordPage.Minutes(45), RecordPage.Minutes(74 * 60 + 28.4), RecordPage.Minutes(59.7)));
    }

    /// <summary>In this match a player left after round 6.</summary>
    [Fact]
    public void A_round_without_the_player_cannot_be_recorded()
    {
        string file = Path.Combine(demos, "left.dem"); File.WriteAllText(file, "left"); File.Copy(Path.Combine(AppContext.BaseDirectory, "Data", "left-match.json"), Path.ChangeExtension(file, ".json"));
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(200); RecordPage r = Page(w); r.Picker.File = file; await Until(() => r.Picker.Match != null, "the demo to be read");
            Assert.False(r.Start.IsEnabled); r.Picker.Views.SelectedItem = r.Picker.Views.Items.Cast<DemoPicker.PlayerItem>().Single(p => p.Text == "Player 4"); Assert.True(r.Start.IsEnabled); Assert.InRange(r.Picker.Chosen!.Round.Number, 1, 6); int before = r.Picker.Chosen.Round.Number;
            var absent = (RoundLine)r.Rounds.Items[8]; Assert.Equal(("Not in this round", "-", "-", true), (absent.AtOnce, absent.Dies, absent.Value, absent.Absent)); r.Rounds.SelectedItem = absent; Assert.Equal(before, r.Picker.Chosen!.Round.Number); Assert.Equal(before, ((RoundLine)r.Rounds.SelectedItem).Number);
            Assert.DoesNotContain(r.Picker.Parts.Items.Cast<DemoPicker.PartItem>(), p => p.Round > 6); await Task.Delay(200); Save((FrameworkElement)w.Content, "6-record-player-left"); w.Close();
        });
    }

    [Fact]
    public void A_video_is_recorded_from_its_own_page()
    {
        string before = File.Exists(Path.Combine(root, "results.csv")) ? File.ReadAllText(Path.Combine(root, "results.csv")) : "";
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(1000); RecordPage r = Page(w); Save((FrameworkElement)w.Content, "6-record-empty"); Assert.False(r.Start.IsEnabled); Assert.Equal(("No demo yet", "Suggest a demo", "Choose a demo first."), (r.EmptyTitle.Text, r.EmptyHelp.Content, r.Estimate.Text));
            r.Picker.File = Path.Combine(demos, "broken.dem"); await Until(() => r.Picker.State == DemoState.Broken, "the damaged demo"); Assert.Equal(("The demo could not be read", "This demo cannot be recorded."), (r.EmptyTitle.Text, r.Estimate.Text));
            r.Picker.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => r.Picker.Match != null, "the demo to be read"); Assert.True(r.Start.IsEnabled); Assert.Equal(("1280", "720"), (r.Wide.Text, r.High.Text)); Assert.Equal("autoexec.cfg", r.Config.Text); await Task.Delay(300); await WindowHost.TablesFit(w); Save((FrameworkElement)w.Content, "6-record");
            Assert.Equal("You play at 1280 x 720.", r.SizeNote.Text); r.High.Text = "960"; Assert.Equal(("You play at 1280 x 720. The video will be 16:9, 1706 x 960.", true), (r.SizeNote.Text, r.ToShape.IsVisible)); await Task.Delay(200); Save((FrameworkElement)w.Content, "6-record-stretched"); r.High.Text = "720"; Assert.Equal("You play at 1280 x 720.", r.SizeNote.Text);
            (w.Width, w.Height) = (1000, 640); await Task.Delay(300); await WindowHost.TablesFit(w); Save((FrameworkElement)w.Content, "7-smallest-record"); (w.Width, w.Height) = (1600, 1000); await Task.Delay(300); await WindowHost.TablesFit(w); Save((FrameworkElement)w.Content, "6-record-large"); (w.Width, w.Height) = (1320, 880);
            string Dies() => (string)r.Rounds.Columns.Last().Header; Assert.Equal("You die", Dies()); Assert.Contains("you die", r.Strip.DeathText); r.Picker.Views.SelectedIndex = 3; Assert.Equal("Dies", Dies()); Assert.DoesNotContain("you", r.Strip.DeathText); r.Picker.Views.SelectedIndex = 0; Assert.Equal("You die", Dies()); // somebody else dies, not the user
            r.Rounds.SelectedIndex = 4; Assert.Equal(5, r.Picker.Chosen!.Round.Number); r.Picker.Parts.SelectedIndex = 1; Assert.Contains("parts, together", r.Estimate.Text); Assert.Null(r.Rounds.SelectedItem);
            r.Commands.Text = "cl_drawhud 0"; r.Folder.Text = "videos"; Click(r.Start); await r.Recording; Assert.Contains("Choose a folder", r.Problem.Text); Assert.Equal((false, true), (r.Start.IsEnabled, r.ToSetting.IsVisible));
            pc.Folder.Write("behavior.txt", "long video"); r.Folder.Text = pc.Folder["videos"]; Click(r.Start); Assert.False(r.Start.IsEnabled); Click(r.Start); await Task.Delay(100); Assert.False(r.Recording.IsCompleted); await Until(() => Programs.IsRunning("cs2"), "CS2"); await Task.Delay(1500); Assert.Matches(@"^Step 1 of 2: CS2 records \d+ parts, together \d:\d\d min\. Running for 0:0\d\.( Less than a minute left| About \d+ min left| It takes longer|$)", r.Hint.Text); Assert.Contains("Do not use the PC until then", r.Estimate.Text); Assert.Equal("Recording", r.Status.Text); Assert.True(r.Bar.IsIndeterminate); Save((FrameworkElement)w.Content, "6-record-running"); Assert.True(w.Model.Recording); Assert.False(r.Options.IsEnabled);
            w.NavBenchmark.IsChecked = true; Click(w.Test.Start); await Task.Delay(100); Assert.Contains("video is being recorded", w.Test.Problem.Text); w.OpenRecord();
            await Until(() => r.Bar.Value > 0, "the second part"); Assert.Equal("Making the video file", r.Status.Text); Assert.StartsWith("Step 2 of 2", r.Hint.Text); Assert.Contains("do not start CS2", r.Estimate.Text); Assert.False(r.Bar.IsIndeterminate); Save((FrameworkElement)w.Content, "6-record-converting"); await r.Recording; await Task.Delay(100); Save((FrameworkElement)w.Content, "6-record-done"); Assert.Equal("Your video is ready", r.Status.Text); Assert.StartsWith(Path.GetFileName((string)r.Hint.ToolTip) + ", ", r.Hint.Text); Assert.EndsWith("in " + pc.Folder["videos"], r.Hint.Text); Assert.True(File.Exists((string)r.Hint.ToolTip)); Assert.Equal(pc.Folder["videos"], Path.GetDirectoryName((string)r.Hint.ToolTip)); Assert.True(r.Play.IsVisible); Assert.False(w.Model.Recording); Assert.Contains("exec autoexec\\nvolume 1", File.ReadAllText(pc.Folder["video.json"])); Assert.Contains("\\ncl_drawhud 0\"", File.ReadAllText(pc.Folder["video.json"]));
            Assert.Equal("cl_drawhud 0", AppSettings.Load(root, out _).Recording?.Text("Commands"));
            r.Recorder.SelectedIndex = 1; Assert.Equal(("Watch or record a demo", false, true, "Show last video"), (r.Status.Text, r.Play.IsVisible, r.ShowFile.IsVisible, r.ShowFile.Content)); Assert.Contains("GB on the drive of CS2", r.RecorderNote.Text); Assert.Equal(0, r.LogRow.Height.Value); r.Wide.Text = ""; Assert.Equal((false, "Size: enter the width and the height"), (r.Settings.IsRight, r.Problem.Text)); r.Wide.Text = "1280"; Assert.True(r.Start.IsEnabled); await Task.Delay(200); r.View.SelectedIndex = 1; await Task.Delay(300); r.RecorderNote.BringIntoView(); await Task.Delay(200); Save((FrameworkElement)w.Content, "6-record-options"); r.View.SelectedIndex = 0;
            pc.Folder.Write("behavior.txt", "no film"); Click(r.Start); await r.Recording; Assert.Equal("The video could not be made", r.Status.Text); Assert.Contains("FFmpeg returned an error. You can also try to record with HLAE.", r.Hint.Text); Assert.False(r.Play.IsVisible); await Task.Delay(100); Save((FrameworkElement)w.Content, "6-record-failed");
            pc.Folder.Write("behavior.txt", ""); Assert.Equal((true, "Try with HLAE"), (r.Retry.IsVisible, r.Retry.Content)); Click(r.Retry); await r.Recording; Assert.Equal(("Your video is ready", 0, false), (r.Status.Text, r.Recorder.SelectedIndex, r.Retry.IsVisible)); Assert.True(r.LogRow.Height.Value > 0);
            pc.Folder.Write("behavior.txt", "closed early"); r.Picker.Parts.SelectedIndex = 0; Click(r.Start); w.NavBenchmark.IsChecked = true; await r.Recording; Assert.Equal("Your video is not complete", r.Status.Text); Assert.StartsWith("Only 0:04 of 1:16 min were recorded. Did CS2 close too early? ", r.Hint.Text); Assert.Contains("The video is not complete, only 0:04 of 1:16 min were recorded: ", w.Test.Log.Text); w.Close();
        });
        Assert.Equal(before, File.Exists(Path.Combine(root, "results.csv")) ? File.ReadAllText(Path.Combine(root, "results.csv")) : ""); // it is no test
    }

    /// <summary>The demo opens in CS2 with a window beside it and an overlay above it. What is marked there is recorded afterwards.</summary>
    [Fact]
    public void A_demo_is_watched_and_its_marked_parts_are_recorded()
    {
        byte[] video = File.ReadAllBytes(pc.At.VideoSettings()!);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(300); RecordPage r = Page(w); Assert.False(r.Watch.IsEnabled); r.Picker.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => r.Picker.Match != null, "the demo to be read"); r.Folder.Text = pc.Folder["videos"]; Assert.True(r.Watch.IsEnabled);
            int asked = 0; r.Warned = d => { asked++; Assert.True(d.Overlay.IsChecked); return false; }; Click(r.Watch); await r.Recording; Assert.Equal(1, asked); Assert.False(Programs.IsRunning("cs2")); Assert.True(w.Model.Settings.Watching.Warn); // no is no
            r.Warned = d => { asked++; d.WindowStartupLocation = WindowStartupLocation.Manual; (d.Left, d.Top, d.ShowActivated) = (-20000, 0, false); d.Show(); d.UpdateLayout(); Save((FrameworkElement)d.Content, "9-watch-warning"); d.Never.IsChecked = true; d.Close(); return true; };
            Click(r.Watch); await Until(() => r.Beside != null, "the window beside the game"); WatchWindow b = r.Beside!; Assert.False(b.Mark.IsEnabled); await Until(() => b.Mark.IsEnabled, "the demo"); Assert.Equal((2, false), (asked, AppSettings.Load(root, out _).Watching.Warn)); Assert.True(w.Model.Recording); Assert.False(r.Start.IsEnabled); Save((FrameworkElement)w.Content, "6-record-watching");
            await Until(() => r.Above?.Shown.Contains("Latency 9.5 ms") == true, "the overlay"); Assert.Contains("FPS 500", r.Above!.Shown); Assert.Matches(@"CPU \d+ %", r.Above.Shown); Save((FrameworkElement)r.Above.Content, "9-overlay");
            string Told() { if (!File.Exists(pc.Folder["remote.txt"])) return ""; using var s = new StreamReader(new FileStream(pc.Folder["remote.txt"], FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return s.ReadToEnd(); } /* the stand-in may just be writing */ DemoMatch m = r.Picker.Match!; int third = (int)m.Rounds[2].From; b.Rounds.SelectedIndex = 1; await Until(() => b.Place.Text.StartsWith($"Round {m.Rounds[1].Number}, 0:0") && b.Mark.IsEnabled, "the second round"); /* the demo began in the third one */ b.Rounds.SelectedIndex = 2; await Until(() => b.Place.Text.StartsWith($"Round {m.Rounds[2].Number}, 0:0"), "the third round"); await Until(() => Told().Contains($"goto {third}\n"), "the jump");
            Click(b.Whole); Assert.Equal($"Round {m.Rounds[2].Number}, all of it", Assert.Single(b.Clips.All).Name); Click(b.Hold); Assert.Equal("Play", b.Hold.Content); b.Rounds.SelectedIndex = 4; await Until(() => b.Place.Text.StartsWith($"Round {m.Rounds[4].Number}") && b.Mark.IsEnabled, "the fifth round"); Assert.EndsWith(", paused", b.Place.Text);
            Click(b.Mark); Assert.Equal(("End here", false), (b.Mark.Content, b.Make.IsEnabled)); Click(b.Forward); await Until(() => b.Mark.IsEnabled, "15 seconds later"); Click(b.Mark); Assert.Equal(2, b.Clips.All.Count); b.Speed.SelectedIndex = 1; await Until(() => Told().Contains("pause\n") && Told().Contains("speed 0.5\n"), "the commands"); await Task.Delay(200); Assert.Equal(Look.Brush("Ink"), ((ListBoxItem)b.Rounds.ItemContainerGenerator.ContainerFromIndex(3)).Foreground); Save((FrameworkElement)b.Content, "9-watch-window");
            DemoClip last = b.Clips.All[1]; Assert.Equal(15 * 64, last.To - last.From); Click(b.Make); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Log.Text + r.Problem.Text); Assert.Null(r.Above); Assert.Null(r.Beside); string told = File.ReadAllText(pc.Folder["video.json"]); Assert.Contains($"{last.From}", told); Assert.Contains($"{last.To}", told); Assert.Contains("clips", Path.GetFileName((string)r.Hint.ToolTip)); Assert.False(w.Model.Recording);
            // without the overlay, and with a game that does not start
            w.Model.Settings.Watching = new() { Overlay = false, Warn = false }; Click(r.Watch); await Until(() => r.Beside?.Mark.IsEnabled == true, "the demo"); await Task.Delay(600); Assert.Null(r.Above); r.Beside!.Close(); await r.Recording; Assert.Equal((2, ""), (asked, r.Problem.Text)); Assert.False(Programs.IsRunning("cs2"));
            pc.Folder.Write("behavior.txt", "player fails"); Click(r.Watch); await r.Recording; Assert.Equal("The demo could not be watched: CS2 did not get to tick 1 of the demo: Host_Error", r.Problem.Text); Assert.True(r.Watch.IsEnabled); pc.Folder.Write("behavior.txt", ""); w.Close();
        });
        Assert.Equal(video, File.ReadAllBytes(pc.At.VideoSettings()!)); Assert.False(Directory.Exists(pc.At.DemoSettings)); Assert.False(Directory.Exists(pc.At.VideoBackup)); Assert.False(Directory.Exists(pc.At.OwnBackup)); // CS2 only had a copy
    }

    /// <summary>Everything that CS Demo Manager, HLAE and FFmpeg can be told is in the view "Video settings". What is chosen there is used at once and kept.</summary>
    [Fact]
    public void All_recording_options_are_on_the_page()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(300); RecordPage r = Page(w); r.Picker.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => r.Picker.Match != null, "the demo to be read"); Assert.StartsWith("MP4, H.264, quality 23, sound AAC, HLAE, saved in ", r.OptionsNote.Text);
            Assert.False(r.Settings.IsVisible); Click(r.Change); RecordSettings d = r.Settings; Assert.True(d.IsVisible); await Task.Delay(300); Assert.All(VideoOptions.All, o => Assert.True(d.Boxes[o.Key].IsVisible, o.Key)); Assert.Equal((false, true), (d.Boxes[VideoOptions.RoundsPerPiece].IsEnabled, r.Start.IsEnabled));
            ComboBox Choice(string key) => (ComboBox)d.Boxes[key]; TextBox Box(string key) => (TextBox)d.Boxes[key]; Choice(VideoOptions.Codec).SelectedItem = "H.265 on NVIDIA"; Assert.Contains("p7 (slowest)", Choice(VideoOptions.Preset).Items.Cast<string>()); Choice(VideoOptions.Preset).SelectedItem = "p7 (slowest)";
            Box(VideoOptions.Quality).Text = "99"; Assert.False(r.Start.IsEnabled); Box(VideoOptions.Quality).Text = "19"; Assert.True(r.Start.IsEnabled); Choice(VideoOptions.Rate).SelectedItem = "Bitrate"; Assert.Equal((false, true), (Box(VideoOptions.Quality).IsEnabled, Box(VideoOptions.Bitrate).IsEnabled)); Choice(VideoOptions.Rate).SelectedItem = "Quality";
            Choice(VideoOptions.Container).SelectedItem = "AVI"; Assert.False(r.Start.IsEnabled); Choice(VideoOptions.Container).SelectedItem = "MKV"; Assert.True(r.Start.IsEnabled); d.RateBox.Text = "90"; d.People[0].Name.Text = "Star"; d.People[1].Kills.IsChecked = false;
            Assert.StartsWith("MKV, H.265 on NVIDIA, quality 19, sound AAC, HLAE, saved in ", r.OptionsNote.Text); Assert.EndsWith("5 settings changed. 2 players changed.", r.OptionsNote.Text); Assert.Equal("90 FPS", r.Fps.SelectedItem);
            r.Folder.Text = pc.Folder["videos"]; Click(r.Start); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Log.Text); string told = File.ReadAllText(pc.Folder["video.json"]); Assert.Contains("-preset p7 -rc vbr -cq 19 -b:v 0 -pix_fmt yuv420p", told); Assert.Contains("Star", told); Assert.EndsWith(".mkv", (string)r.Hint.ToolTip);
            // CS2 itself records, and starts again after each round
            r.Recorder.SelectedIndex = 1; Assert.True(Box(VideoOptions.RoundsPerPiece).IsEnabled); Box(VideoOptions.RoundsPerPiece).Text = "1"; r.Picker.Parts.SelectedIndex = 1; Assert.Matches(@"CS2 starts \d+ times, and the pieces are joined\.$", r.Estimate.Text); await Task.Delay(300); Save((FrameworkElement)w.Content, "6-record-pieces");
            pc.Folder.Write("behavior.txt", "long video"); Click(r.Start); await Until(() => r.Status.Text == "Recording (2 of " + Regex.Match(r.Log.Text, @"Piece \d+ of (\d+)").Groups[1].Value + ")", "the second piece"); Assert.True(r.Bar.Value > 0); Assert.Contains("Do not use the PC until then", r.Estimate.Text); Save((FrameworkElement)w.Content, "6-record-second-piece"); pc.Folder.Write("behavior.txt", ""); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Log.Text); w.Close();
            // everything is there at the next start
            w = WindowHost.Open(root); w.OpenRecord(); await Task.Delay(300); r = Page(w); Assert.StartsWith("MKV, H.265 on NVIDIA, quality 19", r.OptionsNote.Text); Assert.Equal(("90 FPS", "1"), (r.Fps.SelectedItem, ((TextBox)r.Settings.Boxes[VideoOptions.RoundsPerPiece]).Text)); w.Close();
        });
    }

    /// <summary>It happens once. What the user turns off afterwards stays off.</summary>
    [Fact]
    public void Our_own_demo_player_and_latency_monitor_are_on_from_the_first_start()
    {
        var model = new AppModel(root); Assert.Equal(new OwnTools(), model.Settings.Tools); model.OfferOwnTools(); Assert.Equal(new OwnTools { Demos = true, Latency = true }, AppSettings.Load(root, out _).Tools); Assert.Equal(model.Sets(TestKind.Dust2).Count + model.Sets(TestKind.Demo).Count > 0, model.FirstProblem?.Contains("Do not compare their results") == true);
        model.Use(new OwnTools { Latency = true }); model = new AppModel(root); model.OfferOwnTools(); Assert.Equal((new OwnTools { Latency = true }, null), (model.Settings.Tools, model.FirstProblem));
        using var tmp = new TempFolder(); string away = pc.At.OwnLatency + ".away"; File.Move(pc.At.OwnLatency, away); try { model = new AppModel(tmp.Path); model.OfferOwnTools(); Assert.Equal((new OwnTools(), false), (model.Settings.Tools, model.Settings.OwnToolsOffered)); } finally { File.Move(away, pc.At.OwnLatency); } // half of the app was copied

        // somebody with results is told
        File.WriteAllLines(BenchPlan.ResultsFile(tmp.Path, TestKind.Dust2), new[] { "Label,Run,Date,AvgFps", "one,1,2030-01-01T10:00:00,300" }); model = new AppModel(tmp.Path); model.OfferOwnTools(); Assert.StartsWith("The app now uses its own demo player and latency monitor.", model.FirstProblem);
    }

    [Fact]
    public void A_question_mark_explains_its_setting()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); await Task.Delay(300); w.Test.Demo.IsChecked = true; await Task.Delay(300); Button[] marks = Below<Button>(w.Test).Where(b => Equals(b.Content, "?")).ToArray(); Assert.Equal(marks.Length, marks.Select(m => m.Tag).Distinct().Count()); Assert.Contains(marks, m => Equals(m.Tag, "Demo.Part"));
            var seen = new HashSet<Button>(marks.Where(m => m.IsVisible)); foreach (Button side in new[] { w.Test.ChangeDemo, w.Test.MoreOptions }) { Click(side); await Task.Delay(300); seen.UnionWith(marks.Where(m => m.IsVisible)); } Assert.All(marks.Where(m => m.Tag is not ("Test.Rounds" or "Test.AsRanked")), m => Assert.True(seen.Contains(m), (string)m.Tag)); /* these two are only there with a demo */ Button runs = marks.Single(m => Equals(m.Tag, "Test.Runs")); Click(runs); await Task.Delay(300); Assert.True(Help.Shown.IsOpen); Save((FrameworkElement)Help.Shown.Child, "9-help"); Assert.Equal("Scored runs of each side", Below<TextBlock>(Help.Shown.Child).First().Text); Help.Shown.IsOpen = false; Save((FrameworkElement)w.Content, "9-help-marks");
            foreach ((string name, Action open) in w.Everywhere.Where(e => e.Name is not ("benchmark" or "pro"))) { open(); await Task.Delay(300); Assert.Contains(Below<Button>(w.PageHost), b => Equals(b.Content, "?") && b.IsVisible); }
            var d = new GuideDialog(w, "Watch and record") { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); await Task.Delay(400); Save((FrameworkElement)d.Content, "9-guide"); d.Search.Text = "smooth gradients"; Assert.Equal(3, d.List.Children.Count); d.Search.Text = "xyz123"; Assert.Single(d.List.Children); d.Close(); w.Close();
        });
    }

    static RecordPage Page(MainWindow w) => (RecordPage)w.Page;

    [Fact]
    public void The_rounds_are_measured_once_and_the_heaviest_is_tested()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); TestPage t = w.Test; DemoPicker p = t.Picker; w.Model.Use(new OwnTools { Demos = true }); p.File = Path.Combine(demos, "premier-mirage.dem"); t.Demo.IsChecked = true; t.Dust2.IsChecked = false; await Until(() => p.Match != null, "the demo"); Click(t.ChangeDemo); await Task.Delay(300);
            HeavyRounds h = t.Heavy; Assert.True(h.IsVisible); Assert.Equal("Predicted from smokes, fires, shots and living players. Not measured yet.", h.State); Assert.StartsWith("Measure them, ", $"{h.Go.Content}"); Assert.Equal(5, h.Table.Items.Count); Assert.Equal(p.Chosen!.Round.Number, ((HeavyRounds.Row)h.Table.SelectedItem).Number); Assert.False(t.Ranked.IsVisible); Assert.True(t.OwnRes.IsVisible); Save((FrameworkElement)w.Content, "1-test-rounds-predicted");
            // a finished measurement in which round 4 is the heaviest
            DemoMatch m = p.Match!; int[] all = m.Rounds.Select(r => r.Number).ToArray(); double Ms(int round, int second) => (round == 4 ? 4.1 : 2.6 + 0.04 * round) + (second is >= 20 and < 30 ? 0.9 : 0.1 * Math.Sin(second)); IReadOnlyList<PlanStep>? played = null;
            RoundRanking Made(bool finished, int count) { int n = 0; return new RoundRanking(EngineChecks.RecipeNow(root)! with { Key = RoundRecipe.KeyOf(p.File), Player = p.Player, PlayerName = "Player 1" }, "2026-12-28T10:00:00", finished, all, all[0], Enumerable.Range(0, finished ? 3 : 1).SelectMany(pass => all.Take(count).Select(r => new RoundPass(r, ++n, pass == 0 ? RoundRole.First : RoundRole.Repeat, n * 60, Enumerable.Range(0, 60).Select(s => new RoundSecond(s, 300, Ms(r, s), Ms(r, s) * 1.6, 1, 0)).ToList()))).ToList()); }
            t.Pretend = plan => { played = plan; Assert.False(w.IsVisible); Made(false, 3).Save(root); return Task.FromResult(new SessionResult(true, null, false, Array.Empty<string>(), Array.Empty<string>())); }; await t.MeasureRounds(); Assert.Equal("", t.Problem.Text); Assert.True(Assert.Single(played!).Request.Ranking); await Until(() => h.State.StartsWith("Stopped"), "what was measured until then"); Assert.StartsWith("Go on, ", $"{h.Go.Content}"); Assert.True(t.DemoSide.IsVisible); Save((FrameworkElement)w.Content, "1-test-rounds-stopped");
            t.Pretend = _ => { Made(true, all.Length).Save(root); return Task.FromResult(new SessionResult(false, null, false, Array.Empty<string>(), Array.Empty<string>())); }; await t.MeasureRounds(); await Until(() => h.State.StartsWith("Measured"), "the measurement"); Assert.Equal("Measured on 28 December 2026.", h.State);
            var first = (HeavyRounds.Row)h.Table.Items[0]; Assert.Equal((4, "1", "5.00 ms"), (first.Number, first.Rank, first.Heavy)); Assert.Equal(4, p.Chosen!.Round.Number); Assert.StartsWith("Round 4: 5.00 ms", h.Why); Assert.Equal((true, false), (t.Ranked.IsVisible, t.OwnRes.IsVisible)); Assert.True(t.Chosen.DemoChoice.AsRanked); await Task.Delay(300); Save((FrameworkElement)w.Content, "1-test-rounds-measured");
            h.Table.SelectedIndex = 2; Assert.Equal(((HeavyRounds.Row)h.Table.Items[2]).Number, p.Chosen!.Round.Number); t.Ranked.IsChecked = false; t.Ranked.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Assert.False(t.Chosen.DemoChoice.AsRanked); Assert.True(t.OwnRes.IsVisible); Assert.Empty(w.Model.Sets(TestKind.Demo)); w.Close();
        });
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

    /// <summary>What Explorer sends when files are dropped.</summary>
    static void Drop(Window w, params string[] files)
    {
        byte[] names = Encoding.Unicode.GetBytes(string.Concat(files.Select(f => f + "\0")) + "\0"); IntPtr drop = GlobalAlloc(0x40, (UIntPtr)(20 + names.Length)); System.Runtime.InteropServices.Marshal.WriteInt32(drop, 20); System.Runtime.InteropServices.Marshal.WriteInt32(drop, 16, 1); System.Runtime.InteropServices.Marshal.Copy(names, 0, drop + 20, names.Length);
        SendMessage(new System.Windows.Interop.WindowInteropHelper(w).Handle, FileDrop.Dropped, drop, IntPtr.Zero);
    }

    [Fact]
    public void A_demo_is_opened_once_for_all_pages()
    {
        WindowHost.Run(async () =>
        {
            string mirage = Path.Combine(demos, "premier-mirage.dem"), nuke = Path.Combine(demos, "mm-nuke.dem"); MainWindow w = WindowHost.Open(root); TestPage t = w.Test; t.Demo.IsChecked = true; t.Picker.File = mirage; await Until(() => t.Picker.Match != null, "the demo"); Assert.Equal(mirage, w.Model.Demo);
            RecordPage r = w.OpenRecord(); Assert.Equal(mirage, r.Picker.File); await Until(() => r.Picker.Match?.Map == "de_mirage", "the same demo on the Demos page"); int round = r.Picker.Scores.First(s => s.Plays && s.Round.Number != t.Picker.Chosen!.Round.Number).Round.Number; r.Picker.ChooseRound(round);
            // dropped on the Demos page, and there on the Benchmark page too. What cannot be a demo is refused with a reason
            Drop(w, Path.Combine(demos, "readme.txt"), nuke); await Until(() => r.Picker.Match?.Map == "de_nuke", "the dropped demo"); w.NavBenchmark.IsChecked = true; await Until(() => t.Picker.Match?.Map == "de_nuke", "the dropped demo on the Benchmark page"); Assert.Contains("mm-nuke", t.DemoWhat.Text);
            Drop(w, Path.Combine(demos, "readme.txt")); await Until(() => w.Notice.IsVisible, "the reason"); Assert.StartsWith("Only a demo can be dropped here", w.NoticeText.Text); Assert.Equal(nuke, t.Picker.File);
            // a packed demo is unpacked, and it is no pro match
            string packed = Path.Combine(demos, "my match.dem.gz"); using (var to = new System.IO.Compression.GZipStream(File.Create(packed), System.IO.Compression.CompressionMode.Compress)) to.Write(Encoding.ASCII.GetBytes("packed"), 0, 6);
            w.NavResults.IsChecked = true; Drop(w, packed); await Until(() => w.Model.Demo.EndsWith("my match.dem"), "the packed demo"); Assert.IsType<RecordPage>(w.Page); string made = w.Model.Demo; Assert.Equal(Path.GetDirectoryName(pc.At.ProDemos), Path.GetDirectoryName(made)); Assert.Equal("packed", File.ReadAllText(made)); Assert.True(File.Exists(packed)); Assert.Equal(made, t.Picker.File); Assert.Empty(w.Model.ProDemos.Files());
            File.WriteAllText(packed, "damaged"); _ = r.Picker.Open(packed); await Until(() => r.Picker.PartNote.Text.Contains("damaged"), "what is wrong with it"); Assert.Equal(made, r.Picker.File); w.Close();
        });
    }

    /// <summary>What a set measured counts, and not what the page shows at that moment.</summary>
    [Fact]
    public void A_set_is_measured_again_as_it_was()
    {
        File.WriteAllLines(Path.Combine(root, "results.csv"), new[] { "Label,Run,Date,Demo,StartTick,Seconds,OwnResolution,Resolution,Round,Pov,Player,Playback,AvgFps,Low1", "old,1,2026-12-20T10:00:00,premier-mirage.dem,5000,60,False,1280x720,2,other,Player 4,cs2-demo,400,200", "new,1,2026-12-20T11:00:00,premier-mirage.dem,5000,60,False,1280x720,2,other,Player 4,cs2-demo,410,205" });
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); TestPage t = w.Test; t.Demo.IsChecked = true; t.Picker.File = Path.Combine(demos, "mm-nuke.dem"); await Until(() => t.Picker.Match != null, "another demo");
            w.Model.MeasureInTurns(TestKind.Demo, "old", "new"); await Until(() => t.Pending != null, "the comparison"); BenchOptions o = t.Pending!.Options; Assert.Equal(("premier-mirage.dem", 2, 5000, "76561190000000004", false), (Path.GetFileName(o.DemoFile), o.DemoChoice.Round, o.DemoChoice.Start, o.DemoChoice.Player, o.OwnResolution)); Assert.Equal("Set your PC back first", t.Ask.Text); Assert.Equal("", t.Problem.Text); Click(t.GiveUp);
            // the demo that a test measured is remembered, also when another one is open by now
            t.Picker.File = Path.Combine(demos, "mm-nuke.dem"); await Until(() => t.Picker.Match?.Map == "de_nuke", "another demo again"); t.Remember(o, true); LastTest last = w.Model.Settings.Testing; Assert.Equal(("premier-mirage.dem", 2, 5000, "76561190000000004"), (Path.GetFileName(last.File), last.Round, last.Start, last.Player));
            w.Model.AddSensors(TestKind.Demo, "new"); await Until(() => t.HwOnly.IsChecked == true, "the sensor run"); o = t.Chosen; Assert.Equal(("new", true, 2, 5000), (o.Label, o.HwInfoOnly, o.DemoChoice.Round, o.DemoChoice.Start)); t.Label.Text = "something else"; Assert.NotEqual(5000, t.Chosen.DemoChoice.Start);
            File.Move(Path.Combine(demos, "premier-mirage.dem"), Path.Combine(demos, "gone.dem")); w.Model.MeasureInTurns(TestKind.Demo, "old", "new"); await Until(() => t.Problem.Text.Length > 0, "that the demo is gone"); Assert.Contains("premier-mirage.dem", t.Problem.Text); Assert.Null(t.Pending); w.Close();
        });
    }
}
