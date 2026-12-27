using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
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

    static async Task Until(Func<bool> done, string what) { for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what}"); }
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    void Save(FrameworkElement part, string name) => WindowHost.Picture(part, Path.Combine(pictures, name + ".png"));

    [Fact]
    public void A_demo_test_shows_the_own_view_and_the_hardest_moment()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); DemoPicker p = w.Test.Picker; p.File = Path.Combine(demos, "premier-mirage.dem"); await Task.Delay(800); Assert.Null(p.Match); // the demo options are hidden, so nothing is read
            w.Test.Demo.IsChecked = true; w.Test.Dust2.IsChecked = false; await Until(() => p.Match != null, "the demo to be read");
            Assert.Equal("Player 1 (you)", p.Views.Text); Assert.Equal("Found as you: signed in to Steam", p.ViewNote.Text); Assert.StartsWith("5 smokes, 2 fires and 2 HE at once, 21 s into round 9. Score 95", p.PartNote.Text); Assert.Equal(new DemoChoice(), p.Choice); Assert.Equal(9, p.Chosen!.Round.Number); Assert.Equal(10, p.Views.Items.Count);
            await Task.Delay(300); Save((FrameworkElement)w.Content, "1-test-demo");
            p.ChooseRound(5); p.Views.SelectedIndex = 3; Assert.Equal(5, p.Chosen!.Round.Number); Assert.Equal((DemoPart.Utility, 5, p.Player), (p.Choice.Part, p.Choice.Round, p.Choice.Player)); Assert.NotEqual("76561190000000001", p.Player);
            p.Parts.SelectedIndex = 1; Assert.Equal(DemoPart.FullBuy, p.Choice.Part); Assert.Null(p.Chosen); p.File = Path.Combine(demos, "broken.dem"); await Until(() => p.Problem.Length > 0, "the damaged demo"); Assert.Contains("could not be read", p.PartNote.Text); p.File = "nothing.dem"; await Task.Delay(700); Assert.Contains("does not exist", p.PartNote.Text); w.Close();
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
            var d = new DemosDialog(w, model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; d.Show(); await Task.Delay(100); await d.Reading; await Task.Delay(300); Save((FrameworkElement)d.Content, "8-demos");
            string[] order = d.Lines.OrderByDescending(l => l.Peak).Select(l => l.Name).ToArray(); Assert.Equal(new[] { "premier-mirage.dem", "faceit-inferno.dem" }, order.Take(2)); Assert.Equal("broken.dem", order.Last()); Assert.EndsWith("premier-mirage.dem", d.Chosen); Assert.Equal("Player 1", d.Lines[0].You); Assert.Contains("Ancient on", new System.Windows.Documents.TextRange(d.LeetifyText.ContentStart, d.LeetifyText.ContentEnd).Text);
            Assert.Contains("could not be read", d.Lines.Single(l => l.Name == "broken.dem").AtOnce, StringComparison.OrdinalIgnoreCase); Assert.Equal(45, d.Lines.Single(l => l.Name == "mm-nuke.dem").Drop!.Value, 6); d.Close();
            var again = new DemosDialog(w, model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false }; again.Show(); await Task.Delay(400); Assert.Equal(4, again.Lines.Count(l => l.Match != null)); again.Close(); w.Close(); // what was read is remembered
        });
        server.Stop();
    }

    [Fact]
    public void A_video_is_recorded_from_its_own_page()
    {
        string before = File.Exists(Path.Combine(root, "results.csv")) ? File.ReadAllText(Path.Combine(root, "results.csv")) : "";
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); w.NavRecord.IsChecked = true; await Task.Delay(300); RecordPage r = Page(w); Save((FrameworkElement)w.Content, "6-record-empty"); Assert.False(r.Start.IsEnabled);
            r.Picker.File = Path.Combine(demos, "premier-mirage.dem"); await Until(() => r.Picker.Match != null, "the demo to be read"); Assert.True(r.Start.IsEnabled); Assert.Equal(("1280", "720"), (r.Wide.Text, r.High.Text)); Assert.Equal("autoexec.cfg", r.Config.SelectedItem); await Task.Delay(300); Save((FrameworkElement)w.Content, "6-record");
            r.Rounds.SelectedIndex = 4; Assert.Equal(5, r.Picker.Chosen!.Round.Number); r.Picker.Parts.SelectedIndex = 1; Assert.Contains("parts, together", r.Estimate.Text); Assert.Null(r.Rounds.SelectedItem);
            r.Commands.Text = "cl_drawhud 0"; r.Folder.Text = "videos"; Click(r.Start); await r.Recording; Assert.Contains("Choose a folder", r.Problem.Text);
            r.Folder.Text = pc.Folder["videos"]; Click(r.Start); await Until(() => Programs.IsRunning("cs2"), "CS2"); await Task.Delay(300); Save((FrameworkElement)w.Content, "6-record-running"); Assert.True(w.Model.Recording); Assert.False(r.Options.IsEnabled);
            w.NavTest.IsChecked = true; Click(w.Test.Start); await Task.Delay(100); Assert.Contains("video is being recorded", w.Test.Problem.Text); w.NavRecord.IsChecked = true;
            await r.Recording; await Task.Delay(100); Save((FrameworkElement)w.Content, "6-record-done"); Assert.Equal("Your video is ready", r.Status.Text); Assert.True(r.Play.IsVisible); Assert.False(w.Model.Recording); Assert.Contains("exec autoexec\\ncl_drawhud 0", File.ReadAllText(pc.Folder["video.json"]));
            Assert.Equal("cl_drawhud 0", AppSettings.Load(root, out _).Recording?.Text("Commands")); w.Close();
        });
        Assert.Equal(before, File.Exists(Path.Combine(root, "results.csv")) ? File.ReadAllText(Path.Combine(root, "results.csv")) : ""); // it is no test
    }

    static RecordPage Page(MainWindow w) => (RecordPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child;
}
