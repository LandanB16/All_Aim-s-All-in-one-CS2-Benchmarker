using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>The longest frames of all shown runs. A click goes there in every time graph.</summary>
sealed class SlowestView : UserControl
{
    const int Most = 100;
    public sealed record Entry(PickedFrame Frame, Brush Key, string Run, string At, string Took, string Times, string Limit, double Milliseconds, double Seconds);
    readonly GraphState state; readonly DataGrid grid = new() { BorderThickness = default, Background = Brushes.Transparent, HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 28 }; readonly TextBlock none = new() { Style = Look.Style("EmptyText"), VerticalAlignment = VerticalAlignment.Center }; bool filling;

    public SlowestView(GraphState state)
    {
        this.state = state; var both = new Grid(); both.Children.Add(grid); both.Children.Add(none); Content = both; System.Windows.Automation.AutomationProperties.SetName(grid, PanelText.Title(PanelKind.Slowest));
        var key = new FrameworkElementFactory(typeof(Border)); key.SetValue(WidthProperty, 9.0); key.SetValue(HeightProperty, 9.0); key.SetValue(Border.CornerRadiusProperty, new CornerRadius(4.5)); key.SetBinding(Border.BackgroundProperty, new Binding(nameof(Entry.Key))); grid.Columns.Add(new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = key }, Width = 26 });
        void Add(string head, string property, string sort, double width, bool number) => grid.Columns.Add(Tables.Column(head, property, width, number, sort));
        Add("Took", nameof(Entry.Took), nameof(Entry.Milliseconds), 86, true); Add("Longer", nameof(Entry.Times), nameof(Entry.Milliseconds), 76, true); Add("At", nameof(Entry.At), nameof(Entry.Seconds), 88, true); Add("Limit", nameof(Entry.Limit), nameof(Entry.Limit), 84, false); Add("Run", nameof(Entry.Run), nameof(Entry.Run), 0, false);
        grid.RequestBringIntoView += (_, e) => e.Handled = true; // the list may scroll itself, but not the whole page
        grid.SelectionChanged += delegate { if (!filling && grid.SelectedItem is Entry e) state.GoTo(e.Frame); };
        void Again() { if (grid.SelectedItem is Entry e) state.GoTo(e.Frame); } // the row is already chosen, but the graphs show something else by now
        grid.PreviewMouseLeftButtonUp += (_, e) => { for (var o = e.OriginalSource as DependencyObject; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : null) if (o is DataGridRow) { Again(); return; } }; grid.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Again(); } };
        Loaded += delegate { state.RunsChanged += Fill; state.LimitsChosen += Fill; state.PickedChanged += Mark; Fill(); }; Unloaded += delegate { state.RunsChanged -= Fill; state.LimitsChosen -= Fill; state.PickedChanged -= Mark; filling = true; grid.ItemsSource = null; filling = false; };
    }

    void Fill()
    {
        filling = true;
        List<Entry> all = state.Runs.SelectMany(r => r.Data.Stutters(state.StutterMs, Most).Select(i => (Run: r, Details: r.Data.Details(i)))).OrderByDescending(e => e.Details.FrameMs).Take(Most).Select(e =>
            new Entry(new PickedFrame(e.Run, e.Details.Index), Look.Frozen(e.Run.Color), e.Run.Name, Units.Seconds(e.Details.Seconds), Units.Ms(e.Details.FrameMs), $"{Numbers.Show(e.Details.Times, "0.0")}x", e.Details.Limit switch { FrameLimit.Cpu => "CPU", FrameLimit.Gpu => "GPU", FrameLimit.Waiting => "Waiting", _ => "-" }, e.Details.FrameMs, e.Details.Seconds)).ToList();
        grid.ItemsSource = all; grid.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; none.Visibility = all.Count > 0 ? Visibility.Collapsed : Visibility.Visible; none.Text = state.Runs.Count == 0 ? "" : $"No frame took longer than {Numbers.Write(state.StutterMs)} ms.";
        filling = false; Mark();
    }

    void Mark()
    {
        filling = true; Entry? e = (grid.ItemsSource as IEnumerable<Entry>)?.FirstOrDefault(x => state.Picked != null && x.Frame.Run.Data == state.Picked.Run.Data && x.Frame.Index == state.Picked.Index);
        grid.SelectedItem = e; if (e != null) grid.ScrollIntoView(e); filling = false;
    }
}

/// <summary>As many digits as somebody can use: more for small numbers, fewer for large ones.</summary>
sealed class Compact : IValueConverter
{
    public static readonly Compact Instance = new();
    public object Convert(object? value, Type target, object? parameter, System.Globalization.CultureInfo culture) => value is double v ? Numbers.ShowValue(v, "") : "";
    public object ConvertBack(object? value, Type target, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

static class Tables
{
    /// <summary>A column of a table. Numbers stand on the right, with digits of the same width, so they can be compared at a glance.</summary>
    public static DataGridTextColumn Column(string head, string property, double width = 0, bool number = false, string? sort = null, string? format = null, bool compact = false, bool first = false, bool tip = false)
    {
        var style = new Style(typeof(TextBlock)); style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(first ? 20 : 12, 0, 12, 0))); style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        if (number) { style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right)); style.Setters.Add(new Setter(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular)); }
        if (tip) style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(property))); // for names that can be cut off
        var binding = new Binding(property); if (compact) binding.Converter = Compact.Instance; if (format != null) { binding.StringFormat = format; binding.ConverterCulture = Numbers.Invariant; }
        var c = new DataGridTextColumn { Header = head, Binding = binding, ElementStyle = style }; c.Width = width > 0 ? width : new DataGridLength(1, DataGridLengthUnitType.Star); if (width <= 0) c.MinWidth = 80; if (sort != null) c.SortMemberPath = sort; if (number) c.HeaderStyle = Look.Style("NumberHeader"); else if (first) c.HeaderStyle = Look.Style("FirstHeader");
        return c;
    }
}
