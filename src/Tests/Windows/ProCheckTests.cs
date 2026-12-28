using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The window confirms the pro demos by itself, says what it found, and never does it beside a test.</summary>
[Collection("Windows")]
public sealed class ProCheckTests : IDisposable
{
    const string Old = "2026-12-13-furia-vs-natus-vincere-m1-mirage-unverified.dem", New = "2026-12-13-furia-vs-natus-vincere-m1-mirage.dem";
    readonly StandIns pc; readonly PretendPandaScore server = new(); readonly string root, pictures, old, now;

    public ProCheckTests()
    {
        pc = new(web: server.Address); server.Pages["/matches"] = ("<title>Matches</title><body>x", null); root = pc.Folder["samples"]; pictures = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES") ?? pc.Folder["pictures"]; Directory.CreateDirectory(root); Directory.CreateDirectory(pc.At.ProDemos); Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Installation.InTests = pc.At;
        server.Answers["/csgo/matches/past?range[scheduled_at]=2026-12-1"] = $"[{ProTests.Match(9, ProTests.Furia, ProTests.Navi, "2026-12-13T09:00:00Z", "finished", 2, 1, 1)}]"; old = ProRecordTests.Demo(pc.At.ProDemos, Old, "FURIA", "NAVI"); now = Path.Combine(pc.At.ProDemos, New); ProRecordTests.Demo(pc.At.ProDemos, "2026-12-13-furia-vs-mouz.dem", "Mix A", "Mix B");
        ResultFile.AddRow(BenchPlan.ResultsFile(root, TestKind.Demo), new Dictionary<string, string> { ["Label"] = "before", ["Run"] = "1", ["Date"] = "2026-12-20 10:00:00", ["Demo"] = Old, ["AvgFps"] = "400", ["Low1"] = "200" }); ResultFile.AddRow(BenchPlan.ResultsFile(root, TestKind.Demo), new Dictionary<string, string> { ["Label"] = "after", ["Run"] = "1", ["Date"] = "2026-12-28 10:00:00", ["Demo"] = New, ["AvgFps"] = "410", ["Low1"] = "210" });
        new AppSettings { Tools = new OwnTools { Demos = true }, OwnToolsOffered = true, PandaScoreKey = Leetify.Hide("good"), Testing = new LastTest { Demo = true, File = old, Round = 3 } }.Save(root);
    }

    public void Dispose() { Installation.InTests = null; server.Dispose(); pc.Dispose(); }

    static async Task Until(Func<bool> done, string what) { for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what}"); }
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static ProPage Page(MainWindow w) => (ProPage)w.Page;
    void Save(MainWindow w, string name) => WindowHost.Picture((FrameworkElement)w.Content, Path.Combine(pictures, name + ".png"));
    static ProPage.DemoLine Line(ProPage p, string name) => p.Demos.Items.Cast<ProPage.DemoLine>().Single(l => l.File.Name == name);

    [Fact]
    public void An_old_demo_is_confirmed_after_the_start_and_everything_follows_its_new_name()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); AppModel m = w.Model; DemoPicker picker = w.Test.Picker; for (int i = 0; i < 200 && picker.Match == null; i++) await Task.Delay(50); Assert.True(picker.Match != null, $"{picker.State}, {picker.Problem}, {picker.Steps}"); Assert.Empty(server.Asked); Assert.Equal(old, w.Test.Picker.File); DemoMatch read = w.Test.Picker.Match!; Assert.Contains("demo", string.Join(" ", Comparison.OtherChanges(m.Table(TestKind.Demo), "before", "after")));
            m.Checks.Start(TimeSpan.Zero); await Until(() => File.Exists(now) && m.Checks.Done.IsCompleted, "the new name"); Assert.False(File.Exists(old)); Assert.Equal((now, now), (m.Settings.Testing.File, w.Test.Picker.File)); Assert.Same(read, w.Test.Picker.Match); Assert.Equal(now, AppSettings.Load(root, out _).Testing.File);
            Assert.Equal(2, m.Table(TestKind.Demo).Rows.Count(r => r["Demo"] == New)); Assert.Empty(Comparison.OtherChanges(m.Table(TestKind.Demo), "before", "after")); Assert.Contains(Old, File.ReadAllText(BenchPlan.ResultsFile(root, TestKind.Demo))); // its results are found, and still say what they said
            w.OpenPro(); ProPage p = Page(w); p.OpenPage = _ => { }; await Until(() => p.Demos.Items.Count == 2, "the list"); p.Demos.SelectedItem = Line(p, New); await Until(() => p.TestIt.Content is "Test round 3", "the rounds"); Assert.Equal(("FURIA vs NAVI", "Mirage 13:9", "Confirmed"), (Line(p, New).Match, Line(p, New).MapScore, Line(p, New).State)); Assert.Equal("Confirmed by PandaScore: FURIA vs NAVI, Mirage, 13:9", p.MatchHead.Text); Assert.StartsWith("PandaScore has this match on 13 Dec 2026", p.MatchNote.Text); Assert.False(p.AskNow.IsVisible); Save(w, "7-pro-confirmed");
            p.Demos.SelectedItem = Line(p, "2026-12-13-furia-vs-mouz.dem"); Assert.StartsWith("Not confirmed: Mix A vs Mix B", p.MatchHead.Text); Assert.Contains("in the demo are Mix A and Mix B", p.MatchNote.Text); Assert.Contains("It is asked about again", p.MatchNote.Text); Assert.Equal("Check now", p.AskNow.Content); DateTime? before = Line(p, "2026-12-13-furia-vs-mouz.dem").Record.LastCheck; Click(p.AskNow); await Until(() => m.Checks.Done.IsCompleted && Line(p, "2026-12-13-furia-vs-mouz.dem").Record.LastCheck > before, "another check");
            await Task.Delay(300); Save(w, "7-pro-not-confirmed"); await WindowHost.TablesFit(w); w.Width = 1000; w.Height = 640; await Task.Delay(300); Save(w, "7-smallest-pro-not-confirmed"); await WindowHost.TablesFit(w); w.Close();
        });
    }

    [Fact]
    public void Without_a_key_the_page_says_so_and_a_new_key_confirms()
    {
        new AppSettings { Tools = new OwnTools { Demos = true }, OwnToolsOffered = true }.Save(root); File.Delete(Path.Combine(pc.At.ProDemos, "2026-12-13-furia-vs-mouz.dem"));
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); w.Model.Checks.Start(TimeSpan.Zero); w.OpenPro(); ProPage p = Page(w); p.OpenPage = _ => { }; await Until(() => p.MatchNote.Text.Contains("there is no PandaScore key"), "the reason"); Assert.Empty(server.Asked); Assert.True(File.Exists(old)); Assert.Equal("Add a key", p.AskNow.Content); Save(w, "7-pro-no-key");
            Click(p.AskNow); Assert.True(p.PandaKey.IsVisible); Click(p.PandaKey.Cancel); /* trying a key and its tables are tested in ProPageTests */ w.Model.Settings.PandaScoreKey = Leetify.Hide("good"); w.Model.Checks.KeysChanged(); await Until(() => p.MatchHead.Text.StartsWith("Confirmed by PandaScore"), "the key to be used"); await Until(() => ((ProPage.DemoLine)p.Demos.SelectedItem).File.Name == New, "the new name in the list"); w.Close();
        });
    }

    /// <summary>This is how the label came into the app: a download with this word in its name, from the web page and with no match.</summary>
    [Fact]
    public void A_download_from_the_page_of_the_match_is_confirmed_and_loses_the_label()
    {
        new AppSettings { Tools = new OwnTools { Demos = true }, OwnToolsOffered = true }.Save(root); foreach (string f in Directory.GetFiles(pc.At.ProDemos)) File.Delete(f); string Download(string name) { string file = Path.Combine(pc.At.Downloads, name); Directory.CreateDirectory(pc.At.Downloads); File.WriteAllText(file, name); return file; }
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); w.OpenPro(); ProPage p = Page(w); ProPage.Awaited From(string page, string title) => new("x", "", _ => true, demo => ProFiles.Name(demo, null), DateTime.UtcNow, new ProOrigin { Page = page, PageTitle = title }); string page = server.Address + "/matches/2399991/furia-vs-natus-vincere-pgl-major-singapore-2026", title = "FURIA vs. Natus Vincere at PGL Major Singapore 2026 | HLTV.org";
            string real = ProRecordTests.Demo(pc.At.ProDemos, "furia-vs-natus-vincere-unverified.dem", "FURIA", "NAVI"); File.Delete(real); await p.Take(Download("FURIA vs Natus Vincere (Unverified).dem"), From(page, title)); await Until(() => File.Exists(Path.Combine(pc.At.ProDemos, "furia-vs-natus-vincere.dem")), "the name without the label"); await Until(() => p.MatchHead.Text == "Confirmed by HLTV: FURIA vs NAVI, Mirage, 13:9", "the state"); Assert.StartsWith("The page of HLTV has this match", p.MatchNote.Text);
            string fake = ProRecordTests.Demo(pc.At.ProDemos, "furia-vs-natus-vincere-final-unverified.dem", "Mix A", "Mix B"); File.Delete(fake); await p.Take(Download("FURIA vs Natus Vincere final (Unverified).dem"), From(page, title)); await Until(() => p.MatchHead.Text.StartsWith("Not confirmed: Mix A vs Mix B"), "the fake"); Assert.True(File.Exists(fake)); Assert.Contains("in the demo are Mix A and Mix B", p.MatchNote.Text); Assert.Empty(server.Asked); w.Close();
        });
    }

    [Fact]
    public void Nothing_is_asked_while_it_has_to_be_quiet()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); AppModel m = w.Model; IDisposable test = m.Quiet(); m.Checks.Start(TimeSpan.Zero); m.Recording = true; await Task.Delay(500); test.Dispose(); test.Dispose(); Assert.True(m.IsQuiet); m.Checks.Soon(); await Task.Delay(300); Assert.Empty(server.Asked); Assert.True(File.Exists(old)); m.Recording = false; await Until(() => File.Exists(now), "the check to go on");
            m.UsePro(new ProChoice { Shown = false }); ProRecordTests.Demo(pc.At.ProDemos, "2026-12-12-a.dem", "FURIA", "MOUZ"); int asked = server.Asked.Count; m.Checks.Soon(); await Task.Delay(300); Assert.Equal(asked, server.Asked.Count); w.Close(); // the page is turned off, so nobody is asked
        });
    }
}
