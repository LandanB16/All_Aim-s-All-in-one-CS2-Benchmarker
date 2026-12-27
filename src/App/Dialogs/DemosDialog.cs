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
    internal sealed class DemoLine
    {
        public DemoLine(FileInfo file, double? drop) { File = file; Drop = drop; }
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
        public string Date => Written.ToString("d", CultureInfo.CurrentCulture);
        public string You => Match == null ? "" : Owner.IsKnown ? Match.NameOf(Owner.Player) : "-";
        public double Peak => Best?.Peak ?? -1;
        public double Share { get; set; }
        public string AtOnce => Problem.Length > 0 ? Problem : Reading ? "Reading ..." : Best == null ? "Not read yet" : Best.Peak > 0 ? $"{Best.Grenades()}, round {Best.Round.Number}" : "No grenades";
        public string Measured => Drop is double d ? Numbers.ShowPercent(-d) : "-";
        public double MeasuredDrop => Drop ?? -1;
    }

    readonly AppModel model; readonly CancellationTokenSource stop = new(); readonly List<DemoLine> lines; readonly DataGrid demos = new(), rounds = new(); readonly TextBlock head, about, progress, roundHead, leetify = new();
    readonly ProgressBar bar = new() { Height = 4, Maximum = 1, Margin = new Thickness(0, 0, 0, 12) }; readonly Button use; readonly DockPanel leetifyRow = new() { Margin = new Thickness(0, 14, 0, 0) }; bool byUser, filling;

    /// <summary>The demo that the user wants.</summary>
    public string? Chosen => ((DemoLine?)demos.SelectedItem)?.File.FullName;
    /// <summary>Done when every demo was read.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;
    internal IReadOnlyList<DemoLine> Lines => lines;
    internal TextBlock LeetifyText => leetify;

    public DemosDialog(Window owner, AppModel model) : base(owner)
    {
        this.model = model; Title = "Suggest a demo"; Width = 1000; Height = 720; MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = SystemParameters.WorkArea.Width;
        Dictionary<string, double> drops = DemoDrops.Measured(model.Table(TestKind.Demo)); lines = model.Demos.Files().Select(f => new DemoLine(f, drops.TryGetValue(f.Name, out double d) ? d : null)).ToList();

        head = Text("", "Title", new Thickness(0, 0, 0, 6)); head.FontSize = 19; AutomationProperties.SetLiveSetting(head, AutomationLiveSetting.Polite);
        about = Text("CS2 has the most to draw when many smokes, fires and explosions are there at once. So the demo with the heaviest moment comes first. This is an estimate. \"Measured\" is what your own tests showed: how far the 1% low was below the average.", "Note", new Thickness(0, 0, 0, 14));
        progress = Text("", "Note", new Thickness(0, 0, 0, 6)); roundHead = Text("Choose a demo to see its rounds", "Head", new Thickness(0, 16, 0, 8));

        AutomationProperties.SetName(demos, "Demos on this PC");
        foreach (DataGridColumn c in new DataGridColumn[]
        {
            Tables.Column("Map", nameof(DemoLine.MapName), 104, first: true), Tables.Column("Demo", nameof(DemoLine.Name), 0, tip: true), Tables.Column("Date", nameof(DemoLine.Date), 112, sort: nameof(DemoLine.Written)), Tables.Column("You", nameof(DemoLine.You), 104, tip: true),
            Tables.Column("Most grenades at once", nameof(DemoLine.AtOnce), 276, sort: nameof(DemoLine.Peak), tip: true), ShareBar.Column("", nameof(DemoLine.Share), 84, nameof(DemoLine.Peak)), Tables.Column("Measured", nameof(DemoLine.Measured), 92, true, nameof(DemoLine.MeasuredDrop))
        }) demos.Columns.Add(c);
        RoundLine.Prepare(rounds);
        foreach (DataGrid t in new[] { demos, rounds }) { Rounded.SetRadius(t, 9); t.BorderThickness = default; t.Background = Brushes.Transparent; WindowChrome.SetIsHitTestVisibleInChrome(t, true); }
        demos.SelectionChanged += delegate { if (!filling) { byUser = demos.SelectedItem != null; ShowRounds(); } }; demos.MouseDoubleClick += (_, e) => { if (e.OriginalSource is TextBlock or Border && Chosen != null && use!.IsEnabled) DialogResult = true; };

        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; use = Answer("Use this demo", true); use.MinWidth = 150; use.Click += delegate { DialogResult = true; };
        BuildLeetify(); var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) }; StackPanel answers = Row(cancel, use); DockPanel.SetDock(answers, Dock.Right); foot.Children.Add(answers); foot.Children.Add(new Border());

        var all = new Grid { Margin = new Thickness(26, 22, 26, 24) }; int row = 0;
        void Add(UIElement e, GridLength high) { all.RowDefinitions.Add(new RowDefinition { Height = high }); Grid.SetRow(e, row++); all.Children.Add(e); }
        Border Card(UIElement e) => new() { Style = Look.Style("Inner"), Padding = new Thickness(1), Child = e };
        Add(head, GridLength.Auto); Add(about, GridLength.Auto); Add(progress, GridLength.Auto); Add(bar, GridLength.Auto); Add(Card(demos), new GridLength(1.1, GridUnitType.Star)); Add(roundHead, GridLength.Auto); Add(Card(rounds), new GridLength(1, GridUnitType.Star)); Add(leetifyRow, GridLength.Auto); Add(foot, GridLength.Auto);
        Content = Framed(all); Closed += delegate { stop.Cancel(); }; Loaded += delegate { Reading = ReadAll(); }; Show(""); if (lines.Count == 0) { roundHead.Visibility = Visibility.Collapsed; }
    }

    // ---------- reading ----------

    async Task ReadAll()
    {
        DemoLibrary library = model.Demos;
        try
        {
            await Task.Run(() => { foreach (DemoLine l in lines) if (library.Known(l.File.FullName) is DemoMatch m) l.Take(m, library.OwnerOf(m)); else l.Guess(DemoLibrary.MapOf(l.File.FullName)); });
            if (stop.IsCancellationRequested) return; Show("");
            if (!library.CanRead) { Show("CS Demo Manager is needed to read demos. It was not found."); return; }
            IReadOnlyList<LeetifyMatch> matches = await AskLeetify(); List<DemoLine> left = lines.Where(l => l.Match == null).ToList();
            // Leetify already knows how many grenades were thrown, so the most promising demos are read first
            double Promise(DemoLine l) => LeetifyMatch.Of(matches, l.Map, l.File.LastWriteTimeUtc)?.PerRound ?? 0;
            left = left.OrderByDescending(Promise).ThenByDescending(l => l.Written).ToList();
            for (int i = 0; i < left.Count && !stop.IsCancellationRequested; i++)
            {
                DemoLine l = left[i]; l.Reading = true; Show($"Reading demo {i + 1} of {left.Count}. You can already choose one.", (double)i / left.Count);
                try { (DemoMatch m, DemoOwner o) = await Task.Run(() => { DemoMatch m = library.Read(l.File.FullName, stop.Token); return (m, library.OwnerOf(m)); }); l.Take(m, o); }
                catch (OperationCanceledException) { return; }
                catch (Exception e) { l.Problem = $"Could not be read: {e.Message}"; } // the others can still be compared
                finally { l.Reading = false; }
            }
            if (!stop.IsCancellationRequested) Show("");
        }
        catch (Exception e) when (Errors.OfFile(e)) { Show($"The demos could not be compared: {e.Message}"); }
    }

    /// <summary>Shows the demos in their order. The first one is chosen until the user chooses another.</summary>
    void Show(string text, double? done = null)
    {
        double most = Math.Max(1, lines.Count > 0 ? lines.Max(l => l.Peak) : 1); foreach (DemoLine l in lines) l.Share = Math.Max(0, l.Peak) / most;
        List<DemoLine> order = lines.OrderByDescending(l => l.Peak).ThenByDescending(l => l.Written).ToList(); DemoLine? best = order.FirstOrDefault(l => l.Peak > 0); var chosen = (DemoLine?)demos.SelectedItem;
        filling = true; SortDescription[] sorted = demos.Items.SortDescriptions.ToArray(); demos.ItemsSource = order; foreach (SortDescription s in sorted) demos.Items.SortDescriptions.Add(s); demos.SelectedItem = byUser && chosen != null ? chosen : best ?? order.FirstOrDefault(); filling = false;
        progress.Text = text; progress.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; bar.Visibility = done != null ? Visibility.Visible : Visibility.Collapsed; bar.Value = done ?? 0;
        head.Text = lines.Count == 0 ? "No demos were found on this PC" : best == null ? $"{lines.Count} {(lines.Count == 1 ? "demo" : "demos")} on this PC" : $"{(done != null ? "So far the hardest" : "Suggested")}: {best.MapName} from {best.Date}, with {best.Best!.Grenades()} at once";
        if (lines.Count == 0) about.Text = "Demos are looked for on the desktop, in the downloads, in the replays folder of CS2, and in the folders you have set up in CS Demo Manager.";
        ShowRounds();
    }

    void ShowRounds()
    {
        var l = (DemoLine?)demos.SelectedItem; use.IsEnabled = l != null; DemoMatch? m = l?.Match;
        rounds.ItemsSource = m == null ? null : UtilityScore.Rate(m, l!.Owner.Player).Select(s => new RoundLine(s, m.TickRate, l.Owner.IsKnown)).ToList();
        roundHead.Text = l == null ? "Choose a demo to see its rounds" : m == null ? $"The rounds of {l.Name} show here when it was read" : $"Rounds of {l.Name}, scored against each other";
    }

    // ---------- Leetify ----------

    void BuildLeetify()
    {
        leetifyRow.Visibility = Leetify.Show(model.Settings.LeetifyKey).Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var badge = new Button { Style = Look.Style("RowButton"), Padding = default, Cursor = Cursors.Hand, ToolTip = "Data Provided by Leetify", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), Content = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/CS2 Benchmark;component/Pictures/leetify.png")), Height = 40 } };
        AutomationProperties.SetName(badge, "Data Provided by Leetify"); badge.Click += delegate { Links.Open(Leetify.Home, model); }; WindowChrome.SetIsHitTestVisibleInChrome(badge, true); DockPanel.SetDock(badge, Dock.Left);
        leetify.Style = Look.Style("Note"); leetify.TextWrapping = TextWrapping.Wrap; leetify.VerticalAlignment = VerticalAlignment.Center; leetify.Text = "Asking Leetify ..."; leetifyRow.Children.Add(badge); leetifyRow.Children.Add(leetify);
    }

    async Task<IReadOnlyList<LeetifyMatch>> AskLeetify()
    {
        string key = Leetify.Show(model.Settings.LeetifyKey); if (key.Length == 0) return Array.Empty<LeetifyMatch>();
        try
        {
            string id = await Task.Run(() => model.Demos.OwnSteamId); if (id.Length == 0) { leetify.Text = "Leetify was not asked, because nobody is signed in to Steam on this PC."; return Array.Empty<LeetifyMatch>(); }
            IReadOnlyList<LeetifyMatch> all = await model.Leetify.Matches(key, id, stop.Token); LeetifyMatch? most = all.OrderByDescending(m => m.PerRound).FirstOrDefault(); if (most == null) { leetify.Text = "Leetify has no matches of you yet."; return all; }
            bool here = lines.Any(l => LeetifyMatch.Of(all, l.Map, l.File.LastWriteTimeUtc) == most);
            leetify.Inlines.Clear(); leetify.Inlines.Add($"Your match with the most grenades: {DemoMatch.MapName(most.Map)} on {most.Finished.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)}, {most.Grenades} grenades in {most.Rounds} rounds. {(here ? "Its demo is in the list." : "Its demo is not on this PC.")}  ");
            var link = new Hyperlink(new Run("View on Leetify")) { Foreground = Look.Frozen(Look.FromHex("#F84982")), FontWeight = FontWeights.Bold }; link.Click += delegate { Links.Open(most.Link, model); }; leetify.Inlines.Add(link); WindowChrome.SetIsHitTestVisibleInChrome(leetify, true); return all;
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
}
