using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>The newest tests on the Benchmark page. Each stands on the same line as its baseline, so what helped can be seen without opening anything. Only as many as have room.</summary>
sealed class TestRows : Panel
{
    const double RowHeight = 40, HeadHeight = 30, FpsWidth = 96, LinkWidth = 78; const int Most = 12;
    double NameWidth => narrow ? 150 : 210; double SaysWidth => narrow ? 184 : 232; bool narrow, tight; // tight: no room for the dots, so only the words stay
    AppModel? model;

    /// <summary>The user wants to see this test beside its baseline.</summary>
    public event Action<string, string>? CompareWanted;

    public void Connect(AppModel model) { this.model = model; model.ResultsChanged += Fill; model.PairChanged += Fill; Fill(); }

    void Fill()
    {
        Children.Clear(); if (model == null) return; TestKind test = model.PairTest; IReadOnlyList<RunSet> sets = model.Sets(test); if (sets.Count == 0) return; CsvTable table = model.Table(test); string baseline = (model.PairOf(test) is (string b, _) ? model.SetOf(test, b) : null)?.Label ?? sets[sets.Count - 1].Label;
        List<PairAnswer?> values = sets.Take(Most).Select(s => s.Label == baseline ? null : PairAnswer.Of(table, baseline, s.Label)).ToList(); /* the same answer as on Compare */ double span = RunDots.SpanFor(values.Where(v => v != null).Select(v => v!.Value == "Average FPS" ? v.Percent : 0)), middle = Average(table, baseline) ?? 0;
        var head = new Grid(); foreach ((string text, HorizontalAlignment at) in new[] { ($"{Numbers.Show(span, "0")}% slower", HorizontalAlignment.Left), (baseline, HorizontalAlignment.Center), ($"{Numbers.Show(span, "0")}% faster", HorizontalAlignment.Right) }) head.Children.Add(new TextBlock { Text = text, HorizontalAlignment = at, VerticalAlignment = VerticalAlignment.Center, Style = Look.Style("Caption"), Foreground = Look.Brush("Quiet"), MaxWidth = 150 }); Children.Add(head);
        narrow = tight = false; InvalidateMeasure(); for (int i = 0; i < Math.Min(Most, sets.Count); i++) Children.Add(Row(test, table, sets[i], baseline, middle, values[i], span));
    }

    static double? Average(CsvTable table, string label) => ResultFile.Runs(table, label).Select(r => r.Number("AvgFps")).OfType<double>().DefaultIfEmpty(double.NaN).Average() is double v && !double.IsNaN(v) ? v : null;
    static IReadOnlyList<double> Runs(CsvTable table, string label, double middle) => RunDots.InPercent(ResultFile.Runs(table, label).Select(r => r.Number("AvgFps")).OfType<double>(), middle, true);

    UIElement Row(TestKind test, CsvTable table, RunSet set, string baseline, double middle, PairAnswer? v, double span)
    {
        var row = new Grid { Height = RowHeight }; foreach (double w in new[] { NameWidth, 0, FpsWidth, SaysWidth, LinkWidth }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = w > 0 ? new GridLength(w) : new GridLength(1, GridUnitType.Star) });
        void Put(UIElement e, int column) { Grid.SetColumn(e, column); row.Children.Add(e); } TextBlock Text(string text, string color = "Ink") => new() { Text = text, Foreground = Look.Brush(color), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var line = new Border { BorderBrush = Look.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0) }; Grid.SetColumnSpan(line, 5); row.Children.Add(line);
        TextBlock name = Text(set.Label); name.FontWeight = FontWeights.Medium; name.ToolTip = set.Label; name.Margin = new Thickness(0, 0, 14, 0); Put(name, 0);
        IReadOnlyList<double> runs = Runs(table, set.Label, middle); var dots = new RunDots { Margin = new Thickness(0, 0, 26, 0), VerticalAlignment = VerticalAlignment.Center }; dots.Show(v == null ? runs : Array.Empty<double>(), v == null ? Array.Empty<double>() : runs, null, span); Put(dots, 1);
        Put(Text(Average(table, set.Label) is double fps ? $"{Numbers.Show(fps, "N0")} FPS" : "-"), 2);
        if (v == null) Put(Text(When(set.Newest), "Muted"), 3);
        else
        {
            bool clear = v is { Comparable: true, Value: "Average FPS" } && v.Tone != Tone.None; var says = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; string how = $"{Numbers.Show(Math.Abs(v.Percent), "0.0")}% {(v.Percent < 0 ? "slower" : "faster")}";
            says.Inlines.Add(new System.Windows.Documents.Run(clear ? how : v.Comparable ? Comparison.TooClose : "Measured something else") { Foreground = Look.Brush(!clear ? "Muted" : v.Tone == Tone.Win ? "Win" : "Alert") }); if (clear && !v.Certain) says.Inlines.Add(new System.Windows.Documents.Run(", not certain") { Foreground = Look.Brush("Muted") }); Put(says, 3);
            var go = new Button { Style = Look.Style("Link"), Content = "Compare", HorizontalAlignment = HorizontalAlignment.Right }; AutomationProperties.SetName(go, $"Compare {set.Label} with {baseline}"); go.Click += delegate { CompareWanted?.Invoke(baseline, set.Label); }; Put(go, 4);
        }
        return row;
    }

    /// <summary>Such as "25 Dec, 08:34".</summary>
    internal static string When(string date) => DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t.ToString(t.Year == DateTime.Now.Year ? "d MMM, HH:mm" : "d MMM yyyy", CultureInfo.InvariantCulture) : "";

    protected override Size MeasureOverride(Size room)
    {
        double w = double.IsInfinity(room.Width) ? 1000 : room.Width; if (Children.Count == 0) return new Size(0, 0);
        if (w < 860 != narrow || w < 640 != tight) { narrow = w < 860; tight = w < 640; foreach (Grid row in Children.OfType<Grid>().Skip(1)) { row.ColumnDefinitions[0].Width = tight ? new GridLength(1, GridUnitType.Star) : new GridLength(NameWidth); row.ColumnDefinitions[1].Width = tight ? new GridLength(0) : new GridLength(1, GridUnitType.Star); row.ColumnDefinitions[3].Width = new GridLength(SaysWidth); } foreach (TextBlock end in new[] { 0, 2 }.Select(i => (TextBlock)((Grid)Children[0]).Children[i])) end.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible; } Children[0].Measure(new Size(Math.Max(0, w - NameWidth - FpsWidth - SaysWidth - LinkWidth - 26), HeadHeight));
        for (int i = 1; i < Children.Count; i++) Children[i].Measure(new Size(w, RowHeight)); return new Size(w, Math.Min(double.IsInfinity(room.Height) ? 1e6 : room.Height, HeadHeight + RowHeight * (Children.Count - 1)));
    }
    protected override Size ArrangeOverride(Size size)
    {
        if (Children.Count == 0) return size; Children[0].Arrange(new Rect(NameWidth, 0, Math.Max(0, size.Width - NameWidth - FpsWidth - SaysWidth - LinkWidth - 26), HeadHeight));
        for (int i = 1; i < Children.Count; i++) { double y = HeadHeight + RowHeight * (i - 1); bool room = y + RowHeight <= size.Height + 0.5; Children[i].Arrange(room ? new Rect(0, y, size.Width, RowHeight) : new Rect(0, 0, 0, 0)); Children[i].Visibility = room ? Visibility.Visible : Visibility.Hidden; } // a row that is cut in half says nothing
        Children[0].Visibility = !tight && size.Height >= HeadHeight + RowHeight ? Visibility.Visible : Visibility.Hidden; return size;
    }
}
