using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>
/// The numbers of each run for the part that is marked to be measured, or else for the part that the time graphs show. They are calculated from the frames of
/// that part, so zooming into a fight says how that fight went. The tiles above are something else: the saved averages of all runs of a set.
/// </summary>
sealed class PartView : Border
{
    internal static readonly string[] Heads = { "Average", "1% low", "0.1% low", "Usual frame", "Longest frame", "Stutters" };
    readonly GraphState state; readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; readonly Button zoom, clear; readonly DockPanel head; bool slim; readonly Grid table = new() { Margin = new Thickness(0, 4, 4, 0) };
    /// <summary>The numbers follow when the graphs rest. Sorting every frame of the part for each pixel that they move would hold them up.</summary>
    readonly DispatcherTimer later = new() { Interval = TimeSpan.FromMilliseconds(140) };

    public PartView(GraphState state)
    {
        this.state = state; Style = Look.Style("Card"); CornerRadius = new CornerRadius(8); Padding = Around(false); AutomationProperties.SetName(this, "Numbers of the part");
        zoom = new Button { Content = "Zoom to it", Height = 28, Padding = new Thickness(10, 0, 10, 0), FontSize = 12.5, Margin = new Thickness(8, 0, 2, 0), ToolTip = "Show the measured part in every graph over time" }; zoom.Click += delegate { state.ShowSelection(); };
        clear = new Button { Style = Look.Style("IconButton"), Content = new System.Windows.Shapes.Path { Style = Look.Style("Icon"), Data = Look.Icon("Close"), LayoutTransform = new ScaleTransform(0.8, 0.8) }, ToolTip = "Stop measuring (Esc)" }; AutomationProperties.SetName(clear, "Stop measuring"); clear.Click += delegate { state.Select(null, null); };
        head = new DockPanel { Height = 32 }; DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(zoom, Dock.Right); head.Children.Add(clear); head.Children.Add(zoom); head.Children.Add(title);
        var all = new StackPanel(); all.Children.Add(head); all.Children.Add(table); Child = all;
        table.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 90 }); foreach (string _ in Heads) table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 86 });
        later.Tick += delegate { later.Stop(); Update(); };
        Loaded += delegate { state.RunsChanged += Update; state.LimitsChanged += Later; state.PartChanged += Later; Update(); }; Unloaded += delegate { state.RunsChanged -= Update; state.LimitsChanged -= Later; state.PartChanged -= Later; later.Stop(); table.Children.Clear(); };
        MouseLeave += delegate { state.Highlight(null); };
    }

    static Thickness Around(bool slim) => slim ? new Thickness(14, 2, 8, 6) : new Thickness(14, 6, 8, 10);

    /// <summary>In a window that is not high the card has less air around its rows, so that more of the first graph can be seen. It says the same.</summary>
    internal bool Slim
    {
        get => slim;
        set { if (value == slim) return; slim = value; Padding = Around(slim); head.Height = slim ? 28 : 32; zoom.Height = slim ? 24 : 28; if (IsLoaded) Update(); }
    }

    void Later() { ShowTitle(); later.Stop(); later.Start(); } // which part it is can be said at once

    /// <summary>The numbers as they are shown, a row for each run. For the checks.</summary>
    internal List<string[]> Rows { get; } = new();
    internal string Title => title.Text;
    internal bool CanStop => clear.Visibility == Visibility.Visible;

    void ShowTitle()
    {
        (double from, double to) = state.Part; string part = $"{Units.Seconds(from)} to {Units.Seconds(to)} ({Units.Seconds(to - from)})";
        title.Text = state.Selection != null ? $"Measured part: {part}" : state.ShowsAll ? "Whole run" : $"Shown part: {part}";
        zoom.Visibility = clear.Visibility = state.Selection != null ? Visibility.Visible : Visibility.Hidden; // hidden and not gone, so nothing below jumps
    }

    void Update()
    {
        later.Stop(); ShowTitle(); table.Children.Clear(); table.RowDefinitions.Clear(); Rows.Clear(); Visibility = state.Runs.Count > 0 ? Visibility.Visible : Visibility.Collapsed; if (state.Runs.Count == 0) return;
        void Put(UIElement e, int row, int column) { Grid.SetRow(e, row); Grid.SetColumn(e, column); table.Children.Add(e); }
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < Heads.Length; i++) Put(new TextBlock { Text = Heads[i], Style = Look.Style("Caption"), TextAlignment = TextAlignment.Right, Margin = new Thickness(14, 0, 0, 2) }, 0, i + 1);
        (double from, double to) = state.Part; double? first = null; int row = 1;
        foreach (ShownRun r in state.Runs)
        {
            PartStats s = r.Data.Part(from, to, state.StutterMs); table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string change = first is double f && f > 0 && !double.IsNaN(s.AvgFps) ? Numbers.ShowPercent(100 * (s.AvgFps - f) / f) : ""; if (row == 1 && !double.IsNaN(s.AvgFps)) first = s.AvgFps;
            string[] values = { Units.Fps(s.AvgFps), Units.Fps(s.Low1), Units.Fps(s.Low01), Units.Ms(s.MedianMs), Units.Ms(s.LongestMs), s.Frames > 0 ? Numbers.Show(s.Stutters, "#,0") : "-" }; Rows.Add(values);
            var name = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, ToolTip = $"{r.Name}: {Numbers.Show(s.Frames, "#,0")} frames in {Units.Seconds(s.Seconds)}" }; name.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Look.Frozen(r.Color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            name.Children.Add(new TextBlock { Text = r.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }); RunData data = r.Data; name.MouseEnter += delegate { state.Highlight(data); }; name.MouseLeave += delegate { state.Highlight(null); }; Put(name, row, 0);
            for (int i = 0; i < values.Length; i++)
            {
                var value = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Look.Brush("Ink"), TextAlignment = TextAlignment.Right, Margin = new Thickness(14, slim ? 1 : 3, 0, slim ? 1 : 3) }; Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
                if (i == 0 && change.Length > 0) { value.Inlines.Add(new Run(change + "  ") { FontWeight = FontWeights.Normal, FontSize = 12, Foreground = Look.Brush("Muted") }); value.ToolTip = $"{change} against {state.Runs[0].Name} in the same part"; } // only said, not judged: one part of one run proves nothing
                value.Inlines.Add(values[i]); Put(value, row, i + 1);
            }
            row++;
        }
        AutomationProperties.SetHelpText(this, $"{title.Text}. " + string.Join(". ", state.Runs.Select((r, i) => $"{r.Name}: " + string.Join(", ", Rows[i].Select((v, k) => $"{Heads[k]} {v}")))));
    }
}
