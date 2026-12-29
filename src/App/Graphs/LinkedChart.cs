using System;
using System.Collections.Generic;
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
/// A graph that shows something else than frames over the time of the runs, such as a sensor or what happened in a demo. It shows the same part as the
/// graphs of the frames, the same moment and the same measured part, and the mouse does the same in it: the wheel zooms, dragging moves, Shift and
/// dragging zooms into a part, Ctrl and dragging measures one, a double click shows everything.
/// </summary>
abstract class LinkedChart : Chart
{
    protected readonly GraphState State; readonly Border measured; readonly Rectangle selection; readonly TextBlock none;
    Point? pressed; double pressedFrom, pressedTo; bool selecting, measuring, moved, byKey; Point mouse; int lastZoom = Environment.TickCount - 1000;

    protected LinkedChart(GraphState state, Thickness? inset = null) : base(inset)
    {
        State = state; Cursor = Cursors.Cross; Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.###") + " s", MinimumTickSpacing = 60 };
        measured = TimeChart.MeasuredBand(); Over.Children.Insert(0, measured);
        selection = new Rectangle { Fill = new SolidColorBrush(Look.Color("Ink")) { Opacity = 0.10 }, Stroke = Look.Brush("Muted"), StrokeThickness = 1, Visibility = Visibility.Collapsed }; Over.Children.Add(selection);
        none = new TextBlock { Style = Look.Style("EmptyText"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Inset.Left, 0, Inset.Right, Inset.Bottom), IsHitTestVisible = false, Visibility = Visibility.Collapsed }; Children.Add(none);
        MouseWheel += Wheel; MouseLeftButtonDown += Down; MouseMove += Moved; MouseLeftButtonUp += Up; MouseLeave += delegate { if (pressed == null && !byKey) State.Point(null); }; LostKeyboardFocus += delegate { if (!IsMouseOver) State.Point(null); }; LostMouseCapture += delegate { Release(); }; KeyDown += Pressed; SizeChanged += delegate { Follow(); };
        Loaded += delegate { State.RunsChanged += Fill; State.ViewChanged += OnView; State.CursorChanged += Follow; State.SelectionChanged += PlaceBand; State.HighlightChanged += Fade; Fill(); };
        Unloaded += delegate { State.RunsChanged -= Fill; State.ViewChanged -= OnView; State.CursorChanged -= Follow; State.SelectionChanged -= PlaceBand; State.HighlightChanged -= Fade; Forget(); }; // a page that is not shown keeps nothing
    }

    /// <summary>The runs are others. Reads what belongs to them and draws it.</summary>
    protected abstract void Fill();
    /// <summary>Lets go of everything that was read.</summary>
    protected abstract void Forget();
    /// <summary>A run stands out, or none does any more.</summary>
    protected virtual void Fade() { }
    /// <summary>Whether there is anything to point at.</summary>
    protected abstract bool HasData { get; }
    /// <summary>The lowest and the highest value of the axis at the left, for the part of the time that is shown.</summary>
    protected abstract (double Bottom, double Top) Heights();
    /// <summary>What the tooltip says about a moment. Nothing when there is nothing to say: then only the line is shown.</summary>
    protected abstract (string Head, IReadOnlyList<TipRow> Rows)? TipAt(double second);

    /// <summary>What the graph says instead of drawing, or nothing.</summary>
    protected void Say(string text) { none.Text = text; none.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
    internal string Said => none.Visibility == Visibility.Visible ? none.Text : "";
    internal bool ShowsMeasured => measured.Visibility == Visibility.Visible;
    /// <summary>How many seconds one pixel covers.</summary>
    protected double Pixel => (State.To - State.From) / Area.Width;

    protected sealed override void Prepare() { (double bottom, double top) = Heights(); SetAxes(State.From, State.To, bottom, top); PlaceBand(); }

    void OnView() { Redraw(); Follow(); }
    void PlaceBand() => TimeChart.PlaceBand(measured, State.Selection, State.From, State.To, Area);

    /// <summary>The line at the moment that any of the graphs points to, and what this one knows about it.</summary>
    protected void Follow()
    {
        if (State.Cursor is not double at || at < State.From || at > State.To || !HasData) { HideGuide(); return; }
        ShowGuide(PixelX(at)); if (pressed != null || (byKey ? !IsKeyboardFocused : !IsMouseOver)) return;
        Point p = !byKey ? Mouse.GetPosition(this) : new Point(PixelX(at), Area.Top + Area.Height / 2);
        if (TipAt(at) is var (head, rows)) ShowTip(p, head, rows);
    }

    // ---------- mouse and keyboard ----------

    void Wheel(object sender, MouseWheelEventArgs e)
    {
        double factor = Math.Pow(0.8, e.Delta / 120.0); bool same = unchecked(Environment.TickCount - lastZoom) < 300; // the turn of the wheel that has zoomed out still goes on
        if (State.ShowsAll && factor > 1) { if (same) { lastZoom = Environment.TickCount; e.Handled = true; } return; } // there is nothing more to see, so the wheel moves the page
        lastZoom = Environment.TickCount; e.Handled = true; State.Zoom(ValueX(Math.Max(Area.Left, Math.Min(Area.Right, e.GetPosition(this).X))), factor);
    }

    void Down(object sender, MouseButtonEventArgs e)
    {
        Focus(); e.Handled = true; byKey = false; if (e.ClickCount == 2) { Release(); State.ShowAll(); return; }
        pressed = e.GetPosition(this); pressedFrom = State.From; pressedTo = State.To; moved = false; selecting = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); measuring = !selecting && Keyboard.Modifiers.HasFlag(ModifierKeys.Control); CaptureMouse();
    }

    void Moved(object sender, MouseEventArgs e)
    {
        Point p = e.GetPosition(this), now = e.GetPosition(null); if (now == mouse && byKey) return; // WPF also says this when something else has moved under the mouse
        mouse = now; byKey = false;
        if (pressed is not Point from) { double? at = p.X < Area.Left || p.X > Area.Right ? null : ValueX(p.X); if (at == State.Cursor) Follow(); else State.Point(at); return; }
        if (!moved && Math.Abs(p.X - from.X) < 4 && Math.Abs(p.Y - from.Y) < 4) return;
        moved = true; HideGuide(); double Inside(double x) => ValueX(Math.Max(Area.Left, Math.Min(Area.Right, x)));
        if (selecting) { double a = Math.Max(Area.Left, Math.Min(from.X, p.X)), b = Math.Min(Area.Right, Math.Max(from.X, p.X)); selection.Width = Math.Max(1, b - a); selection.Height = Area.Height; Canvas.SetLeft(selection, a); Canvas.SetTop(selection, Area.Top); selection.Visibility = Visibility.Visible; }
        else if (measuring) State.Select(Inside(from.X), Inside(p.X));
        else { Cursor = Cursors.ScrollWE; State.MoveFrom(pressedFrom, pressedTo, (from.X - p.X) / Area.Width * (pressedTo - pressedFrom)); }
    }

    void Up(object sender, MouseButtonEventArgs e)
    {
        if (pressed is not Point from) return;
        Point p = e.GetPosition(this); bool zoom = selecting && Math.Abs(p.X - from.X) >= 6; Release();
        if (zoom) { double a = ValueX(Math.Min(from.X, p.X)), b = ValueX(Math.Max(from.X, p.X)); State.SetView(Math.Max(State.From, a), Math.Min(State.To, b)); }
    }

    void Release() { pressed = null; selecting = measuring = false; selection.Visibility = Visibility.Collapsed; Cursor = Cursors.Cross; if (IsMouseCaptured) ReleaseMouseCapture(); }

    void Pressed(object sender, KeyEventArgs e)
    {
        double wide = State.To - State.From, middle = State.Cursor is double c && c >= State.From && c <= State.To ? c : (State.From + State.To) / 2; bool before = byKey; byKey = true; e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) State.Move(-wide / 4); else State.Point(Math.Max(State.From, middle - wide / 100)); break;
            case Key.Right: if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) State.Move(wide / 4); else State.Point(Math.Min(State.To, middle + wide / 100)); break;
            case Key.Add: case Key.OemPlus: State.Zoom(middle, 0.7); break;
            case Key.Subtract: case Key.OemMinus: State.Zoom(middle, 1 / 0.7); break;
            case Key.Home: State.ShowAll(); break;
            default: e.Handled = false; byKey = before; break;
        }
    }

    protected const string Keys = "Arrow keys move through the time, with Shift they move the graph. Plus and minus zoom, Home shows everything.";
}
