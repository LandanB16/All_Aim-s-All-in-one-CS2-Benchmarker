using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>
/// Professional CS2: the events with their matches and teams, and the demos of them. Each round of a demo has the same rank as everywhere in the app, and can be
/// tested or recorded from here. Everything only happens while this page can be seen, so nothing of it runs beside a test.
/// </summary>
partial class ProPage : UserControl
{
    internal sealed record EventLine(ProEvent Event)
    {
        public string Name => Event.Name; public DateTime Begin => Event.Begin ?? DateTime.MaxValue; public string Dates => Days(Event.Begin, Event.End);
        public override string ToString() => $"{Name}, {Dates}"; // what a screen reader says
    }
    internal sealed record MatchLine(ProMatch Match, string Demo)
    {
        public DateTime Begin => Match.Begin ?? DateTime.MaxValue; public string When => Match.Begin is DateTime t ? t.ToLocalTime().ToString("d MMM HH:mm", Numbers.Invariant) : "-"; public string Stage => Match.Stage; public string Name => Match.Name;
        public string Score => Match.Running ? $"{Match.Score} live" : Match.Off ? Match.Status : Match.Forfeit ? "forfeit" : Match.Score; public string BestOf => Match.BestOf > 0 ? $"{Match.BestOf}" : "";
        public override string ToString() => $"{Name}, {Stage}, {When}, {Score}, {Demo}";
    }
    internal sealed record TeamLine(ProTeamRecord Record)
    {
        public string Name => Record.Team.Name; public string Matches => $"{Record.Won} - {Record.Lost}"; public int Won => Record.Won * 100 - Record.Lost; public string Maps => $"{Record.MapsWon} - {Record.MapsLost}"; public int MapsWon => Record.MapsWon * 100 - Record.MapsLost;
        public string Players => string.Join(", ", Record.Team.Players); public override string ToString() => $"{Name}, {Matches}, {Players}";
    }
    /// <summary>A demo on this PC. The match is what is in it, and the name of the file only stands there until it was read.</summary>
    internal sealed class DemoLine : INotifyPropertyChanged
    {
        readonly string head; ProRecord record;
        public DemoLine(FileInfo file, string map, ProRecord record) { File = file; head = map; this.record = record; }
        public FileInfo File { get; }
        public ProRecord Record { get => record; set { if (record.Equals(value)) return; record = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("")); } }
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Name => Path.GetFileNameWithoutExtension(File.Name); public string Match => Record.Teams.Length > 0 ? Record.Teams : Name; public string MapName => DemoMatch.MapName(Record.Map.Length > 0 ? Record.Map : head); public string MapScore => Record.Map.Length > 0 ? $"{MapName} {Record.ScoreA}:{Record.ScoreB}" : MapName;
        public string State => Record.State switch { MatchState.Confirmed => "Confirmed", MatchState.Checking => "Checking", _ => "Not confirmed" };
        public string About => $"{(Record.Title.Length > 0 ? Record.Title + "\n" : "")}{File.Name}"; public string AboutState => Head(Record) + "\n" + Record.Reason; public override string ToString() => $"{Match}, {MapScore}, {State}, {File.Name}"; // what a screen reader says
    }
    internal sealed record PlayerLine(ProPlayer Player)
    {
        public string Name => Player.Name; public int Kills => Player.Kills; public int Deaths => Player.Deaths; public double Ratio => Player.Ratio; public double PerRound => Player.PerRound; public double Survived => Player.Survived; public int Rounds => Player.Rounds;
    }

    readonly AppModel model; readonly DispatcherTimer look = new() { Interval = TimeSpan.FromSeconds(2) };
    /// <summary>A demo that the user is downloading in the browser.</summary>
    /// <param name="Fits">Whether a file with this name is it.</param>
    /// <param name="Name">The new name of a demo in it.</param>
    /// <param name="From">What the app knows about the place it comes from.</param>
    internal sealed record Awaited(string Id, string Title, Func<string, bool> Fits, Func<string, string> Name, DateTime Since, ProOrigin? From = null);
    readonly List<Awaited> wanted = new(); readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
    List<ProEvent> events = new(); List<ProMatch> matches = new(); DemoMatch? read; List<UtilityScore> scores = new(); RoundRanking? ranking, shownRanking; RoundRecipe? now; CancellationTokenSource? asking, reading, taking; bool filling, loaded; string trouble = "", taken = ""; int turn; (string File, Awaited? For)? unfinished; KeyForm key = null!; WebPane web = null!; bool large;

    /// <summary>Done when nothing is asked, read or taken in any more. For the tests.</summary>
    internal Task Asking { get; private set; } = Task.CompletedTask; internal Task Reading { get; private set; } = Task.CompletedTask; internal Task Taking { get; private set; } = Task.CompletedTask;
    internal KeyForm PandaKey => key; internal WebPane Web => web;
    /// <summary>Opens a page in the browser. The tests only look at the address.</summary>
    internal Action<string> OpenPage { get; set; }

    public ProPage(AppModel model)
    {
        this.model = model; OpenPage = address => Links.Open(address, model); InitializeComponent(); Theme.Help.AddTo(this); Prepare(); Connect(); ConnectWeb(); filling = true; Times.SelectedIndex = What.SelectedIndex = Inside.SelectedIndex = 0; filling = false;
        Times.SelectionChanged += delegate { if (!filling) { ShowArea(); ShowOther(); } }; LanOnly.Click += delegate { ShowArea(); ShowOther(); }; Events.SelectionChanged += delegate { if (!filling) Asking = LoadMatches(); };
        What.SelectionChanged += delegate { ShowOne(Matches, Teams, What.SelectedIndex == 0); }; Inside.SelectionChanged += delegate { ShowOne(Rounds, Players, Inside.SelectedIndex == 0); };
        Matches.SelectionChanged += delegate { if (!filling) { taken = ""; ChooseDemoOfMatch(); ShowDemoState(); } }; Demos.SelectionChanged += delegate { if (!filling) StartReading(); }; Rounds.SelectionChanged += delegate { if (!filling) ShowRound(); };
        Refresh.Click += delegate { if (OnWeb) { web.Home(); return; } if (OnFaceit) { Ranking.Refresh(); return; } model.PandaScore.Forget(); Asking = LoadEvents(); }; GetDemo.Click += delegate { if (!OnFaceit) AskForDemo(); else if (Ranking.Chosen is FaceitPlayer p) Asking = AskForDemo(p); }; AddFile.Click += delegate { ChooseFile(); }; TestIt.Click += delegate { Use(false); }; RecordIt.Click += delegate { Use(true); };
        ChangeKey.Click += delegate { (OnFaceit ? Ranking.Key : key).Change(); };
        look.Tick += delegate { LookForDownloads(); }; IsVisibleChanged += delegate { if (IsVisible) Resume(); else Rest(); }; model.ProChanged += delegate { web.Stop(); key.Again(); Ranking.Key.Again(); Ranking.Again(); ShowArea(); }; ConnectChecks(); model.ToolsChanged += delegate { read = null; if (IsVisible) StartReading(); }; ShowArea(); ShowOther();
    }

    void ShowOther() { ShowEvents(); Asking = LoadMatches(); }

    void Prepare()
    {
        foreach (DataGrid t in new[] { Events, Matches, Teams, Demos, Players }) Tables.Choices(t); RoundLine.Prepare(Rounds); RoundLine.SetView(Rounds, false);
        foreach (DataGridColumn c in new[] { Tables.Column("Event", nameof(EventLine.Name), first: true, tip: true), Tables.Column("Dates", nameof(EventLine.Dates), 128, sort: nameof(EventLine.Begin)) }) Events.Columns.Add(c);
        DataGridColumn stage = Tables.Column("Stage", nameof(MatchLine.Stage), 120, tip: true), best = Tables.Hint(Tables.Column("Best of", nameof(MatchLine.BestOf), 70, true), "How many maps are played at most");
        foreach (DataGridColumn c in new[] { Tables.Hint(Tables.Column("Time", nameof(MatchLine.When), 128, sort: nameof(MatchLine.Begin), first: true), "In the time zone of this PC"), Tables.Column("Match", nameof(MatchLine.Name), tip: true), Tables.Column("Score", nameof(MatchLine.Score), 86), best, stage, Tables.Column("Demo", nameof(MatchLine.Demo), 96) }) Matches.Columns.Add(c);
        Tables.OnWidth(Matches, wide => { stage.Visibility = wide > 640 ? Visibility.Visible : Visibility.Collapsed; best.Visibility = wide > 560 ? Visibility.Visible : Visibility.Collapsed; });
        DataGridColumn players = Tables.Column("Players", nameof(TeamLine.Players), tip: true); players.Width = new DataGridLength(2, DataGridLengthUnitType.Star);
        foreach (DataGridColumn c in new[] { Tables.Column("Team", nameof(TeamLine.Name), first: true, tip: true), Tables.Hint(Tables.Column("Matches", nameof(TeamLine.Matches), 86, sort: nameof(TeamLine.Won)), "Won and lost at this event"), Tables.Hint(Tables.Column("Maps", nameof(TeamLine.Maps), 78, sort: nameof(TeamLine.MapsWon)), "Won and lost at this event"), players }) Teams.Columns.Add(c);
        DataGridColumn map = Tables.Column("Map", nameof(DemoLine.MapScore), 112);
        foreach (DataGridColumn c in new[] { Tables.Column("Demo", nameof(DemoLine.Match), first: true, tip: true, tipOf: nameof(DemoLine.About)), map, Tables.Hint(Tables.Column("Match", nameof(DemoLine.State), 118, tip: true, tipOf: nameof(DemoLine.AboutState)), "Whether a source has confirmed that this is a real match") }) Demos.Columns.Add(c); Tables.OnWidth(Demos, wide => map.Visibility = wide > 430 ? Visibility.Visible : Visibility.Collapsed);
        foreach (DataGridColumn c in new[] { Tables.Column("Player", nameof(PlayerLine.Name), first: true, tip: true), Tables.Column("Kills", nameof(PlayerLine.Kills), 66, true), Tables.Column("Deaths", nameof(PlayerLine.Deaths), 74, true), Tables.Hint(Tables.Column("K/D", nameof(PlayerLine.Ratio), 66, true, format: "0.00"), "Kills for each death"), Tables.Hint(Tables.Column("Per round", nameof(PlayerLine.PerRound), 92, true, format: "0.00"), "Kills in each round"), Tables.Hint(Tables.Column("Survived", nameof(PlayerLine.Survived), 86, true, format: "0'%'"), "Rounds in which the player lived to the end") }) Players.Columns.Add(c);
    }

    static void ShowOne(UIElement first, UIElement second, bool one) { first.Visibility = one ? Visibility.Visible : Visibility.Collapsed; second.Visibility = one ? Visibility.Collapsed : Visibility.Visible; }

    /// <summary>Such as "24 Nov - 13 Dec".</summary>
    static string Days(DateTime? from, DateTime? to)
    {
        static string Day(DateTime t) => t.ToLocalTime().ToString("d MMM", Numbers.Invariant); if (from == null && to == null) return "-"; if (from == null || to == null) return from == null ? $"until {Day(to!.Value)}" : $"from {Day(from.Value)}"; string a = Day(from.Value), b = Day(to.Value); return a == b ? a : $"{a} - {b}";
    }

    // ---------- while the page can be seen ----------

    void Resume()
    {
        if (!loaded && !key.Needed) Asking = LoadEvents(); if (OnFaceit) Ranking.Load(); FillDemos((Demos.SelectedItem as DemoLine)?.File.FullName); StartReading();
        if (unfinished is var (file, of)) { unfinished = null; Taking = Take(file, of); } if (wanted.Count > 0) look.Start();
    }

    /// <summary>What was not finished goes on when the page is seen again.</summary>
    void Rest() { look.Stop(); reading?.Cancel(); taking?.Cancel(); }

    // ---------- the keys ----------

    void Connect()
    {
        KeyHost.Child = key = new KeyForm("PandaScore", "Connect PandaScore to see events", "Events, teams and results come from PandaScore. Its free plan is enough and asks for no credit card. Make an account, copy your access token and paste it here. It is encrypted on this PC. Do not give it to anybody else.",
            () => model.Settings.Pro.Tables ? model.Settings.PandaScoreKey : "", hidden =>
            {
                asking?.Cancel(); turn++; model.Settings.PandaScoreKey = hidden; model.SaveSettings(); if (hidden.Length > 0) return; model.PandaScore.Forget(); loaded = false; events = new(); matches = new(); ShowOther();
            }, k => model.PandaScore.Events(k, ProMajor.Last(DateTime.UtcNow).Begin, CancellationToken.None), () => OpenPage(PandaScore.KeyPage));
        key.Changed += delegate { ShowArea(); if (!key.Needed) Asking = LoadEvents(); }; Ranking.Connect(model, address => OpenPage(address)); Ranking.Wanted += p => { if (taking == null) Asking = AskForDemo(p); }; Ranking.Changed += delegate { if (OnFaceit) { taken = ""; ShowArea(); } };
    }

    /// <summary>The ranking of FACEIT is shown, and not the events.</summary>
    bool OnFaceit => Times.SelectedIndex == 3;
    KeyForm KeyNow => OnFaceit ? Ranking.Key : key;
    /// <summary>Without a key there are the public pages.</summary>
    bool OnWeb => model.Settings.Pro.Web && KeyNow.Key.Length == 0 && !KeyNow.Open;
    /// <summary>The user wants neither the pages nor the tables.</summary>
    bool Off => !model.Settings.Pro.Web && !model.Settings.Pro.Tables;

    WebPane.Place PlaceNow()
    {
        string hltv = model.At.Hltv, faceit = model.At.FaceitSite, saved = model.Settings.FaceitPage; if (OnFaceit) return new("faceit", WebPane.At(saved, faceit) ? saved : faceit + "/en", faceit); string Day(DateTime t) => t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (ProTime)Times.SelectedIndex switch { ProTime.Now => new("now", hltv + "/matches", hltv), ProTime.Upcoming => new("upcoming", hltv + "/events", hltv), _ => new(LanOnly.IsChecked == true ? "lan" : "over", $"{hltv}/results?startDate={Day(ProMajor.Last(DateTime.UtcNow).Begin)}&endDate={Day(DateTime.UtcNow)}{(LanOnly.IsChecked == true ? "&matchType=Lan" : "")}", hltv) };
    }

    void ConnectWeb()
    {
        WebHost.Child = web = new WebPane(model.At.WebData, model.ProDemos.DownloadFolder, new AdFilter(model.At.AdDns), model.At.CookiesBlocked, () => model.Settings.Pro); web.Leaving += address => { OpenPage(address); if (ProFiles.OfPage(address) is not { } fits) return; wanted.RemoveAll(w => w.Id == address); wanted.Add(new(address, "", fits, demo => NewName(demo, demo), DateTime.UtcNow, new ProOrigin { Page = address })); look.Start(); Say("Download the demo in your browser. When it is done, it is unpacked and shown here."); }; web.Said += (text, problem) => { taken = ""; Say(text, problem); }; web.Size.Click += delegate { large = !large; ShowArea(); };
        web.Moved += (p, address) => { if (p.Id == "faceit" && model.Settings.FaceitPage != address) { model.Settings.FaceitPage = address; model.SaveSettings(); } };
        web.Downloaded += file => { string name = Path.GetFileName(file); Taking = TakeNext(file, new(file, name, _ => true, demo => NewName(name, demo), DateTime.UtcNow, new ProOrigin { Page = web.From.Address, PageTitle = web.From.Title })); };
    }

    /// <summary>FACEIT names a demo only after the number of its match, so it gets the day and the beginning of that.</summary>
    static string NewName(string download, string demo) => Regex.Match(download, "^1-([0-9a-f]{8})-", RegexOptions.IgnoreCase) is { Success: true } m ? $"{DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-faceit-{m.Groups[1].Value}.dem" : ProFiles.Name(demo, null);

    async Task TakeNext(string file, Awaited of) { while (taking != null) await Task.Delay(200); await Take(file, of); }

    void ShowArea()
    {
        bool ask = KeyNow.Needed, onWeb = OnWeb, off = Off; if (!onWeb) large = false; Ranking.Visibility = OnFaceit && !onWeb && !off ? Visibility.Visible : Visibility.Collapsed; KeyHost.Visibility = !OnFaceit && ask && !onWeb && !off ? Visibility.Visible : Visibility.Collapsed; EventsArea.Visibility = !OnFaceit && !ask ? Visibility.Visible : Visibility.Collapsed;
        Above.Height = new GridLength(onWeb ? 1.5 : 1, GridUnitType.Star); Between.Height = new GridLength(large ? 0 : 14); Below.MinHeight = large ? 0 : 290; /* in a low window the web page gives way, because the buttons of a demo have to stay */ Below.Height = large ? new GridLength(0) : new GridLength(1.1, GridUnitType.Star); DemoArea.Visibility = large ? Visibility.Collapsed : Visibility.Visible; web.Size.Content = large ? "Smaller" : "Larger"; Refresh.Content = onWeb ? "Home" : "Refresh"; if (onWeb) web.Show(PlaceNow()); WebHost.Visibility = onWeb ? Visibility.Visible : Visibility.Collapsed;
        Refresh.IsEnabled = onWeb || !ask; ChangeKey.IsEnabled = model.Settings.Pro.Tables && (onWeb || !ask); OffCard.Visibility = off ? Visibility.Visible : Visibility.Collapsed; LanOnly.IsEnabled = !OnFaceit && !ask || onWeb && Times.SelectedIndex == 2; if (OnFaceit && IsVisible) Ranking.Load(); ShowDemoState();
    }

    // ---------- events, matches and teams ----------

    ProMajor Major => ProMajor.Last(DateTime.UtcNow, events);
    ProEvent? Event => (Events.SelectedItem as EventLine)?.Event;
    ProMatch? Match => (Matches.SelectedItem as MatchLine)?.Match;

    async Task LoadEvents()
    {
        if (key.Key.Length == 0) return; asking?.Cancel(); var stop = asking = new CancellationTokenSource(); Refresh.IsEnabled = false; trouble = ""; Look.Tell(Source, "Asking PandaScore ...");
        try { List<ProEvent> all = await model.PandaScore.Events(key.Key, Major.Begin, stop.Token); if (stop.IsCancellationRequested) return; events = all; loaded = true; if (Of(ProTime.Now).Count == 0 && Times.SelectedIndex == 0) { filling = true; Times.SelectedIndex = 2; filling = false; } } // between two events the last ones are of more use than an empty list
        catch (OperationCanceledException) { return; }
        catch (InvalidOperationException e) { if (stop.IsCancellationRequested) return; trouble = $"{e.Message}."; }
        ShowArea(); ShowEvents(); await LoadMatches();
    }

    List<ProEvent> Of(ProTime time)
    {
        IEnumerable<ProEvent> all = events.Where(e => e.When(DateTime.UtcNow) == time && (LanOnly.IsChecked != true || e.Lan)); return (time == ProTime.Upcoming ? all.OrderBy(e => e.Begin ?? DateTime.MaxValue) : all.OrderByDescending(e => e.End ?? DateTime.MaxValue)).ThenBy(e => e.Name).ToList();
    }

    void ShowEvents()
    {
        if (OnFaceit) return;
        long? before = Event?.Id; List<EventLine> lines = Of((ProTime)Times.SelectedIndex).Select(e => new EventLine(e)).ToList(); filling = true; Tables.Refill(Events, lines); Events.SelectedItem = lines.FirstOrDefault(l => l.Event.Id == before) ?? lines.FirstOrDefault(); filling = false;
        string kind = LanOnly.IsChecked == true ? "LAN events" : "events", none = (ProTime)Times.SelectedIndex switch { ProTime.Now => $"No {kind} are running now. ", ProTime.Upcoming => $"No {kind} are announced. ", _ => "" };
        Source.Foreground = Look.Brush(trouble.Length > 0 ? "Alert" : "Muted"); Look.Tell(Source, trouble.Length > 0 ? trouble : !loaded ? "" : $"{(lines.Count == 0 ? none : "")}{((ProTime)Times.SelectedIndex == ProTime.Over ? $"Since {Major.Name}, the last Major. " : "")}Source: PandaScore");
    }

    async Task LoadMatches()
    {
        int now = ++turn; ProEvent? e = Event; long? before = Match?.Id; if (e == null) { matches = new(); EventName.Text = loaded ? "No event" : ""; EventNote.Text = ""; ShowMatches(null); return; }
        EventName.Text = e.Name; string about = string.Join(", ", new[] { Days(e.Begin, e.End), e.Country, e.Lan ? "LAN" : "online", e.Prize }.Where(t => t.Length > 0)); EventNote.Text = about; matches = new(); ShowMatches(null);
        try { List<ProMatch> all = await model.PandaScore.Matches(key.Key, e.Id, CancellationToken.None); if (now != turn) return; matches = all; ShowMatches(before); }
        catch (InvalidOperationException problem) { if (now == turn) Look.Tell(EventNote, $"{problem.Message}."); }
    }

    /// <summary>The next matches come first for an event that is not over, else the last ones.</summary>
    void ShowMatches(long? choose)
    {
        ProEvent? e = Event; long? before = choose ?? Match?.Id; HashSet<string> files = new(model.ProDemos.Files().Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        string Demo(ProMatch m) => files.Any(f => ProFiles.Belongs(f, m)) ? "on this PC" : wanted.Any(w => w.Id == IdOf(m)) ? "waiting" : m.Played ? "on HLTV" : "";
        IEnumerable<ProMatch> order = matches.Where(m => m.Running).Concat((e?.When(DateTime.UtcNow) == ProTime.Over ? matches.OrderByDescending(m => m.Begin) : matches.Where(m => !m.Finished && !m.Off).OrderBy(m => m.Begin ?? DateTime.MaxValue).Concat(matches.Where(m => m.Finished || m.Off).OrderByDescending(m => m.Begin))).Where(m => !m.Running));
        List<MatchLine> lines = order.Select(m => new MatchLine(m, Demo(m))).ToList(); filling = true; Tables.Refill(Matches, lines); Matches.SelectedItem = lines.FirstOrDefault(l => l.Match.Id == before) ?? lines.FirstOrDefault(l => l.Match.Played) ?? lines.FirstOrDefault(); filling = false;
        Tables.Refill(Teams, e == null ? new List<TeamLine>() : e.Records(matches).Select(r => new TeamLine(r)).ToList()); ShowDemoState();
    }

    // ---------- getting a demo ----------

    static string IdOf(ProMatch m) => $"PandaScore {m.Id}";
    static string IdOf(FaceitPlayer p) => $"FACEIT {p.Id}";
    static Awaited For(ProMatch m) => new(IdOf(m), m.Name, file => ProFiles.Fits(file, m), demo => ProFiles.Name(demo, m), DateTime.UtcNow, new ProOrigin { Match = m });

    void ShowDemoState()
    {
        if (web.Loading) return; ProMatch? m = OnFaceit || key.Needed ? null : Match; FaceitPlayer? p = OnFaceit ? Ranking.Chosen : null; bool can = m is { Played: true } || p != null, waits = wanted.Any(w => m != null && w.Id == IdOf(m) || p != null && w.Id == IdOf(p)), busy = taking != null;
        GetDemo.Visibility = OnWeb || Off ? Visibility.Collapsed : Visibility.Visible; GetDemo.IsEnabled = can && !busy; AddFile.IsEnabled = !busy; GetDemo.Content = waits ? "Open it again" : p != null ? "Get latest demo" : "Get the demo"; if (busy) return; // it says itself how far it is
        Say(taken.Length > 0 ? taken : p != null ? waits ? $"Press \"Watch demo\" on the page of the match. You may have to sign in to FACEIT. When the download is done, it is unpacked and shown here." : $"{p.Name}: FACEIT does not let programs download demos. So the page of the last match opens in your browser, and the rest is done here."
            : waits ? $"Open the page of {m!.Name} on HLTV and press its demo button. When the download is done, it is unpacked and shown here." : m is { Played: true } ? $"{m.Name}: HLTV has the demo, but only lets people download it, not programs. So your browser opens, and the rest is done here." : m != null ? "There is a demo when this match is over." : OnWeb ? OnFaceit ? "Open the ranking on FACEIT, then a player and the last match. Press \"Watch demo\" there, and the demo comes here by itself. If FACEIT wants you to sign in, use \"Open in browser\" on that page." : "Open a match that is over and press its demo download. The demo comes here by itself." : "Demos that you download yourself can be added here.");
    }

    void Say(string text, bool problem = false) { DemoNote.Foreground = Look.Brush(problem ? "Alert" : "Muted"); Look.Tell(DemoNote, text); }

    void AskForDemo()
    {
        if (Match is not { Played: true } m) return; taken = ""; if (wanted.All(w => w.Id != IdOf(m))) wanted.Add(For(m)); OpenPage(ProFiles.SearchPage(m, Event?.Name ?? "")); look.Start(); ShowMatches(m.Id);
    }

    /// <summary>Looks for the last match of a player that has a demo, and opens its page.</summary>
    async Task AskForDemo(FaceitPlayer p)
    {
        taken = ""; GetDemo.IsEnabled = false; Say($"Looking for the last match of {p.Name} ..."); FaceitMatch? match; int without;
        try { (match, without) = await model.Faceit.Latest(Ranking.Key.Key, p.Id, CancellationToken.None); } catch (InvalidOperationException e) { ShowDemoState(); Say($"{e.Message}.", true); return; }
        if (!OnFaceit || Ranking.Chosen?.Id != p.Id) return; // something else was chosen meanwhile
        if (match == null) { ShowDemoState(); Say(without > 0 ? $"FACEIT has no demo of the last matches of {p.Name} yet. Try it later, or take another player." : $"{p.Name} has played no match in the last month.", true); return; }
        wanted.RemoveAll(w => w.Id == IdOf(p)); wanted.Add(new(IdOf(p), p.Name, match.Fits, _ => match.FileName(p.Name), DateTime.UtcNow, new ProOrigin { Page = match.Page })); look.Start(); OpenPage(match.Page); ShowDemoState(); if (without > 0) Say($"The newest match has no demo yet, so an older one was opened. {DemoNote.Text}");
    }

    void ChooseFile()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = DemoPicker.Filter }; if (d.ShowDialog(Window.GetWindow(this)) == true) TakeIn(d.FileName);
    }

    /// <summary>A file that the user gave. When it has the names of a match that is shown, it belongs to it.</summary>
    internal void TakeIn(string file)
    {
        string name = Path.GetFileName(file); Taking = Take(file, wanted.FirstOrDefault(w => w.Fits(name)) ?? (matches.FirstOrDefault(m => m.Played && ProFiles.Fits(name, m)) is ProMatch match ? For(match) : null));
    }

    /// <summary>Only a file with the names of both teams, or the number of the match, is taken by itself, because the user can download other things too.</summary>
    internal void LookForDownloads()
    {
        if (taking != null || model.Recording) return; if (wanted.Count == 0) { look.Stop(); return; }
        foreach (FileInfo f in model.ProDemos.Fresh(wanted.Min(w => w.Since)).Where(f => !seen.Contains(f.FullName)))
        {
            Awaited? of = wanted.FirstOrDefault(w => (f.CreationTimeUtc >= w.Since || f.LastWriteTimeUtc >= w.Since) && w.Fits(f.Name)); if (of == null) continue; Taking = Take(f.FullName, of); return;
        }
    }

    internal async Task Take(string file, Awaited? of)
    {
        if (taking != null) return; using var stop = new CancellationTokenSource(); taking = stop; ShowDemoState(); Say($"Unpacking {Path.GetFileName(file)} ..."); string problem = ""; List<string> made = new(); bool stopped = false;
        try { made = await Task.Run(() => of == null ? model.ProDemos.Import(file, null, stop.Token) : model.ProDemos.ImportAs(file, of.Name, stop.Token)); }
        catch (OperationCanceledException) { stopped = true; }
        catch (InvalidOperationException e) { problem = $"{e.Message}."; }
        taking = null; if (stopped) { unfinished = (file, of); if (IsVisible) Resume(); return; } // the page can already be seen again
        seen.Add(file); if (problem.Length > 0) { ShowMatches(null); Say(problem, true); return; } if (of != null) wanted.RemoveAll(w => w.Id == of.Id);
        taken = $"{(made.Count == 1 ? "1 demo is" : $"{made.Count} demos are")} ready. The downloaded file is still in its folder, and you can delete it."; model.ProRecords.Came(made, (of?.From ?? new ProOrigin()) with { Download = Path.GetFileName(file) }); FillDemos(made[0]); ShowMatches(null); StartReading(); model.Checks.Soon();
    }

    // ---------- the demos on this PC ----------

    void FillDemos(string? choose)
    {
        List<FileInfo> files = model.ProDemos.Files(); if (files.Count == Demos.Items.Count && files.Zip(Demos.Items.OfType<DemoLine>(), (f, l) => f.FullName == l.File.FullName && f.Length == l.File.Length).All(same => same) && (choose == null || (Demos.SelectedItem as DemoLine)?.File.FullName == choose)) { foreach (DemoLine l in Demos.Items) l.Record = model.ProRecords.Of(l.File); ShowRecord(); return; }
        List<DemoLine> lines = files.Select(f => new DemoLine(f, DemoLibrary.MapOf(f.FullName), model.ProRecords.Of(f))).ToList(); filling = true; Tables.Refill(Demos, lines); Demos.SelectedItem = lines.FirstOrDefault(l => l.File.FullName.Equals(choose, StringComparison.OrdinalIgnoreCase)) ?? lines.FirstOrDefault(); filling = false; if (Demos.SelectedItem is object chosen) Demos.ScrollIntoView(chosen); ShowRecord();
    }

    // ---------- whether they are real matches ----------

    void ConnectChecks()
    {
        model.Checks.Changed += delegate { if (IsVisible) FillDemos((Demos.SelectedItem as DemoLine)?.File.FullName); }; // the others can have another name now
        Demos.SelectionChanged += delegate { ShowRecord(); }; key.Changed += delegate { model.Checks.KeysChanged(); }; Ranking.Key.Changed += delegate { model.Checks.KeysChanged(); }; model.ProChanged += delegate { model.Checks.KeysChanged(); };
        model.DemoMoved += (from, to) => { if (IsVisible && Demos.SelectedItem is DemoLine l && l.File.FullName.Equals(from, StringComparison.OrdinalIgnoreCase)) { FillDemos(to); StartReading(); } };
        AskNow.Click += delegate
        {
            if (Demos.SelectedItem is not DemoLine l) return; if (l.Record.Needs.Length == 0) { model.Checks.Ask(l.File.FullName); return; }
            bool faceit = l.Record.Needs == ProRecords.FaceitName; if (faceit != OnFaceit) Times.SelectedIndex = faceit ? 3 : 0; large = false; KeyNow.Change(); // the form to enter it
        };
    }

    static string Head(ProRecord r) => r.State switch { MatchState.Confirmed => $"Confirmed by {r.Source}", MatchState.Checking => "Checking now", _ => "Not confirmed" };

    /// <summary>The match of the chosen demo, who confirmed it or why nobody did, and when it is asked about again.</summary>
    void ShowRecord()
    {
        MatchRow.Visibility = Demos.SelectedItem is DemoLine ? Visibility.Visible : Visibility.Collapsed; if (Demos.SelectedItem is not DemoLine l) return; ProRecord r = l.Record; string title = r.Title.Length > 0 ? r.Title : l.Name; bool open = r.State == MatchState.NotConfirmed;
        MatchHead.Text = $"{Head(r)}: {title}"; MatchHead.ToolTip = l.About; string next = open && r.NextCheck is DateTime t && model.Settings.Pro.Shown ? $" It is asked about again {When(t)}." : r.NameIsOld ? " Its file is open, so it gets its new name later." : "";
        Look.Tell(MatchNote, r.State == MatchState.Checking ? "The demo is read, and the sources are asked." : r.Reason + next); AskNow.Visibility = open ? Visibility.Visible : Visibility.Collapsed; AskNow.Content = r.Needs.Length > 0 ? "Add a key" : "Check now"; AskNow.IsEnabled = r.Needs.Length == 0 || model.Settings.Pro.Tables; AskNow.ToolTip = r.Needs.Length > 0 ? $"Opens the form for your {r.Needs} key" : "Asks the sources about this demo again";
    }

    static string When(DateTime utc) { DateTime t = utc.ToLocalTime(); return t <= DateTime.Now ? "soon" : t.Date == DateTime.Now.Date ? $"today at {t.ToString("HH:mm", Numbers.Invariant)}" : t.ToString("'on' d MMM 'at' HH:mm", Numbers.Invariant); }

    void ChooseDemoOfMatch() { if (Match is ProMatch m && !(Demos.SelectedItem is DemoLine now && ProFiles.Belongs(now.File.Name, m)) && Demos.Items.OfType<DemoLine>().Where(l => ProFiles.Belongs(l.File.Name, m)).OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is DemoLine first) { Demos.SelectedItem = first; Demos.ScrollIntoView(first); } }

    void StartReading() { if (IsVisible) Reading = Read(Demos.SelectedItem as DemoLine); }

    async Task Read(DemoLine? line)
    {
        reading?.Cancel(); using var stop = new CancellationTokenSource(); reading = stop; OwnTools tools = model.Settings.Tools; string file = line?.File.FullName ?? "";
        try
        {
            if (line == null) { ShowDemo(null, "No demo yet"); return; }
            (DemoMatch? known, RoundRanking? before, RoundRecipe? pc) = await Task.Run(() => (model.Demos.Known(file), RoundRanking.Load(model.Root, file, ""), EngineChecks.RecipeNow(model.Root))); if (stop.IsCancellationRequested) return; ranking = before; now = pc; if (known != null) { ShowDemo(known, ""); return; } // the list of what is known can be long
            if (!model.Demos.CanRead(tools)) { ShowDemo(null, $"{tools.DemoProgram} is needed to read demos"); return; }
            ShowDemo(null, "Reading the demo ..."); DemoMatch match = await Task.Run(() => model.Demos.Read(file, tools, stop.Token)); if (!stop.IsCancellationRequested) ShowDemo(match, "");
        }
        catch (OperationCanceledException) { } // another demo was chosen, or the page was left
        catch (Exception e) when (!stop.IsCancellationRequested) { ShowDemo(null, DemoPicker.Why(e, tools)); }
        catch (Exception) { } // nobody waits for this demo any more
        finally { if (reading == stop) reading = null; }
    }

    /// <summary>The rounds have the rank that the Test page shows for them when nobody is chosen there.</summary>
    void ShowDemo(DemoMatch? match, string note)
    {
        if (match != null && match == read && ranking?.Measured == shownRanking?.Measured) { ShowRound(); return; } read = match; shownRanking = ranking; scores = match == null ? new() : UtilityScore.Rate(match, ""); UtilityScore? best = match == null ? null : ranking?.Heaviest is RankedRound top && scores.FirstOrDefault(s => s.Round.Number == top.Round) is UtilityScore measured ? measured : UtilityScore.Best(scores, match.TickRate, 60, 3);
        List<RoundLine> rounds = match == null ? new() : RoundLine.Of(scores, RoundList.Of(match, "", ranking, now), match.TickRate, false); filling = true; Tables.Refill(Rounds, rounds); Rounds.SelectedItem = rounds.FirstOrDefault(r => r.Rated == best); filling = false; if (Rounds.SelectedItem is object hardest) Rounds.ScrollIntoView(hardest);
        Tables.Refill(Players, match == null ? new List<PlayerLine>() : ProPlayer.Of(match).Select(p => new PlayerLine(p)).ToList());
        Look.Tell(DemoHead, match == null ? note : best!.Peak > 0 ? $"{DemoMatch.MapName(match.Map)}: {(ranking?.Heaviest == null ? "predicted hardest" : "hardest")} is round {best.Round.Number}, with {best.Grenades()} at once" : $"{DemoMatch.MapName(match.Map)}: no grenades"); DemoHead.ToolTip = DemoHead.Text; ShowRound();
    }

    int Round => (Rounds.SelectedItem as RoundLine)?.Number ?? 0;

    void ShowRound() { TestIt.IsEnabled = RecordIt.IsEnabled = Round > 0; TestIt.Content = Round > 0 ? $"Test round {Round}" : "Test this round"; RoundNote.Text = Round > 0 ? ((RoundLine)Rounds.SelectedItem).Why : ""; }

    void Use(bool forVideo) { if (Round > 0 && Demos.SelectedItem is DemoLine l) model.UseDemo(l.File.FullName, Round, forVideo); }
}
