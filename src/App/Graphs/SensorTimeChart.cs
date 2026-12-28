using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Color = System.Windows.Media.Color;
using Path = System.IO.Path;

namespace Cs2Benchmark.App.Graphs;

/// <summary>
/// One value of the sensor log over the time of the runs, a line for each set. The sensors are logged in a run of their own after the scored ones, so
/// the line is not from the runs whose frames are shown. It is the same test, second for second, which is why it stands below them.
/// </summary>
sealed class SensorTimeChart : LinkedChart
{
    sealed record SetLog(string Label, Color Color, RunData[] Runs, HwLog Log, double[] Seconds);
    sealed record Drawn(SetLog Set, double[] Values, RunLine Line);
    readonly Button pick; readonly TextBlock picked = new() { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 380 }; readonly PanelKind kind;
    readonly Dictionary<string, (long Stamp, Task<HwLog> Log)> read = new(StringComparer.OrdinalIgnoreCase); List<SetLog> logs = new(); List<Drawn> drawn = new(); string wanted, shown = "", unit = ""; int turn;

    /// <summary>The user chose another value. It is its device and its name with "|" between.</summary>
    public event Action<string>? Chosen;

    /// <param name="sensor">The value that was chosen before, or empty for the first main one.</param>
    public SensorTimeChart(GraphState state, PanelKind kind, string sensor) : base(state, new Thickness(Normal.Left, 38, Normal.Right, Normal.Bottom))
    {
        this.kind = kind; wanted = sensor;
        var content = new StackPanel { Orientation = Orientation.Horizontal }; content.Children.Add(picked); content.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M 0,0 L 4,4 L 8,0"), Stroke = Look.Brush("Muted"), StrokeThickness = 1.6, Margin = new Thickness(8, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center }); // drawn, because no font is sure to have an arrow
        pick = new Button { Content = content, Height = 26, Padding = new Thickness(9, 0, 9, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Inset.Left, 6, 0, 0), Cursor = System.Windows.Input.Cursors.Arrow, Visibility = Visibility.Collapsed, ToolTip = "Choose the value that this graph shows" };
        pick.Click += delegate { OpenList(); }; Children.Add(pick); // above the graph, where it covers no line
        Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##"), MinimumTickSpacing = 26 };
    }

    /// <summary>What is drawn: the value with its unit, and the sets that have it.</summary>
    internal string Shown => shown.Length == 0 ? "" : picked.Text;
    internal IReadOnlyList<string> Sets => drawn.Select(d => d.Set.Label).ToList();
    /// <summary>Every value that can be chosen, as device and name.</summary>
    internal IReadOnlyList<string> Choices => logs.SelectMany(l => Enumerable.Range(0, l.Log.Names.Length).Where(i => HasValues(l.Log, i)).Select(i => KeyOf(l.Log, i))).Distinct().ToList();
    /// <summary>The logs are read.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    protected override bool HasData => drawn.Count > 0;
    protected override void Fill() => Reading = Read();

    /// <summary>The log of each set that is shown. One that was read stays until its file changes or its set is gone.</summary>
    async Task Read()
    {
        int now = ++turn; var found = new List<SetLog>(); var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in State.Runs.GroupBy(r => Path.GetDirectoryName(r.Data.Run.Recording) ?? "").Where(g => g.Key.Length > 0).ToList())
        {
            string file = Path.Combine(set.Key, "hwinfo.csv"); files.Add(file);
            try
            {
                if (!File.Exists(file)) continue; long stamp = File.GetLastWriteTimeUtc(file).Ticks;
                if (!read.TryGetValue(file, out var known) || known.Stamp != stamp) read[file] = known = (stamp, Task.Run(() => HwLog.Read(file)));
                HwLog log = await known.Log; if (now != turn) return;
                if (log.Times.Length > 1) found.Add(new SetLog(set.First().Data.Run.Label, set.First().Color, set.Select(r => r.Data).ToArray(), log, Array.ConvertAll(log.Times, t => (t - log.Times[0]).TotalSeconds)));
            }
            catch (Exception e) when (Errors.OfFile(e)) { if (now != turn) return; read.Remove(file); } // a set without a log that can be read is a set without a line
        }
        foreach (string gone in read.Keys.Where(k => !files.Contains(k)).ToList()) read.Remove(gone);
        logs = found; Build();
    }

    protected override void Forget() { turn++; Plot.Clear(); logs = new(); drawn = new(); read.Clear(); }

    static string KeyOf(HwLog log, int column) => $"{log.Devices[column]}|{log.Names[column]}";
    static string NameIn(string key) => key.Substring(key.IndexOf('|') + 1);
    static bool HasValues(HwLog log, int column) { foreach (double v in log.Values[column]) if (!double.IsNaN(v)) return true; return false; }

    /// <summary>The column of a value in a log. A PC part can be called differently in another log, so the name alone counts when the device is not there. -1 when the log does not have it.</summary>
    static int Column(HwLog log, string key)
    {
        if (key.Length == 0) return -1;
        for (int i = 0; i < log.Names.Length; i++) if (KeyOf(log, i) == key && HasValues(log, i)) return i;
        string name = NameIn(key); for (int i = 0; i < log.Names.Length; i++) if (log.Names[i] == name && HasValues(log, i)) return i;
        return -1;
    }

    /// <summary>Without a choice it is the first of the values that most people look for.</summary>
    string First()
    {
        foreach (bool main in new[] { true, false }) foreach (SetLog l in logs) for (int i = 0; i < l.Log.Names.Length; i++) if (HasValues(l.Log, i) && (!main || Comparison.IsMainSensor(HwSummary.SplitUnit(l.Log.Names[i]).Name))) return KeyOf(l.Log, i);
        return "";
    }

    void Build()
    {
        Plot.Clear(); drawn = new(); shown = ""; string title = PanelText.Title(kind);
        if (logs.Count > 0) shown = logs.Any(l => Column(l.Log, wanted) >= 0) ? wanted : First(); // a value that these sets do not have stays the wish, for the sets that have it
        if (shown.Length == 0)
        {
            pick.Visibility = Visibility.Collapsed; Say(State.Runs.Count == 0 ? "" : "No sensors were logged for these sets. Tick the sensor run on the Test page to log them."); Describe(title, Said); Redraw(); HideGuide(); return;
        }
        foreach (SetLog l in logs) { int c = Column(l.Log, shown); if (c >= 0) drawn.Add(new Drawn(l, l.Log.Values[c], new RunLine(l.Seconds, l.Log.Values[c], l.Color, 0) { Pale = IsPale(l) })); }
        Plot.PlottableList.AddRange(drawn.Select(d => d.Line)); (string name, string its) = HwSummary.SplitUnit(NameIn(shown)); unit = its == "Yes/No" ? "% of the time" : its;
        Say(""); picked.Text = unit.Length > 0 ? $"{name} ({unit})" : name; pick.Visibility = Visibility.Visible; AutomationProperties.SetName(pick, $"Value: {picked.Text}");
        Describe(title, $"{picked.Text}, logged in the sensor run of each set. " + string.Join(". ", drawn.Select(d => { double[] known = d.Values.Where(v => !double.IsNaN(v)).ToArray(); return $"{d.Set.Label}: {Text(known.Min())} to {Text(known.Max())}, average {Text(known.Average())}"; })) + ". " + Keys);
        Redraw(); Follow();
    }

    bool IsPale(SetLog set) => State.Highlighted != null && !set.Runs.Contains(State.Highlighted);
    protected override void Fade() { foreach (Drawn d in drawn) d.Line.Pale = IsPale(d.Set); Redraw(); }

    string Text(double v) => double.IsNaN(v) ? "-" : unit.Length > 0 ? $"{Numbers.ShowValue(v, unit)} {unit}" : Numbers.ShowValue(v, unit);

    /// <summary>The values that can be seen fill the height, with some room, because a temperature that moves by three degrees would be a flat line on an axis from zero.</summary>
    protected override (double Bottom, double Top) Heights()
    {
        double low = double.MaxValue, high = double.MinValue;
        foreach (Drawn d in drawn) for (int i = 0; i < d.Values.Length; i++) { double v = d.Values[i]; if (double.IsNaN(v) || d.Set.Seconds[i] < State.From || d.Set.Seconds[i] > State.To) continue; if (v < low) low = v; if (v > high) high = v; }
        if (low > high) return (0, 1);
        double room = high > low ? (high - low) * 0.12 : Math.Max(0.5, Math.Abs(high) * 0.1); return (low >= 0 ? Math.Max(0, low - room) : low - room, high + room);
    }

    /// <summary>The value that was logged closest to a moment. After the end of a log there is none.</summary>
    static double At(SetLog set, double[] values, double second)
    {
        double[] x = set.Seconds; if (x.Length == 0 || second > x[x.Length - 1] + 2 * (x[x.Length - 1] - x[0]) / x.Length) return double.NaN;
        int i = Array.BinarySearch(x, second); if (i < 0) i = ~i; i = Math.Min(x.Length - 1, i); if (i > 0 && second - x[i - 1] < x[i] - second) i--;
        return values[i];
    }

    protected override (string Head, IReadOnlyList<TipRow> Rows)? TipAt(double second) => ($"{Units.Seconds(second)} in the sensor run", drawn.Select(d => new TipRow(d.Set.Color, d.Set.Label, Text(At(d.Set, d.Values, second)))).ToList());

    // ---------- the choice ----------

    /// <summary>Takes another value, as the list does.</summary>
    internal void Choose(string key) { wanted = key; Chosen?.Invoke(key); Build(); }

    /// <summary>The values that most people look for, and below them all others by their device.</summary>
    void OpenList()
    {
        var menu = new ContextMenu { PlacementTarget = pick, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        MenuItem Item(string key) { (string name, string its) = HwSummary.SplitUnit(NameIn(key)); var item = new MenuItem { Header = its.Length > 0 ? $"{name} ({its})" : name, IsChecked = key == shown }; item.Click += delegate { Choose(key); }; return item; }
        IReadOnlyList<string> all = Choices; List<string> main = all.Where(k => Comparison.IsMainSensor(HwSummary.SplitUnit(NameIn(k)).Name)).ToList();
        foreach (string key in main) menu.Items.Add(Item(key)); if (main.Count > 0) menu.Items.Add(new Separator());
        foreach (var device in all.GroupBy(k => k.Substring(0, k.IndexOf('|'))))
        {
            var below = new MenuItem { Header = device.Key.Length > 0 ? device.Key : "Other values" }; foreach (string key in device) below.Items.Add(Item(key)); menu.Items.Add(below);
        }
        menu.IsOpen = true;
    }
}
