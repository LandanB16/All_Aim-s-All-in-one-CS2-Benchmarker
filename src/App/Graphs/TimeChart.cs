using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Line = System.Windows.Shapes.Line;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Cs2Benchmark.App.Graphs;

/// <summary>
/// The line of one run. Far away it shows the average of each column of pixels in a band from the shortest to the longest frame, so a stutter is never lost
/// between two pixels. Close up it shows every single frame.
/// </summary>
sealed class RunLine : IPlottable
{
    readonly double[] x, y; readonly SKColor color; readonly byte band; readonly bool dashed;
    /// <param name="band">How strong the band is, 0 for none. Several bands over each other have to be light, or their colors turn to mud.</param>
    public RunLine(double[] x, double[] y, Color color, byte band, bool dashed = false) { this.x = x; this.y = y; this.color = color.ToSKColor(); this.band = band; this.dashed = dashed; }

    /// <summary>The run this line belongs to.</summary>
    public RunData? Of { get; init; }
    /// <summary>Another run stands out, so this one steps back.</summary>
    public bool Pale { get; set; }
    /// <summary>How thick the line is, in pixels.</summary>
    public float Width { get; init; } = (float)GraphSetup.NormalLineWidth;
    const byte PaleAlpha = 64;

    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => Array.Empty<LegendItem>();
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;

    (double From, double To, int Columns) known; (double[] Low, double[] High, double[] Mean) columns0 = (Array.Empty<double>(), Array.Empty<double>(), Array.Empty<double>());

    /// <summary>The values of each column of pixels. The axis and the drawing need the same ones, so they are only calculated once.</summary>
    public (double[] Low, double[] High, double[] Mean) Columns(double from, double to, int columns)
    {
        if (known != (from, to, columns)) { columns0 = GraphMath.Columns(x, y, from, to, columns); known = (from, to, columns); }
        return columns0;
    }

    public void Render(RenderPack rp)
    {
        double from = Axes.XAxis.Min, to = Axes.XAxis.Max; if (x.Length == 0 || !(to > from)) return;
        int first = Math.Max(0, Find(from) - 1), last = Math.Min(x.Length - 1, Find(to) + 1), columns = Math.Max(1, (int)rp.DataRect.Width); // one more frame on each side, so the line does not end before the edge
        rp.CanvasState.Save(); rp.CanvasState.Clip(rp.DataRect);
        using var paint = new SKPaint { IsAntialias = true, Color = Pale ? color.WithAlpha(PaleAlpha) : color, Style = SKPaintStyle.Stroke, StrokeWidth = Width, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        if (dashed) paint.PathEffect = SKPathEffect.CreateDash(new[] { 5f, 4f }, 0);
        if (last - first > 2 * columns) Far(rp, paint, from, to, columns); else Near(rp, paint, first, last, columns);
        rp.CanvasState.Restore();
    }

    int Find(double at) { int i = Array.BinarySearch(x, at); return i >= 0 ? i : ~i; }

    void Far(RenderPack rp, SKPaint paint, double from, double to, int columns)
    {
        (double[] low, double[] high, double[] mean) = Columns(from, to, columns); using var line = new SKPath(); using var area = new SKPath(); bool open = false; var back = new List<SKPoint>();
        void CloseArea() { for (int i = back.Count - 1; i >= 0; i--) area.LineTo(back[i]); if (back.Count > 0) area.Close(); back.Clear(); }
        for (int c = 0; c < columns; c++)
        {
            if (double.IsNaN(mean[c])) { CloseArea(); open = false; continue; }
            float px = rp.DataRect.Left + c + 0.5f, m = Axes.GetPixelY(mean[c]), h = Axes.GetPixelY(high[c]), l = Axes.GetPixelY(low[c]);
            if (open) { line.LineTo(px, m); area.LineTo(px, h); } else { line.MoveTo(px, m); area.MoveTo(px, h); open = true; }
            back.Add(new SKPoint(px, l));
        }
        CloseArea();
        if (band > 0 && !Pale)
        {
            using var fill = new SKPaint { IsAntialias = true, Color = color.WithAlpha(band), Style = SKPaintStyle.Fill }; rp.Canvas.DrawPath(area, fill);
            using var edge = new SKPaint { IsAntialias = true, Color = color.WithAlpha(120), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f }; rp.Canvas.DrawPath(area, edge); // a single long frame is only one pixel wide, so it needs an edge to be seen
        }
        rp.Canvas.DrawPath(line, paint);
    }

    void Near(RenderPack rp, SKPaint paint, int first, int last, int columns)
    {
        using var line = new SKPath(); bool open = false, dots = last - first < columns / 9; using var dot = new SKPaint { IsAntialias = true, Color = paint.Color, Style = SKPaintStyle.Fill };
        for (int i = first; i <= last; i++)
        {
            if (double.IsNaN(y[i])) { open = false; continue; }
            float px = Axes.GetPixelX(x[i]), py = Axes.GetPixelY(y[i]); if (open) line.LineTo(px, py); else { line.MoveTo(px, py); open = true; }
            if (dots) rp.Canvas.DrawCircle(px, py, 1.8f + Width / 2, dot);
        }
        rp.Canvas.DrawPath(line, paint);
    }
}

/// <summary>The stutters of a run as dots that can be clicked.</summary>
sealed class StutterDots : IPlottable
{
    readonly (double X, double Y)[] at; readonly SKColor color, ring;
    public StutterDots(IEnumerable<(double, double)> at, Color color) { this.at = at.ToArray(); this.color = color.ToSKColor(); ring = Look.Color("Card").ToSKColor(); }
    public RunData? Of { get; init; }
    public bool Pale { get; set; }
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => Array.Empty<LegendItem>();
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;
    public void Render(RenderPack rp)
    {
        if (Pale) return;
        using var fill = new SKPaint { IsAntialias = true, Color = color }; using var around = new SKPaint { IsAntialias = true, Color = ring };
        rp.CanvasState.Save(); rp.CanvasState.Clip(rp.DataRect.Expand(5));
        foreach ((double x, double y) in at) { if (x < Axes.XAxis.Min || x > Axes.XAxis.Max || y > Axes.YAxis.Max) continue; float px = Axes.GetPixelX(x), py = Axes.GetPixelY(y); rp.Canvas.DrawCircle(px, py, 6, around); rp.Canvas.DrawCircle(px, py, 4, fill); }
        rp.CanvasState.Restore();
    }
}

/// <summary>The notes of the user as small flags at the upper edge, in the color of their run.</summary>
sealed class NoteFlags : IPlottable
{
    readonly Func<IReadOnlyList<PinnedNote>> notes; readonly SKColor ring = Look.Color("Card").ToSKColor();
    /// <summary>The notes are asked for at every drawing, because they change with every letter that is typed.</summary>
    public NoteFlags(Func<IReadOnlyList<PinnedNote>> notes) => this.notes = notes;
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => Array.Empty<LegendItem>();
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;
    public const float Size = 9;
    public void Render(RenderPack rp)
    {
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill }; using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2, Color = ring, StrokeJoin = SKStrokeJoin.Round }; using var pole = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        foreach (PinnedNote n in notes())
        {
            double at = n.Second; if (at < Axes.XAxis.Min || at > Axes.XAxis.Max) continue; float x = Axes.GetPixelX(at), top = rp.DataRect.Top + 1;
            fill.Color = n.Run.Color.ToSKColor(); pole.Color = fill.Color.WithAlpha(110); rp.Canvas.DrawLine(x, top + Size, x, rp.DataRect.Bottom, pole);
            using var flag = new SKPath(); flag.MoveTo(x - Size / 2, top); flag.LineTo(x + Size / 2, top); flag.LineTo(x + Size / 2, top + Size * 0.7f); flag.LineTo(x, top + Size * 1.25f); flag.LineTo(x - Size / 2, top + Size * 0.7f); flag.Close(); rp.Canvas.DrawPath(flag, edge); rp.Canvas.DrawPath(flag, fill);
        }
    }
}

/// <summary>What a time graph shows of each run.</summary>
sealed record Series(string Name, Func<RunData, double[]> Values, bool Dashed = false);

/// <summary>
/// A graph over time. The wheel zooms, dragging moves, Shift and dragging zooms into a part, Ctrl and dragging marks a part to be measured, a double click
/// shows everything. All time graphs of the page show the same part, the same moment and the same measured part.
/// </summary>
sealed class TimeChart : Chart
{
    const int MostDots = 60;
    readonly GraphState state; readonly PanelKind kind; readonly Series[] series; readonly Rectangle selection; readonly Border measured; readonly Ellipse picked; readonly LimitLine? limit; readonly bool band;
    readonly Dictionary<RunData, Curve> fps = new();
    /// <summary>A click waits until it cannot become a double-click any more. Only its ring is there at once. It opens the details, and then the graph would not be under the mouse for the second click.</summary>
    readonly DispatcherTimer click = new() { Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime()) };
    [DllImport("user32.dll")] static extern int GetDoubleClickTime();
    readonly List<RunLine> lines = new(); readonly List<StutterDots> marks = new(); readonly List<(double X, double Y, ShownRun Run, int Index)> dots = new();
    Point? pressed; double pressedFrom, pressedTo; bool selecting, measuring, moved; double shrink = 1; // how far the user has zoomed into the values
    PickedFrame? pickedBefore, clicked; bool byKey; Point mouse; int lastZoom = Environment.TickCount - 1000; (double Bottom, double Top) axis = (0, 1);

    /// <summary>The values at the mouse for the head of the panel. Empty when the mouse is somewhere else.</summary>
    public event Action<IReadOnlyList<(Color Key, string Text)>>? Readout;

    public TimeChart(GraphState state, PanelKind kind)
    {
        this.state = state; this.kind = kind; band = kind is PanelKind.FrameTime or PanelKind.Latency;
        series = kind switch
        {
            PanelKind.Fps => new[] { new Series("", _ => Array.Empty<double>()) },
            PanelKind.CpuGpu => new[] { new Series("CPU", r => r.CpuMs), new Series("GPU", r => r.GpuMs, true) },
            PanelKind.Latency => new[] { new Series("", r => r.LatencyMs) },
            _ => new[] { new Series("", r => r.FrameMs) }
        };
        selection = new Rectangle { Fill = new SolidColorBrush(Look.Color("Ink")) { Opacity = 0.10 }, Stroke = Look.Brush("Muted"), StrokeThickness = 1, Visibility = Visibility.Collapsed };
        measured = MeasuredBand(); Over.Children.Insert(0, measured); // below the line that follows the mouse
        picked = new Ellipse { Width = 17, Height = 17, Stroke = Look.Brush("Ink"), StrokeThickness = 1.5, Visibility = Visibility.Collapsed }; Over.Children.Add(selection); Over.Children.Add(picked);
        if (kind is PanelKind.FrameTime or PanelKind.Fps) limit = new LimitLine(Over);
        Cursor = Cursors.Cross; Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.###") + " s", MinimumTickSpacing = 60 };
        Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, kind == PanelKind.Fps ? "#,0" : "#,0.##"), MinimumTickSpacing = 26 };
        MouseWheel += Wheel; MouseLeftButtonDown += Down; MouseMove += Moved; MouseLeftButtonUp += Up; MouseLeave += delegate { if (pressed == null && !byKey) state.Point(null); }; LostKeyboardFocus += delegate { if (!IsMouseOver) state.Point(null); }; LostMouseCapture += delegate { Release(); }; KeyDown += Pressed; SizeChanged += delegate { Follow(); };
        click.Tick += delegate { click.Stop(); PickedFrame? chosen = clicked; clicked = null; if (chosen != null && state.Runs.Contains(chosen.Run)) state.Pick(chosen); };
        Loaded += delegate { state.RunsChanged += Rebuild; state.ViewChanged += OnView; state.CursorChanged += Follow; state.PickedChanged += PlaceMarks; state.LimitsChanged += Relimit; state.WholeShown += Unshrink; state.SelectionChanged += PlaceMarks; state.HighlightChanged += Fade; state.StyleChanged += Restyle; state.NotesChanged += Redraw; Rebuild(); };
        Unloaded += delegate { state.RunsChanged -= Rebuild; state.ViewChanged -= OnView; state.CursorChanged -= Follow; state.PickedChanged -= PlaceMarks; state.LimitsChanged -= Relimit; state.WholeShown -= Unshrink; state.SelectionChanged -= PlaceMarks; state.HighlightChanged -= Fade; state.StyleChanged -= Restyle; state.NotesChanged -= Redraw; click.Stop(); clicked = pickedBefore = null; Plot.Clear(); lines.Clear(); marks.Clear(); dots.Clear(); fps.Clear(); }; // a page that is not shown keeps no recordings
    }

    void Unshrink() { shrink = 1; Redraw(); }

    /// <summary>The FPS are averaged over another time now, so the curves that are kept are old.</summary>
    void Restyle() { fps.Clear(); Rebuild(); }
    float LineWidth => (float)state.Style.Width;

    /// <summary>The note whose flag is under the mouse.</summary>
    PinnedNote? FlagNear(Point p)
    {
        if (kind != PanelKind.FrameTime || p.Y < Area.Top - 2 || p.Y > Area.Top + NoteFlags.Size * 1.6) return null;
        PinnedNote? best = null; double nearest = NoteFlags.Size; foreach (PinnedNote n in state.Notes) { double away = Math.Abs(PixelX(n.Second) - p.X); if (n.Second >= state.From && n.Second <= state.To && away < nearest) { nearest = away; best = n; } }
        return best;
    }
    /// <summary>The pixels at the upper edge that are kept free for the flags, so that a flag, the dot of a stutter and the ring of the chosen frame are not on top of each other.</summary>
    const double FlagRoom = 26;
    /// <summary>The value at the upper edge.</summary>
    internal double Highest => axis.Top;
    /// <summary>How many flags of notes can be seen.</summary>
    internal int Flags => kind != PanelKind.FrameTime ? 0 : state.Notes.Count(n => n.Second >= state.From && n.Second <= state.To);

    /// <summary>The mark of a measured part. Every graph over time has the same one, also the overview.</summary>
    internal static Border MeasuredBand() => new() { Background = new SolidColorBrush(Look.Color("Fire")) { Opacity = 0.13 }, BorderBrush = Look.Brush("Fire"), BorderThickness = new Thickness(1, 0, 1, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };

    /// <summary>Puts the mark where a part of the time is drawn, or takes it away when nothing of it can be seen.</summary>
    internal static void PlaceBand(Border band, (double From, double To)? part, double left, double right, Rect area)
    {
        if (part is not var (a, b) || b <= left || a >= right || !(right > left)) { band.Visibility = Visibility.Collapsed; return; }
        double Pixel(double at) => area.Left + (Math.Max(left, Math.Min(right, at)) - left) / (right - left) * area.Width; double x = Pixel(a);
        band.BorderThickness = new Thickness(a >= left ? 1 : 0, 0, b <= right ? 1 : 0, 0); // an edge that is not there is somewhere outside
        band.Width = Math.Max(1, Pixel(b) - x); band.Height = area.Height; Canvas.SetLeft(band, x); Canvas.SetTop(band, area.Top); band.Visibility = Visibility.Visible;
    }

    internal bool ShowsMeasured => measured.Visibility == Visibility.Visible;

    void Fade() { foreach (RunLine l in lines) l.Pale = l.Of != null && state.Highlighted != null && l.Of != state.Highlighted; foreach (StutterDots d in marks) d.Pale = d.Of != null && state.Highlighted != null && d.Of != state.Highlighted; Redraw(); }

    // ---------- data ----------

    void Rebuild()
    {
        Plot.Clear(); lines.Clear(); marks.Clear(); dots.Clear();
        foreach (RunData gone in fps.Keys.Where(k => state.Runs.All(r => r.Data != k)).ToList()) fps.Remove(gone);
        foreach (ShownRun r in state.Runs)
        {
            if (kind == PanelKind.Fps) { Curve c = FpsOf(r.Data); lines.Add(new RunLine(c.X, c.Y, r.Color, 0) { Of = r.Data, Pale = state.IsPale(r), Width = LineWidth }); continue; }
            foreach (Series s in series) lines.Add(new RunLine(r.Data.Seconds, s.Values(r.Data), r.Color, (byte)(!band || !state.Style.Band ? 0 : state.Runs.Count > 1 ? 22 : 56), s.Dashed) { Of = r.Data, Pale = state.IsPale(r), Width = LineWidth });
        }
        Plot.PlottableList.AddRange(lines);
        if (kind == PanelKind.FrameTime)
            foreach (ShownRun r in state.Runs)
            {
                List<(double, double, ShownRun, int)> its = r.Data.Stutters(state.StutterMs, MostDots).Select(i => (r.Data.Seconds[i], r.Data.FrameMs[i], r, i)).ToList(); dots.AddRange(its); var mark = new StutterDots(its.Select(d => (d.Item1, d.Item2)), r.Color) { Of = r.Data, Pale = state.IsPale(r) }; marks.Add(mark); Plot.PlottableList.Add(mark);
            }
        if (kind == PanelKind.FrameTime) Plot.PlottableList.Add(new NoteFlags(() => state.Notes));
        Describe(PanelText.Title(kind), string.Join(". ", state.Runs.Select(r => $"{r.Name}: usually {Units.Ms(r.Data.Median)}, longest {Units.Ms(r.Data.Count > 0 ? r.Data.Sorted[^1] : double.NaN)}, {r.Data.Stutters(state.StutterMs, int.MaxValue).Count} stutters over {Numbers.Write(state.StutterMs)} ms"))
            + ". Arrow keys move through the time, with Shift they move the graph. Plus and minus zoom, Home shows everything, Page up and Page down go from stutter to stutter, Enter chooses a frame. Ctrl and dragging the mouse measures a part.");
        Redraw(); Follow();
    }

    void OnView() { Redraw(); Follow(); }

    void Relimit() { if (kind == PanelKind.FrameTime) Rebuild(); else Redraw(); }

    Curve FpsOf(RunData r) { if (!fps.TryGetValue(r, out Curve? c)) fps[r] = c = GraphMath.Fps(r, state.Style.FpsSeconds); return c; }

    /// <summary>The values fit to what can be seen at the moment. While a limit is moved they stay, otherwise it would run away from the mouse.</summary>
    protected override void Prepare()
    {
        if (!IsDraggingLimit)
        {
            double high = 0, low = double.MaxValue; int columns = Math.Max(1, (int)Area.Width);
            foreach (RunLine l in lines) { (double[] lows, double[] highs, double[] means) = l.Columns(state.From, state.To, columns); foreach (double v in kind == PanelKind.CpuGpu ? means : highs) if (v > high) high = v; foreach (double v in lows) if (v < low) low = v; }
            if (kind == PanelKind.FrameTime && state.ShowsAll) high = Math.Max(high, state.StutterMs * 1.1); // the limit is always there to be moved
            if (kind == PanelKind.Fps && state.FpsTarget is double target) { high = Math.Max(high, target); low = Math.Min(low, target); }
            if (high <= 0) high = 1;
            double bottom = kind == PanelKind.Fps && low < double.MaxValue ? Math.Max(0, low - (high - low) * 0.15) : 0; if (kind == PanelKind.Fps && bottom < high * 0.35) bottom = 0;
            // A flag of a note stands at the upper edge, where the highest frame would be too. So with flags the lines end below them:
            // the room is added to the usual one, because in a high graph the usual one is as much as a flag is high and the two would still meet.
            double room = Flags > 0 && Area.Height > 4 * FlagRoom ? 1.08 * Area.Height / (Area.Height - FlagRoom) : 1.08;
            axis = (bottom, bottom + (high - bottom) * room * shrink);
        }
        SetAxes(state.From, state.To, axis.Bottom, axis.Top); PlaceMarks();
    }

    /// <summary>How many seconds one pixel covers.</summary>
    double Pixel => (state.To - state.From) / Area.Width;
    /// <summary>Whether one pixel covers several frames. Then a single one of them would say nothing about what is drawn there.</summary>
    bool IsFar(ShownRun r) => kind != PanelKind.Fps && r.Data.Count > 0 && r.Data.Count / r.Data.Length * Pixel > 2;

    double ValueAt(ShownRun r, Series s, double second)
    {
        if (kind == PanelKind.Fps) { Curve c = FpsOf(r.Data); if (c.X.Length == 0 || second > r.Data.Length + 0.05) return double.NaN; int i = Array.BinarySearch(c.X, second); if (i < 0) i = ~i; return c.Y[Math.Max(0, Math.Min(c.X.Length - 1, i))]; }
        int f = r.Data.IndexAt(second); return f < 0 || second > r.Data.Length + 0.05 ? double.NaN : s.Values(r.Data)[f];
    }

    /// <summary>What a run shows at a moment: one frame close up, average and longest of all frames in this pixel from far away, or only the averages of CPU and GPU.</summary>
    string[] ValuesAt(ShownRun r, double at)
    {
        if (!IsFar(r)) return series.Select(s => Text(ValueAt(r, s, at))).ToArray();
        if (kind == PanelKind.CpuGpu) return series.Select(s => Text(r.Data.Between(s.Values(r.Data), at - Pixel / 2, at + Pixel / 2).Mean)).ToArray();
        (double mean, double highest, _) = r.Data.Between(series[0].Values(r.Data), at - Pixel, at + Pixel); return new[] { Text(mean), Text(highest) }; // a peak is as wide as its dot, so the pixels beside it belong to it
    }

    string[] HeadsAt(bool far) => kind == PanelKind.CpuGpu ? far ? new[] { "CPU average", "GPU average" } : new[] { "CPU", "GPU" } : far ? new[] { "average", "longest" } : Array.Empty<string>();

    string Text(double v) => kind == PanelKind.Fps ? Units.Fps(v) : Units.Ms(v);

    // ---------- marks ----------

    internal bool ShowsRing => picked.Visibility == Visibility.Visible;

    void PlaceMarks()
    {
        PlaceBand(measured, state.Selection, state.From, state.To, Area);
        if (kind == PanelKind.FrameTime) limit!.Show(PixelY(state.StutterMs), Area, $"Stutter over {Numbers.Write(state.StutterMs)} ms");
        if (kind == PanelKind.Fps) { if (state.FpsTarget is double t) limit!.Show(PixelY(t), Area, $"Target {Numbers.Show(t, "N0")} FPS"); else limit!.Hide(); }
        PickedFrame? ring = clicked ?? state.Picked; bool there = kind is PanelKind.FrameTime or PanelKind.Latency && ring is PickedFrame p && p.Run.Data.Seconds[p.Index] >= state.From && p.Run.Data.Seconds[p.Index] <= state.To; picked.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
        if (!there) return;
        RunData d = ring!.Run.Data; double v = series[0].Values(d)[ring.Index]; if (double.IsNaN(v)) { picked.Visibility = Visibility.Collapsed; return; }
        Canvas.SetLeft(picked, PixelX(d.Seconds[ring.Index]) - 8.5); Canvas.SetTop(picked, PixelY(v) - 8.5);
    }

    /// <summary>The stutter whose dot is close to the mouse.</summary>
    (double X, double Y, ShownRun Run, int Index)? DotNear(Point p)
    {
        (double, double, ShownRun, int)? best = null; double nearest = 11; // larger than the dot, so that it is easy to hit
        foreach (var d in dots) { if (d.X < state.From || d.X > state.To) continue; double away = (new Point(PixelX(d.X), PixelY(d.Y)) - p).Length; if (away < nearest) { nearest = away; best = d; } }
        return best;
    }

    /// <summary>The line at the moment that any of the graphs points to, and the exact values.</summary>
    void Follow()
    {
        if (state.Cursor is not double at || at < state.From || at > state.To || state.Runs.Count == 0) { HideGuide(); Readout?.Invoke(Array.Empty<(Color, string)>()); return; }
        ShowGuide(PixelX(at)); bool far = state.Runs.Any(IsFar);
        Readout?.Invoke(state.Runs.Select(r => (r.Color, kind == PanelKind.CpuGpu ? string.Join(" / ", ValuesAt(r, at)).Replace(" ms /", " /") : ValuesAt(r, at)[0])).ToList());
        if (pressed != null || (byKey ? !IsKeyboardFocused : !IsMouseOver)) return;
        Point p = !byKey ? Mouse.GetPosition(this) : new Point(PixelX(at), Area.Top + Area.Height / 2);
        if (!byKey && FlagNear(p) is PinnedNote note) { ShowGuide(PixelX(note.Second)); ShowTip(p, $"Your note: {(note.Text.Length > 90 ? note.Text.Substring(0, 88) + "..." : note.Text)}", new[] { new TipRow(note.Run.Color, note.Run.Name, Units.Seconds(note.Second)) }); return; }
        if (!byKey && DotNear(p) is var (x, _, run, index)) { FrameDetails d = run.Data.Details(index); ShowGuide(PixelX(x)); ShowTip(p, $"Stutter at {Units.Seconds(x)}. A click shows more", new[] { new TipRow(run.Color, run.Name, Units.Ms(d.FrameMs)) }); return; }
        ShowTip(p, Units.Seconds(at), state.Runs.Select(r => new TipRow(r.Color, r.Name, ValuesAt(r, at))).ToList(), HeadsAt(far));
    }

    // ---------- mouse and keyboard ----------

    bool OnLimit(Point p) => limit?.IsShown == true && Math.Abs(p.Y - limit.At) < 6 && p.X > Area.Left && p.X < Area.Right;

    void Wheel(object sender, MouseWheelEventArgs e)
    {
        double factor = Math.Pow(0.8, e.Delta / 120.0);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; shrink = Math.Max(0.02, Math.Min(1, shrink * factor)); Redraw(); return; }
        bool same = unchecked(Environment.TickCount - lastZoom) < 300; // the turn of the wheel that has zoomed out still goes on
        if (state.ShowsAll && factor > 1) { if (same) { lastZoom = Environment.TickCount; e.Handled = true; } return; } // there is nothing more to see, so the wheel moves the page
        lastZoom = Environment.TickCount; e.Handled = true; state.Zoom(ValueX(Math.Max(Area.Left, Math.Min(Area.Right, e.GetPosition(this).X))), factor);
    }

    void Down(object sender, MouseButtonEventArgs e)
    {
        Focus(); e.Handled = true; Point p = e.GetPosition(this);
        byKey = false; click.Stop(); clicked = null; if (e.ClickCount == 2) { Release(); state.Pick(pickedBefore); PlaceMarks(); state.ShowAll(); return; } // the first click of the two may have chosen a dot, which nobody wanted
        pressed = p; pressedFrom = state.From; pressedTo = state.To; moved = false; pickedBefore = state.Picked; bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); selecting = shift; measuring = !shift && Keyboard.Modifiers.HasFlag(ModifierKeys.Control); if (limit != null) limit.Dragging = !shift && !measuring && OnLimit(p) && DotNear(p) == null; CaptureMouse();
    }

    bool IsDraggingLimit => limit?.Dragging == true;

    void Moved(object sender, MouseEventArgs e)
    {
        Point p = e.GetPosition(this), now = e.GetPosition(null); if (now == mouse && byKey) return; // WPF also says this when something else has moved under the mouse
        mouse = now; byKey = false;
        if (pressed is not Point from)
        {
            Cursor = DotNear(p) != null || FlagNear(p) != null ? Cursors.Hand : OnLimit(p) ? Cursors.SizeNS : Cursors.Cross; double? at = p.X < Area.Left || p.X > Area.Right ? null : ValueX(p.X);
            if (at == state.Cursor) Follow(); else state.Point(at); return; // up and down the moment stays the same, but not what is under the mouse
        }
        if (!moved && Math.Abs(p.X - from.X) < 4 && Math.Abs(p.Y - from.Y) < 4) return;
        moved = true; HideGuide();
        if (IsDraggingLimit)
        {
            double v = ValueY(Math.Max(Area.Top, Math.Min(Area.Bottom, p.Y))); if (kind == PanelKind.Fps) state.SetLimits(state.ChosenStutterMs, Math.Round(v / 5) * 5, false); else state.SetLimits(Math.Round(v, 1), state.FpsTarget, false);
        }
        else if (selecting)
        {
            double a = Math.Max(Area.Left, Math.Min(from.X, p.X)), b = Math.Min(Area.Right, Math.Max(from.X, p.X)); selection.Width = Math.Max(1, b - a); selection.Height = Area.Height; Canvas.SetLeft(selection, a); Canvas.SetTop(selection, Area.Top); selection.Visibility = Visibility.Visible;
        }
        else if (measuring) { double Inside(double x) => ValueX(Math.Max(Area.Left, Math.Min(Area.Right, x))); state.Select(Inside(from.X), Inside(p.X)); } // at once, so the numbers follow the mouse
        else { Cursor = Cursors.ScrollWE; state.MoveFrom(pressedFrom, pressedTo, (from.X - p.X) / Area.Width * (pressedTo - pressedFrom)); }
    }

    void Up(object sender, MouseButtonEventArgs e)
    {
        if (pressed is not Point from) return;
        Point p = e.GetPosition(this); bool limitWasMoved = IsDraggingLimit && moved, zoom = selecting && Math.Abs(p.X - from.X) >= 6, single = !moved && !selecting; Release(); // a limit that was only clicked is a click like every other
        if (limitWasMoved) { state.SetLimits(state.ChosenStutterMs, state.FpsTarget, true); Redraw(); }
        else if (zoom) { double a = ValueX(Math.Min(from.X, p.X)), b = ValueX(Math.Max(from.X, p.X)); state.SetView(Math.Max(state.From, a), Math.Min(state.To, b)); }
        else if (single) { clicked = Nearest(p); PlaceMarks(); click.Start(); } // the ring is there at once
    }

    void Release()
    {
        pressed = null; selecting = measuring = false; if (limit != null) limit.Dragging = false; selection.Visibility = Visibility.Collapsed; Cursor = Cursors.Cross;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    /// <summary>
    /// A click takes the dot under the mouse. Beside one it takes the peak of this graph that is closest, because that is what people aim at. A point of the FPS
    /// stands for a whole second, so there it is the longest frame of that second.
    /// </summary>
    PickedFrame? Nearest(Point p)
    {
        if (FlagNear(p) is PinnedNote note) return new PickedFrame(note.Run, note.Index); // a click on a flag opens its note
        if (DotNear(p) is var (_, _, dotted, dot)) return new PickedFrame(dotted, dot);
        double at = ValueX(p.X), reach = kind == PanelKind.Fps ? state.Style.FpsSeconds / 2 : 6 * Pixel; PickedFrame? best = null; double nearest = double.MaxValue;
        foreach (ShownRun r in state.Runs)
            foreach (Series s in series)
            {
                int i = kind == PanelKind.Fps ? r.Data.LongestBetween(at - reach, at + reach) : r.Data.HighestBetween(s.Values(r.Data), at - reach, at + reach); if (i < 0) continue;
                double v = kind == PanelKind.Fps ? ValueAt(r, s, at) : s.Values(r.Data)[i], away = double.IsNaN(v) ? double.MaxValue / 2 : Math.Abs(PixelY(v) - p.Y); if (away < nearest) { nearest = away; best = new PickedFrame(r, i); }
            }
        return best;
    }

    void Pressed(object sender, KeyEventArgs e)
    {
        double wide = state.To - state.From, middle = state.Cursor is double c && c >= state.From && c <= state.To ? c : (state.From + state.To) / 2; bool before = byKey; byKey = true; e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) state.Move(-wide / 4); else state.Point(Math.Max(state.From, middle - wide / 100)); break;
            case Key.Right: if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) state.Move(wide / 4); else state.Point(Math.Min(state.To, middle + wide / 100)); break;
            case Key.Add: case Key.OemPlus: state.Zoom(middle, 0.7); break;
            case Key.Subtract: case Key.OemMinus: state.Zoom(middle, 1 / 0.7); break;
            case Key.Home: state.ShowAll(); break;
            case Key.PageDown: state.NextStutter(1); break;
            case Key.PageUp: state.NextStutter(-1); break;
            case Key.Enter: state.Pick(Nearest(new Point(PixelX(middle), Area.Top))); break;
            default: e.Handled = false; byKey = before; break;
        }
    }
}

/// <summary>A line that can be moved up and down with the mouse, with its name at the end.</summary>
sealed class LimitLine
{
    readonly Line line; readonly TextBlock name; readonly Border back;
    public LimitLine(Canvas canvas)
    {
        line = new Line { Stroke = Look.Brush("Muted"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 }, SnapsToDevicePixels = true }; name = new TextBlock { FontSize = 12, Foreground = Look.Brush("Ink") };
        back = new Border { Background = Look.Brush("CardFill"), Padding = new Thickness(5, 0, 5, 1), CornerRadius = new CornerRadius(3), Child = name }; canvas.Children.Add(line); canvas.Children.Add(back); Hide();
    }
    public double At { get; private set; }
    public bool Dragging { get; set; }
    public bool IsShown => line.Visibility == Visibility.Visible;
    public void Hide() => line.Visibility = back.Visibility = Visibility.Collapsed;
    public void Show(double y, Rect area, string text)
    {
        At = y; if (y < area.Top - 1 || y > area.Bottom) { Hide(); return; } // zoomed away
        line.X1 = area.Left; line.X2 = area.Right; line.Y1 = line.Y2 = Math.Round(y) + 0.5; name.Text = text; back.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(back, area.Right - back.DesiredSize.Width - 4); Canvas.SetTop(back, y - back.DesiredSize.Height - 3 < area.Top ? y + 4 : y - back.DesiredSize.Height - 3); line.Visibility = back.Visibility = Visibility.Visible;
    }
}
