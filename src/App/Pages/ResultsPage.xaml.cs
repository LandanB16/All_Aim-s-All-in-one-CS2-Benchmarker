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
    public sealed record Line(SavedRun Run, string Label, double? Number, string Date, string Day, string Resolution, double? AvgFps, double? Low1, double? Low01, double? LongestMs, double? LatencyMs);

    readonly AppModel model; readonly AveragesView averages = new(); TestKind test;
    (TestKind Test, string Label, string Text)? noted; // the set whose note is in the box, and what the file has

    public ResultsPage(AppModel model)
    {
        this.model = model; InitializeComponent(); Help.AddTo(this); AverageHost.Child = averages;
        DataGridColumn Add(DataGridColumn c) { Table.Columns.Add(c); return c; }
        Add(Tables.Column("Name", nameof(Line.Label), first: true, tip: true)).MinWidth = 130; Add(Tables.Column("Run", nameof(Line.Number), 54, true)); DataGridColumn date = Add(Tables.Column("Date", nameof(Line.Date), 150)), day = Add(Tables.Column("Date", nameof(Line.Day), 104, sort: nameof(Line.Date))), resolution = Add(Tables.Column("Resolution", nameof(Line.Resolution), 110));
        void Fit() { double wide = Table.ActualWidth; resolution.Visibility = wide < 940 ? Visibility.Collapsed : Visibility.Visible; date.Visibility = wide < 820 ? Visibility.Collapsed : Visibility.Visible; day.Visibility = wide < 820 ? Visibility.Visible : Visibility.Collapsed; } Tables.OnWidth(Table, _ => Fit()); Fit(); // the name is worth more than the year
        foreach ((string head, string property, double width, string format) in new[] { ("Average FPS", nameof(Line.AvgFps), 106, "#,0.0"), ("1% low", nameof(Line.Low1), 80, "#,0.0"), ("0.1% low", nameof(Line.Low01), 86, "#,0.0"), ("Longest (ms)", nameof(Line.LongestMs), 104, "0.00"), ("Latency (ms)", nameof(Line.LatencyMs), 104, "0.00") }) Add(Tables.Column(head, property, width, true, null, format));
        Which.SelectionChanged += delegate { SaveNote(); test = Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2; Fill(); };
        Table.SelectionChanged += delegate { OpenGraphs.IsEnabled = Chosen.Any(r => r.HasRecording); ShowNote(); }; Search.TextChanged += delegate { Fill(); }; Note.LostKeyboardFocus += delegate { SaveNote(); }; Note.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SaveNote(); } };
        Loaded += delegate { if (Window.GetWindow(this) is Window w) { w.Closing -= OnClosing; w.Closing += OnClosing; } }; Table.MouseDoubleClick += (_, e) => { if (Tables.RowOf(e.OriginalSource) != null) Open(Chosen); }; Table.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Chosen.Count > 0) { e.Handled = true; Open(Chosen); } };
        OpenGraphs.Click += delegate { Open(Chosen); }; averages.Chosen += set => Open(set.Runs); Copy.Click += delegate { CopyRuns(); }; Rename.Click += delegate { if (noted is { } n) new Dialogs.NameDialog(Window.GetWindow(this)!, $"Rename {n.Label}", "Its runs, its folder, its note and its color stay together.", n.Label, name => RenameTo(name)).ShowDialog(); }; OpenFolder.Click += delegate { Folders.Open(model.Root, model); }; Delete.Click += delegate { AskToDelete(); }; model.ResultsChanged += Fill;
        Which.SelectedIndex = model.Newest?.Test == nameof(TestKind.Demo) ? 1 : 0;
    }

    List<SavedRun> Chosen => Table.SelectedItems.OfType<Line>().Select(l => l.Run).ToList();
    void Open(IReadOnlyList<SavedRun> runs)
    {
        if (runs.Any(r => r.HasRecording)) model.ShowInGraphs(test, runs); else QuestionTell();
        void QuestionTell() => Dialogs.QuestionDialog.Tell(Window.GetWindow(this)!, "There is no recording of this run any more", "Its numbers are still in the table, but the folder with the recorded frames was deleted or moved.");
    }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e) => SaveNote();

    /// <summary>The note can be changed while all chosen runs belong to one set.</summary>
    void ShowNote()
    {
        SaveNote(); List<string> labels = Chosen.Select(r => r.Label).Distinct().ToList(); noted = null;
        string text = labels.Count == 1 ? SetNote.Read(model.Root, test, labels[0]) : ""; Note.Text = text; Note.IsEnabled = Rename.IsEnabled = Delete.IsEnabled = labels.Count == 1; if (labels.Count == 1) noted = (test, labels[0], text);
    }

    /// <summary>Returns what is wrong, or null when the chosen set has the new name.</summary>
    internal string? RenameTo(string name)
    {
        if (noted is not { } n || name == n.Label) return null;
        if (model.Recording) return "A video is being recorded. Wait until it is done.";
        SaveNote(); model.Forget(); if (ResultFile.Rename(model.Root, n.Test, n.Label, name) is string wrong) return wrong;
        noted = null; model.Settings.Renamed(n.Test, n.Label, name); model.SaveSettings(); model.Reload(); return null;
    }

    void AskToDelete()
    {
        if (noted is not { } n) return; int runs = model.Sets(n.Test).FirstOrDefault(s => s.Label == n.Label)?.Runs.Count ?? 0; Window owner = Window.GetWindow(this)!;
        if (!Dialogs.QuestionDialog.Ask(owner, $"Delete {n.Label}?", $"Its {(runs == 1 ? "run leaves" : $"{runs} runs leave")} the results and the comparisons. Its folder with the recordings goes to the Recycle Bin of Windows, with a copy of its numbers in it.", "Delete", "Cancel")) return;
        if (DeleteSet() is string wrong) Dialogs.QuestionDialog.Tell(owner, "Not everything was deleted", wrong);
    }

    /// <summary>Returns what is wrong, or null when the chosen set is gone from the results and its folder is in the Recycle Bin.</summary>
    internal string? DeleteSet()
    {
        if (noted is not { } n) return null;
        if (model.Recording) return "A video is being recorded. Wait until it is done.";
        SaveNote(); model.Forget(); if (ResultFile.Remove(model.Root, n.Test, n.Label) is string wrong) return wrong;
        noted = null; string folder = BenchPlan.Folder(model.Root, n.Test, n.Label); string? left = null;
        try { if (System.IO.Directory.Exists(folder)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (System.Exception e) when (Errors.OfFile(e) || e is System.OperationCanceledException) { left = $"{n.Label} is gone from the results, but its folder could not be moved to the Recycle Bin: {e.Message} It is still here: {folder}"; }
        model.Reload(); return left;
    }

    void SaveNote()
    {
        if (noted is not { } n || Note.Text.Trim() == n.Text) return;
        try { SetNote.Write(model.Root, n.Test, n.Label, Note.Text); noted = n with { Text = Note.Text.Trim() }; }
        catch (System.Exception e) when (Errors.OfFile(e)) { model.Say($"The note for {n.Label} could not be saved: {e.Message}"); }
    }

    void CopyRuns()
    {
        List<SavedRun> runs = Chosen; if (runs.Count == 0) runs = Table.Items.OfType<Line>().Select(l => l.Run).ToList();
        try { Clipboard.SetDataObject(model.Table(test).ToTabs(runs.Select(r => r.Row)), true); model.Say($"Copied {runs.Count} {(runs.Count == 1 ? "run" : "runs")}. Paste them into a spreadsheet."); }
        catch (System.Runtime.InteropServices.ExternalException e) { model.Say($"Windows could not copy the runs, because another program uses the clipboard: {e.Message}"); }
    }

    /// <summary>Without the seconds. They only decide the order.</summary>
    static string ShortDate(string date) => (date.Length >= 16 ? date.Substring(0, 16) : date).Replace('T', ' ');

    void Fill()
    {
        SaveNote(); IReadOnlyList<RunSet> all = model.Sets(test), sets = Search.Text.Trim().Length == 0 ? all : all.Where(s => SetNote.Fits(Search.Text, s.Label, SetNote.Read(model.Root, test, s.Label))).ToList();
        Table.ItemsSource = sets.SelectMany(s => s.Runs).OrderByDescending(r => r.Row["Date"], System.StringComparer.Ordinal).Select(r => new Line(r, r.Label, r.Row.Number("Run"), ShortDate(r.Row["Date"]), ShortDate(r.Row["Date"]) is { Length: 16 } full ? full.Substring(5) : "", r.Row["Resolution"], r.Row.Number("AvgFps"), r.Row.Number("Low1"), r.Row.Number("Low01"), r.Row.Number("LongestMs"), r.Row.Number("LatencyMs"))).ToList();
        List<string> odd = sets.Select(s => RunCheck.Odd(s.Runs.Select(r => r.Row).ToList())).Where(o => o != null).Select(o => o!).ToList(); Odd.Text = string.Join("\n", odd.Take(2)) + (odd.Count > 2 ? $"\nThe same goes for {odd.Count - 2} more." : ""); if (sets.Count == 0 && all.Count > 0) Odd.Text = "No name and no note has these words."; Odd.Visibility = Odd.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Copy.IsEnabled = sets.Count > 0;
        averages.Show(sets, s => model.ColorOf(test, s.Label)); Tools.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; EmptyHost.Child = all.Count > 0 ? null : new EmptyCard("Results", $"There are no {test} results yet", "Every scored run appears here. Start with a test named baseline, change one thing on your PC, and run it again under a new name.", model.GoToTest);
    }
}

static class Folders
{
    public static void Open(string folder, AppModel model)
    {
        try { using (Process.Start("explorer.exe", $"\"{folder}\"")) { } } catch (System.ComponentModel.Win32Exception e) { model.Say($"The folder could not be opened: {e.Message}"); }
    }
}
