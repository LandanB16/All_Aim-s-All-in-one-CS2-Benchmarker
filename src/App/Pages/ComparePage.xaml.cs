using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using LookOf = Cs2Benchmark.App.Theme.Look;

namespace Cs2Benchmark.App.Pages;

/// <summary>
/// Two sets side by side: whether the change helped or can be chance, what may explain it, and every number. The answer is about the two tests and stays the same in every view; only the table
/// and what is said about it change.
/// </summary>
partial class ComparePage : UserControl, ITopBar, IEclipsePage
{
    /// <summary>A line of the table. The numbers are written for people, and sorted by what they are.</summary>
    public sealed class Line
    {
        public Line(ComparedValue v, DotRow? dots = null) { Value = v; Dots = dots; }
        public ComparedValue Value { get; }
        public DotRow? Dots { get; }
        public string Name => Unit.Length == 0 || Value.Name.IndexOf(Unit, StringComparison.Ordinal) >= 0 || Dots != null && Unit == "FPS" ? Short(Value.Name) : $"{Short(Value.Name)}, {Unit}";
        public string Unit => Value.Unit;
        public string Before => Value.Before is double v ? Numbers.ShowValue(v, Unit) : "-";
        public string After => Value.After is double v ? Numbers.ShowValue(v, Unit) : "-";
        /// <summary>In words, because a minus is good for a time and bad for the FPS.</summary>
        public string Change => Value.Percent is not double p ? "" : p == 0 ? "the same" : $"{Numbers.Show(Math.Abs(p), "0.0")}% {(Unit switch { "FPS" => p > 0 ? "higher" : "lower", "ms" => p > 0 ? "longer" : "shorter", _ => p > 0 ? "more" : "less" })}";
        public string Result => Value.Shown;
        /// <summary>The names of the results file are for people who know them. Here there is little room.</summary>
        static string Short(string name) => name switch { "99th percentile frame time" => "99% frame time", "99th percentile latency" => "99% latency", "1st percentile FPS" => "1st percentile", "Frame time variation (std. dev.)" => "Variation", "99th percentile minus median" => "99% minus median", "Slow frames (over 2.5x median)" => "Slow frames", _ => name };
        /// <summary>The whole name, when the mouse is over it.</summary>
        public string Full => Value.Name;
        public string Device => Value.Device;
        public Tone Tone => Value.Tone;
    }

    const int RunsOfEach = 3;
    /// <summary>What most people look for. The other values of the overview are one click away.</summary>
    static readonly string[] MainColumns = { "AvgFps", "Low1", "Low01", "P99Ms", "LatencyMs", "CpuBusyMs", "GpuBusyMs" };
    readonly AppModel model; readonly PairBar pair; readonly Dictionary<string, List<CoreSpeed>> speeds = new(); readonly DataGridColumn dots, bars, change, result, device, before, after;
    List<ComparedValue> rows = new(); IReadOnlyDictionary<string, DotRow> dotsOf = new Dictionary<string, DotRow>(); int reading; bool all, more; string? shownPair;

    public ComparePage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); pair = new PairBar(model); foreach (string v in Comparison.AllViews) Look.Items.Add(v);
        DataGridColumn Add(DataGridColumn c) { Table.Columns.Add(c); return c; } string Of(string property) => $"{nameof(Line.Value)}.{property}";
        Add(Tables.Column("", nameof(Line.Name), 190, first: true, tip: true, tipOf: nameof(Line.Full))); before = Add(Tables.Column("Before", nameof(Line.Before), 92, true, Of(nameof(ComparedValue.Before)))); after = Add(Tables.Column("After", nameof(Line.After), 92, true, Of(nameof(ComparedValue.After)))); dots = Add(DotsCell.Column(nameof(Line.Dots)));
        var bar = new FrameworkElementFactory(typeof(ChangeBar)); bar.SetBinding(ChangeBar.ValueProperty, new Binding(nameof(Line.Value))); bar.SetValue(MarginProperty, new Thickness(16, 0, 16, 0)); bar.SetValue(VerticalAlignmentProperty, VerticalAlignment.Stretch); bar.SetValue(HeightProperty, 32.0); bars = Add(new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = bar }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 116, CanUserSort = false });
        change = Add(Tables.Column("Change", nameof(Line.Change), 122, sort: Of(nameof(ComparedValue.Percent)))); result = Add(Tables.Hint(Tables.Column("Result", nameof(Line.Result), 158), $"{Comparison.TooClose}: the single runs of both sets overlap. Not certain: the real change can also be none. Tiny: a clear change, but under {Certainty.Noticed} %, which hardly anybody notices.")); device = Add(Tables.Column("Device", nameof(Line.Device), 220));
        Look.SelectionChanged += delegate { Compare(); }; Search.TextChanged += delegate { ShowRows(); }; Meaning.Click += delegate { new Dialogs.GuideDialog(Window.GetWindow(this)!, Guide.Values).ShowDialog(); }; MoreValues.Click += delegate { all = !all; ShowRows(); }; MoreWords.Click += delegate { more = !more; ShowMore(); };
        OpenGraphs.Click += delegate { OpenRuns(1); }; Copy.Click += delegate { CopyAnswer(); }; Next.Click += delegate { if (Again && Names is (string a, string b)) model.MeasureInTurns(model.PairTest, a, b); else model.GoToTest(); }; Loaded += delegate { ShowNotes(); }; model.PairChanged += Compare; model.ToolsChanged += Compare;
        // a click on a row shows all the runs behind it, up to three of each set. It has to begin there too: a list that is open takes the press for itself and closes, and only the release comes here
        DataGridRow? pressed = null; Table.PreviewMouseLeftButtonDown += (_, e) => pressed = Tables.RowOf(e.OriginalSource);
        Table.PreviewMouseLeftButtonUp += (_, e) => { DataGridRow? began = pressed; pressed = null; if (began != null && began == Tables.RowOf(e.OriginalSource) && OpenGraphs.IsEnabled) OpenRuns(RunsOfEach); }; Table.PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter || Table.SelectedItem == null || !OpenGraphs.IsEnabled) return; e.Handled = true; OpenRuns(RunsOfEach); };
        Room.Watch(this, Fit); Look.SelectedIndex = 0;
    }

    public UIElement TopBar => pair;
    public UIElement Breath => Sun.Breath;
    // for the tests and the pictures
    internal ListBox Which => pair.Which; internal ComboBox Before => pair.Before; internal ComboBox After => pair.After;

    /// <summary>In a small window the table keeps at least the lower half, and the eclipse makes room for the words.</summary>
    void Fit(Room room)
    {
        room.Fit(Headline); Lead.FontSize = room.Low ? 14 : 16; Lead.LineHeight = room.Low ? 21 : 24; Sun.Visibility = room.Width < 900 ? Visibility.Collapsed : Visibility.Visible; Sun.Size = room.Low ? 320 : 420; Words.MaxHeight = Math.Max(180, room.Height * (more ? 0.62 : 0.52)); result.Visibility = Judged ? Visibility.Visible : Visibility.Collapsed;
        change.Visibility = room.Width >= 900 || !Judged ? Visibility.Visible : Visibility.Collapsed; result.MinWidth = 0; result.Width = room.Width >= 900 ? 170 : 190; result.MinWidth = result.Width.Value; dots.MinWidth = room.Width >= 900 ? 260 : 170;
        Legend.Visibility = room.Low ? Visibility.Collapsed : Visibility.Visible;
    }

    string View => (string)Look.SelectedItem; bool Scores => Comparison.IsScoreView(View); bool Sensors => View == Comparison.SensorView; bool Judged => Scores || View == Comparison.StretchView; // the others have no better or worse
    (string Before, string After)? Names => model.Pair;
    string Folder(string label) => BenchPlan.Folder(model.Root, model.PairTest, label);

    /// <param name="each">How many runs of each set. One is the typical run, which is the easiest to read.</param>
    void OpenRuns(int each)
    {
        if (Names is not (string a, string b)) return; var runs = new List<SavedRun>();
        foreach (string label in new[] { a, b }.Distinct()) if (model.SetOf(model.PairTest, label) is RunSet set && set.Runs.Any(r => r.HasRecording)) runs.AddRange(each == 1 ? new[] { GraphsPage.Typical(set) } : set.Runs.Where(r => r.HasRecording).Take(each));
        model.ShowInGraphs(model.PairTest, runs);
    }

    // ---------- comparing ----------

    /// <summary>What one view shows and says.</summary>
    sealed record Seen(List<ComparedValue> Rows, List<Suggestion> Advice, string Note);

    PairAnswer? answer; bool Again => answer is { Comparable: true, Certain: false };

    async void Compare()
    {
        if (Look.SelectedItem == null) return;
        int turn = ++reading; string view = View; bool scores = Scores, sensors = Sensors; /* the view can be another one when the reading is done */ TestKind test = model.PairTest; CsvTable table = model.Table(test); bool empty = Names == null; Answer.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        EmptyHost.Child = empty ? new EmptyCard("There is nothing to compare yet", "Measure your PC as it is now. Then change one thing, and the app measures again and says if it helped.", "Measure your PC", model.GoToTest) : null; if (empty) return;
        (string a, string b) = Names!.Value; bool one = a == b; string x = Folder(a), y = Folder(b), root = model.Root; string? broken = null; PairAnswer? p = null; OpenGraphs.IsEnabled = new[] { a, b }.Any(l => model.SetOf(test, l)?.Runs.Any(r => r.HasRecording) == true); Seen s;
        try { p = one ? null : await Task.Run(() => PairAnswer.Of(table, a, b, root, test)); } catch (Exception e) when (Errors.OfFile(e)) { broken = $"These sets could not be compared: {e.Message}"; }
        CsvTable judged = p is { Comparable: true } ? p.Judged : table; // the same runs as the answer, or the numbers would not fit to it
        try { s = one ? await Task.Run(() => Alone(view, x)) : scores ? new(Comparison.OfScores(judged, a, b, view), new(), view == Comparison.OverviewView ? "" : Comparison.Headline(Comparison.OfScores(judged, a, b, view), b) ?? "") : await Task.Run(() => OfFiles(view, x, y)); } // reading a sensor log takes a moment
        catch (Exception e) when (Errors.OfFile(e)) { s = new(new(), new(), Missing(view, x, y) is string missing ? missing : $"These sets could not be compared: {e.Message}"); }
        if (turn != reading) return;
        answer = p; ShowAnswer(p, broken, a, b, one); rows = s.Rows; dotsOf = scores && !one ? DotsOf(judged, a, b, rows) : new Dictionary<string, DotRow>(); Fill(ViewAdvice, s.Advice, 0); Note.Text = s.Note; Note.Visibility = s.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed; ViewWords.Visibility = s.Note.Length > 0 || s.Advice.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowNotes(); Copy.IsEnabled = !one && rows.Count > 0; before.Header = Short(a); after.Header = Short(b); SearchBox.Visibility = sensors ? Visibility.Visible : Visibility.Collapsed; device.Visibility = sensors ? Visibility.Visible : Visibility.Collapsed; Table.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed; ShowRows(); Fit(new Room(ActualWidth, ActualHeight));
    }

    void ShowAnswer(PairAnswer? p, string? broken, string a, string b, bool one)
    {
        if (shownPair != $"{a}|{b}") { shownPair = $"{a}|{b}"; more = false; }
        LookOf.Tell(Headline, one ? "There is only one test so far" : p?.Headline ?? "No scored runs to compare"); Lead.Text = broken ?? (one ? "Two different tests are needed. Change one thing on your PC, and the app measures again and says if it helped." : p?.Text ?? "These two have no scored runs in common. What was recorded beside them is in the views below.");
        List<Suggestion> advice = p?.Advice.ToList() ?? new(); if (p?.Cause is Suggestion cause) { advice.RemoveAll(s => s.Problem == cause.Problem); advice.Insert(0, cause); } else if (p?.Explains is string why) advice.Insert(0, new Suggestion("What may explain it", why));
        Fill(Suggestions, advice, 0, 1); Fill(MoreSuggestions, advice, 1); PairNote.Text = string.Join("\n", p?.Notes ?? Array.Empty<string>()); MoreWords.Visibility = advice.Count > 1 || PairNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Next.Content = Again ? "Test both in turns" : one ? "Test a change" : "Test the next change"; Next.ToolTip = Again ? "Measures both sides again, one after the other, so that a warm PC or a busy evening cannot look like your change" : null; ShowMore();
        Sun.Light = p == null || p.Tone == Tone.None ? RimLight.Pale : p.Tone == Tone.Win ? RimLight.Moon : RimLight.Fire; Sun.Progress = p is { Comparable: true } ? 1 : 0; Sun.Inside = p is { Comparable: true } ? Disc(p) : null;
        Legend.Text = p == null ? "" : $"A dot is one run, and the band is where the real change lies.\n{string.Join(" ", new[] { p.Same, p.NotRecorded }.Where(t => t.Length > 0))}";
    }

    static UIElement Disc(PairAnswer p)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; box.Children.Add(new TextBlock { Text = Numbers.ShowPercent(p.Percent), Style = LookOf.Style("Title"), FontSize = 42, TextAlignment = TextAlignment.Center });
        box.Children.Add(new TextBlock { Text = $"{p.Value.Replace("Average", "average")}{(p.Tone == Tone.None ? "\ntoo close to call" : p.Certain ? "" : "\nnot certain")}", Style = LookOf.Style("Note"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0) }); return new Viewbox { Child = box, StretchDirection = StretchDirection.DownOnly };
    }

    void ShowMore() { More.Visibility = more ? Visibility.Visible : Visibility.Collapsed; MoreWords.Content = more ? "Less" : "More about this"; Words.MaxHeight = Math.Max(180, ActualHeight * (more ? 0.62 : 0.52)); }

    string TestFor(string view) => view switch { Comparison.DpcView => $"the {model.Settings.Tools.LatencyProgram} test", Comparison.StretchView or Comparison.SensorView => $"the {model.Settings.Tools.SensorProgram} test", _ => "the benchmark" };
    /// <summary>What a view needs that one of the sets does not have.</summary>
    string? Missing(string view, params string[] folders)
    {
        string[] without = folders.Where(f => !(view switch { Comparison.DpcView => Directory.Exists(f) && Directory.GetFiles(f, "*latencymon-report.txt").Length > 0, Comparison.StretchView => System.IO.File.Exists(Path.Combine(f, "hwinfo.csv")), Comparison.SensorView => System.IO.File.Exists(Path.Combine(f, "hwinfo-summary.csv")), _ => true })).Select(f => Path.GetFileName(f)).ToArray(); if (without.Length == 0) return null;
        const string Prefix = "dust2_"; return $"{string.Join(" and ", without.Select(n => n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? n.Substring(Prefix.Length) : n))} {(without.Length == 1 ? "has" : "have")} no {(view == Comparison.DpcView ? "run for driver delays" : "run for heat and clocks")}. Turn it on under Also record for the next test, or add it to this set on the Results page. It measures the PC as it is now, so it cannot explain a day that is over.";
    }

    static string[] Reports(string folder) => Directory.GetFiles(folder, "*latencymon-report.txt") is { Length: > 0 } found ? found : throw new FileNotFoundException($"There is no report about DPCs in {folder}");
    static DpcReport Dpcs(string folder) => DpcReport.Average(Reports(folder).Select(DpcReport.Read).ToList());

    /// <summary>Reading a sensor log takes a moment, so the results are kept while the window is open.</summary>
    List<CoreSpeed> SpeedOf(string folder)
    {
        string file = Path.Combine(folder, "hwinfo.csv"), key = $"{file} {System.IO.File.GetLastWriteTimeUtc(file).Ticks}";
        lock (speeds) { if (speeds.TryGetValue(key, out List<CoreSpeed>? known)) return known; }
        List<CoreSpeed> speed = CoreSpeed.From(HwLog.Read(file)); lock (speeds) speeds[key] = speed; return speed;
    }

    /// <summary>What is known about the sensors of a test. The log itself does not say which program made it, only the summary does.</summary>
    static CsvTable SummaryOf(string folder) => CsvTable.ReadIfThere(Path.Combine(folder, "hwinfo-summary.csv"));

    /// <summary>One set alone already has something to say in two of the views.</summary>
    Seen Alone(string view, string folder)
    {
        string note = $"There must be two different sets to compare. Run {TestFor(view)} again under another name, for example after changing a setting.";
        if (view == Comparison.StretchView && System.IO.File.Exists(Path.Combine(folder, "hwinfo.csv"))) return new(new(), Advice.ForStretching(SpeedOf(folder)), note);
        if (view == Comparison.DpcView && Directory.Exists(folder) && Directory.GetFiles(folder, "*latencymon-report.txt").Length > 0) { DpcReport r = Dpcs(folder); return new(new(), Advice.ForDpcs(r, r, HwSummary.CoreUsage(folder)), string.Join(" ", new[] { DriverDelays.Beside(Reports(folder)), note }.Where(t => t != null))); }
        return new(new(), new(), note);
    }

    Seen OfFiles(string view, string x, string y)
    {
        if (Missing(view, x, y) is string missing) return new(new(), new(), missing);
        if (view is Comparison.SensorView or Comparison.StretchView)
        {
            CsvTable first = SummaryOf(x), second = SummaryOf(y); string program = HwSummary.ProgramOf(second), mixed = HwSummary.Mixed(HwSummary.ProgramOf(first), program); if (mixed.Length > 0) mixed += " ";
            if (view == Comparison.SensorView) { List<ComparedValue> found = Comparison.OfSensors(first, second); return new(found, new(), $"{mixed}Averages of one {(mixed.Length > 0 ? "" : program + " ")}run each, so small differences can be chance. {found.Count} values were found in both."); }
            List<CoreSpeed> before = SpeedOf(x), after = SpeedOf(y); List<ComparedValue> rows = CoreSpeed.Compare(before, after, mixed.Length == 0);
            return new(rows, Advice.ForStretching(after), mixed + (rows.Count > 0 ? "How much of its reported clock each core really reached while it was awake. Under 97 % it is stretching. The effective clock alone is lower, because cores sleep between frames." : "These logs have no clock, effective clock and C0 residency for each core, so stretching cannot be calculated."));
        }
        DpcReport a = Dpcs(x), b = Dpcs(y); return new(DpcReport.Compare(a, b), Advice.ForDpcs(a, b, HwSummary.CoreUsage(y)), string.Join(" ", new[] { DpcReport.Note(a, b), DriverDelays.Beside(Reports(y)) is string held ? $"In the newer set: {held}" : null }.Where(t => t != null)));
    }

    /// <summary>The single runs behind each number, in percent around the average before.</summary>
    static IReadOnlyDictionary<string, DotRow> DotsOf(CsvTable table, string a, string b, IEnumerable<ComparedValue> rows)
    {
        List<CsvTable.Row> before = ResultFile.Runs(table, a), after = ResultFile.Runs(table, b); var result = new Dictionary<string, DotRow>();
        foreach (ComparedValue v in rows)
        {
            Stat stat = Comparison.Stats.First(s => s.Name == v.Name); bool higher = stat.HigherIsBetter ?? true; IReadOnlyList<double> Of(List<CsvTable.Row> runs) => RunDots.InPercent(runs.Select(r => Comparison.ValueOf(r, stat.Column)).OfType<double>(), v.Before ?? 0, higher);
            result[v.Name] = new(Of(before), Of(after), v.Range is (double from, double to) ? higher ? (from, to) : (-to, -from) : null);
        }
        return result;
    }

    // ---------- showing ----------

    /// <summary>A name for the head of a narrow column.</summary>
    static TextBlock Short(string name) => new() { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 68, ToolTip = name };

    static void Fill(StackPanel at, List<Suggestion> advice, int from, int most = 9)
    {
        at.Children.Clear();
        foreach (Suggestion s in advice.Skip(from).Take(most))
        {
            at.Children.Add(new TextBlock { Text = s.Problem, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 14, LineHeight = 21, Margin = new Thickness(0, 14, 0, 0) });
            at.Children.Add(new TextBlock { Text = s.Todo, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, Foreground = LookOf.Brush("Muted") });
        }
    }

    /// <summary>What the user wrote about the two sets on the Results page.</summary>
    void ShowNotes()
    {
        IEnumerable<string> notes = Names is not (string a, string b) ? Array.Empty<string>() : new[] { a, b }.Distinct().Select(l => (Label: l, Text: SetNote.Read(model.Root, model.PairTest, l))).Where(n => n.Text.Length > 0).Select(n => $"{n.Label}: {n.Text}");
        Written.Text = string.Join("\n", notes); Written.Visibility = Written.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal string AsText => Comparison.ToText($"CS2 Benchmark, {model.PairTest}, {View}: {Names?.Before}, then {Names?.After}", new[] { Headline.Text, Lead.Text, Written.Text, PairNote.Text, Note.Text }.Concat(new[] { Suggestions, MoreSuggestions, ViewAdvice }.SelectMany(p => p.Children.OfType<TextBlock>()).Select(t => t.Text)), rows);

    void CopyAnswer()
    {
        try { Clipboard.SetDataObject(AsText, true); model.Say("Copied the comparison as text."); }
        catch (System.Runtime.InteropServices.ExternalException e) { model.Say($"Windows could not copy the comparison, because another program uses the clipboard: {e.Message}"); }
    }

    void ShowRows()
    {
        string[] words = Sensors ? Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>(); bool overview = View == Comparison.OverviewView;
        List<ComparedValue> shown = rows.Where(r => words.All(w => $"{r.Device} {r.Name} {r.Unit}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList(); if (Sensors && words.Length == 0) shown = shown.OrderByDescending(r => r.Main).ToList(); // what most people look for comes first
        if (overview) { List<string> main = Comparison.Stats.Where(s => MainColumns.Contains(s.Column)).Select(s => s.Name).ToList(); int rest = shown.Count(r => !main.Contains(r.Name)); if (!all) shown = shown.Where(r => main.Contains(r.Name)).ToList(); MoreValues.Content = all ? "Fewer values" : $"{rest} more values"; MoreValues.Visibility = rest > 0 ? Visibility.Visible : Visibility.Collapsed; } else MoreValues.Visibility = Visibility.Collapsed;
        bool dotted = dotsOf.Count > 0; dots.Visibility = dotted ? Visibility.Visible : Visibility.Collapsed; bars.Visibility = dotted ? Visibility.Collapsed : Visibility.Visible;
        if (dotted) { double span = RunDots.SpanFor(shown.Where(r => r.Unit.Length > 0 && r.Verdict != Comparison.TooClose).DefaultIfEmpty().Select(r => r?.Percent ?? 0)); DotsCell.SetSpan(Table, span); dots.Header = DotsCell.Head(span); }
        double full = Comparison.BarScale(shown.Where(r => r.Percent != null && (r.Main || words.Length > 0)).ToList()); ChangeBar.SetFull(Table, full); bars.Header = $"Full bar: {Numbers.Show(full, "0.#")}%"; ChangeBar.SetJudged(Table, Judged); Table.ItemsSource = shown.Select(r => new Line(r, dotsOf.TryGetValue(r.Name, out DotRow? d) ? d : null)).ToList();
    }
}
