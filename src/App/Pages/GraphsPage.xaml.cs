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
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Path = System.Windows.Shapes.Path;

namespace Cs2Benchmark.App.Pages;

/// <summary>Any runs over each other, in the graphs the user has chosen and arranged.</summary>
partial class GraphsPage : UserControl, ITopBar, IToolRow
{
    public const int MostRuns = 6;
    /// <summary>A run alone has the color of its set, as on every other page. Several runs of one set have it in different brightness, which belongs to the number of the run.</summary>
    internal static readonly double[] Shades = { 0, 0.4, -0.2, 0.58, 0.2, 0.74 };

    readonly AppModel model; readonly GraphState state = new(); readonly Board board = new(); readonly Popup popup = new() { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom, PopupAnimation = PopupAnimation.None };
    readonly List<SavedRun> chosen = new(); readonly PairBar pair; TestKind test; int loading; (TestKind, string?, string?) shown; bool changing;
    readonly StackPanel tools = new() { Orientation = Orientation.Horizontal };
    internal Button All { get; } = new() { Style = Look.Style("IconButton"), Width = 34, Height = 34, ToolTip = "Show the whole run", Margin = new Thickness(0, 0, 6, 0), Content = new Path { Style = Look.Style("Icon"), Data = Look.Icon("Fit") } };
    internal Button Views { get; } = new() { Content = "Views", Margin = new Thickness(0, 0, 8, 0), ToolTip = "Saved views: graphs, numbers, limits and runs under one name" };
    internal Button Customize { get; } = new() { Content = "Customize", ToolTip = "Choose graphs, numbers and limits" };
    internal ListBox Which => pair.Which;
    public UIElement TopBar => pair;
    public UIElement ToolRow => tools;

    public GraphsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); pair = new PairBar(model, true); AutomationProperties.SetName(All, "Show the whole run"); Help.SetTopic(Customize, "Graphs.Views"); foreach (Button b in new[] { All, Views, Customize }) tools.Children.Add(b); Help.AddTo(this); Help.AddTo(tools); BoardHost.Child = board; InspectorHost.Child = new Inspector(state);
        GraphSetup setup = model.Settings.Graphs; state.SetLimits(setup.StutterMs, setup.FpsTarget, false); BuildBoard();
        board.Reordered += SaveSetup; state.LimitsChosen += SaveSetup; Tiles.SizeChanged += delegate { ShowChanges(); }; model.ResultsChanged += Refresh; model.Forgotten += () => { loading++; state.Show(Array.Empty<ShownRun>()); }; // a test begins and needs the memory; afterwards the results change and everything comes back
        // both this page and Compare are about the same two tests. Another pair shows its typical runs, and whoever wants others adds them below
        model.PairChanged += async delegate { if (changing || shown == PairNow) return; Select(model.PairTest); ChooseTypical(); Loading = Load(); await Loading; };
        All.Click += delegate { state.ShowAll(); }; Views.Click += delegate { OpenViews(); }; Customize.Click += delegate { OpenCustomize(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && state.Picked != null && !popup.IsOpen) { state.Pick(null); e.Handled = true; } };
        Select(model.PairTest); ChooseTypical(); Loading = Load();
    }

    internal GraphState State => state;
    internal Board Panels => board;
    internal Popup Menu => popup;
    /// <summary>The recordings that are being read.</summary>
    internal Task Loading { get; private set; }

    (TestKind, string?, string?) PairNow => (model.PairTest, model.Pair?.Before, model.Pair?.After);
    void Select(TestKind t) { test = t; if (model.PairTest != t) { changing = true; model.UsePair(t); changing = false; } shown = PairNow; }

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
chosen.Clear(); if (model.PairOf(test) is not (string before, string after)) return;
        foreach (string label in new[] { before, after }.Distinct()) if (model.SetOf(test, label) is RunSet set && set.Runs.Any(r => r.HasRecording)) chosen.Add(Typical(set));
        if (chosen.Count == 0 && model.Sets(test).FirstOrDefault(s => s.Runs.Any(r => r.HasRecording)) is RunSet any) chosen.Add(Typical(any)); // recordings of old tests can be gone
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
        state.Show(data.Select(d => new ShownRun(d.Data, ColorOf(d.Run))).ToList()); ShowTiles(); ShowAverages(); ShowEmpty(data.Count == 0);
    }

    void ShowEmpty(bool on)
    {
        Scroll.Visibility = on ? Visibility.Hidden : Visibility.Visible; EmptyHost.Child = null; if (!on) return;
        bool results = model.Sets(test).Count > 0, recordings = model.Sets(test).Any(s => s.Runs.Any(r => r.HasRecording));
        string title = recordings ? "No run is chosen" : results ? "The recordings of these runs are gone" : $"There are no {test} results yet";
        string text = recordings ? "Choose a run above to see it here." : results ? "The results are still in the table, but the folders with the recorded frames were deleted or moved. New tests can be shown here." : "Run a test first. Afterwards every frame of it can be seen here.";
        EmptyHost.Child = new EmptyCard(title, text, "Measure your PC", recordings ? null : model.GoToTest);
    }

    Color SetColor(string label) => model.ColorOf(test, label);

    /// <summary>A run keeps its shade for as long as it is shown, also when others of its set come and go. A new one gets the first shade that is free.</summary>
    readonly Dictionary<string, int> shades = new();
    void GiveShades()
    {
        foreach (string gone in shades.Keys.Where(k => chosen.All(r => r.Key != k)).ToList()) shades.Remove(gone);
        foreach (SavedRun run in chosen) if (!shades.ContainsKey(run.Key)) shades[run.Key] = Enumerable.Range(0, MostRuns + 1).First(i => chosen.All(r => r.Label != run.Label || !shades.TryGetValue(r.Key, out int taken) || taken != i));
    }

    Color ColorOf(SavedRun run) => Look.Shade(SetColor(run.Label), Shades[shades[run.Key] % Shades.Length]);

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
            var dot = new Button { Style = Look.Style("IconButton"), Width = 26, Height = 26, Content = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = Look.Frozen(ColorOf(run)) }, ToolTip = "Choose a color for this set" }; AutomationProperties.SetName(dot, $"Color of {run.Label}"); dot.Click += delegate { OpenColors(dot, run.Label); };
            var away = new Button { Style = Look.Style("IconButton"), Width = 26, Height = 26, Content = new Path { Style = Look.Style("Icon"), Data = Look.Icon("Close"), LayoutTransform = new ScaleTransform(0.7, 0.7) }, ToolTip = "Remove" }; AutomationProperties.SetName(away, $"Remove {run.Name}"); away.Click += async delegate { chosen.Remove(run); Task load = Load(); add!.Focus(); await load; }; // the button is gone, and the focus with it
            var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(dot); line.Children.Add(new TextBlock { Text = run.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Margin = new Thickness(3, 0, 3, 0) }); line.Children.Add(away);
            Chips.Children.Add(new Border { BorderBrush = Look.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), Padding = new Thickness(3, 2, 3, 2), Margin = new Thickness(0, 0, 8, 8), Child = line });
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
            Tiles.Children.Add(new Border { Style = Look.Style("Card"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Child = part });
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
        UIElement graph = setting.Kind switch { PanelKind.Spread => new ShapeChart(state, false), PanelKind.Percentiles => new ShapeChart(state, true), PanelKind.Averages => new AveragesView(), PanelKind.Slowest => new SlowestView(state), _ => new TimeChart(state, setting.Kind) };
        if (graph is AveragesView a) a.Chosen += async set => { List<SavedRun> runs = Limited(set.Runs).ToList(); if (runs.Count == 0) { model.Say($"The recordings of {set.Label} are gone"); return; } chosen.Clear(); chosen.AddRange(runs); await Load(); };
        var panel = new GraphPanel(setting, state, graph); panel.Changed += _ => { board.InvalidateMeasure(); SaveSetup(); }; panel.Removed += p => { board.Children.Remove(p); SaveSetup(); }; panel.Moved += board.Move; panel.Said += model.Say; board.Add(panel);
    }

    void ShowAverages() { foreach (AveragesView a in board.Panels.Select(p => p.Graph).OfType<AveragesView>()) a.Show(model.Sets(test).Take(12).ToList(), s => SetColor(s.Label)); }

    GraphSetup Current => new() { Panels = board.Panels.Select(p => p.Setting).ToList(), Numbers = model.Settings.Graphs.Numbers, FpsTarget = state.FpsTarget, StutterMs = state.ChosenStutterMs };
    void SaveSetup() { model.Settings.Graphs = Current; model.SaveSettings(); }

    void Use(GraphSetup setup) { model.Settings.Graphs = setup; state.SetLimits(setup.StutterMs, setup.FpsTarget, false); BuildBoard(); ShowTiles(); ShowAverages(); model.SaveSettings(); }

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

    void OpenColors(UIElement below, string label)
    {
        StackPanel list = Open(below, 236); list.Children.Add(Heading($"Color of {label}")); var row = new WrapPanel { Margin = new Thickness(4, 0, 4, 4) }; string key = AppSettings.ColorKey(test, label);
        async void Set(string hex) { popup.IsOpen = false; model.Settings.Colors[key] = hex; model.SaveSettings(); pair.ShowColors(); Task load = Load(); Chips.Children.OfType<Border>().Select(b => ((StackPanel)b.Child).Children[0]).FirstOrDefault(d => AutomationProperties.GetName(d) == $"Color of {label}")?.Focus(); await load; }
        for (int i = 1; i <= AppModel.SetColors; i++) { string hex = Look.ToHex(Look.Color($"Set{i}")); var b = new Button { Style = Look.Style("IconButton"), Width = 34, Height = 34, Content = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Look.Frozen(Look.FromHex(hex)), BorderBrush = Look.Brush("Ink"), BorderThickness = new Thickness(Look.ToHex(SetColor(label)) == hex ? 2 : 0) } }; AutomationProperties.SetName(b, $"Color {i}"); b.Click += delegate { Set(hex); }; row.Children.Add(b); }
        list.Children.Add(row); var own = new TextBox { Text = Look.ToHex(SetColor(label)), MaxLength = 7, Margin = new Thickness(8, 0, 8, 4) }; AutomationProperties.SetName(own, "Own color"); var hint = new TextBlock { Style = Look.Style("Note"), Text = "Or type an own color, such as #ffcc00", Margin = new Thickness(8, 0, 8, 6) };
        own.TextChanged += delegate { bool valid = AppSettings.IsColor(own.Text), seen = valid && Look.Contrast(Look.Shade(Look.FromHex(own.Text), Shades.Min()), Look.Color("Card")) >= 3; hint.Text = !valid ? "Six digits after #, such as #ffcc00" : seen ? "Press Enter to use it" : "Too dark to be seen on these cards"; own.Tag = seen; };
        own.KeyDown += (_, e) => { if (e.Key == Key.Enter && own.Tag is true) Set(own.Text.ToLowerInvariant()); }; list.Children.Add(own); list.Children.Add(hint);
    }

    void OpenCustomize()
    {
        StackPanel list = Open(Customize, 300); list.Children.Add(Heading("Graphs"));
        foreach (PanelKind kind in (PanelKind[])Enum.GetValues(typeof(PanelKind)))
        {
            var box = new CheckBox { Content = PanelText.Title(kind), IsChecked = board.Panels.Any(p => p.Setting.Kind == kind), Margin = new Thickness(8, 4, 8, 4), ToolTip = new TextBlock { Text = PanelText.About(kind), TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } };
            box.Checked += delegate { AddPanel(new PanelSetting(kind, kind is PanelKind.FrameTime or PanelKind.Fps)); ShowAverages(); SaveSetup(); }; box.Unchecked += delegate { foreach (GraphPanel p in board.Panels.Where(p => p.Setting.Kind == kind).ToList()) board.Children.Remove(p); SaveSetup(); }; list.Children.Add(box);
        }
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
        var box = new TextBox { Text = value, Width = 76, MaxLength = 6 }; AutomationProperties.SetName(box, name); DockPanel.SetDock(box, Dock.Right); var line = new DockPanel { Margin = new Thickness(8, 3, 8, 3) }; line.Children.Add(box); line.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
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
