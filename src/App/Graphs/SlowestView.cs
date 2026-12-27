using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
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
        void Add(string head, string property, string sort, double width, bool number) => grid.Columns.Add(Tables.Column(head, property, width, number, sort, tip: property == nameof(Entry.Run)));
        Add("Took", nameof(Entry.Took), nameof(Entry.Milliseconds), 86, true); Add("Longer", nameof(Entry.Times), nameof(Entry.Milliseconds), 76, true); Add("At", nameof(Entry.At), nameof(Entry.Seconds), 88, true); Add("Limit", nameof(Entry.Limit), nameof(Entry.Limit), 84, false); Add("Run", nameof(Entry.Run), nameof(Entry.Run), 0, false);
        Tables.OnWidth(grid, wide => { grid.Columns[2].Visibility = wide < 450 ? Visibility.Collapsed : Visibility.Visible; grid.Columns[4].Visibility = wide < 370 ? Visibility.Collapsed : Visibility.Visible; }); // half of a number helps nobody; both are also in the details of the frame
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

static class Tables
{
    /// <summary>The row that something in a table belongs to, or null for the head and the empty space.</summary>
    public static DataGridRow? RowOf(object? o)
    {
        var d = o as DependencyObject; while (d is not null and not DataGridRow) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return d as DataGridRow;
    }

    /// <summary>
    /// Lets a table show or hide columns by its width. WPF can leave the column that takes the rest as narrow as it was, for example when the table was hidden
    /// before. So this looks after each layout whether the columns fill the table, and sets that column again when they do not.
    /// </summary>
    public static void OnWidth(DataGrid table, Action<double> fit)
    {
        table.SizeChanged += (_, e) => { if (e.WidthChanged) fit(table.ActualWidth); }; bool waiting = false; (double, double) tried = default;
        table.LayoutUpdated += delegate
        {
            if (waiting || Gap(table) == null) return; waiting = true;
            table.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => // before that WPF still works on the widths itself, and would undo this
            {
                waiting = false; if (Gap(table) is not var (rest, room, used) || (room, used) == tried) return; tried = (room, used); // once for each width, so that this can never go on forever
                DataGridLength width = rest.Width; rest.Width = new DataGridLength(rest.MinWidth); rest.Width = width; if (Gap(table) == null) tried = default;
            }));
        };
    }

    /// <summary>The column that takes the rest, when the columns do not fill the table or are wider than it, though they could be narrower. Null when all is well.</summary>
    static (DataGridColumn Star, double Room, double Used)? Gap(DataGrid table)
    {
        if (!table.IsVisible || table.Template?.FindName("DG_ScrollViewer", table) is not ScrollViewer { ViewportWidth: > 0 } view) return null;
        DataGridColumn[] seen = table.Columns.Where(c => c.Visibility == Visibility.Visible).ToArray(); if (seen.FirstOrDefault(c => c.Width.IsStar) is not { } rest) return null;
        double used = seen.Sum(c => c.ActualWidth); return Math.Abs(view.ViewportWidth - used) < 1 || used > view.ViewportWidth && rest.ActualWidth <= rest.MinWidth ? null : (rest, view.ViewportWidth, used);
    }

    static readonly DependencyProperty ByKeyboard = DependencyProperty.RegisterAttached("ByKeyboard", typeof(bool), typeof(Tables), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>For a table whose rows are choices: Tab goes to the table once and not to each cell, and the row with the keyboard has a frame.</summary>
    public static void Choices(DataGrid table)
    {
        KeyboardNavigation.SetTabNavigation(table, KeyboardNavigationMode.Once); table.PreviewKeyDown += delegate { table.SetValue(ByKeyboard, true); }; table.GotKeyboardFocus += delegate { if (InputManager.Current.MostRecentInputDevice is KeyboardDevice) table.SetValue(ByKeyboard, true); }; table.PreviewMouseDown += delegate { table.SetValue(ByKeyboard, false); };
        var row = new Style(typeof(DataGridRow), Look.Style("ChoiceRow")); var there = new MultiTrigger(); there.Conditions.Add(new Condition(ByKeyboard, true)); there.Conditions.Add(new Condition(UIElement.IsKeyboardFocusWithinProperty, true)); there.Setters.Add(new Setter(FrameworkElement.TagProperty, true)); row.Triggers.Add(there); table.RowStyle = row;
    }

    /// <summary>Explains a column when the mouse is over its head.</summary>
    public static T Hint<T>(T column, string text) where T : DataGridColumn
    {
        var style = new Style(typeof(DataGridColumnHeader), column.HeaderStyle ?? (Style)Application.Current.FindResource(typeof(DataGridColumnHeader))); style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, text)); column.HeaderStyle = style; return column;
    }

    /// <summary>Gives a table new rows. The order that the user chose stays, with its arrow.</summary>
    public static void Refill(DataGrid table, System.Collections.IEnumerable rows)
    {
        SortDescription[] sorted = table.Items.SortDescriptions.ToArray(); var arrows = table.Columns.Select(c => (Column: c, c.SortDirection)).Where(c => c.SortDirection != null).ToList(); table.ItemsSource = rows;
        foreach (SortDescription s in sorted) table.Items.SortDescriptions.Add(s); foreach ((DataGridColumn c, ListSortDirection? d) in arrows) c.SortDirection = d;
    }

    /// <summary>A column of a table. Numbers stand on the right, with digits of the same width, so they can be compared at a glance.</summary>
    public static DataGridTextColumn Column(string head, string property, double width = 0, bool number = false, string? sort = null, string? format = null, bool first = false, bool tip = false, string? tipOf = null)
    {
        var style = new Style(typeof(TextBlock)); style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(first ? 20 : 12, 0, 12, 0))); style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        if (number) { style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right)); style.Setters.Add(new Setter(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular)); }
        if (tip) style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(tipOf ?? property))); // for names that can be cut off
        var binding = new Binding(property); if (format != null) { binding.StringFormat = format; binding.ConverterCulture = Numbers.Invariant; }
        var c = new DataGridTextColumn { Header = head, Binding = binding, ElementStyle = style }; c.Width = width > 0 ? width : new DataGridLength(1, DataGridLengthUnitType.Star); c.MinWidth = width > 0 ? width : 80; /* without it a table that gets narrow shrinks its columns, and never makes them wide again */ if (sort != null) c.SortMemberPath = sort; if (number) c.HeaderStyle = Look.Style("NumberHeader"); else if (first) c.HeaderStyle = Look.Style("FirstHeader");
        return c;
    }
}
