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
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using LookOf = Cs2Benchmark.App.Theme.Look;

namespace Cs2Benchmark.App.Pages;

/// <summary>Two sets side by side: what changed, whether it is good, and what to do about it.</summary>
partial class ComparePage : UserControl
{
    /// <summary>A line of the table. The numbers are written for people, and sorted by what they are.</summary>
    public sealed class Line
    {
        public Line(ComparedValue v) => Value = v;
        public ComparedValue Value { get; }
        public string Name => Unit.Length == 0 || Value.Name.IndexOf(Unit, StringComparison.Ordinal) >= 0 ? Value.Name : $"{Value.Name} ({Unit})";
        public string Unit => Value.Unit;
        public string Before => Value.Before is double v ? Numbers.ShowValue(v, Unit) : "-";
        public string After => Value.After is double v ? Numbers.ShowValue(v, Unit) : "-";
        public string Difference => Value.Difference is double v ? Numbers.ShowDifference(v, Value.After ?? v, Unit) : "";
        public string Change => Value.Percent is double v ? Numbers.ShowPercent(v) : "";
        public string Result => Value.Shown;
        public string Device => Value.Device;
        public Tone Tone => Value.Tone;
    }

    const int RunsOfEach = 3;
    readonly AppModel model; readonly Dictionary<string, string> newest = new(); readonly Dictionary<string, List<CoreSpeed>> speeds = new(); readonly DataGridColumn difference, bars, result, device;
    TestKind test; List<ComparedValue> rows = new(); bool filling; int reading;

    public ComparePage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); foreach (string v in Comparison.AllViews) Look.Items.Add(v);
        DataGridColumn Add(DataGridColumn c) { Table.Columns.Add(c); return c; } string Of(string property) => $"{nameof(Line.Value)}.{property}";
        Add(Tables.Column("Value", nameof(Line.Name), 240, first: true, tip: true)); Add(Tables.Column("Before", nameof(Line.Before), 88, true, Of(nameof(ComparedValue.Before)))); Add(Tables.Column("After", nameof(Line.After), 88, true, Of(nameof(ComparedValue.After))));
        difference = Add(Tables.Column("Difference", nameof(Line.Difference), 106, true, Of(nameof(ComparedValue.Difference)))); Add(Tables.Column("Change", nameof(Line.Change), 86, true, Of(nameof(ComparedValue.Percent))));
        var bar = new FrameworkElementFactory(typeof(ChangeBar)); bar.SetBinding(ChangeBar.ValueProperty, new Binding(nameof(Line.Value))); bar.SetValue(MarginProperty, new Thickness(6, 0, 6, 0)); bar.SetValue(VerticalAlignmentProperty, VerticalAlignment.Stretch); bar.SetValue(HeightProperty, 32.0); bars = Add(new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = bar }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 116, CanUserSort = false });
        result = Add(Tables.Column("Result", nameof(Line.Result), 150)); var head = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), (Style)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader))); head.Setters.Add(new Setter(ToolTipProperty, $"{Comparison.TooClose}: the single runs of both sets overlap. Tiny: a clear change, but under {Certainty.Noticed} %, which hardly anybody notices.")); result.HeaderStyle = head; device = Add(Tables.Column("Device", nameof(Line.Device), 220));
        Which.SelectionChanged += delegate { test = Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2; FillLists(); }; Look.SelectionChanged += delegate { FillLists(); }; Before.SelectionChanged += delegate { Compare(); }; After.SelectionChanged += delegate { Compare(); }; Search.TextChanged += delegate { ShowRows(); };
        Tables.OnWidth(Table, wide => difference.Visibility = wide < 900 ? Visibility.Collapsed : Visibility.Visible); // the change in percent says the same
        OpenGraphs.Click += delegate { OpenRuns(1); }; Copy.Click += delegate { CopyAnswer(); }; Loaded += delegate { ShowNotes(); }; model.ResultsChanged += FillLists; model.ToolsChanged += Compare;
        // a click on a row shows all the runs behind it, up to three of each set. It has to begin there too: a list that is open takes the press for itself and closes, and only the release comes here
        DataGridRow? pressed = null; Table.PreviewMouseLeftButtonDown += (_, e) => pressed = Tables.RowOf(e.OriginalSource);
        Table.PreviewMouseLeftButtonUp += (_, e) => { DataGridRow? began = pressed; pressed = null; if (began != null && began == Tables.RowOf(e.OriginalSource) && OpenGraphs.IsEnabled) OpenRuns(RunsOfEach); }; Table.PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter || Table.SelectedItem == null || !OpenGraphs.IsEnabled) return; e.Handled = true; OpenRuns(RunsOfEach); };
        Look.SelectedIndex = 0; TestKind newest = model.Newest?.Test == nameof(TestKind.Demo) ? TestKind.Demo : TestKind.Dust2, other = newest == TestKind.Demo ? TestKind.Dust2 : TestKind.Demo;
        Which.SelectedIndex = (model.Sets(newest).Count < 2 && model.Sets(other).Count >= 2 ? other : newest) == TestKind.Demo ? 1 : 0; // one with something to compare
    }

    string View => (string)Look.SelectedItem; bool Scores => Comparison.IsScoreView(View); bool Sensors => View == Comparison.SensorView; bool Judged => Scores || View == Comparison.StretchView; // the others have no better or worse
    string? File => View switch { Comparison.SensorView => "hwinfo-summary.csv", Comparison.StretchView => "hwinfo.csv", Comparison.DpcView => "*latencymon-report.txt", _ => null };
    string Folder(string label) => BenchPlan.Folder(model.Root, test, label);

    // ---------- choosing ----------

    /// <summary>The names of all sets that have what this view needs, newest first. The sensor log and the latency monitor save theirs in the folders of the tests.</summary>
    List<string> Names()
    {
        if (File is not string file) return model.Sets(test).Select(s => s.Label).ToList();
        const string Prefix = "dust2_"; if (!Directory.Exists(model.Root)) return new();
        return Directory.GetDirectories(model.Root).Select(d => (Name: Path.GetFileName(d), File: Directory.GetFiles(d, file).FirstOrDefault())).Where(d => d.File != null && d.Name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == (test == TestKind.Dust2))
            .OrderByDescending(d => System.IO.File.GetLastWriteTimeUtc(d.File!)).Select(d => test == TestKind.Dust2 ? d.Name.Substring(Prefix.Length) : d.Name).ToList();
    }

    void FillLists()
    {
        if (Look.SelectedItem == null || Which.SelectedIndex < 0) return;
        List<string> names; try { names = Names(); } catch (Exception e) when (Errors.OfFile(e)) { names = new(); model.Say($"The folders with the tests could not be read: {e.Message}"); }
        string? a = Before.SelectedItem as string, b = After.SelectedItem as string; string what = $"{test} {File}"; List<string> shown = Before.Items.Cast<string>().Select(BenchPlan.SafeLabel).ToList(); filling = true;
        try
        {
            Before.ItemsSource = names; After.ItemsSource = names; if (Comparison.DefaultPair(names) is not (string before, string after)) return;
            // The chosen sets stay, unless there is a newer one: then that is what the user wants to see. Some views list the names of folders, which have no spaces, so they are compared in that form
            string? Here(string? name) => name == null ? null : names.FirstOrDefault(n => n == name) ?? names.FirstOrDefault(n => BenchPlan.SafeLabel(n) == BenchPlan.SafeLabel(name)); a = Here(a); b = Here(b);
            bool known = newest.TryGetValue(what, out string? last) ? last == names[0] : shown.Contains(BenchPlan.SafeLabel(names[0])), keep = known && a != null && b != null;
            newest[what] = names[0]; Before.SelectedItem = keep ? a : before; After.SelectedItem = keep ? b : after;
        }
        finally { filling = false; Compare(); }
    }

    /// <param name="each">How many runs of each set. One is the typical run, which is the easiest to read.</param>
    void OpenRuns(int each)
    {
        var runs = new List<SavedRun>();
        foreach (string? label in new[] { Before.SelectedItem as string, After.SelectedItem as string }.Distinct()) if (SetOf(label) is RunSet set && set.Runs.Any(r => r.HasRecording)) runs.AddRange(each == 1 ? new[] { GraphsPage.Typical(set) } : set.Runs.Where(r => r.HasRecording).Take(each));
        model.ShowInGraphs(test, runs);
    }

    /// <summary>The set with this name. The names of the folders have no spaces, so they are compared in that form.</summary>
    RunSet? SetOf(string? label) => label == null ? null : model.Sets(test).FirstOrDefault(s => s.Label == label) ?? model.Sets(test).FirstOrDefault(s => BenchPlan.SafeLabel(s.Label) == label);

    // ---------- comparing ----------

    sealed record Outcome(List<ComparedValue> Rows, List<Suggestion> Advice, string Note, string? Headline = null, string? Other = null);

    async void Compare()
    {
        if (filling) return;
        string? a = Before.SelectedItem as string, b = After.SelectedItem as string; string view = View; int turn = ++reading; Outcome o;
        OpenGraphs.IsEnabled = new[] { a, b }.Any(l => SetOf(l)?.Runs.Any(r => r.HasRecording) == true);
        CsvTable table = model.Table(test); string? x = a != null ? Folder(a) : null, y = b != null ? Folder(b) : null; bool one = a == null || b == null || a == b;
        try { o = one ? await Task.Run(() => Alone(view, x)) : Scores ? await Task.Run(() => OfScores(table, a!, b!, view, x!, y!)) : await Task.Run(() => OfFiles(view, x!, y!)); } // reading a sensor log takes a moment
        catch (Exception e) when (Errors.OfFile(e)) { o = new(new(), new(), $"These sets could not be compared: {e.Message}"); }
        if (turn != reading) return;
        rows = o.Rows; Headline.Text = o.Headline ?? ""; Headline.Visibility = o.Headline != null ? Visibility.Visible : Visibility.Collapsed; Other.Text = o.Other ?? ""; Other.Visibility = o.Other != null ? Visibility.Visible : Visibility.Collapsed; Note.Text = o.Note; ShowAdvice(o.Advice); ShowNotes(); Copy.IsEnabled = !one && rows.Count > 0;
        SearchBox.Visibility = Sensors ? Visibility.Visible : Visibility.Collapsed; result.Visibility = Judged ? Visibility.Visible : Visibility.Collapsed; device.Visibility = Sensors ? Visibility.Visible : Visibility.Collapsed; TableCard.Visibility = one ? Visibility.Collapsed : Visibility.Visible;
        bool empty = Before.Items.Count == 0; Pair.Visibility = empty ? Visibility.Collapsed : Visibility.Visible; Answer.Visibility = empty ? Visibility.Collapsed : Visibility.Visible; EmptyHost.Child = empty ? new EmptyCard("Compare", "There is nothing to compare yet", $"Run {TestFor(view)} once as it is now and call it baseline. Then change one thing on your PC, and run it again under a new name.", model.GoToTest) : null; ShowRows();
    }

    string TestFor(string view) => view switch { Comparison.DpcView => $"the {model.Settings.Tools.LatencyProgram} test", Comparison.StretchView or Comparison.SensorView => $"the {model.Settings.Tools.SensorProgram} test", _ => "the benchmark" };

    static string[] Reports(string folder) => Directory.GetFiles(folder, "*latencymon-report.txt") is { Length: > 0 } all ? all : throw new FileNotFoundException($"There is no report about DPCs in {folder}");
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
    Outcome Alone(string view, string? folder)
    {
        string note = $"There must be two different sets to compare. Run {TestFor(view)} again under another name, for example after changing a setting.";
        if (folder == null) return new(new(), new(), note);
        if (view == Comparison.StretchView) return new(new(), Advice.ForStretching(SpeedOf(folder)), note);
        if (view == Comparison.DpcView) { DpcReport r = Dpcs(folder); return new(new(), Advice.ForDpcs(r, r, HwSummary.CoreUsage(folder)), note, null, DriverDelays.Beside(Reports(folder))); }
        return new(new(), new(), note);
    }

    static Outcome OfScores(CsvTable table, string a, string b, string view, string x, string y)
    {
        List<ComparedValue> rows = Comparison.OfScores(table, a, b, view); List<string> changes = Comparison.OtherChanges(table, a, b); PcState? then = PcState.Read(x), now = PcState.Read(y); changes.AddRange(PcState.Changes(then, now));
        string odd = string.Join(" ", new[] { a, b }.Select(l => RunCheck.Odd(ResultFile.Runs(table, l))).Where(o => o != null));
        string note = string.Join(" ", new[] { Comparison.Note(table, a, b), Comparison.AllTiny(rows), odd, Comparison.WithoutOdd(table, a, b), PcState.Missing(a, then, b, now) }.Where(t => !string.IsNullOrEmpty(t)));
        return new(rows, Advice.ForSets(rows, changes, Causes.Of(rows, SummaryOf(x), SummaryOf(y)), Certainty.OfClose(table, a, b)), rows.Count > 0 ? note : "One of these sets was recorded before this tool saved these values. Run it again to compare them.", Comparison.Headline(rows, b), Comparison.Exceptions(rows));
    }

    Outcome OfFiles(string view, string x, string y)
    {
        if (view is Comparison.SensorView or Comparison.StretchView)
        {
            CsvTable first = SummaryOf(x), second = SummaryOf(y); string program = HwSummary.ProgramOf(second), mixed = HwSummary.Mixed(HwSummary.ProgramOf(first), program); if (mixed.Length > 0) mixed += " ";
            if (view == Comparison.SensorView) { List<ComparedValue> all = Comparison.OfSensors(first, second); return new(all, new(), $"{mixed}Averages of one {(mixed.Length > 0 ? "" : program + " ")}run each, so small differences can be chance. {all.Count} values were found in both."); }
            List<CoreSpeed> before = SpeedOf(x), after = SpeedOf(y); List<ComparedValue> rows = CoreSpeed.Compare(before, after, mixed.Length == 0);
            return new(rows, Advice.ForStretching(after), mixed + (rows.Count > 0 ? "How much of its reported clock each core really reached while it was awake. Under 97 % it is stretching. The effective clock alone is lower, because cores sleep between frames." : "These logs have no clock, effective clock and C0 residency for each core, so stretching cannot be calculated."));
        }
        DpcReport a = Dpcs(x), b = Dpcs(y);
        return new(DpcReport.Compare(a, b), Advice.ForDpcs(a, b, HwSummary.CoreUsage(y)), DpcReport.Note(a, b), null, DriverDelays.Beside(Reports(y)) is string held ? $"In the newer set: {held}" : null);
    }

    // ---------- showing ----------

    void ShowAdvice(List<Suggestion> advice)
    {
        Suggestions.Children.Clear();
        foreach (Suggestion s in advice)
        {
            Suggestions.Children.Add(new TextBlock { Text = s.Problem, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 13.5, Margin = new Thickness(0, 12, 0, 2) });
            Suggestions.Children.Add(new TextBlock { Text = s.Todo, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = LookOf.Brush("Muted") });
        }
    }

    /// <summary>What the user wrote about the two sets on the Results page.</summary>
    void ShowNotes()
    {
        IEnumerable<string> notes = new[] { Before.SelectedItem as string, After.SelectedItem as string }.OfType<string>().Distinct().Select(l => (Label: l, Text: SetNote.Read(model.Root, test, l))).Where(n => n.Text.Length > 0).Select(n => $"{n.Label}: {n.Text}");
        Written.Text = string.Join("\n", notes); Written.Visibility = Written.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal string AsText => Comparison.ToText($"CS2 Benchmark, {test}, {View}: {Before.SelectedItem}, then {After.SelectedItem}", new[] { Headline.Text, Other.Text, Written.Text, Note.Text }.Concat(Suggestions.Children.OfType<TextBlock>().Select(t => t.Text)), Table.Items.OfType<Line>().Select(l => l.Value).ToList());

    void CopyAnswer()
    {
        try { Clipboard.SetDataObject(AsText, true); model.Say("Copied the comparison as text."); }
        catch (System.Runtime.InteropServices.ExternalException e) { model.Say($"Windows could not copy the comparison, because another program uses the clipboard: {e.Message}"); }
    }

    void ShowRows()
    {
        string[] words = Sensors ? Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        List<ComparedValue> shown = rows.Where(r => words.All(w => $"{r.Device} {r.Name} {r.Unit}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList(); if (Sensors && words.Length == 0) shown = shown.OrderByDescending(r => r.Main).ToList(); // what most people look for comes first
        double full = Comparison.BarScale(shown.Where(r => r.Percent != null && (r.Main || words.Length > 0)).ToList()); ChangeBar.SetFull(Table, full); bars.Header = $"Full bar: {Numbers.Show(full, "0.#")}%"; ChangeBar.SetJudged(Table, Judged); Table.ItemsSource = shown.Select(r => new Line(r)).ToList();
    }
}
