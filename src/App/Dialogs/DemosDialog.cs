using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>
/// Compares the demos on this PC and suggests the one that should cost the most FPS. The demos are read one after another at low priority, and only while this
/// is open.
/// </summary>
sealed class DemosDialog : Dialog
{
    internal sealed class DemoLine : INotifyPropertyChanged
    {
        public DemoLine(FileInfo file, double? drop) { File = file; Drop = drop; string? where = EngineChecks.DemoPathProblem(file.FullName); Misplaced = where != null; Problem = where != null ? where + "." : ""; }
        public event PropertyChangedEventHandler? PropertyChanged;
        /// <summary>Shows what is new in the same row.</summary>
        public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        /// <summary>CS2 cannot play a demo from this folder.</summary>
        public bool Misplaced { get; }
        public FileInfo File { get; } public string Map { get; private set; } = "?"; public double? Drop { get; }
        public DemoMatch? Match { get; private set; } public DemoOwner Owner { get; private set; } = DemoOwner.Nobody; public UtilityScore? Best { get; private set; } public string Problem { get; set; } = ""; public bool Reading { get; set; }

        public void Take(DemoMatch match, DemoOwner owner)
        {
            Match = match; Owner = owner; if (match.Map.Length > 0) Map = match.Map; Best = UtilityScore.Best(UtilityScore.Rate(match, owner.Player), match.TickRate, 60, 3);
        }

        /// <summary>The map before the demo was read.</summary>
        public void Guess(string map) { if (map.Length > 0) Map = map; }

        public string Name => File.Name;
        public string MapName => DemoMatch.MapName(Map);
        public DateTime Written => File.LastWriteTime;
        public string Date => Written.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); // as in Results
        public string You => Match == null ? "" : Owner.IsKnown ? Match.NameOf(Owner.Player) : "-";
        public double Peak => Best?.Peak ?? -1;
        public double Share { get; set; }
        public int Round => Best is { Peak: > 0 } b ? b.Round.Number : 0;
        public string RoundText => Round > 0 ? $"{Round}" : "";
        public string AtOnce => Misplaced ? EngineChecks.DemoPathHelp(File.FullName) : Problem.Length > 0 ? "Could not be read" : Reading ? "Reading ..." : Best == null ? "Not read yet" : Best.Peak > 0 ? Best.Grenades() : "No grenades";
        /// <summary>For the mouse: the whole text, or why there is none.</summary>
        public string About => Problem.Length > 0 ? Problem : AtOnce;
        public string Measured => Drop is double d ? Numbers.ShowPercent(-d) : "Not tested";
        public override string ToString() => $"{MapName}, {Name}, {Date}, {AtOnce}{(Round > 0 ? $" in round {Round}" : "")}"; // what a screen reader says
        public double MeasuredDrop => Drop ?? -1;
    }

    readonly AppModel model; readonly bool forVideo; readonly CancellationTokenSource stop = new(); List<DemoLine> lines = new(); DemoMatch? shownMatch; string shownPlayer = ""; List<UtilityScore> shownScores = new(); bool looking = true; readonly DataGrid demos = new(), rounds = new(); readonly TextBlock head, about, progress, roundHead, leetify = new();
    readonly ProgressBar bar = new() { Height = 4, Maximum = 1, Margin = new Thickness(0, 0, 0, 12) }; readonly Button use; readonly DockPanel leetifyRow = new() { Margin = new Thickness(0, 14, 0, 0) }; bool byUser, touched, filling, away; int round; readonly string usual;
    readonly StackPanel empty = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), Visibility = Visibility.Collapsed }; readonly Border roundsCard; readonly Button showFile; readonly RowDefinition roundsRow;

    /// <summary>The demo that the user wants.</summary>
    public string? Chosen => ((DemoLine?)demos.SelectedItem)?.File.FullName;
    /// <summary>The round that the user wants instead of the hardest one, or 0.</summary>
    public int ChosenRound => round;
    /// <summary>Done when every demo was read.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;
    internal IReadOnlyList<DemoLine> Lines => lines; internal DataGrid Demos => demos; internal DataGrid Rounds => rounds; internal Button Use => use; internal Button ShowFile => showFile;
    internal TextBlock LeetifyText => leetify;

    /// <param name="forVideo">The demo is for a video and not for a test.</param>
    public DemosDialog(Window owner, AppModel model, bool forVideo) : base(owner)
    {
        this.model = model; this.forVideo = forVideo; Title = "Suggest a demo"; Width = 1100; Height = Math.Max(740, Math.Min(960, SystemParameters.WorkArea.Height * 0.8)); MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = SystemParameters.WorkArea.Width;
        head = Text("", "Title", new Thickness(0, 0, 0, 6)); head.FontSize = 19; AutomationProperties.SetLiveSetting(head, AutomationLiveSetting.Polite);
        usual = forVideo ? "The demo with the most smokes, fires and explosions at once comes first." : "Many smokes, fires and explosions at once cost the most FPS. The demo with the most in one round comes first. This is an estimate."; about = Text(usual, "Note", new Thickness(0, 0, 0, 14));
        progress = Text("", "Note", new Thickness(0, 0, 0, 6)); roundHead = Text("Choose a demo to see its rounds", "Head", new Thickness(0, 16, 0, 8));

        AutomationProperties.SetName(demos, "Demos on this PC");
        Tables.Choices(demos); DataGridColumn you = Tables.Column("You", nameof(DemoLine.You), 104, tip: true), bar2 = Tables.Hint(ShareBar.Column("Load", nameof(DemoLine.Share), 84, nameof(DemoLine.Peak)), "How much CS2 has to draw at that moment, compared with the heaviest demo"); Tables.OnWidth(demos, wide => bar2.Visibility = you.Visibility = wide > 940 ? Visibility.Visible : Visibility.Collapsed); // the name of a demo needs the room more
        foreach (DataGridColumn c in new DataGridColumn[]
        {
            Tables.Column("Map", nameof(DemoLine.MapName), 104, first: true), Tables.Column("Demo", nameof(DemoLine.Name), 0, tip: true), Tables.Column("Date", nameof(DemoLine.Date), 106, sort: nameof(DemoLine.Written)), you,
            Tables.Column("Round", nameof(DemoLine.RoundText), 74, sort: nameof(DemoLine.Round)), Tables.Column("Most grenades at once", nameof(DemoLine.AtOnce), 262, sort: nameof(DemoLine.Peak), tip: true, tipOf: nameof(DemoLine.About)), bar2,
            Tables.Hint(Tables.Column("1% low drop", nameof(DemoLine.Measured), 108, true, nameof(DemoLine.MeasuredDrop)), "How far the 1% low was below the average FPS in your own tests of this demo")
        }) demos.Columns.Add(c);
        if (forVideo) demos.Columns.Last().Visibility = Visibility.Collapsed; // a video measures nothing
        RoundLine.Prepare(rounds); rounds.SelectionChanged += delegate { if (!filling) ChooseRound(); }; foreach (DataGrid t in new[] { demos, rounds })
        {
            t.MouseDoubleClick += (_, e) => { if (Tables.RowOf(e.OriginalSource) != null && use!.IsEnabled) DialogResult = true; };
            t.PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter || Tables.RowOf(e.OriginalSource) == null) return; e.Handled = true; if (use!.IsEnabled) DialogResult = true; };
        }
        rounds.SizeChanged += delegate { if (rounds.SelectedItem is object chosen) rounds.ScrollIntoView(chosen); }; // it stays in view when the window gets smaller
        rounds.PreviewMouseLeftButtonDown += (_, e) => { if (Tables.RowOf(e.OriginalSource) != null) byUser = true; }; // who looks at the rounds of a demo wants to keep it
        foreach (DataGrid t in new[] { demos, rounds }) { Rounded.SetRadius(t, 9); t.BorderThickness = default; t.Background = Brushes.Transparent; WindowChrome.SetIsHitTestVisibleInChrome(t, true); }
        demos.SelectionChanged += delegate { if (!filling) { byUser = demos.SelectedItem != null; ShowRounds(); } };
        // a click on the demo that is already chosen changes nothing, but it says that the user wants this one
        demos.PreviewMouseLeftButtonDown += (_, e) => { if (Tables.RowOf(e.OriginalSource) != null) byUser = true; }; demos.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && demos.SelectedItem != null) byUser = true; };

        // the rows keep their places while the user is in the table, though more demos are read
        demos.PreviewMouseDown += delegate { touched = true; }; demos.PreviewMouseWheel += delegate { touched = true; }; demos.PreviewKeyDown += delegate { touched = true; };

        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; use = Answer("Use this demo", true); use.MinWidth = 150; use.Click += delegate { if (NoDemos) LookAgain(); else DialogResult = true; };
        empty.Children.Add(new TextBlock { Style = Look.Style("EmptyTitle"), Text = "How to get a demo" }); empty.Children.Add(new TextBlock { Style = Look.Style("EmptyText"), Text = "In CS2, open Watch, then Your Matches, and download a match. FACEIT and other sites have the demo on the page of the match." });
        BuildLeetify(); var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) }; StackPanel answers = Row(cancel, use); DockPanel.SetDock(answers, Dock.Right); foot.Children.Add(answers); showFile = Answer("Show in folder", false); showFile.Margin = default; showFile.HorizontalAlignment = HorizontalAlignment.Left; showFile.Click += delegate { if (Chosen is string file) { Links.ShowFile(file, model); away = true; } }; Activated += delegate { if (away) { away = false; Reading = MovedTo(((DemoLine?)demos.SelectedItem)?.Name); } }; foot.Children.Add(showFile);

        var all = new Grid { Margin = new Thickness(26, 22, 26, 24) }; int row = 0;
        void Add(UIElement e, GridLength high) { all.RowDefinitions.Add(new RowDefinition { Height = high }); Grid.SetRow(e, row++); all.Children.Add(e); }
        Border Card(UIElement e) => new() { Style = Look.Style("Inner"), Padding = new Thickness(1), Child = e }; roundsCard = Card(rounds); var first = new Grid(); first.Children.Add(demos); first.Children.Add(empty);
        Add(head, GridLength.Auto); Add(about, GridLength.Auto); Add(progress, GridLength.Auto); Add(bar, GridLength.Auto); Add(Card(first), new GridLength(1.1, GridUnitType.Star)); Add(roundHead, GridLength.Auto); Add(roundsCard, new GridLength(1, GridUnitType.Star)); roundsRow = all.RowDefinitions[row - 1]; Add(leetifyRow, GridLength.Auto); Add(foot, GridLength.Auto);
        Content = Framed(all); Closed += delegate { stop.Cancel(); }; Loaded += delegate { Reading = ReadAll(); }; Show("");
    }

    // ---------- reading ----------

    void LookAgain() { looking = true; byUser = touched = false; Show(""); Reading = ReadAll(); }

    /// <summary>The user comes back from the folder of a demo that had to be moved. It is chosen again in its new place.</summary>
    internal async Task MovedTo(string? name)
    {
        await Reading; if (stop.IsCancellationRequested || Chosen is not string old || File.Exists(old)) return; looking = true; byUser = touched = false; Show(""); await ReadAll();
        if (!byUser && !stop.IsCancellationRequested && lines.FirstOrDefault(l => l.Name == name) is DemoLine moved) { demos.SelectedItem = moved; demos.ScrollIntoView(moved); }
    }

    async Task ReadAll()
    {
        DemoLibrary library = model.Demos; OwnTools tools = forVideo ? library.ReaderForVideos(model.Settings.Tools) : model.Settings.Tools;
        try
        {
            Dictionary<string, double> drops = DemoDrops.Measured(model.Table(TestKind.Demo)); (lines, pc) = await Task.Run(() => (library.Files().Select(f => new DemoLine(f, drops.TryGetValue(f.Name, out double d) ? d : null)).ToList(), EngineChecks.RecipeNow(model.Root))); // a folder can be on a slow network
            if (stop.IsCancellationRequested) return; looking = false; Show("");
            await Task.Run(() => { foreach (DemoLine l in lines) if (l.Misplaced) l.Guess(DemoLibrary.MapOf(l.File.FullName)); else if (library.Known(l.File.FullName) is DemoMatch m) l.Take(m, library.OwnerOf(m)); else l.Guess(DemoLibrary.MapOf(l.File.FullName)); });
            if (stop.IsCancellationRequested) return; Show("");
            // Leetify already knows how many grenades were thrown, so the most promising demos are read first. It is not waited for longer than a moment
            Task<IReadOnlyList<LeetifyMatch>> asked = AskLeetify(); if (!library.CanRead(tools)) { Show($"{tools.DemoProgram} is needed to read demos. It was not found."); await asked; return; }
            await Task.WhenAny(asked, Task.Delay(1500)); List<DemoLine> left = lines.Where(l => l.Match == null && !l.Misplaced).ToList(); int all = left.Count;
            double Promise(DemoLine l) => asked.Status == TaskStatus.RanToCompletion ? LeetifyMatch.Of(asked.Result, l.Map, l.File.LastWriteTimeUtc)?.PerRound ?? 0 : 0;
            while (left.Count > 0 && !stop.IsCancellationRequested)
            {
                DemoLine l = left.OrderByDescending(Promise).ThenByDescending(l => l.Written).First(); left.Remove(l); int i = all - left.Count; l.Reading = true; Show($"Reading demo {i} of {all}. You can already choose one.", (i - 1.0) / all);
                DemoLine[] nobody = lines.Where(o => o.Match != null && !o.Owner.IsKnown).ToArray();
                try
                {
                    (DemoMatch m, DemoOwner o, DemoOwner[] now) = await Task.Run(() => { DemoMatch m = library.Read(l.File.FullName, tools, stop.Token); return (m, library.OwnerOf(m), nobody.Select(n => library.OwnerOf(n.Match!)).ToArray()); }); l.Take(m, o);
                    for (int n = 0; n < nobody.Length; n++) if (now[n].IsKnown) nobody[n].Take(nobody[n].Match!, now[n]); // who is in most demos is only known after a few of them
                }
                catch (OperationCanceledException) { return; }
                catch (Exception e) { l.Problem = DemoPicker.Why(e, tools); } // the others can still be compared
                finally { l.Reading = false; }
            }
            await asked; if (!stop.IsCancellationRequested) { touched = false; Show(""); if (demos.SelectedItem is object kept) demos.ScrollIntoView(kept); } // now in the right order
        }
        catch (Exception e) when (Errors.OfFile(e)) { Show($"The demos could not be compared: {e.Message}"); }
    }

    bool NoDemos => !looking && lines.Count == 0;

    /// <summary>Shows the demos in their order. The first one is chosen until the user chooses another. While the user is in the table, the rows only get their new values.</summary>
    void Show(string text, double? done = null)
    {
        double most = Math.Max(1, lines.Count > 0 ? lines.Max(l => l.Peak) : 1); foreach (DemoLine l in lines) l.Share = Math.Max(0, l.Peak) / most;
        List<DemoLine> order = lines.OrderByDescending(l => l.Peak).ThenByDescending(l => l.Written).ToList(); DemoLine? best = order.FirstOrDefault(l => l.Peak > 0); var chosen = (DemoLine?)demos.SelectedItem;
        filling = true; bool stay = touched && demos.Items.Count == lines.Count, typing = demos.IsKeyboardFocusWithin; if (stay) foreach (DemoLine l in lines) l.Refresh(); else Tables.Refill(demos, order); demos.SelectedItem = byUser && chosen != null ? chosen : best ?? order.FirstOrDefault(); filling = false; if (typing && !stay && demos.SelectedItem is object here) { demos.ScrollIntoView(here); demos.CurrentCell = new DataGridCellInfo(here, demos.Columns[0]); demos.Focus(); } // the keyboard stays in the table
        empty.Visibility = NoDemos ? Visibility.Visible : Visibility.Collapsed; demos.Visibility = roundsCard.Visibility = NoDemos ? Visibility.Collapsed : Visibility.Visible; roundsRow.Height = new GridLength(NoDemos ? 0 : 1, GridUnitType.Star); progress.Text = text; progress.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; bar.Visibility = done != null ? Visibility.Visible : Visibility.Collapsed; bar.Value = done ?? 0;
        Look.Tell(head, looking ? "Looking for demos ..." : lines.Count == 0 ? "No demos were found on this PC" : best == null ? $"{lines.Count} {(lines.Count == 1 ? "demo" : "demos")} on this PC" : $"{(done != null ? "So far the hardest" : "Suggested")}: {best.MapName} from {best.Date}, with {best.Best!.Grenades()} at once");
        roundHead.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed; about.Text = NoDemos ? "Demos are looked for on the desktop, in the downloads, in C:\\Demos, in the replays folder of CS2, and in the folders you have set up in CS Demo Manager." : usual;
        ShowRounds();
    }

    void ShowRounds()
    {
        var l = (DemoLine?)demos.SelectedItem; DemoMatch? m = l?.Match;
        if (m != shownMatch || l?.Owner.Player != shownPlayer) // reading goes on, and the place in the table stays
        {
            shownMatch = m; shownPlayer = l?.Owner.Player ?? ""; filling = true; shownScores = m == null ? new() : UtilityScore.Rate(m, shownPlayer); RoundRanking? ranking = m == null ? null : RoundRanking.Load(model.Root, l!.File.FullName, m.Plays(shownPlayer) ? shownPlayer : ""); measured = ranking?.Heaviest?.Round ?? 0; if (measured > 0 && !shownScores.Any(s => s.Plays && s.Round.Number == measured)) measured = 0;
            Tables.Refill(rounds, m == null ? new List<RoundLine>() : RoundLine.Of(shownScores, RoundList.Of(m, shownPlayer, ranking, pc), m.TickRate, shownPlayer.Length > 0)); filling = false; round = 0; SelectRound();
        }
        ShowChoice();
    }

    /// <summary>Says what is used when the user presses the button.</summary>
    void ShowChoice()
    {
        var l = (DemoLine?)demos.SelectedItem; use.IsEnabled = NoDemos || l is { Problem.Length: 0 }; showFile.Visibility = l is { Misplaced: true } ? Visibility.Visible : Visibility.Collapsed; use.Content = NoDemos ? "Look again" : round > 0 ? $"Use round {round}" : "Use this demo";
        string why = measured == 0 && l is { Match: DemoMatch m, Best: UtilityScore b } ? UtilityScore.WhyNotHighest(shownScores, b, m.TickRate, "") : "";
        roundHead.ToolTip = l?.Problem.Contains(DemoPicker.Details) == true ? l.Problem : null; roundHead.Text = l == null ? "Choose a demo to see its rounds" : l.Problem.Length > 0 ? l.Problem.Split(new[] { DemoPicker.Details }, StringSplitOptions.None)[0] : l.Match == null ? $"The rounds of {l.Name} show here once it has been read" : round > 0 ? $"Rounds of {l.Name}. Round {round} is chosen." : why.Length > 0 ? $"Rounds of {l.Name}. Round {l.Best!.Round.Number} is chosen. {why}." : measured > 0 ? $"Rounds of {l.Name}. The heaviest one that was measured is chosen, and you can choose another." : $"Rounds of {l.Name}. The one that is predicted to be the heaviest is chosen, and you can choose another.";
    }

    /// <summary>The first round of the measurement, or 0 when nothing was measured.</summary>
    int measured; RoundRecipe? pc;
    int HeaviestRound => measured > 0 ? measured : ((DemoLine?)demos.SelectedItem)?.Best?.Round.Number ?? 0;

    /// <summary>The hardest round is chosen until the user chooses another. A round without the user cannot be chosen.</summary>
    void ChooseRound()
    {
        int best = HeaviestRound; if (rounds.SelectedItem is RoundLine { Rated.Plays: true } r) { round = r.Number == best ? 0 : r.Number; byUser = true; }
        SelectRound(); ShowChoice();
    }

    void SelectRound()
    {
        int number = round > 0 ? round : HeaviestRound; RoundLine? line = rounds.Items.OfType<RoundLine>().FirstOrDefault(r => r.Number == number);
        filling = true; rounds.SelectedItem = line; filling = false; if (line != null) rounds.ScrollIntoView(line);
    }

    // ---------- Leetify ----------

    void BuildLeetify()
    {
        leetifyRow.Visibility = model.Settings.UseLeetify && Leetify.Show(model.Settings.LeetifyKey).Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var badge = new Button { Style = Look.Style("RowButton"), Padding = default, Cursor = Cursors.Hand, ToolTip = "Data Provided by Leetify", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), Content = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/CS2 Benchmark;component/Pictures/leetify.png")), Height = 40 } };
        AutomationProperties.SetName(badge, "Data Provided by Leetify"); badge.Click += delegate { Links.Open(Leetify.Home, model); }; WindowChrome.SetIsHitTestVisibleInChrome(badge, true); DockPanel.SetDock(badge, Dock.Left);
        leetify.Style = Look.Style("Note"); leetify.TextWrapping = TextWrapping.Wrap; leetify.VerticalAlignment = VerticalAlignment.Center; leetify.Text = "Asking Leetify ..."; leetifyRow.Children.Add(badge); leetifyRow.Children.Add(leetify);
    }

    async Task<IReadOnlyList<LeetifyMatch>> AskLeetify()
    {
        string key = model.Settings.UseLeetify ? Leetify.Show(model.Settings.LeetifyKey) : ""; if (key.Length == 0) return Array.Empty<LeetifyMatch>();
        try
        {
            string id = await Task.Run(() => model.Demos.OwnSteamId); if (id.Length == 0) { leetify.Text = "Leetify was not asked, because no Steam account was found on this PC."; return Array.Empty<LeetifyMatch>(); }
            IReadOnlyList<LeetifyMatch> all = await model.Leetify.Matches(key, id, stop.Token); LeetifyMatch? most = all.OrderByDescending(m => m.PerRound).FirstOrDefault(); if (most == null) { leetify.Text = "Leetify has no matches of you yet."; return all; }
            bool here = lines.Any(l => LeetifyMatch.Of(all, l.Map, l.File.LastWriteTimeUtc) == most);
            leetify.Inlines.Clear(); leetify.Inlines.Add($"Your match with the most grenades per round: {DemoMatch.MapName(most.Map)} on {most.Finished.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, {most.Grenades} grenades in {most.Rounds} rounds. {(here ? "Its demo is in the list." : "Its demo does not seem to be in the list.")}  ");
            var link = new Hyperlink(new Run("View\u00A0on\u00A0Leetify")) { Foreground = Look.Frozen(Look.FromHex("#F84982")), FontWeight = FontWeights.Bold }; link.Click += delegate { Links.Open(most.Link, model); }; leetify.Inlines.Add(link); WindowChrome.SetIsHitTestVisibleInChrome(leetify, true); return all;
        }
        catch (InvalidOperationException e) { leetify.Text = e.Message + ". The demos are compared without it."; return Array.Empty<LeetifyMatch>(); }
        catch (OperationCanceledException) { return Array.Empty<LeetifyMatch>(); }
    }
}

/// <summary>Opens a page in the browser of the user.</summary>
static class Links
{
    public static void Open(string address, AppModel model)
    {
        // through the desktop, so that the browser does not run as administrator like this program
        try { using (Process.Start("explorer.exe", $"\"{address}\"")) { } } catch (Win32Exception e) { model.Say($"{address} could not be opened: {e.Message}"); }
    }

    public static void ShowFile(string file, AppModel model) { try { using (Process.Start("explorer.exe", $"/select,\"{file}\"")) { } } catch (Win32Exception e) { model.Say($"The folder could not be opened: {e.Message}"); } }
}
