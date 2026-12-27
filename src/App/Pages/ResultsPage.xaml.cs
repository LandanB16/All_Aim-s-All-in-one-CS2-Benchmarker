using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Pages;

/// <summary>Every scored run in a table, and the average of each set.</summary>
partial class ResultsPage : UserControl
{
    /// <summary>A line of the table.</summary>
    public sealed record Line(SavedRun Run, string Label, double? Number, string Date, string Resolution, double? AvgFps, double? Low1, double? Low01, double? LongestMs, double? LatencyMs);

    readonly AppModel model; readonly AveragesView averages = new(); TestKind test;

    public ResultsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); AverageHost.Child = averages;
        Table.Columns.Add(Tables.Column("Name", nameof(Line.Label), first: true)); Table.Columns.Add(Tables.Column("Run", nameof(Line.Number), 62, true)); Table.Columns.Add(Tables.Column("Date", nameof(Line.Date), 160)); Table.Columns.Add(Tables.Column("Resolution", nameof(Line.Resolution), 110));
        foreach ((string head, string property, double width, string format) in new[] { ("Average FPS", nameof(Line.AvgFps), 116, "#,0.0"), ("1% low", nameof(Line.Low1), 92, "#,0.0"), ("0.1% low", nameof(Line.Low01), 96, "#,0.0"), ("Longest (ms)", nameof(Line.LongestMs), 116, "0.00"), ("Latency (ms)", nameof(Line.LatencyMs), 116, "0.00") }) Table.Columns.Add(Tables.Column(head, property, width, true, null, format));
        Which.SelectionChanged += delegate { test = Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2; Fill(); };
        Table.SelectionChanged += delegate { OpenGraphs.IsEnabled = Chosen.Any(r => r.HasRecording); }; Table.MouseDoubleClick += (_, e) => { if (e.OriginalSource is DependencyObject o && RowOf(o) != null) Open(Chosen); }; Table.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Chosen.Count > 0) { e.Handled = true; Open(Chosen); } };
        OpenGraphs.Click += delegate { Open(Chosen); }; averages.Chosen += set => Open(set.Runs); OpenFolder.Click += delegate { Folders.Open(model.Root, model); }; model.ResultsChanged += Fill;
        Which.SelectedIndex = model.Newest?.Test == nameof(TestKind.Demo) ? 1 : 0;
    }

    static DataGridRow? RowOf(DependencyObject o) { while (o is not null and not DataGridRow) o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); return o as DataGridRow; }

    List<SavedRun> Chosen => Table.SelectedItems.OfType<Line>().Select(l => l.Run).ToList();
    void Open(IReadOnlyList<SavedRun> runs)
    {
        if (runs.Any(r => r.HasRecording)) model.ShowInGraphs(test, runs); else QuestionTell();
        void QuestionTell() => Dialogs.QuestionDialog.Tell(Window.GetWindow(this)!, "There is no recording of this run any more", "Its numbers are still in the table, but the folder with the recorded frames was deleted or moved.");
    }

    /// <summary>Without the seconds. They only decide the order.</summary>
    static string ShortDate(string date) => (date.Length >= 16 ? date.Substring(0, 16) : date).Replace('T', ' ');

    void Fill()
    {
        IReadOnlyList<RunSet> sets = model.Sets(test);
        Table.ItemsSource = sets.SelectMany(s => s.Runs).OrderByDescending(r => r.Row["Date"], System.StringComparer.Ordinal).Select(r => new Line(r, r.Label, r.Row.Number("Run"), ShortDate(r.Row["Date"]), r.Row["Resolution"], r.Row.Number("AvgFps"), r.Row.Number("Low1"), r.Row.Number("Low01"), r.Row.Number("LongestMs"), r.Row.Number("LatencyMs"))).ToList();
        averages.Show(sets, s => model.ColorOf(test, s.Label)); EmptyHost.Child = sets.Count > 0 ? null : new EmptyCard("Results", $"There are no {test} results yet", "Every scored run appears here. Start with a test named baseline, change one thing on your PC, and run it again under a new name.", model.GoToTest);
    }
}

static class Folders
{
    public static void Open(string folder, AppModel model)
    {
        try { using (Process.Start("explorer.exe", $"\"{folder}\"")) { } } catch (System.ComponentModel.Win32Exception e) { model.Say($"The folder could not be opened: {e.Message}"); }
    }
}
