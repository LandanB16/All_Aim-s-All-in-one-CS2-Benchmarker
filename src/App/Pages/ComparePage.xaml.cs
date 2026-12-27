using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;
using LookOf = Cs2Benchmark.App.Theme.Look;

namespace Cs2Benchmark.App.Pages;

/// <summary>Two sets side by side: what changed, whether it is good, and what to do about it.</summary>
partial class ComparePage : UserControl
{
    const int MostBars = 13;
    readonly AppModel model; readonly Dictionary<string, string> newest = new(); readonly Dictionary<string, List<CoreSpeed>> speeds = new();
    TestKind test; List<ComparedValue> rows = new(); bool filling; int reading;

    public ComparePage(AppModel model)
    {
        this.model = model; InitializeComponent(); foreach (string v in Comparison.AllViews) Look.Items.Add(v);
        void Add(string head, string property, double width, bool number, string? format = null, bool compact = false) => Table.Columns.Add(Tables.Column(head, property, width, number, null, format, compact));
        Add("Value", nameof(ComparedValue.Name), 230, false); Add("Before", nameof(ComparedValue.Before), 110, true, compact: true); Add("After", nameof(ComparedValue.After), 110, true, compact: true); Add("Unit", nameof(ComparedValue.Unit), 80, false); Add("Difference", nameof(ComparedValue.Difference), 116, true, "+0.###;-0.###;0"); Add("Change", nameof(ComparedValue.Percent), 104, true, "+0.0' %';-0.0' %';0.0' %'"); Add("Result", nameof(ComparedValue.Verdict), 0, false); Add("Device", nameof(ComparedValue.Device), 0, false);
        Which.SelectionChanged += delegate { test = Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2; FillLists(); }; Look.SelectionChanged += delegate { FillLists(); }; Before.SelectionChanged += delegate { Compare(); }; After.SelectionChanged += delegate { Compare(); }; Search.TextChanged += delegate { ShowRows(); };
        OpenGraphs.Click += delegate { OpenRuns(); }; model.ResultsChanged += FillLists;
        Look.SelectedIndex = 0; Which.SelectedIndex = model.Newest?.Test == nameof(TestKind.Demo) ? 1 : 0;
    }

    string View => (string)Look.SelectedItem; bool Scores => Comparison.IsScoreView(View); bool Sensors => View == Comparison.SensorView; bool Judged => Scores || View == Comparison.StretchView; // the others have no better or worse
    string? File => View switch { Comparison.SensorView => "hwinfo-summary.csv", Comparison.StretchView => "hwinfo.csv", Comparison.DpcView => "*latencymon-report.txt", _ => null };
    string Folder(string label) => BenchPlan.Folder(model.Root, test, label);

    // ---------- choosing ----------

    /// <summary>The names of all sets that have what this view needs, newest first. HWiNFO64 and LatencyMon save theirs in the folders of the tests.</summary>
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
        List<string> names; try { names = Names(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { names = new(); model.Say($"The folders with the tests could not be read: {e.Message}"); }
        string? a = Before.SelectedItem as string, b = After.SelectedItem as string; string what = $"{test} {File}"; filling = true;
        try
        {
            Before.ItemsSource = names; After.ItemsSource = names; if (Comparison.DefaultPair(names) is not (string before, string after)) return;
            // The chosen sets stay, unless there is a newer one: then that is what the user wants to see.
            bool keep = newest.TryGetValue(what, out string? last) && last == names[0] && a != null && b != null && names.Contains(a) && names.Contains(b);
            newest[what] = names[0]; Before.SelectedItem = keep ? a : before; After.SelectedItem = keep ? b : after;
        }
        finally { filling = false; Compare(); }
    }

    void OpenRuns()
    {
        var runs = new List<SavedRun>();
        foreach (string? label in new[] { Before.SelectedItem as string, After.SelectedItem as string }.Distinct()) if (SetOf(label) is RunSet set && set.Runs.Any(r => r.HasRecording)) runs.Add(GraphsPage.Typical(set));
        model.ShowInGraphs(test, runs);
    }

    /// <summary>The set with this name. The names of the folders have no spaces, so they are compared in that form.</summary>
    RunSet? SetOf(string? label) => label == null ? null : model.Sets(test).FirstOrDefault(s => s.Label == label) ?? model.Sets(test).FirstOrDefault(s => BenchPlan.SafeLabel(s.Label) == label);

    // ---------- comparing ----------

    sealed record Outcome(List<ComparedValue> Rows, List<Suggestion> Advice, string Note);

    async void Compare()
    {
        if (filling) return;
        string? a = Before.SelectedItem as string, b = After.SelectedItem as string; string view = View; int turn = ++reading; Outcome o;
        OpenGraphs.IsEnabled = new[] { a, b }.Any(l => SetOf(l)?.Runs.Any(r => r.HasRecording) == true);
        CsvTable table = model.Table(test); string? x = a != null ? Folder(a) : null, y = b != null ? Folder(b) : null; bool one = a == null || b == null || a == b;
        try { o = one ? await Task.Run(() => Alone(view, x)) : Scores ? OfScores(table, a!, b!, view) : await Task.Run(() => OfFiles(view, x!, y!)); } // reading a sensor log takes a moment
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException) { o = new(new(), new(), $"These sets could not be compared: {e.Message}"); }
        if (turn != reading) return;
        rows = o.Rows; Note.Text = o.Note; ShowAdvice(o.Advice); SearchBox.Visibility = Sensors ? Visibility.Visible : Visibility.Collapsed; Table.Columns[6].Visibility = Judged ? Visibility.Visible : Visibility.Collapsed; Table.Columns[7].Visibility = Sensors ? Visibility.Visible : Visibility.Collapsed; Content2.Visibility = one ? Visibility.Collapsed : Visibility.Visible; ShowRows();
    }

    static string Report(string folder) => Directory.GetFiles(folder, "*latencymon-report.txt").First();

    /// <summary>Reading a sensor log takes a moment, so the results are kept while the window is open.</summary>
    List<CoreSpeed> SpeedOf(string folder)
    {
        string file = Path.Combine(folder, "hwinfo.csv"), key = $"{file} {System.IO.File.GetLastWriteTimeUtc(file).Ticks}";
        lock (speeds) { if (speeds.TryGetValue(key, out List<CoreSpeed>? known)) return known; }
        List<CoreSpeed> speed = CoreSpeed.From(HwLog.Read(file)); lock (speeds) speeds[key] = speed; return speed;
    }

    /// <summary>One set alone already has something to say in two of the views.</summary>
    Outcome Alone(string view, string? folder)
    {
        string test = view switch { Comparison.DpcView => "the LatencyMon test", Comparison.StretchView or Comparison.SensorView => "the HWiNFO64 test", _ => "the benchmark" }; string note = $"There must be two different sets to compare. Run {test} again under another name, for example after changing a setting.";
        if (folder == null) return new(new(), new(), note);
        if (view == Comparison.StretchView) return new(new(), Advice.ForStretching(SpeedOf(folder)), note);
        if (view == Comparison.DpcView) { DpcReport r = DpcReport.Read(Report(folder)); return new(new(), Advice.ForDpcs(r, r, HwSummary.CoreUsage(folder)), note); }
        return new(new(), new(), note);
    }

    static Outcome OfScores(CsvTable table, string a, string b, string view)
    {
        List<ComparedValue> rows = Comparison.OfScores(table, a, b, view);
        return new(rows, Advice.ForScores(rows, Comparison.OtherChanges(table, a, b)), rows.Count > 0 ? $"{Comparison.Note(table, a, b)} 'Too close to call' means that the single runs of both sets overlap. Use at least 3 runs each for a reliable answer." : "One of these sets was recorded before this tool saved these values. Run it again to compare them.");
    }

    Outcome OfFiles(string view, string x, string y)
    {
        if (view == Comparison.SensorView)
        {
            List<ComparedValue> rows = Comparison.OfSensors(CsvTable.Read(Path.Combine(x, "hwinfo-summary.csv")), CsvTable.Read(Path.Combine(y, "hwinfo-summary.csv")));
            return new(rows, new(), $"Averages of one HWiNFO64 run each, so small differences can be chance. {rows.Count} values were found in both.");
        }
        if (view == Comparison.StretchView)
        {
            List<CoreSpeed> before = SpeedOf(x), after = SpeedOf(y); List<ComparedValue> rows = CoreSpeed.Compare(before, after);
            return new(rows, Advice.ForStretching(after), rows.Count > 0 ? "How much of its reported clock each core really reached while it was awake. Under 97 % it is stretching. The effective clock alone is lower, because cores sleep between frames." : "These logs have no clock, effective clock and C0 residency for each core, so stretching cannot be calculated.");
        }
        DpcReport a = DpcReport.Read(Report(x)), b = DpcReport.Read(Report(y));
        return new(DpcReport.Compare(a, b), Advice.ForDpcs(a, b, HwSummary.CoreUsage(y)), $"One LatencyMon run each, so small differences can be chance. Longest DPC: {a.LongestDriver}, then {b.LongestDriver}. Most DPC time: {a.TotalDriver}, then {b.TotalDriver}. The report names only these drivers.");
    }

    // ---------- showing ----------

    void ShowAdvice(List<Suggestion> advice)
    {
        Suggestions.Children.Clear(); AdviceBox.Visibility = advice.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (Suggestion s in advice)
        {
            Suggestions.Children.Add(new TextBlock { Text = s.Problem, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 13.5 });
            Suggestions.Children.Add(new TextBlock { Text = s.Todo, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = LookOf.Brush("Muted"), Margin = new Thickness(0, 2, 0, 10) });
        }
    }

    void ShowRows()
    {
        string[] words = Sensors ? Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        List<ComparedValue> shown = rows.Where(r => words.All(w => $"{r.Device} {r.Name} {r.Unit}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList(); Table.ItemsSource = shown;
        ShowBars(shown.Where(r => r.Percent != null && (words.Length > 0 || r.Main)).Take(MostBars).ToList(), words.Length > 0);
    }

    Brush ColorOf(ComparedValue r) => LookOf.Brush(!Judged ? "Fire" : r.Tone switch { Tone.Win => "Win", Tone.Loss => "Loss", _ => "Quiet" });

    /// <summary>One bar per value: to the right it went up, to the left it went down. The color says whether that is good.</summary>
    void ShowBars(List<ComparedValue> drawn, bool searched)
    {
        Bars.Children.Clear(); Legend.Children.Clear(); double full = Comparison.BarScale(drawn);
        BarTitle.Text = drawn.Count == 0 ? "Nothing to compare" : $"Change from {Before.SelectedItem} to {After.SelectedItem}{(Sensors ? searched ? ", first values found" : ", main values" : "")}{(drawn.Any(r => Math.Abs(r.Percent!.Value) > full) ? $" (bars end at {Numbers.Show(full, "0.#")} %)" : "")}";
        if (Judged && drawn.Count > 0)
            foreach ((string name, string color) in new[] { ("Better", "Win"), ("Worse", "Loss"), ("No clear change", "Quiet") })
            {
                Legend.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = LookOf.Brush(color), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }); Legend.Children.Add(new TextBlock { Text = name, Style = LookOf.Style("Caption") });
            }
        foreach (ComparedValue r in drawn) Bars.Children.Add(Bar(r, full));
    }

    Button Bar(ComparedValue r, double full)
    {
        double percent = r.Percent!.Value, share = Comparison.BarShare(percent, full); bool up = percent >= 0; var g = new Grid { Height = 22 }; foreach (GridLength w in new[] { new GridLength(210), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        g.Children.Add(new TextBlock { Text = r.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) });
        var half = new Grid(); Grid.SetColumn(half, up ? 2 : 1); GridLength bar = new(Math.Max(0.003, share), GridUnitType.Star), rest = new(Math.Max(0.0001, 1 - share), GridUnitType.Star), text = new(66);
        foreach (GridLength w in up ? new[] { bar, text, rest } : new[] { rest, text, bar }) half.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        var mark = new Border { Height = 12, Background = ColorOf(r), CornerRadius = up ? new CornerRadius(0, 3, 3, 0) : new CornerRadius(3, 0, 0, 3), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(mark, up ? 0 : 2); half.Children.Add(mark);
        var value = new TextBlock { Text = Numbers.ShowPercent(percent), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextAlignment = up ? TextAlignment.Left : TextAlignment.Right, Margin = new Thickness(7, 0, 7, 0) }; Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular); Grid.SetColumn(value, 1); half.Children.Add(value); g.Children.Add(half);
        var zero = new Border { Width = 1, Background = LookOf.Brush("Strong"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -3, 0, -3) }; Grid.SetColumn(zero, 2); g.Children.Add(zero);
        string about = $"{r.Name}: {Compact.Show(r.Before ?? 0)}, then {Compact.Show(r.After ?? 0)} {r.Unit}".TrimEnd() + (r.Verdict.Length > 0 ? $". {r.Verdict}" : ""); var b = new Button { Style = LookOf.Style("RowButton"), Padding = new Thickness(8, 2, 8, 2), Content = g, ToolTip = about + (OpenGraphs.IsEnabled ? "\nA click shows the runs behind it" : "") }; AutomationProperties.SetName(b, about); b.Click += delegate { if (OpenGraphs.IsEnabled) OpenRuns(); }; return b;
    }
}
