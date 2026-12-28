using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>Where a test before and after a change stands: what is measured, what is next, and what the user does between them.</summary>
sealed class TurnSteps : StackPanel
{
    public void Show(Turns t, AppModel model)
    {
        Children.Clear(); TestKind test = t.Options.Dust2 ? TestKind.Dust2 : TestKind.Demo;
        for (int i = 0; i < t.Steps; i++)
        {
            string label = i % 2 == 1 ? t.After : t.Before; bool done = i < t.Done, next = i == t.Done; double[] fps = done && t.Rounds == 1 ? model.SetOf(test, label)?.Runs.Select(r => r.Row.Number("AvgFps")).OfType<double>().ToArray() ?? new double[0] : new double[0];
            var row = new Grid { Height = 34 }; foreach (GridLength w in new[] { new GridLength(28), new GridLength(1, GridUnitType.Star), GridLength.Auto }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            var ring = new Ellipse { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, Stroke = Look.Brush(next ? "Rim" : done ? "Muted" : "Edge"), StrokeThickness = next ? 2 : 1.5, Fill = done ? Look.Brush("Muted") : null }; row.Children.Add(ring);
            var name = new TextBlock { Text = label, FontWeight = next ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 15, Foreground = Look.Brush(next ? "Ink" : "Muted"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; Grid.SetColumn(name, 1); row.Children.Add(name);
            string says = done ? fps.Length > 0 ? $"{Numbers.Show(fps.Average(), "N0")} FPS" : "measured" : next ? "next" : ""; var state = new TextBlock { Text = says, FontSize = 14, Foreground = Look.Brush(next ? "Rim" : "Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }; Grid.SetColumn(state, 2); row.Children.Add(state);
            AutomationProperties.SetName(row, $"Step {i + 1} of {t.Steps}: {label}{(says.Length > 0 ? ", " + says : "")}"); Children.Add(row);
        }
    }
}
