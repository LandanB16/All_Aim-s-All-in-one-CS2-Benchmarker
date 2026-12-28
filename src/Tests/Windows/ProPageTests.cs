using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The page of professional matches in the real window, with a stand-in for PandaScore. Its answers are made up, except for the names.</summary>
[Collection("Windows")]
public sealed class ProPageTests : IDisposable
{
    static readonly string? Folder = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES");
    readonly StandIns pc; readonly PretendPandaScore server = new(); readonly string root, pictures;

    public ProPageTests()
    {
        pc = new(web: server.Address); foreach (string page in new[] { "/matches", "/events", "/results", "/en" }) server.Pages[page] = ($"<title>Page {page}</title><body>{page} <a id=log href=/login>Sign in</a>", null); root = pc.Folder["samples"]; pictures = Folder ?? pc.Folder["pictures"]; Samples.Make(root); File.Delete(Path.Combine(root, AppSettings.FileName)); Directory.CreateDirectory(pc.At.Downloads); File.Copy(DemoTests.RealMatch, pc.Folder["real.json"]);
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Installation.InTests = pc.At; string Iso(double days) => DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        server.Answers["/tournaments/running"] = $"[{ProTests.Stage(5, 8, "Test League", "Winter Finals", "Group A", Iso(-2), Iso(3))},{ProTests.Stage(6, 11, "Test League", "Online Cup", "Group A", Iso(-2), Iso(3), "online")}]"; server.Answers["/tournaments/upcoming"] = $"[{ProTests.Stage(7, 9, "Test League", "Spring Finals", "Group A", Iso(30), Iso(35))}]";
        server.Answers["/tournaments/past"] = $"[{ProTests.Stage(1, 7, "PGL", "Major Singapore 2026", "Playoffs", "2026-11-24T02:00:00Z", "2026-12-13T14:00:00Z")}]";
        server.Answers["filter[serie_id]=7"] = $"[{ProTests.Match(9, ProTests.Furia, ProTests.Navi, "2026-12-13T09:00:00Z", "finished", 3, 1, 1, 5)},{ProTests.Match(8, ProTests.Navi, ProTests.Vitality, "2026-12-12T09:00:00Z", "finished", 0, 2, 2)}]"; server.Answers["filter[serie_id]=8"] = $"[{ProTests.Match(12, ProTests.Furia, ProTests.Navi, Iso(1), "not_started", 0, 0, 0)}]";
    }

    public void Dispose() { Installation.InTests = null; server.Dispose(); pc.Dispose(); }

    static Task Until(Func<bool> done, string what) => Until(done, () => what);
    static async Task Until(Func<bool> done, Func<string> what) { for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what()}"); }
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    void Save(MainWindow w, string name) => WindowHost.Picture((FrameworkElement)w.Content, Path.Combine(pictures, name + ".png"));
    static ProPage Page(MainWindow w) => (ProPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child;
    static IEnumerable<string> Names(System.Windows.Controls.DataGrid t) => t.Items.Cast<object>().Select(o => o is ProPage.EventLine e ? e.Name : ((ProPage.MatchLine)o).Name);

    [Fact]
    public void From_the_key_to_a_test_of_the_hardest_round()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); w.NavPro.IsChecked = true; await Task.Delay(400); ProPage p = Page(w); var opened = new List<string>(); p.OpenPage = opened.Add; Assert.False(p.PandaKey.IsVisible); await Until(() => p.Web.IsVisible, "the web view to be seen"); Click(p.ChangeKey); await Until(() => p.PandaKey.IsVisible, "the form for the key"); Save(w, "7-pro-key"); Assert.False(p.Web.IsVisible); Assert.Empty(server.Asked); Assert.False(p.GetDemo.IsEnabled); // nothing is asked without a key
            KeyForm k = p.PandaKey; k.Box.Password = "bad"; Click(k.SaveIt); await k.Saving; Assert.Equal("PandaScore does not accept this key. The key was not saved.", k.Note.Text); k.Box.Password = "good"; Click(k.SaveIt); await k.Saving; await p.Asking; Assert.False(k.IsVisible); Assert.DoesNotContain("good", w.Model.Settings.PandaScoreKey);

            Assert.Equal(new[] { "Test League Winter Finals" }, Names(p.Events)); Assert.Equal(new[] { "FURIA vs Natus Vincere" }, Names(p.Matches)); Assert.False(p.GetDemo.IsEnabled); Assert.StartsWith("There is a demo when", p.DemoNote.Text); p.LanOnly.IsChecked = false; Click(p.LanOnly); await p.Asking; Assert.Equal(2, p.Events.Items.Count); p.LanOnly.IsChecked = true; Click(p.LanOnly);
            p.Times.SelectedIndex = 1; await p.Asking; Assert.Equal(new[] { "Test League Spring Finals" }, Names(p.Events)); p.Times.SelectedIndex = 2; await p.Asking; Assert.Equal(new[] { "PGL Major Singapore 2026" }, Names(p.Events)); Assert.Equal(new[] { "FURIA vs Natus Vincere", "Natus Vincere vs Team Vitality" }, Names(p.Matches)); Assert.Equal("Since PGL Major Singapore 2026, the last Major. Source: PandaScore", p.Source.Text);
            p.What.SelectedIndex = 1; await Task.Delay(200); Assert.Equal(("FURIA", "1 - 0", "KSCERATO, yuurih"), (((ProPage.TeamLine)p.Teams.Items[0]).Name, ((ProPage.TeamLine)p.Teams.Items[0]).Matches, ((ProPage.TeamLine)p.Teams.Items[0]).Players)); Save(w, "7-pro-teams"); p.What.SelectedIndex = 0;

            Assert.True(p.GetDemo.IsEnabled); Click(p.GetDemo); Assert.StartsWith("https://duckduckgo.com/?q=site%3Ahltv.org", Assert.Single(opened)); Assert.Equal("waiting", ((ProPage.MatchLine)p.Matches.Items[0]).Demo); ProDemoTests.Rar(Path.Combine(pc.At.Downloads, "something-else.rar"), ("x.dem", "x"));
            Directory.CreateDirectory(pc.At.ProDemos); File.Copy(DemoTests.RealMatch, Path.Combine(pc.At.ProDemos, "2026-12-13-furia-vs-natus-vincere-m1-dust2.json")); /* what the stand-in for the reader answers */ ProDemoTests.Rar(Path.Combine(pc.At.Downloads, "pgl-furia-vs-natus-vincere-bo5.rar"), ("furia-vs-natus-vincere-m1-dust2.dem", "demo"));
            await Until(() => p.TestIt.IsEnabled, "the demo to be found, unpacked and read"); Assert.Equal("on this PC", ((ProPage.MatchLine)p.Matches.Items[0]).Demo); Assert.StartsWith("1 demo is ready.", p.DemoNote.Text); Assert.Single(p.Demos.Items); /* the other download was left alone */ await Until(() => p.MatchNote.Text.Contains("does not say which teams played"), "the check of the new demo"); Assert.StartsWith("Not confirmed: Mirage, ", p.MatchHead.Text);
            DemoMatch m = w.Model.Demos.Known(Path.Combine(pc.At.ProDemos, "2026-12-13-furia-vs-natus-vincere-m1-dust2.dem"))!; int hardest = UtilityScore.Best(UtilityScore.Rate(m, ""), m.TickRate, 60, 3).Round.Number; Assert.Equal($"Test round {hardest}", p.TestIt.Content); Assert.Equal(m.Rounds.Count, p.Rounds.Items.Count); await Task.Delay(300); Save(w, "7-pro"); await WindowHost.TablesFit(w); p.Inside.SelectedIndex = 1; await Task.Delay(200); Assert.Equal(10, p.Players.Items.Count); Save(w, "7-pro-players"); p.Inside.SelectedIndex = 0;
            w.Width = 1000; w.Height = 640; await Task.Delay(300); Save(w, "7-smallest-pro"); await WindowHost.TablesFit(w); w.Width = 1320; w.Height = 880;

            p.Rounds.SelectedItem = p.Rounds.Items.Cast<RoundLine>().First(r => r.Number != hardest); int other = ((RoundLine)p.Rounds.SelectedItem).Number, score = ((RoundLine)p.Rounds.SelectedItem).Score; Click(p.TestIt); await Until(() => w.Test.Picker.Match != null, "the Test page"); Assert.True(w.NavTest.IsChecked); Assert.True(w.Test.Demo.IsChecked); Assert.Equal((other, score), (w.Test.Picker.Chosen!.Round.Number, w.Test.Picker.Chosen.Score));
            w.NavPro.IsChecked = true; await Until(() => p.RecordIt.IsEnabled, "the page again"); Click(p.RecordIt); await Until(() => w.NavRecord.IsChecked == true, "the Record page"); RecordPage r = (RecordPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Until(() => r.Picker.Match != null, "the demo on the Record page"); Assert.Equal(other, r.Picker.Chosen!.Round.Number);
            w.NavPro.IsChecked = true; Click(p.ChangeKey); Click(k.Remove); Assert.Equal("", w.Model.Settings.PandaScoreKey); Assert.False(k.IsVisible); Assert.True(p.Web.IsVisible); Assert.True(p.TestIt.IsEnabled); /* the demos can still be used */ w.Close();
        });
    }

    [Fact]
    public void The_best_players_of_every_region_have_a_button_for_their_last_demo()
    {
        const string Id = "1-0f0e0d0c-1111-2222-3333-444455556666"; string Ranking(string region) => $"{{\"items\":[{string.Join(",", Enumerable.Range(1, 10).Select(i => $"{{\"player_id\":\"{region}-{i}\",\"nickname\":\"{region} player {i}\",\"position\":{i},\"country\":\"de\",\"faceit_elo\":{4000 - i * 10},\"game_skill_level\":10}}"))}]}}";
        server.Answers["/data/v4/games/cs2"] = "{\"regions\":[\"EU\",\"NA\",\"OCE\",\"SA\",\"SEA\"]}"; foreach (string r in new[] { "EU", "NA", "OCE", "SA", "SEA" }) server.Answers[$"/rankings/games/cs2/regions/{r}?"] = Ranking(r);
        server.Answers["/players/EU-2/history"] = $"{{\"items\":[{{\"match_id\":\"1-new\",\"status\":\"finished\",\"finished_at\":1798300000}},{{\"match_id\":\"{Id}\",\"status\":\"finished\",\"finished_at\":1798200000}}]}}"; server.Answers["/matches/1-new"] = "{\"match_id\":\"1-new\",\"faceit_url\":\"https://www.faceit.com/{lang}/cs2/room/1-new\"}"; server.Answers["/players/EU-3/history"] = "{\"items\":[]}";
        server.Answers["/matches/" + Id] = $"{{\"match_id\":\"{Id}\",\"faceit_url\":\"https://www.faceit.com/{{lang}}/cs2/room/{Id}\",\"finished_at\":1798200000,\"demo_url\":[\"https://demos.example/x.dem.zst\"],\"voting\":{{\"map\":{{\"pick\":[\"de_mirage\"]}}}}}}";
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address), faceit: new Faceit(server.Address)); w.NavPro.IsChecked = true; ProPage p = Page(w); var opened = new List<string>(); p.OpenPage = opened.Add; p.Times.SelectedIndex = 3; await Task.Delay(300); FaceitView f = p.Ranking; await Until(() => p.Web.IsVisible, "the web view to be seen"); Click(p.ChangeKey); await Until(() => f.Key.IsVisible, "the form for the key"); Save(w, "7-pro-faceit-key"); Assert.Empty(server.Asked);
            f.Key.Box.Password = "bad"; Click(f.Key.SaveIt); await f.Key.Saving; Assert.StartsWith("FACEIT does not accept this key", f.Key.Note.Text); f.Key.Box.Password = "good"; Click(f.Key.SaveIt); await f.Key.Saving; await f.Asking; Assert.Equal(new[] { "All regions", "Europe", "North America", "Oceania", "South America", "Southeast Asia" }, f.Regions.Items.Cast<FaceitView.RegionLine>().Select(l => l.Name)); Assert.Equal(50, f.Players.Items.Count); await Task.Delay(300); Save(w, "7-pro-faceit"); await WindowHost.TablesFit(w);
            f.Regions.SelectedIndex = 1; Assert.Equal(10, f.Players.Items.Count); f.UpdateLayout(); await Task.Delay(200); Button Of(int i) => Below<Button>(f.Players).Single(b => b.IsVisible && ((b.DataContext as FaceitView.PlayerLine)?.Place ?? 0) == i); Click(Of(3)); await p.Asking; Assert.Equal("EU player 3 has played no match in the last month.", p.DemoNote.Text); Assert.Empty(opened);
            Click(Of(2)); await p.Asking; Assert.Equal($"https://www.faceit.com/en/cs2/room/{Id}", Assert.Single(opened)); Assert.StartsWith("The newest match has no demo yet", p.DemoNote.Text);
            Directory.CreateDirectory(pc.At.ProDemos); File.Copy(DemoTests.RealMatch, Path.Combine(pc.At.ProDemos, "2026-12-25-faceit-eu-player-2-mirage.json")); string file = Path.Combine(pc.At.Downloads, Id + "-1-1.dem.zst"); using (var z = new ZstdSharp.Compressor()) File.WriteAllBytes(file, z.Wrap(System.Text.Encoding.ASCII.GetBytes("demo")).ToArray());
            await Until(() => p.TestIt.IsEnabled, "the demo to be found, unpacked and read"); Assert.Equal("2026-12-25-faceit-eu-player-2-mirage", ((ProPage.DemoLine)p.Demos.Items[0]).Name); Assert.StartsWith("1 demo is ready", p.DemoNote.Text); await Task.Delay(300); Save(w, "7-pro-faceit-demo"); w.Width = 1000; w.Height = 640; await Task.Delay(300); Save(w, "7-smallest-pro-faceit"); await WindowHost.TablesFit(w); w.Close();
        });
    }

    [Fact]
    public void Without_a_key_the_public_pages_are_shown_and_a_demo_is_taken_from_them()
    {
        const string Demo = "furia-vs-navi-m1-dust2.dem"; server.Pages["/results"] = ($"<title>Results</title><body>Results <a id=log href=/login>Sign in</a> <a id=other href='https://example.com/'>x</a> <a id=popup target=_blank href=/events>y</a> <a id=get href='/files/{Demo}'>Demo</a> <a id=bad href='/files/setup.exe'>z</a> <img src='http://ads.example/x.png'><div id=cookie-banner><button onclick=\"document.body.dataset.said='yes'\">Accept all</button><button onclick=\"document.body.dataset.said='no'\">Reject all</button></div>", null); server.Pages["/resolve"] = ("{\"Answer\":[{\"data\":\"0.0.0.0\"}]}", null); server.Pages["/files/" + Demo] = (null, System.Text.Encoding.ASCII.GetBytes("demo")); server.Pages["/files/setup.exe"] = (null, new byte[] { 1 });
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); w.NavPro.IsChecked = true; ProPage p = Page(w); var opened = new List<string>(); p.OpenPage = opened.Add; WebPane web = p.Web; Task Script(string text) => web.Browser!.ExecuteScriptAsync(text); string Source() => web.Browser?.Source ?? "";
            async Task At(string path, string title) => await Until(() => Source().StartsWith(server.Address + path) && web.Browser!.DocumentTitle == title, () => $"{path}, but it is {Source()}"); await At("/matches", "Page /matches"); p.Times.SelectedIndex = 1; await At("/events", "Page /events"); p.Times.SelectedIndex = 2; await At("/results?startDate=2026-11-2", "Results"); Assert.EndsWith("&matchType=Lan", Source()); Click(p.LanOnly); await Task.Delay(100); Assert.Empty(server.Asked);
            await Task.Delay(400); Assert.Equal("\"none\"", await web.Browser!.ExecuteScriptAsync("getComputedStyle(document.getElementById('log')).display")); Assert.Equal("\"yes\"", await web.Browser.ExecuteScriptAsync("document.body.dataset.said")); Assert.True(web.AdsBlocked > 0); string before = Source(); foreach (string id in new[] { "log", "other" }) await Script($"document.getElementById('{id}').click()"); await Script("window.open('https://example.com/')"); await Task.Delay(500); Assert.Equal(before, Source()); Assert.Empty(opened); // it stays on the site, and there is no other window
            using (var s = new MemoryStream()) { await web.Browser.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, s); Assert.True(s.Length > 0); } Save(w, "7-pro-web"); await Script("document.getElementById('bad').click()"); await Until(() => p.DemoNote.Text.StartsWith("setup.exe is no demo"), "the refusal"); Assert.Empty(Directory.GetFiles(pc.At.Downloads));
            Directory.CreateDirectory(pc.At.ProDemos); File.Copy(DemoTests.RealMatch, Path.Combine(pc.At.ProDemos, "furia-vs-navi-m1-dust2.json")); await Script("document.getElementById('get').click()"); await Until(() => p.TestIt.IsEnabled, () => $"the demo to be taken in: {p.DemoNote.Text} | {p.DemoHead.Text} | {string.Join(", ", Directory.GetFiles(pc.At.Downloads).Concat(Directory.GetFiles(pc.At.ProDemos)).Select(Path.GetFileName))}"); Assert.Equal("furia-vs-navi-m1-dust2", ((ProPage.DemoLine)Assert.Single(p.Demos.Items.Cast<object>())).Name); Assert.StartsWith("1 demo is ready", p.DemoNote.Text);
            Click(web.Size); await Task.Delay(100); Save(w, "7-pro-web-large"); Assert.False(p.DemoArea.IsVisible); Click(web.Size); Click(web.Outside); Assert.Equal(before, Assert.Single(opened)); w.NavTest.IsChecked = true; await Until(() => web.Browser == null, "the browser to close when the page is left"); pc.NoCookies = true; w.NavPro.IsChecked = true; await At("/results", "Results"); await Task.Delay(500); Assert.Equal("\"no\"", await web.Browser!.ExecuteScriptAsync("document.body.dataset.said")); p.Times.SelectedIndex = 3; await At("/en", "Page /en"); w.Close();
        });
    }

    [Fact]
    public void Every_part_can_be_turned_off_in_the_settings()
    {
        server.Pages["/resolve"] = ("{\"Answer\":[{\"data\":\"0.0.0.0\"}]}", null); server.Pages["/matches"] = ("<title>Matches</title><body><img src='http://ads.example/x.png'><div id=cookie-banner><button onclick=\"document.body.dataset.said='yes'\">Accept all</button></div>", null);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore(server.Address)); w.NavPro.IsChecked = true; ProPage p = Page(w); await Until(() => p.Web.Browser?.DocumentTitle == "Matches", "the page"); w.NavSettings.IsChecked = true; var s = (SettingsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await Until(() => s.ProShown.IsVisible, "the settings"); s.ProShown.BringIntoView(); await Task.Delay(300); Save(w, "7-pro-settings");
            s.ProAds.IsChecked = s.ProCookies.IsChecked = false; int ads = p.Web.AdsBlocked; w.NavPro.IsChecked = true; await Until(() => p.Web.Browser?.DocumentTitle == "Matches", "the page again"); await Task.Delay(700); Assert.Equal("null", await p.Web.Browser!.ExecuteScriptAsync("document.body.dataset.said || null")); Assert.Equal(ads, p.Web.AdsBlocked);
            s.ProWeb.IsChecked = false; Assert.False(s.ProAds.IsEnabled); await Task.Delay(300); Assert.Null(p.Web.Browser); Assert.False(p.Web.IsVisible); Assert.True(p.PandaKey.IsVisible); s.ProTables.IsChecked = false; await Task.Delay(100); Assert.False(p.PandaKey.IsVisible); Assert.True(p.OffCard.IsVisible); Assert.True(p.AddFile.IsEnabled); Assert.False(p.ChangeKey.IsEnabled); p.Times.SelectedIndex = 3; await Task.Delay(100); Assert.True(p.OffCard.IsVisible); Assert.False(p.Ranking.IsVisible); Save(w, "7-pro-off");
            s.ProShown.IsChecked = false; Assert.False(w.NavPro.IsVisible); Assert.False(s.ProWeb.IsEnabled); s.ProShown.IsChecked = true; Assert.True(w.NavPro.IsVisible); Assert.Empty(server.Asked); w.Close();
        });
    }

    [Theory]
    [InlineData("https://www.hltv.org/matches", true, false)] [InlineData("https://hltv.org/x", true, false)] [InlineData("https://evilhltv.org/x", false, false)] [InlineData("http://www.hltv.org/x", false, false)] [InlineData("https://www.hltv.org/login", true, true)] [InlineData("https://accounts.hltv.org/", true, true)]
    public void The_pages_stay_on_their_site(string address, bool on, bool signIn) => Assert.Equal((on, signIn), (WebPane.At(address, "https://www.hltv.org"), WebPane.IsSignIn(address)));

    static IEnumerable<T> Below<T>(DependencyObject of) where T : DependencyObject { for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(of); i++) { DependencyObject c = System.Windows.Media.VisualTreeHelper.GetChild(of, i); if (c is T t) yield return t; foreach (T deeper in Below<T>(c)) yield return deeper; } }

    [Fact]
    public void A_problem_is_shown_and_the_page_goes_on()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root, pandaScore: new PandaScore("http://127.0.0.1:9")); w.Model.Settings.PandaScoreKey = Leetify.Hide("good"); w.NavPro.IsChecked = true; ProPage p = Page(w); await p.Asking; Assert.StartsWith("PandaScore cannot be reached", p.Source.Text); Assert.True(p.Refresh.IsEnabled);
            string broken = pc.Folder.Write("broken.rar", "x"); await p.Take(broken, null); Assert.Contains("could not be unpacked", p.DemoNote.Text); Assert.True(p.AddFile.IsEnabled); Assert.Equal("No demo yet", p.DemoHead.Text); w.Close();
        });
    }
}
