using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Path = System.Windows.Shapes.Path;

namespace Cs2Benchmark.App.Pages;

/// <summary>Any runs over each other, in the graphs the user has chosen and arranged.</summary>
partial class GraphsPage : UserControl
{
    public const int MostRuns = 6;
    /// <summary>A run alone has the color of its set, as on every other page. Several runs of one set have it in different brightness, which belongs to the number of the run.</summary>
    internal static readonly double[] Shades = { 0, 0.4, -0.2, 0.58, 0.2, 0.74 };

    readonly AppModel model; readonly GraphState state = new(); readonly Board board = new(); readonly Popup popup = new() { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom, PopupAnimation = PopupAnimation.None };
    readonly List<SavedRun> chosen = new(); TestKind test; int loading; bool changing;
    /// <summary>Runs that stay chosen but are not drawn at the moment, by their key. A click on the name of a run puts it here and takes it out again.</summary>
    readonly HashSet<string> hidden = new(); List<(SavedRun Run, RunData Data)> loaded = new();

    public GraphsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); BoardHost.Child = board; InspectorHost.Child = new Inspector(state); ShowExtras();
        GraphSetup setup = model.Settings.Graphs; state.SetLimits(setup.StutterMs, setup.FpsTarget, false); state.SetStyle(StyleOf(setup)); state.NoteWritten += WriteNote; BuildBoard();
        board.Reordered += SaveSetup; state.LimitsChosen += SaveSetup; state.RunsChanged += ShowExtras; Tiles.SizeChanged += delegate { ShowChanges(); }; model.ResultsChanged += Refresh; model.Forgotten += () => { loading++; loaded = new(); state.Show(Array.Empty<ShownRun>()); }; // a test begins and needs the memory; afterwards the results change and everything comes back
        Which.SelectionChanged += async delegate { if (!changing) { test = Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2; ChooseTypical(); await Load(); } };
        All.Click += delegate { state.ShowAll(); }; Views.Click += delegate { OpenViews(); }; Customize.Click += delegate { OpenCustomize(); };
        Scroll.SizeChanged += delegate { FitHeight(); };
        PreviewKeyDown += (_, e) => { if (e.Key != Key.Escape || popup.IsOpen) return; if (state.Picked != null) { state.Pick(null); e.Handled = true; } else if (state.Selection != null) { state.Select(null, null); e.Handled = true; } }; // first the chosen frame, then the measured part
        test = model.Sets(TestKind.Dust2).Count > 0 || model.Sets(TestKind.Demo).Count == 0 ? TestKind.Dust2 : TestKind.Demo; Select(test); ChooseTypical(); Loading = Load();
    }

    internal GraphState State => state;
    internal Board Panels => board;
    internal Popup Menu => popup;
    /// <summary>The recordings that are being read.</summary>
    internal Task Loading { get; private set; }

    void Select(TestKind t) { changing = true; Which.SelectedIndex = t == TestKind.Demo ? 1 : 0; changing = false; test = t; }

    /// <summary>For the other pages.</summary>
    public async void Show(TestKind t, IReadOnlyList<SavedRun> runs) { Select(t); chosen.Clear(); chosen.AddRange(Limited(runs)); Loading = Load(); await Loading; }

    static IEnumerable<SavedRun> Limited(IEnumerable<SavedRun> runs) => runs.Where(r => r.HasRecording).Take(MostRuns);

    /// <summary>The results have changed, so a run can be gone or have other numbers.</summary>
    void Refresh()
    {
        Dictionary<string, SavedRun> now = model.Sets(test).SelectMany(s => s.Runs).GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.First()); List<SavedRun> still = chosen.Where(r => now.ContainsKey(r.Key)).Select(r => now[r.Key]).Where(r => r.HasRecording).ToList(); chosen.Clear(); chosen.AddRange(still);
        if (chosen.Count == 0) ChooseTypical(); Loading = Load();
    }

    // ---------- runs ----------

    /// <summary>
    /// To begin with, one run each of the two sets that are most likely to be compared. It is the run in the middle: the best or worst one would give a wrong
    /// picture.
    /// </summary>
    void ChooseTypical()
    {
        chosen.Clear(); List<RunSet> sets = model.Sets(test).Where(s => s.Runs.Any(r => r.HasRecording)).ToList(); if (Comparison.DefaultPair(sets.Select(s => s.Label).ToList()) is not (string before, string after)) return;
        foreach (string label in new[] { before, after }.Distinct()) chosen.Add(Typical(sets.First(s => s.Label == label)));
    }

    internal static SavedRun Typical(RunSet set) { List<SavedRun> runs = set.Runs.Where(r => r.HasRecording).OrderBy(r => r.Row.Number("AvgFps") ?? 0).ToList(); return runs[(runs.Count - 1) / 2]; }

    async Task Load()
    {
        int turn = ++loading; GiveShades(); ShowChips(); var data = new List<(SavedRun Run, RunData Data)>(); var problems = new List<string>(); if (chosen.Count > 0) board.Opacity = 0.55; // the last graphs stay until the new ones are there
        foreach (SavedRun run in chosen.ToList())
            try { data.Add((run, await model.Data(run))); }
            catch (Exception e) when (Errors.OfFile(e)) { problems.Add($"{run.Name} could not be read: {e.Message}"); }
        if (turn != loading) return; // the user has chosen something else meanwhile
        board.Opacity = 1;
        List<string> unsure = data.Where(d => !d.Data.Certain).Select(d => d.Run.Name).ToList(); if (unsure.Count > 0) problems.Add($"The measured part of {string.Join(" and ", unsure)} could not be found for certain, because these results are from an older version. The graphs show the most likely part.");
        Note.Text = string.Join("\n", problems); NoteBox.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        loaded = data; ReadNotes(); Reshow(); ShowTiles(); ShowAverages(); ShowEmpty(data.Count == 0);
    }

    /// <summary>Draws the runs that are read and not hidden.</summary>
    void Reshow() { hidden.RemoveWhere(k => chosen.All(r => r.Key != k)); List<ShownRun> runs = loaded.Where(d => !hidden.Contains(d.Run.Key)).Select(d => new ShownRun(d.Data, ColorOf(d.Run))).ToList(); state.ShowNotes(NotesOf(runs)); state.Show(runs); } // the notes first, for whoever looks for one when the runs change

    // ---------- notes ----------

    /// <summary>The notes of each set that has a run here, by its folder. They are read with the runs.</summary>
    readonly Dictionary<string, List<MomentNote>> notes = new(StringComparer.OrdinalIgnoreCase);
    static string FolderOf(SavedRun run) => System.IO.Path.GetDirectoryName(run.Recording) ?? "";

    void ReadNotes() { notes.Clear(); foreach (string folder in loaded.Select(d => FolderOf(d.Run)).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)) notes[folder] = MomentNotes.Read(folder); }

    /// <summary>A note belongs to the frame that is closest to its second. One after the end of the run is from a recording that was longer once, and is left out.</summary>
    List<PinnedNote> NotesOf(IEnumerable<ShownRun> runs) => runs.SelectMany(r => notes.TryGetValue(FolderOf(r.Data.Run), out List<MomentNote>? all) && r.Data.Count > 0 ? all.Where(n => n.Run == r.Data.Run.Number && n.Second <= r.Data.Length + 0.001).Select(n => new PinnedNote(r, r.Data.IndexAt(n.Second), n.Text)) : Enumerable.Empty<PinnedNote>()).ToList();

    void WriteNote(PickedFrame frame, string text)
    {
        SavedRun run = frame.Run.Data.Run; string folder = FolderOf(run); if (folder.Length == 0) return;
        try { List<MomentNote> all = MomentNotes.With(MomentNotes.Read(folder), run.Number, frame.Run.Data.Seconds[frame.Index], text); MomentNotes.Write(folder, all); notes[folder] = all; }
        catch (Exception e) when (Errors.OfFile(e)) { model.Say($"The note could not be saved: {e.Message}"); return; }
        state.ShowNotes(NotesOf(state.Runs));
    }

    internal bool IsHidden(SavedRun run) => hidden.Contains(run.Key);

    /// <summary>Takes a run out of all graphs or puts it back. It stays chosen and keeps its color.</summary>
    internal void Hide(SavedRun run, bool hide) { if (hide ? !hidden.Add(run.Key) : !hidden.Remove(run.Key)) return; Reshow(); ShowChips(); }

    void ShowEmpty(bool on)
    {
        Scroll.Visibility = on ? Visibility.Hidden : Visibility.Visible; EmptyHost.Child = null; if (!on) return;
        bool results = model.Sets(test).Count > 0, recordings = model.Sets(test).Any(s => s.Runs.Any(r => r.HasRecording));
        string title = recordings ? "No run is chosen" : results ? "The recordings of these runs are gone" : $"There are no {test} results yet";
        string text = recordings ? "Choose a run above to see it here." : results ? "The results are still in the table, but the folders with the recorded frames were deleted or moved. New tests can be shown here." : "Run a test first. Afterwards every frame of it can be seen here.";
        EmptyHost.Child = new EmptyCard("Graphs", title, text, recordings ? null : model.GoToTest);
    }

    Color SetColor(string label) => model.ColorOf(test, label);

    /// <summary>A run keeps its shade for as long as it is shown, also when others of its set come and go. A new one gets the first shade that is free.</summary>
    readonly Dictionary<string, int> shades = new();
    void GiveShades()
    {
        foreach (string gone in shades.Keys.Where(k => chosen.All(r => r.Key != k)).ToList()) shades.Remove(gone);
        foreach (SavedRun run in chosen) if (!shades.ContainsKey(run.Key)) shades[run.Key] = Enumerable.Range(0, MostRuns + 1).First(i => chosen.All(r => r.Label != run.Label || !shades.TryGetValue(r.Key, out int taken) || taken != i));
    }

    /// <summary>The color that the user gave this run alone, or else the color of its set in the brightness of the run.</summary>
    Color ColorOf(SavedRun run) => OwnColor(run) is string own ? Look.FromHex(own) : Shaded(SetColor(run.Label), Shades[shades[run.Key] % Shades.Length]);

    /// <summary>
    /// The color of a set in the brightness of one of its runs. A brighter run of a set that is bright already would be nearly white, like the text and the grid,
    /// so the brighter shades of such a set end where they can still be told from the text, and keep their order.
    /// </summary>
    internal static Color Shaded(Color set, double amount)
    {
        if (amount <= 0) return Look.Shade(set, amount);
        double most = Shades.Max(), limit = most; Color ink = Look.Color("Ink"); while (limit > 0.1 && Look.Contrast(Look.Shade(set, limit), ink) < ApartFromText) limit -= 0.02;
        return Look.Shade(set, amount * limit / most);
    }
    /// <summary>How much a line has to differ from the text, as a contrast.</summary>
    const double ApartFromText = 1.7;
    string? OwnColor(SavedRun run) => model.Settings.Colors.TryGetValue(AppSettings.ColorKey(run), out string? hex) && AppSettings.IsColor(hex) ? hex : null;
    static LineStyle StyleOf(GraphSetup setup) => new(setup.LineWidth, setup.FpsSeconds, setup.Band);

    Button? add;
    Button AddButton()
    {
        var b = new Button { Height = 32, Padding = new Thickness(12, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8) }; var content = new StackPanel { Orientation = Orientation.Horizontal }; content.Children.Add(new Path { Style = Look.Style("Icon"), Data = Look.Icon("Plus"), Margin = new Thickness(0, 0, 6, 0), LayoutTransform = new ScaleTransform(0.85, 0.85) }); content.Children.Add(new TextBlock { Text = "Choose runs", VerticalAlignment = VerticalAlignment.Center }); b.Content = content; b.Click += delegate { OpenRuns(b); }; AutomationProperties.SetName(b, "Choose runs"); return b;
    }

    void ShowChips()
    {
        Chips.Children.Clear();
        foreach (SavedRun run in chosen)
        {
            var dot = new Button { Style = Look.Style("IconButton"), Width = 26, Height = 26, Content = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = Look.Frozen(ColorOf(run)) }, ToolTip = "Choose a color for this set, or for this run alone" }; AutomationProperties.SetName(dot, $"Color of {run.Label}"); dot.Click += delegate { OpenColors(dot, run); };
            var away = new Button { Style = Look.Style("IconButton"), Width = 26, Height = 26, Content = new Path { Style = Look.Style("Icon"), Data = Look.Icon("Close"), LayoutTransform = new ScaleTransform(0.7, 0.7) }, ToolTip = "Remove" }; AutomationProperties.SetName(away, $"Remove {run.Name}"); away.Click += async delegate { chosen.Remove(run); Task load = Load(); add!.Focus(); await load; }; // the button is gone, and the focus with it
            bool off = hidden.Contains(run.Key); var text = new TextBlock { Text = run.Name, FontSize = 13, Opacity = off ? 0.45 : 1, TextDecorations = off ? TextDecorations.Strikethrough : null }; if (off) dot.Opacity = 0.45; // never the color alone
            var name = new Button { Style = Look.Style("RowButton"), Padding = new Thickness(3, 3, 3, 3), VerticalAlignment = VerticalAlignment.Center, Content = text, ToolTip = off ? "Hidden. Click to show this run again" : "Click to hide this run for a moment. Point here to make it stand out" }; AutomationProperties.SetName(name, $"{(off ? "Show" : "Hide")} {run.Name}");
            name.Click += delegate { Hide(run, !hidden.Contains(run.Key)); (Chips.Children.OfType<Border>().Select(b => ((StackPanel)b.Child).Children[1]).FirstOrDefault(b => Equals(((FrameworkElement)b).Tag, run.Key)) as Button)?.Focus(); }; name.Tag = run.Key; // the chips are made again, and the focus stays on this one
            var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(dot); line.Children.Add(name); line.Children.Add(away);
            var chip = new Border { Style = Look.Style("Card"), CornerRadius = new CornerRadius(16), Padding = new Thickness(3, 2, 3, 2), Margin = new Thickness(0, 0, 8, 8), Child = line };
            void StandOut(bool on) => state.Highlight(on ? loaded.FirstOrDefault(d => d.Run.Key == run.Key && !hidden.Contains(run.Key)).Data : null);
            chip.MouseEnter += delegate { StandOut(true); }; chip.MouseLeave += delegate { StandOut(false); }; name.GotKeyboardFocus += delegate { StandOut(true); }; name.LostKeyboardFocus += delegate { StandOut(chip.IsMouseOver); };
            Chips.Children.Add(chip);
        }
        add ??= AddButton(); add.IsEnabled = model.Sets(test).Count > 0; Chips.Children.Add(add); // always the same button, so that the focus can come back to it
    }

    // ---------- numbers ----------

    /// <summary>The chosen numbers of each set, averaged over all of its runs. The first set is the one the others are compared with.</summary>
    void ShowTiles()
    {
        Tiles.Children.Clear(); changes.Clear(); TilesNote.Text = "";
        List<string> labels = chosen.Select(r => r.Label).Distinct().ToList(); List<List<CsvTable.Row>> rows = labels.Select(l => model.Sets(test).First(s => s.Label == l).Runs.Select(r => r.Row).ToList()).ToList();
        if (labels.Count > 0) TilesNote.Text = $"Averages: {string.Join(", ", labels.Select((l, i) => $"{l} ({rows[i].Count} {(rows[i].Count == 1 ? "run" : "runs")})"))}.{(labels.Count > 1 ? $" Change against {labels[0]}." : "")}";
        foreach (string column in model.Settings.Graphs.Numbers)
        {
            Stat stat = Comparison.Stats.First(s => s.Column == column); var part = new StackPanel(); part.Children.Add(new TextBlock { Text = stat.Name + (stat.Unit is "" or "FPS" ? "" : $" ({stat.Unit})"), Style = Look.Style("Caption"), Margin = new Thickness(0, 0, 0, 4) }); double? first = null;
            for (int i = 0; i < labels.Count; i++)
            {
                List<double> values = rows[i].Select(r => Comparison.ValueOf(r, column)).Where(v => v != null).Select(v => v!.Value).ToList(); double? value = values.Count > 0 ? values.Average() : null; if (i == 0) first = value;
                var line = new DockPanel { Margin = new Thickness(0, 1, 0, 1), ToolTip = $"{labels[i]}, average of {values.Count} {(values.Count == 1 ? "run" : "runs")}" }; line.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Look.Frozen(SetColor(labels[i])), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
                if (i > 0 && new ComparedValue(stat.Name, stat.Unit, first, value).Percent is double change)
                {
                    ComparedValue? judged = Comparison.OfScore(model.Table(test), labels[0], labels[i], column); string verdict = judged?.Verdict ?? ""; // only a difference that is not chance gets a color
                    var text = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Look.Brush(judged?.Tone switch { Tone.Win => "Win", Tone.Loss => "Alert", _ => "Muted" }), ToolTip = verdict.Length > 0 ? verdict : null }; changes.Add((text, Numbers.ShowPercent(change), judged?.Tone ?? Tone.None)); DockPanel.SetDock(text, Dock.Right); line.Children.Add(text);
                }
                line.Children.Add(new TextBlock { Text = value is double v ? Numbers.Show(v, stat.Unit == "FPS" ? "#,0" : v < 10 ? "0.00" : "0.#") : "-", Style = Look.Style("Title"), FontSize = labels.Count > 2 ? 16 : 20 }); part.Children.Add(line);
            }
            Tiles.Children.Add(new Border { Style = Look.Style("Card"), CornerRadius = new CornerRadius(8), Padding = TilePadding, Child = part });
        }
        ShowChanges(); Tiles.Visibility = TilesNote.Visibility = Tiles.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Whether a change is good is written beside it. In a narrow tile there is only room for a sign, so that it is never the color alone.</summary>
    void ShowChanges()
    {
        bool narrow = Tiles.Each(Tiles.ActualWidth) < 170;
        foreach ((TextBlock text, string percent, Tone tone) in changes)
        {
            text.Inlines.Clear(); string word = tone switch { Tone.Win => " better", Tone.Loss => " worse", _ => "" }; AutomationProperties.SetName(text, percent + word);
            // drawn and not written, because no font is sure to have these signs
            if (narrow && tone != Tone.None) text.Inlines.Add(new System.Windows.Documents.InlineUIContainer(new Path { Data = Look.Icon(tone == Tone.Win ? "Check" : "Close"), Stroke = text.Foreground, StrokeThickness = 1.8, Width = 9, Height = 9, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 5, 0) }) { BaselineAlignment = BaselineAlignment.Center });
            text.Inlines.Add(narrow ? percent : percent + word);
        }
    }
    readonly List<(TextBlock Text, string Percent, Tone Tone)> changes = new();

    // ---------- graphs ----------

    void BuildBoard() { board.Children.Clear(); foreach (PanelSetting p in model.Settings.Graphs.Panels) AddPanel(p); }

    void AddPanel(PanelSetting setting)
    {
        UIElement graph = setting.Kind switch { PanelKind.Spread => new ShapeChart(state, false), PanelKind.Percentiles => new ShapeChart(state, true), PanelKind.Averages => new AveragesView(), PanelKind.Slowest => new SlowestView(state), PanelKind.Sensor or PanelKind.Sensor2 => new SensorTimeChart(state, setting.Kind, setting.Sensor), PanelKind.Events => new EventsChart(state, MomentsOf), _ => new TimeChart(state, setting.Kind) };
        if (graph is AveragesView a) a.Chosen += async set => { List<SavedRun> runs = Limited(set.Runs).ToList(); if (runs.Count == 0) { model.Say($"The recordings of {set.Label} are gone"); return; } chosen.Clear(); chosen.AddRange(runs); await Load(); };
        var panel = new GraphPanel(setting, state, graph); panel.Changed += _ => { board.InvalidateMeasure(); SaveSetup(); }; panel.Removed += p => { board.Children.Remove(p); SaveSetup(); }; panel.Moved += board.Move; panel.Said += model.Say; board.Add(panel);
        if (graph is SensorTimeChart sensor) sensor.Chosen += panel.Choose;
    }

    /// <summary>What happened in the measured part of a demo run. The measuring begins after the warm-up, which is played from the tick that is saved with the run. Null when the demo is not known.</summary>
    internal List<Moment>? MomentsOf(SavedRun run)
    {
        if (run.Test != TestKind.Demo || run.Row.Number("StartTick") is not double tick || model.Demos.Named(run.Row["Demo"], tick) is not DemoMatch match) return null;
        return DemoMoments.Of(match, tick, model.At.Times.DemoWarmUp, run.Row.Number("Seconds") ?? model.At.Times.DemoMeasured);
    }

    void ShowAverages() { foreach (AveragesView a in board.Panels.Select(p => p.Graph).OfType<AveragesView>()) a.Show(model.Sets(test).Take(12).ToList(), s => SetColor(s.Label)); }

    GraphSetup Current => model.Settings.Graphs with { Panels = board.Panels.Select(p => p.Setting).ToList(), FpsTarget = state.FpsTarget, StutterMs = state.ChosenStutterMs };

    /// <summary>The overview and the numbers of the part, when the user wants them. One that is not wanted is not there at all, so it reads no frames.</summary>
    void ShowExtras()
    {
        GraphSetup setup = model.Settings.Graphs;
        if (!setup.PartNumbers) PartHost.Child = null; else PartHost.Child ??= new PartView(state) { Slim = Short };
        if (!setup.Overview) OverviewHost.Child = null; else OverviewHost.Child ??= new Overview(state) { Slim = Short };
        PartHost.Visibility = setup.PartNumbers ? Visibility.Visible : Visibility.Collapsed; OverviewHost.Visibility = setup.Overview && state.Runs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Below this height of the page, what stands above the graphs is drawn closer together. A window of 800 pixels has about this much.</summary>
    internal const double ShortBelow = 600;
    /// <summary>The window is not high, so the numbers and the overview take less of it and the first graph is not pushed out of sight.</summary>
    internal bool Short { get; private set; }

    void FitHeight() { bool now = Scroll.ActualHeight > 0 && Scroll.ActualHeight < ShortBelow; if (now == Short) return; Short = now; ShowHeight(); }

    void ShowHeight()
    {
        if (Part is PartView part) part.Slim = Short; if (Strip is Overview strip) strip.Slim = Short;
        foreach (FrameworkElement e in new FrameworkElement[] { Tiles, PartHost, OverviewHost }) e.Margin = new Thickness(0, 0, 0, Short ? 8 : 12);
        foreach (Border tile in Tiles.Children.OfType<Border>()) tile.Padding = TilePadding;
    }
    Thickness TilePadding => Short ? new Thickness(12, 6, 12, 6) : new Thickness(12, 10, 12, 10);

    internal PartView? Part => PartHost.Child as PartView;
    internal Overview? Strip => OverviewHost.Child as Overview;
    void SaveSetup() { model.Settings.Graphs = Current; model.SaveSettings(); }

    void Use(GraphSetup setup) { model.Settings.Graphs = setup; state.SetLimits(setup.StutterMs, setup.FpsTarget, false); state.SetStyle(StyleOf(setup)); BuildBoard(); ShowExtras(); ShowTiles(); ShowAverages(); model.SaveSettings(); }

    // ---------- menus ----------

    StackPanel Open(UIElement below, double width)
    {
        var list = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; popup.IsOpen = false; popup.PlacementTarget = below; popup.Child = new Border { Style = Look.Style("Flyout"), Width = width, MaxHeight = 560, Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false } };
        popup.IsOpen = true; popup.Child.PreviewKeyDown += (_, e) => { if (e.Key != Key.Escape) return; e.Handled = true; popup.IsOpen = false; (below as Control)?.Focus(); };
        Dispatcher.BeginInvoke(new Action(() => list.MoveFocus(new TraversalRequest(FocusNavigationDirection.First))), System.Windows.Threading.DispatcherPriority.Input); return list;
    }

    static TextBlock Heading(string text) => new() { Text = text, Style = Look.Style("Caption"), Margin = new Thickness(8, 8, 8, 4) };
    static Border Divider() => new() { Height = 1, Background = Look.Brush("Edge"), Margin = new Thickness(4, 6, 4, 4) };

    void OpenRuns(UIElement below)
    {
        StackPanel list = Open(below, 340); list.Children.Add(Heading($"Up to {MostRuns} runs at the same time")); var boxes = new List<CheckBox>();
        void Limit() { foreach (CheckBox b in boxes) b.IsEnabled = b.IsChecked == true || (chosen.Count < MostRuns && (bool)b.Tag); }
        const int MostSets = 60; if (model.Sets(test).Count > MostSets) list.Children.Add(Heading($"These are the newest {MostSets} sets. Open older ones from the Results page"));
        foreach (RunSet set in model.Sets(test).Take(MostSets))
        {
            list.Children.Add(new TextBlock { Text = set.Label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 10, 8, 2), TextTrimming = TextTrimming.CharacterEllipsis });
            foreach (SavedRun run in set.Runs)
            {
                bool there = run.HasRecording; var line = new DockPanel(); var fps = new TextBlock { Text = there ? run.Row.Number("AvgFps") is double v ? Units.Fps(v) : "" : "recording is gone", Style = Look.Style("Caption"), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(fps, Dock.Right); line.Children.Add(fps); line.Children.Add(new TextBlock { Text = $"Run {run.Number}" });
                var box = new CheckBox { Content = line, IsChecked = chosen.Any(r => r.Key == run.Key), Margin = new Thickness(8, 4, 8, 4), Tag = there }; AutomationProperties.SetName(box, run.Name); boxes.Add(box);
                box.Checked += async delegate { chosen.Add(run); Limit(); await Load(); }; box.Unchecked += async delegate { chosen.RemoveAll(r => r.Key == run.Key); Limit(); await Load(); }; list.Children.Add(box);
            }
        }
        Limit();
    }

    /// <summary>
    /// The colors to choose from. A color is for the whole set, so that its runs stay together, unless "Only this run" is ticked:
    /// then it is for this one run, which is how a run that went wrong can be told apart from the others of its set.
    /// </summary>
    void OpenColors(UIElement below, SavedRun run)
    {
        string label = run.Label, setKey = AppSettings.ColorKey(test, label), runKey = AppSettings.ColorKey(run); bool hasOwn = OwnColor(run) != null;
        StackPanel list = Open(below, 236); TextBlock title = Heading($"Color of {label}"); list.Children.Add(title); var row = new WrapPanel { Margin = new Thickness(4, 0, 4, 4) };
        var alone = new CheckBox { Content = $"Only run {run.Number}", IsChecked = hasOwn, Margin = new Thickness(8, 0, 8, 6) }; AutomationProperties.SetName(alone, "Only this run");
        void Name() => title.Text = alone.IsChecked == true ? $"Color of {label}, run {run.Number} only" : $"Color of {label}"; alone.Checked += delegate { Name(); }; alone.Unchecked += delegate { Name(); }; Name(); // the title says what gets the color
        async void Done() { popup.IsOpen = false; model.SaveSettings(); Task load = Load(); Chips.Children.OfType<Border>().Select(b => ((StackPanel)b.Child).Children[0]).FirstOrDefault(d => AutomationProperties.GetName(d) == $"Color of {label}")?.Focus(); await load; }
        void Set(string hex) { model.Settings.Colors[alone.IsChecked == true ? runKey : setKey] = hex; Done(); }
        Color now = hasOwn ? ColorOf(run) : SetColor(label);
        for (int i = 1; i <= AppModel.SetColors; i++) { string hex = Look.ToHex(Look.Color($"Set{i}")); var b = new Button { Style = Look.Style("IconButton"), Width = 34, Height = 34, Content = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Look.Frozen(Look.FromHex(hex)), BorderBrush = Look.Brush("Ink"), BorderThickness = new Thickness(Look.ToHex(now) == hex ? 2 : 0) } }; AutomationProperties.SetName(b, $"Color {i}"); b.Click += delegate { Set(hex); }; row.Children.Add(b); }
        list.Children.Add(row); var own = new TextBox { Text = Look.ToHex(now), MaxLength = 7, Margin = new Thickness(8, 0, 8, 4) }; AutomationProperties.SetName(own, "Own color"); var hint = new TextBlock { Style = Look.Style("Note"), Text = "Or type an own color, such as #ffcc00", Margin = new Thickness(8, 0, 8, 6) };
        // A color for one run is drawn as it is. One for a set is also drawn in darker shades for its other runs, so the darkest of them has to be seen too.
        own.TextChanged += delegate { bool valid = AppSettings.IsColor(own.Text), seen = valid && Look.Contrast(alone.IsChecked == true ? Look.FromHex(own.Text) : Look.Shade(Look.FromHex(own.Text), Shades.Min()), Look.Color("Card")) >= 3; hint.Text = !valid ? "Six digits after #, such as #ffcc00" : seen ? "Press Enter to use it" : "Too dark to be seen on these cards"; own.Tag = seen; };
        own.KeyDown += (_, e) => { if (e.Key == Key.Enter && own.Tag is true) Set(own.Text.ToLowerInvariant()); }; list.Children.Add(own); list.Children.Add(hint); list.Children.Add(alone);
        if (hasOwn) { var back = new Button { Content = "Use the color of the set again", Style = Look.Style("RowButton") }; back.Click += delegate { model.Settings.Colors.Remove(runKey); Done(); }; list.Children.Add(back); }
    }

    void OpenCustomize()
    {
        StackPanel list = Open(Customize, 300); list.Children.Add(Heading("Graphs"));
        foreach (PanelKind kind in (PanelKind[])Enum.GetValues(typeof(PanelKind)))
        {
            var box = new CheckBox { Content = PanelText.Title(kind), IsChecked = board.Panels.Any(p => p.Setting.Kind == kind), Margin = new Thickness(8, 4, 8, 4), ToolTip = new TextBlock { Text = PanelText.About(kind), TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } };
            box.Checked += delegate { AddPanel(new PanelSetting(kind, kind is PanelKind.FrameTime or PanelKind.Fps or PanelKind.Sensor or PanelKind.Sensor2 or PanelKind.Events, kind == PanelKind.Events ? PanelHeight.Small : PanelHeight.Medium)); ShowAverages(); SaveSetup(); }; box.Unchecked += delegate { foreach (GraphPanel p in board.Panels.Where(p => p.Setting.Kind == kind).ToList()) board.Children.Remove(p); SaveSetup(); }; list.Children.Add(box);
        }
        list.Children.Add(Divider()); list.Children.Add(Heading("Above the graphs"));
        void Extra(string name, string about, bool on, Func<bool, GraphSetup> with) { var box = new CheckBox { Content = name, IsChecked = on, Margin = new Thickness(8, 4, 8, 4), ToolTip = new TextBlock { Text = about, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } }; void Change() { model.Settings.Graphs = with(box.IsChecked == true); ShowExtras(); SaveSetup(); } box.Checked += delegate { Change(); }; box.Unchecked += delegate { Change(); }; list.Children.Add(box); }
        Extra("Numbers of the shown part", "Average, lows, longest frame and stutters of each run, for the part that the graphs show or that is marked with Ctrl and dragging.", model.Settings.Graphs.PartNumbers, on => model.Settings.Graphs with { PartNumbers = on });
        Extra("Overview of the whole run", "A strip with the whole run and a frame around the part that the graphs show. The frame can be dragged.", model.Settings.Graphs.Overview, on => model.Settings.Graphs with { Overview = on });
        list.Children.Add(Divider()); list.Children.Add(Heading("Lines"));
        void Restyle(GraphSetup with) { model.Settings.Graphs = with; state.SetStyle(StyleOf(with)); SaveSetup(); }
        list.Children.Add(Field($"Thickness ({Numbers.Write(GraphSetup.LeastLineWidth)} to {Numbers.Write(GraphSetup.MostLineWidth)} pixels)", Numbers.Write(model.Settings.Graphs.LineWidth), false, v => Restyle(model.Settings.Graphs with { LineWidth = v!.Value }), GraphSetup.LeastLineWidth, GraphSetup.MostLineWidth));
        list.Children.Add(Field("FPS averaged over (seconds)", Numbers.Write(model.Settings.Graphs.FpsSeconds), false, v => Restyle(model.Settings.Graphs with { FpsSeconds = v!.Value }), GraphSetup.LeastFpsSeconds, GraphSetup.MostFpsSeconds));
        var band = new CheckBox { Content = new TextBlock { Text = "Band from the shortest to the longest frame", TextWrapping = TextWrapping.Wrap }, /* wrapped, because the panel is narrower than this line */ IsChecked = model.Settings.Graphs.Band, Margin = new Thickness(8, 4, 8, 4) }; band.Checked += delegate { Restyle(model.Settings.Graphs with { Band = true }); }; band.Unchecked += delegate { Restyle(model.Settings.Graphs with { Band = false }); }; list.Children.Add(band);
        list.Children.Add(Divider()); list.Children.Add(Heading("Limits")); list.Children.Add(Field("Stutter over (ms)", state.ChosenStutterMs is double own ? Numbers.Write(own) : "", true, v => state.SetLimits(v, state.FpsTarget, true), 0.1, 1000)); list.Children.Add(new TextBlock { Style = Look.Style("Note"), Text = "Empty: 5 ms, or 2.5 times the usual frame time when that is longer.", Margin = new Thickness(8, 0, 8, 6) }); list.Children.Add(Field("FPS target (empty for none)", state.FpsTarget is double t ? Numbers.Write(t) : "", true, v => state.SetLimits(state.ChosenStutterMs, v, true), 1, 10000));
        list.Children.Add(Divider()); list.Children.Add(Heading($"Numbers (up to {GraphSetup.MostNumbers})")); var boxes = new List<CheckBox>();
        void Limit() { int n = boxes.Count(b => b.IsChecked == true); foreach (CheckBox b in boxes) b.IsEnabled = b.IsChecked == true || n < GraphSetup.MostNumbers; }
        foreach (Stat s in Comparison.Stats)
        {
            var box = new CheckBox { Content = s.Name, IsChecked = model.Settings.Graphs.Numbers.Contains(s.Column), Margin = new Thickness(8, 4, 8, 4) }; boxes.Add(box);
            void Change() { model.Settings.Graphs = model.Settings.Graphs with { Numbers = Comparison.Stats.Where((x, i) => boxes[i].IsChecked == true).Select(x => x.Column).ToList() }; Limit(); SaveSetup(); ShowTiles(); }
            list.Children.Add(box); box.Checked += delegate { Change(); }; box.Unchecked += delegate { Change(); };
        }
        Limit(); list.Children.Add(Divider()); var reset = new Button { Style = Look.Style("RowButton"), Content = "Back to the normal setup" }; reset.Click += delegate { popup.IsOpen = false; Use(new GraphSetup()); }; list.Children.Add(reset);
    }

    /// <summary>A number that is used as soon as it makes sense.</summary>
    static DockPanel Field(string name, string value, bool optional, Action<double?> use, double low, double high)
    {
        var box = new TextBox { Text = value, Width = 76, MaxLength = 6 }; AutomationProperties.SetName(box, name); DockPanel.SetDock(box, Dock.Right); var line = new DockPanel { Margin = new Thickness(8, 3, 8, 3) }; line.Children.Add(box); line.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        // The old number is marked when the field is entered, so that typing replaces it. Otherwise "3.5" typed into "1.6" is no number and nothing happens.
        box.GotKeyboardFocus += delegate { box.SelectAll(); }; box.PreviewMouseLeftButtonDown += (_, e) => { if (!box.IsKeyboardFocusWithin) { e.Handled = true; box.Focus(); } };
        box.TextChanged += delegate
        {
            string text = box.Text.Trim().Replace(',', '.'); double? v = Numbers.Read(text); bool good = v >= low && v <= high || (optional && text.Length == 0); if (good) { box.ClearValue(Control.BorderBrushProperty); use(v); } else box.BorderBrush = Look.Brush("Alert");
        };
        return line;
    }

    void OpenViews()
    {
        StackPanel list = Open(Views, 300); List<SavedView> views = model.Settings.Views; list.Children.Add(Heading(views.Count > 0 ? "Saved views" : "There are no saved views yet"));
        foreach (SavedView view in views.ToList())
        {
            var open = new Button { Style = Look.Style("RowButton"), Content = new TextBlock { Text = view.Name, TextTrimming = TextTrimming.CharacterEllipsis } }; open.Click += delegate { popup.IsOpen = false; UseView(view); Views.Focus(); };
            var away = new Button { Style = Look.Style("IconButton"), Content = new Path { Style = Look.Style("Icon"), Data = Look.Icon("Close"), LayoutTransform = new ScaleTransform(0.75, 0.75) }, ToolTip = "Delete" }; AutomationProperties.SetName(away, $"Delete {view.Name}"); var line = new DockPanel(); DockPanel.SetDock(away, Dock.Right); line.Children.Add(away); line.Children.Add(open); away.Click += delegate { views.Remove(view); model.SaveSettings(); list.Children.Remove(line); }; list.Children.Add(line);
        }
        list.Children.Add(Divider()); list.Children.Add(Heading("Save what you see now as")); var name = new TextBox { MaxLength = 40, Margin = new Thickness(0, 0, 8, 0) }; AutomationProperties.SetName(name, "Name of the view"); var save = new Button { Content = "Save", Height = 32, IsEnabled = false }; DockPanel.SetDock(save, Dock.Right); var row = new DockPanel { Margin = new Thickness(8, 0, 8, 8) }; row.Children.Add(save); row.Children.Add(name); list.Children.Add(row);
        void Save() { string n = name.Text.Trim(); if (n.Length == 0) return; views.RemoveAll(v => v.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); views.Add(new SavedView(n, Current, test, chosen.Select(r => r.Key).ToList())); if (model.SaveSettings()) popup.IsOpen = false; }
        name.TextChanged += delegate { string n = name.Text.Trim(); save.IsEnabled = n.Length > 0; save.Content = views.Any(v => v.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) ? "Replace" : "Save"; }; name.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); }; save.Click += delegate { Save(); };
    }

    /// <summary>The runs of a view are shown again if they still exist. Otherwise the view is used for the runs that are shown now.</summary>
    internal async void UseView(SavedView view)
    {
        Use(view.Setup); List<SavedRun> runs = Limited(model.Sets(view.Test).SelectMany(s => s.Runs).Where(r => view.Runs.Contains(r.Key))).OrderBy(r => view.Runs.ToList().IndexOf(r.Key)).ToList(); if (runs.Count == 0) return;
        Select(view.Test); chosen.Clear(); chosen.AddRange(runs); Loading = Load(); await Loading;
    }
}
