using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>Average, 1% low and 0.1% low of each set as bars. A click on a set opens its runs.</summary>
sealed class AveragesView : UserControl
{
    /// <summary>The three numbers have the color of their set in three steps. The same steps in gray are the key.</summary>
    internal static readonly (string Column, string Name, double Shade)[] Bars = { ("AvgFps", "Average", 0.45), ("Low1", "1% low", 0), ("Low01", "0.1% low", -0.2) };
    readonly ItemsControl list = new() { Padding = new Thickness(4, 2, 10, 6), Focusable = false }; readonly StackPanel legend = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 6) };

    /// <summary>The user chose this set.</summary>
    public event Action<RunSet>? Chosen;

    public AveragesView()
    {
        foreach (var b in Bars)
        {
            legend.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = Look.Frozen(Look.Shade(Look.Color("Muted"), b.Shade)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            legend.Children.Add(new TextBlock { Text = b.Name, Style = Look.Style("Caption"), Margin = new Thickness(0, 0, 16, 0) });
        }
        var all = new DockPanel(); DockPanel.SetDock(legend, Dock.Top); all.Children.Add(legend); all.Children.Add(list); Content = all;
        // Only the rows that can be seen are made, so a long history opens as fast as a short one.
        var rows = new FrameworkElementFactory(typeof(ItemsPresenter)); rows.SetValue(MarginProperty, list.Padding); var scroll = new FrameworkElementFactory(typeof(ScrollViewer)); scroll.SetValue(ScrollViewer.CanContentScrollProperty, true); scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto); scroll.SetValue(FocusableProperty, false); scroll.AppendChild(rows);
        list.Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll }; list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel))); VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        list.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(Place)) };
    }

    public void Show(IReadOnlyList<RunSet> sets, Func<RunSet, Color> colorOf)
    {
        double most = 1; foreach (RunSet s in sets) foreach (var b in Bars) most = Math.Max(most, ResultFile.Average(s.Runs.Select(r => r.Row), b.Column) ?? 0);
        legend.Visibility = sets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        list.ItemsSource = sets.Select(s => new Lazy<Button>(() => Row(s, most, colorOf(s)))).ToList();
    }

    /// <summary>The place of a row in the list. The row itself is made when it comes into view.</summary>
    sealed class Place : ContentControl { public Place() { Focusable = false; DataContextChanged += delegate { Content = (DataContext as Lazy<Button>)?.Value; }; } }

    Button Row(RunSet set, double most, Color color)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var head = new StackPanel { Orientation = Orientation.Horizontal }; head.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Look.Frozen(color), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = set.Label, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 158, ToolTip = set.Label }); name.Children.Add(head); name.Children.Add(new TextBlock { Text = $"{set.Runs.Count} {(set.Runs.Count == 1 ? "run" : "runs")}", Style = Look.Style("Caption") }); grid.Children.Add(name);
        var bars = new StackPanel(); Grid.SetColumn(bars, 1); var tip = new List<string>();
        foreach (var b in Bars)
        {
            double? value = ResultFile.Average(set.Runs.Select(r => r.Row), b.Column); List<double> single = set.Runs.Select(r => r.Row.Number(b.Column)).Where(v => v != null).Select(v => v!.Value).ToList();
            var line = new Grid { Height = 18 }; double share = (value ?? 0) / most; line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, share), GridUnitType.Star) }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 52 }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - share), GridUnitType.Star) });
            line.Children.Add(new Border { Height = 10, Background = Look.Frozen(Look.Shade(color, b.Shade)), CornerRadius = new CornerRadius(0, 3, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            var text = new TextBlock { Text = value is double v ? Numbers.Show(v, "#,0") : "-", FontSize = 12.5, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular); Grid.SetColumn(text, 1); line.Children.Add(text); bars.Children.Add(line);
            if (single.Count > 0) tip.Add($"{b.Name}: {Numbers.Show(value!.Value, "0.0")} FPS, single runs {Numbers.Show(single.Min(), "0.0")} to {Numbers.Show(single.Max(), "0.0")}");
        }
        grid.Children.Add(bars);
        var button = new Button { Style = Look.Style("RowButton"), Content = grid, ToolTip = string.Join("\n", tip) }; AutomationProperties.SetName(button, $"{set.Label}. {string.Join(". ", tip)}"); button.Click += delegate { Chosen?.Invoke(set); };
        return button;
    }
}
