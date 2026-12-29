using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cursors = System.Windows.Input.Cursors;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Cs2Benchmark.App.Graphs;

/// <summary>
/// The frame time of the whole run in a strip, with a frame around the part that the time graphs show. Dragging the frame moves the part, pulling its edges
/// changes it, and dragging anywhere else chooses a new one. So nobody gets lost after zooming in.
/// </summary>
sealed class Overview : Chart
{
    const double Edge = 6; // pixels beside an edge of the frame that still take it
    internal const double Full = 68, Low = 48;
    enum Hold { None, Move, Left, Right, New }
    readonly GraphState state; readonly List<(RunLine Line, ShownRun Run)> lines = new(); readonly Rectangle before, after; readonly Border window, measured;
    Hold hold; Point pressed; double pressedFrom, pressedTo, anchor; bool moved; int lastZoom = Environment.TickCount - 1000;

    public Overview(GraphState state) : base(new Thickness(Normal.Left, 6, Normal.Right, 22))
    {
        this.state = state; Height = Full; Cursor = Cursors.Cross; // low, because it takes room from the graphs below it
        Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.###") + " s", MinimumTickSpacing = 60 };
        Plot.Axes.Left.TickLabelStyle.IsVisible = false; Plot.Grid.IsVisible = false; // it shows where something happened, not how much
        Brush Veil() => new SolidColorBrush(Look.Color("Card")) { Opacity = 0.64 };
        before = new Rectangle { Fill = Veil(), Visibility = Visibility.Collapsed }; after = new Rectangle { Fill = Veil(), Visibility = Visibility.Collapsed };
        window = new Border { BorderBrush = Look.Brush("Muted"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Look.Color("Ink")) { Opacity = 0.05 }, Visibility = Visibility.Collapsed };
        measured = TimeChart.MeasuredBand(); foreach (UIElement e in new UIElement[] { window, after, before, measured }) Over.Children.Insert(0, e);
        ToolTip = new TextBlock { Text = "The whole run. Drag to choose the part that the graphs show. Drag the frame to move that part, and pull its edges to change it. A double-click shows everything.", TextWrapping = TextWrapping.Wrap, MaxWidth = 360 }; ToolTipService.SetInitialShowDelay(this, 900);
        MouseWheel += Wheel; MouseLeftButtonDown += Down; MouseMove += Moved; MouseLeftButtonUp += Up; LostMouseCapture += delegate { Release(); }; KeyDown += Pressed;
        Loaded += delegate { state.RunsChanged += Rebuild; state.ViewChanged += Place; state.SelectionChanged += Place; state.HighlightChanged += Fade; Rebuild(); };
        Unloaded += delegate { state.RunsChanged -= Rebuild; state.ViewChanged -= Place; state.SelectionChanged -= Place; state.HighlightChanged -= Fade; Plot.Clear(); lines.Clear(); }; // a page that is not shown keeps no recordings
    }

    /// <summary>
    /// In a window that is not high the strip is lower and has no times below it, so that more of the first graph can be seen. The run itself is drawn nearly as
    /// high as before, and the graphs below say the times.
    /// </summary>
    internal bool Slim
    {
        get => Height < Full;
        set { if (value == Slim) return; Height = value ? Low : Full; Plot.Axes.Bottom.TickLabelStyle.IsVisible = !value; SetInset(new Thickness(Normal.Left, 6, Normal.Right, value ? 6 : 22)); Redraw(); }
    }

    void Rebuild()
    {
        Plot.Clear(); lines.Clear();
        foreach (ShownRun r in state.Runs) lines.Add((new RunLine(r.Data.Seconds, r.Data.FrameMs, r.Color, (byte)(state.Runs.Count > 1 ? 22 : 56)) { Of = r.Data, Pale = state.IsPale(r) }, r));
        Plot.PlottableList.AddRange(lines.Select(l => l.Line));
        Describe("Overview", $"The whole run of {Units.Seconds(state.Length)}. The graphs show {Units.Seconds(state.From)} to {Units.Seconds(state.To)}. Left and right move that part, plus and minus zoom, Home shows everything.");
        Redraw(); Place();
    }

    void Fade() { foreach (var l in lines) l.Line.Pale = state.IsPale(l.Run); Redraw(); }

    /// <summary>A single long frame would press everything else flat, so the height ends at six times the usual frame. Longer ones reach the top, and that says enough.</summary>
    protected override void Prepare()
    {
        double top = 0; int columns = Math.Max(1, (int)Area.Width);
        foreach ((RunLine line, ShownRun run) in lines) { double most = 0; foreach (double v in line.Columns(0, state.Length, columns).High) if (v > most) most = v; top = Math.Max(top, Math.Min(most, 6 * run.Data.Median)); }
        SetAxes(0, state.Length, 0, top > 0 ? top * 1.05 : 1); Place();
    }

    // ---------- the frame ----------

    /// <summary>Where the frame is drawn, in pixels of this graph. Nothing when the whole run is shown: then there is no frame.</summary>
    internal (double Left, double Right)? Frame => window.Visibility == Visibility.Visible ? (Canvas.GetLeft(window), Canvas.GetLeft(window) + window.Width) : null;
    internal bool ShowsMeasured => measured.Visibility == Visibility.Visible;

    void Place()
    {
        if (ActualWidth < 1) return;
        Rect a = Area; bool all = state.ShowsAll || state.Runs.Count == 0; before.Visibility = after.Visibility = window.Visibility = all ? Visibility.Collapsed : Visibility.Visible;
        TimeChart.PlaceBand(measured, state.Runs.Count > 0 ? state.Selection : null, 0, state.Length, a); if (all) return;
        double left = Math.Max(a.Left, Math.Min(a.Right, PixelX(state.From))), right = Math.Max(left, Math.Min(a.Right, PixelX(state.To)));
        void Put(FrameworkElement e, double from, double to) { e.Width = Math.Max(0, to - from); e.Height = a.Height; Canvas.SetLeft(e, from); Canvas.SetTop(e, a.Top); }
        Put(before, a.Left, left); Put(after, right, a.Right); Put(window, left, Math.Max(left + 2, right)); // a part of a few frames is still a frame that can be seen
    }

    Hold Under(Point p)
    {
        if (state.ShowsAll || state.Runs.Count == 0) return Hold.New;
        double left = PixelX(state.From), right = PixelX(state.To);
        if (right - left < 3 * Edge) return p.X >= left - Edge && p.X <= right + Edge ? Hold.Move : Hold.New; // too narrow to tell its edges apart
        return Math.Abs(p.X - left) <= Edge ? Hold.Left : Math.Abs(p.X - right) <= Edge ? Hold.Right : p.X > left && p.X < right ? Hold.Move : Hold.New;
    }

    double TimeAt(Point p) => ValueX(Math.Max(Area.Left, Math.Min(Area.Right, p.X)));

    // ---------- mouse and keyboard ----------

    void Down(object sender, MouseButtonEventArgs e)
    {
        Focus(); e.Handled = true; if (e.ClickCount == 2) { Release(); state.ShowAll(); return; }
        if (state.Runs.Count == 0) return;
        pressed = e.GetPosition(this); hold = Under(pressed); pressedFrom = state.From; pressedTo = state.To; anchor = TimeAt(pressed); moved = false; CaptureMouse();
    }

    void Moved(object sender, MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (hold == Hold.None) { Cursor = Under(p) switch { Hold.Left or Hold.Right => Cursors.SizeWE, Hold.Move => Cursors.ScrollWE, _ => Cursors.Cross }; return; }
        if (!moved && Math.Abs(p.X - pressed.X) < 4) return;
        moved = true; double at = TimeAt(p);
        switch (hold)
        {
            case Hold.Move: state.MoveFrom(pressedFrom, pressedTo, ValueX(p.X) - ValueX(pressed.X)); break;
            case Hold.Left: state.SetView(Math.Min(at, pressedTo - GraphState.Shortest), pressedTo); break;
            case Hold.Right: state.SetView(pressedFrom, Math.Max(at, pressedFrom + GraphState.Shortest)); break;
            default: state.SetView(Math.Min(anchor, at), Math.Max(anchor, at)); break;
        }
    }

    /// <summary>A click beside the frame brings the frame there.</summary>
    void Up(object sender, MouseButtonEventArgs e)
    {
        if (hold == Hold.None) return;
        bool click = !moved && hold == Hold.New && !state.ShowsAll; double at = TimeAt(e.GetPosition(this)), wide = state.To - state.From; Release();
        if (click) state.SetView(at - wide / 2, at + wide / 2);
    }

    void Release() { hold = Hold.None; Cursor = Cursors.Cross; if (IsMouseCaptured) ReleaseMouseCapture(); }

    void Wheel(object sender, MouseWheelEventArgs e)
    {
        double factor = Math.Pow(0.8, e.Delta / 120.0); bool same = unchecked(Environment.TickCount - lastZoom) < 300; // the turn of the wheel that has zoomed out still goes on
        if (state.ShowsAll && factor > 1) { if (same) { lastZoom = Environment.TickCount; e.Handled = true; } return; } // there is nothing more to see, so the wheel moves the page
        lastZoom = Environment.TickCount; e.Handled = true; state.Zoom(TimeAt(e.GetPosition(this)), factor);
    }

    void Pressed(object sender, KeyEventArgs e)
    {
        double wide = state.To - state.From, middle = (state.From + state.To) / 2; e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: state.Move(-wide / 4); break;
            case Key.Right: state.Move(wide / 4); break;
            case Key.Add: case Key.OemPlus: state.Zoom(middle, 0.7); break;
            case Key.Subtract: case Key.OemMinus: state.Zoom(middle, 1 / 0.7); break;
            case Key.Home: state.ShowAll(); break;
            default: e.Handled = false; return;
        }
        Tell($"{Units.Seconds(state.From)} to {Units.Seconds(state.To)}");
    }
}
