using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Pages;

/// <summary>All values that HWiNFO64 or our own program logged during a test, and how each of them went.</summary>
partial class SensorsPage : UserControl
{
    public sealed record Line(string Device, string Sensor, string Unit, double? Min, double? Average, double? Max, int Column, double[]? Own = null)
    {
        /// <summary>What is wrong with it, or null. The lowest or the highest value then has a "!", so that nobody needs to see a color for it.</summary>
        public readonly SensorLimits? Limit = SensorLimits.Of(Sensor, Unit, Min, Average, Max);
        public string Lowest => (Limit is { Low: true } ? "! " : "") + Show(Min); public string Middle => Show(Average); public string Highest => (Limit is { Low: false } ? "! " : "") + Show(Max);
        string Show(double? v) => v is double d ? Numbers.ShowValue(d, Unit) : "";
    }
    /// <summary>A test in the list, with its name as the user wrote it. A folder has no spaces in its name.</summary>
    public sealed record Entry(string Folder, string Name) { public override string ToString() => Name; }
    /// <summary>A value that can be laid over the chosen one.</summary>
    public sealed record Second(Line? Value) { public override string ToString() => Value == null ? "Nothing else" : $"{Value.Sensor}{(Value.Unit.Length > 0 ? $" ({Value.Unit})" : "")}"; }
    readonly AppModel model; readonly SensorChart chart = new(); List<Line> rows = new(); Task<HwLog>? log; int turn; bool filling;

    public SensorsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); PlotHost.Child = chart; OtherTitle.Foreground = Look.Frozen(Look.Color(SensorChart.OtherColor));
        foreach (DataGridColumn c in new[] { Tables.Column("Value", nameof(Line.Sensor), 260, first: true, tip: true), Tables.Column("Lowest", nameof(Line.Lowest), 96, true, nameof(Line.Min)), Tables.Column("Average", nameof(Line.Middle), 96, true, nameof(Line.Average)), Tables.Column("Highest", nameof(Line.Highest), 96, true, nameof(Line.Max)), Tables.Column("Unit", nameof(Line.Unit), 76), Tables.Column("Device", nameof(Line.Device), tip: true) }) Table.Columns.Add(c);
        Tests.SelectionChanged += delegate { if (!filling) Read(); }; Search.TextChanged += delegate { Filter(); }; Table.SelectionChanged += delegate { ShowLine(); }; Other.SelectionChanged += delegate { if (!filling) ShowLine(); }; OpenFolder.Click += delegate { Folders.Open(Folder ?? model.Root, model); }; model.PairChanged += delegate { if (Tests.Items.OfType<Entry>().Select(e => e.Folder).ToList() is { Count: > 0 } names) Tests.SelectedIndex = Math.Max(0, OfPair(names)); }; model.ResultsChanged += Fill; model.ToolsChanged += ShowEmpty; Fill();
    }

    string? Folder => Tests.SelectedItem is Entry e ? Path.Combine(model.Root, e.Folder) : null;

    Entry Named(string folder)
    {
        foreach (TestKind test in new[] { TestKind.Dust2, TestKind.Demo })
            if (model.Sets(test).FirstOrDefault(s => Path.GetFileName(BenchPlan.Folder(model.Root, test, s.Label)).Equals(folder, StringComparison.OrdinalIgnoreCase)) is RunSet set) return new(folder, $"{set.Label} ({test})");
        return new(folder, folder); // a sensor run alone has no results
    }

    /// <summary>The newer test of the pair that is compared, when it has a sensor run, else the older one.</summary>
    int OfPair(List<string> names) => model.Pair is (string a, string b) ? new[] { b, a }.Select(l => names.FindIndex(n => n.Equals(Path.GetFileName(BenchPlan.Folder(model.Root, model.PairTest, l)), StringComparison.OrdinalIgnoreCase))).FirstOrDefault(i => i >= 0) : 0;

    void Fill()
    {
        List<string> names; try { names = Directory.GetDirectories(model.Root).Select(d => (Name: Path.GetFileName(d), File: Path.Combine(d, "hwinfo-summary.csv"))).Where(d => File.Exists(d.File)).OrderByDescending(d => File.GetLastWriteTimeUtc(d.File)).Select(d => d.Name).ToList(); }
        catch (Exception e) when (Errors.OfFile(e)) { names = new(); model.Say($"The folders with the tests could not be read: {e.Message}"); }
        filling = true; Tests.ItemsSource = names.Select(Named).ToList(); if (names.Count > 0) Tests.SelectedIndex = Math.Max(0, OfPair(names)); filling = false; ShowEmpty(); Tests.IsEnabled = Search.IsEnabled = names.Count > 0; Read();
    }

    void ShowEmpty() => EmptyHost.Child = Tests.Items.Count > 0 ? null : new EmptyCard("No sensors were recorded yet", $"Tick the {model.Settings.Tools.SensorProgram} run under Also record on the Benchmark page. It logs the temperature, clock, power and load of every part of your PC during one run.", "Go to Benchmark", model.GoToTest);

    void Read()
    {
        rows = new(); log = null; // empty first, so a damaged file never shows the values of another test
        if (Folder is string folder)
            try { rows = CsvTable.Read(Path.Combine(folder, "hwinfo-summary.csv")).Rows.Where(r => int.TryParse(r["Column"], out _)).Select(r => new Line(r["Device"], r["Sensor"], r["Unit"], r.Number("Min"), r.Number("Average"), r.Number("Max"), int.Parse(r["Column"], Numbers.Invariant))).OrderByDescending(l => Comparison.IsMainSensor(l.Sensor)).ToList(); } // what most people look for comes first
            catch (Exception e) when (Errors.OfFile(e)) { model.Say($"The sensors of {Tests.SelectedItem} could not be read: {e.Message}"); }
        Rows(); AddCores();
    }

    /// <summary>Shows all values, and those that are too high or too low above them.</summary>
    void Rows()
    {
        List<string> high = rows.Where(r => r.Limit != null).Select(r => $"{r.Sensor} {r.Limit!.Why}.").Distinct().ToList(); High.Text = high.Count == 0 ? "" : "Marked with \"!\": " + string.Join(" ", high.Take(2)) + (high.Count > 2 ? $" And {high.Count - 2} more." : ""); High.Visibility = high.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        string? kept = Other.SelectedItem?.ToString(); filling = true; List<Second> others = rows.Where(r => r.Average != null).Select(r => new Second(r)).Prepend(new Second(null)).ToList(); Other.ItemsSource = others; Other.SelectedItem = others.FirstOrDefault(o => o.ToString() == kept) ?? others[0]; filling = false; Other.IsEnabled = others.Count > 1; Filter();
    }

    /// <summary>How much of its clock each core really reached is in no log. It is worked out from the log, which takes a moment, so these values come a little later.</summary>
    async void AddCores()
    {
        if (Folder is not string folder || rows.Count == 0) return; List<Line> before = rows; List<Line> cores;
        try
        {
            log ??= Task.Run(() => HwLog.Read(Path.Combine(folder, "hwinfo.csv"))); HwLog all = await log;
            cores = await Task.Run(() => CoreSpeed.Courses(all).Select(c => { double[] known = c.Percent.Where(v => !double.IsNaN(v)).ToArray(); return new Line(c.Device, c.Name, "%", known.Min(), known.Average(), known.Max(), -1, c.Percent); }).ToList());
        }
        catch (Exception e) when (Errors.OfFile(e)) { return; } // the graph says it
        if (before != rows || cores.Count == 0) return; int main = rows.Count(r => Comparison.IsMainSensor(r.Sensor)); rows = rows.Take(main).Concat(cores).Concat(rows.Skip(main)).ToList(); Rows();
    }

    void Filter()
    {
        string[] words = Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); Line? was = Table.SelectedItem as Line;
        List<Line> shown = rows.Where(r => words.All(w => $"{r.Device} {r.Sensor} {r.Unit}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList(); Table.ItemsSource = shown; Table.SelectedItem = shown.FirstOrDefault(r => was != null && r.Column == was.Column && r.Sensor == was.Sensor) ?? shown.FirstOrDefault(r => r.Average != null); if (Table.SelectedItem == null) ShowLine();
    }

    async void ShowLine()
    {
        int now = ++turn; OtherTitle.Visibility = Visibility.Collapsed; if (Table.SelectedItem is not Line line || Folder is not string folder) { PlotTitle.Text = rows.Count > 0 ? "Nothing was found" : ""; chart.Clear(); return; }
        PlotTitle.Text = $"{line.Sensor}{(line.Unit.Length > 0 ? $" ({line.Unit})" : "")}, {line.Device}"; if (line.Average == null) { chart.Clear(); return; }
        try
        {
            log ??= Task.Run(() => HwLog.Read(Path.Combine(folder, "hwinfo.csv"))); HwLog all = await log; if (now != turn) return;
            double[] Of(Line l) => l.Own ?? (l.Column < all.Values.Length ? all.Values[l.Column] : throw new InvalidDataException("The log does not have this value"));
            Line? second = (Other.SelectedItem as Second)?.Value; if (second != null && second.Column == line.Column && second.Sensor == line.Sensor) second = null;
            chart.Show(Array.ConvertAll(all.Times, t => (t - all.Times[0]).TotalSeconds), Of(line), line.Sensor, line.Unit, second == null ? null : (Of(second), second.Sensor, second.Unit));
            if (second != null) { OtherTitle.Text = $"{second.Sensor}, {Numbers.ShowValue(second.Min!.Value, second.Unit)} to {Numbers.ShowValue(second.Max!.Value, second.Unit)} {second.Unit}{(second.Unit == line.Unit ? "" : ", with its own scale")}"; OtherTitle.Visibility = Visibility.Visible; }
        }
        catch (Exception e) when (Errors.OfFile(e)) { if (now != turn) return; chart.Clear(); log = null; PlotTitle.Text = $"The log could not be read: {e.Message}"; }
    }
}
