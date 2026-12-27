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
    public sealed record Line(string Device, string Sensor, string Unit, double? Min, double? Average, double? Max, int Column)
    {
        public string Lowest => Show(Min); public string Middle => Show(Average); public string Highest => Show(Max);
        string Show(double? v) => v is double d ? Numbers.ShowValue(d, Unit) : "";
    }
    /// <summary>A test in the list, with its name as the user wrote it. A folder has no spaces in its name.</summary>
    public sealed record Entry(string Folder, string Name) { public override string ToString() => Name; }
    readonly AppModel model; readonly SensorChart chart = new(); List<Line> rows = new(); Task<HwLog>? log; int turn; bool filling;

    public SensorsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); PlotHost.Child = chart;
        foreach (DataGridColumn c in new[] { Tables.Column("Value", nameof(Line.Sensor), 260, first: true, tip: true), Tables.Column("Lowest", nameof(Line.Lowest), 96, true, nameof(Line.Min)), Tables.Column("Average", nameof(Line.Middle), 96, true, nameof(Line.Average)), Tables.Column("Highest", nameof(Line.Highest), 96, true, nameof(Line.Max)), Tables.Column("Unit", nameof(Line.Unit), 76), Tables.Column("Device", nameof(Line.Device), tip: true) }) Table.Columns.Add(c);
        Tests.SelectionChanged += delegate { if (!filling) Read(); }; Search.TextChanged += delegate { Filter(); }; Table.SelectionChanged += delegate { ShowLine(); }; OpenFolder.Click += delegate { Folders.Open(Folder ?? model.Root, model); }; model.ResultsChanged += Fill; model.ToolsChanged += ShowEmpty; Fill();
    }

    string? Folder => Tests.SelectedItem is Entry e ? Path.Combine(model.Root, e.Folder) : null;

    Entry Named(string folder)
    {
        foreach (TestKind test in new[] { TestKind.Dust2, TestKind.Demo })
            if (model.Sets(test).FirstOrDefault(s => Path.GetFileName(BenchPlan.Folder(model.Root, test, s.Label)).Equals(folder, StringComparison.OrdinalIgnoreCase)) is RunSet set) return new(folder, $"{set.Label} ({test})");
        return new(folder, folder); // a sensor run alone has no results
    }

    void Fill()
    {
        List<string> names; try { names = Directory.GetDirectories(model.Root).Select(d => (Name: Path.GetFileName(d), File: Path.Combine(d, "hwinfo-summary.csv"))).Where(d => File.Exists(d.File)).OrderByDescending(d => File.GetLastWriteTimeUtc(d.File)).Select(d => d.Name).ToList(); }
        catch (Exception e) when (Errors.OfFile(e)) { names = new(); model.Say($"The folders with the tests could not be read: {e.Message}"); }
        filling = true; Tests.ItemsSource = names.Select(Named).ToList(); if (names.Count > 0) Tests.SelectedIndex = 0; filling = false; ShowEmpty(); Tests.IsEnabled = Search.IsEnabled = names.Count > 0; Read();
    }

    void ShowEmpty() => EmptyHost.Child = Tests.Items.Count > 0 ? null : new EmptyCard("Sensors", "No sensors were recorded yet", $"Tick the {model.Settings.Tools.SensorProgram} run on the Test page. It logs the temperature, clock, power and load of every part of your PC during one run.", model.GoToTest);

    void Read()
    {
        rows = new(); log = null; // empty first, so a damaged file never shows the values of another test
        if (Folder is string folder)
            try { rows = CsvTable.Read(Path.Combine(folder, "hwinfo-summary.csv")).Rows.Where(r => int.TryParse(r["Column"], out _)).Select(r => new Line(r["Device"], r["Sensor"], r["Unit"], r.Number("Min"), r.Number("Average"), r.Number("Max"), int.Parse(r["Column"], Numbers.Invariant))).OrderByDescending(l => Comparison.IsMainSensor(l.Sensor)).ToList(); } // what most people look for comes first
            catch (Exception e) when (Errors.OfFile(e)) { model.Say($"The sensors of {Tests.SelectedItem} could not be read: {e.Message}"); }
        Filter();
    }

    void Filter()
    {
        string[] words = Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int? column = (Table.SelectedItem as Line)?.Column;
        List<Line> shown = rows.Where(r => words.All(w => $"{r.Device} {r.Sensor} {r.Unit}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList(); Table.ItemsSource = shown; Table.SelectedItem = shown.FirstOrDefault(r => r.Column == column) ?? shown.FirstOrDefault(r => r.Average != null); if (Table.SelectedItem == null) ShowLine();
    }

    async void ShowLine()
    {
        int now = ++turn; if (Table.SelectedItem is not Line line || Folder is not string folder) { PlotTitle.Text = rows.Count > 0 ? "Nothing was found" : ""; chart.Clear(); return; }
        PlotTitle.Text = $"{line.Sensor}{(line.Unit.Length > 0 ? $" ({line.Unit})" : "")}, {line.Device}"; if (line.Average == null) { chart.Clear(); return; }
        try
        {
            log ??= Task.Run(() => HwLog.Read(Path.Combine(folder, "hwinfo.csv"))); HwLog all = await log; if (now != turn) return;
            if (line.Column >= all.Values.Length) throw new InvalidDataException("The log does not have this value");
            chart.Show(Array.ConvertAll(all.Times, t => (t - all.Times[0]).TotalSeconds), all.Values[line.Column], line.Sensor, line.Unit);
        }
        catch (Exception e) when (Errors.OfFile(e)) { if (now != turn) return; chart.Clear(); log = null; PlotTitle.Text = $"The log could not be read: {e.Message}"; }
    }
}
