using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using Color = System.Windows.Media.Color;

namespace Cs2Benchmark.App.Graphs;

/// <summary>How often each frame time happened, as steps with a light fill, so that several runs can lie over each other.</summary>
sealed class Steps : IPlottable
{
    readonly Curve curve; readonly double step; readonly SKColor color; readonly bool pale;
    /// <param name="pale">Another run stands out, so this one is only an outline.</param>
    public Steps(Curve curve, double step, Color color, bool pale = false) { this.curve = curve; this.step = step; this.color = color.ToSKColor(); this.pale = pale; }
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => Array.Empty<LegendItem>();
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;
    public void Render(RenderPack rp)
    {
        using var line = new SKPath(); using var area = new SKPath(); float floor = Axes.GetPixelY(0); area.MoveTo(Axes.GetPixelX(0), floor);
        for (int i = 0; i < curve.X.Length; i++)
        {
            float a = Axes.GetPixelX(curve.X[i] - step / 2), b = Axes.GetPixelX(curve.X[i] + step / 2), y = Axes.GetPixelY(curve.Y[i]); area.LineTo(a, y); area.LineTo(b, y);
            if (i == 0) line.MoveTo(a, y); else line.LineTo(a, y); line.LineTo(b, y);
        }
        area.LineTo(Axes.GetPixelX(curve.X[^1] + step / 2), floor); area.Close();
        rp.CanvasState.Save(); rp.CanvasState.Clip(rp.DataRect);
        using var fill = new SKPaint { IsAntialias = true, Color = color.WithAlpha((byte)(pale ? 0 : 52)) }; using var stroke = new SKPaint { IsAntialias = true, Color = pale ? color.WithAlpha(64) : color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeJoin = SKStrokeJoin.Round };
        rp.Canvas.DrawPath(area, fill); rp.Canvas.DrawPath(line, stroke); rp.CanvasState.Restore();
    }
}

/// <summary>
/// The spread and the percentiles. They are about the frames of the part that the time graphs show, or of the part that is marked to be measured, and say so
/// when that is not the whole run.
/// </summary>
sealed class ShapeChart : Chart
{
    readonly GraphState state; readonly bool percentiles; readonly List<(ShownRun Run, Curve Curve, double[] Sorted)> curves = new(); double step = 0.1, right = 1, high = 1, keyAt;
    readonly Dictionary<RunData, (double From, double To, double[] Sorted)> parts = new(); readonly TextBlock which = new() { Style = Look.Style("Caption") }; readonly Border whichBox;
    /// <summary>Sorting a hundred thousand frames for every pixel that the time graphs move would hold them up, so this graph follows when they rest.</summary>
    readonly DispatcherTimer later = new() { Interval = TimeSpan.FromMilliseconds(140) };

    /// <summary>The part of the run that is shown, as it is written into the graph. Empty for the whole run.</summary>
    internal string PartNote => whichBox.Visibility == Visibility.Visible ? which.Text : "";

    public ShapeChart(GraphState state, bool percentiles)
    {
        this.state = state; this.percentiles = percentiles; Cursor = Cursors.Cross;
        whichBox = new Border { Background = Look.Brush("CardFill"), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 2), Child = which, Visibility = Visibility.Collapsed }; Canvas.SetRight(whichBox, Inset.Right + 2); Canvas.SetTop(whichBox, Inset.Top); Over.Children.Insert(0, whichBox);
        later.Tick += delegate { later.Stop(); Rebuild(); };
        Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##") + (percentiles ? "" : "%"), MinimumTickSpacing = 26 };
        Plot.Axes.Bottom.TickGenerator = percentiles ? new ScottPlot.TickGenerators.NumericManual(GraphMath.NinesTicks.Select(t => t.Position).ToArray(), GraphMath.NinesTicks.Select(t => t.Label + "%").ToArray())
            : new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##") + " ms", MinimumTickSpacing = 60 };
        MouseMove += delegate { At(Mouse.GetPosition(this)); }; MouseLeave += delegate { HideGuide(); }; LostKeyboardFocus += delegate { HideGuide(); }; MouseLeftButtonDown += delegate { Focus(); };
        KeyDown += (_, e) => { if (e.Key is not (Key.Left or Key.Right)) return; e.Handled = true; keyAt = Math.Max(0, Math.Min(right, keyAt + (e.Key == Key.Left ? -1 : 1) * (percentiles ? right / 60 : step))); At(new Point(PixelX(keyAt) + 0.5, Area.Top + Area.Height / 2)); };
        Loaded += delegate { state.RunsChanged += Rebuild; state.PartChanged += Later; state.HighlightChanged += Rebuild; Rebuild(); };
        Unloaded += delegate { state.RunsChanged -= Rebuild; state.PartChanged -= Later; state.HighlightChanged -= Rebuild; later.Stop(); Plot.Clear(); curves.Clear(); parts.Clear(); }; // a page that is not shown keeps no recordings
    }

    void Later() { later.Stop(); later.Start(); }

    /// <summary>The frame times of the part, shortest first. They are kept until the part is another one, because the same ones are drawn again when a run stands out.</summary>
    double[] SortedOf(ShownRun r)
    {
        (double from, double to) = state.Part; if (state.PartIsAll) return r.Data.Sorted;
        if (!parts.TryGetValue(r.Data, out var known) || known.From != from || known.To != to) parts[r.Data] = known = (from, to, r.Data.SortedBetween(from, to));
        return known.Sorted;
    }

    void Rebuild()
    {
        later.Stop(); Plot.Clear(); curves.Clear(); HideGuide();
        foreach (RunData gone in parts.Keys.Where(k => state.PartIsAll || state.Runs.All(r => r.Data != k)).ToList()) parts.Remove(gone);
        whichBox.Visibility = state.PartIsAll || state.Runs.Count == 0 ? Visibility.Collapsed : Visibility.Visible; which.Text = $"{(state.Selection != null ? "Measured part" : "Shown part")}: {Units.Seconds(state.Part.From)} to {Units.Seconds(state.Part.To)}";
        if (percentiles)
        {
            foreach (ShownRun r in state.Runs) { double[] sorted = SortedOf(r); curves.Add((r, GraphMath.Percentiles(sorted), sorted)); }
            right = curves.Count > 0 ? Math.Max(1, curves.Max(c => c.Curve.X.LastOrDefault())) : 1; high = curves.Count > 0 ? Math.Max(0.1, curves.Max(c => c.Curve.Y.LastOrDefault())) : 1;
            foreach (var c in curves) { if (c.Curve.X.Length == 0) continue; var line = Plot.Add.ScatterLine(c.Curve.X, c.Curve.Y, ToPlot(c.Run.Color, state.IsPale(c.Run))); line.LineWidth = 2; }
        }
        else
        {
            List<(ShownRun Run, double[] Sorted)> all = state.Runs.Select(r => (r, SortedOf(r))).ToList();
            double top = all.Count > 0 ? all.Max(r => r.Sorted.Length > 0 ? FrameStats.Percentile(r.Sorted, 0.997) : 0) * 1.1 : 1; step = GraphMath.NiceStep(top, 70); right = Math.Max(step, Math.Ceiling(top / step) * step);
            foreach (var r in all) curves.Add((r.Run, GraphMath.Spread(r.Sorted, step, right), r.Sorted));
            high = curves.Count > 0 ? Math.Max(0.1, curves.Max(c => c.Curve.Y.Max())) : 1; foreach (var c in curves) Plot.PlottableList.Add(new Steps(c.Curve, step, c.Run.Color, state.IsPale(c.Run)));
        }
        Describe(PanelText.Title(percentiles ? PanelKind.Percentiles : PanelKind.Spread), string.Join(". ", curves.Select(c => $"{c.Run.Name}: half of all frames take up to {Units.Ms(FrameStats.Percentile(c.Sorted, 0.5))}, 99 percent up to {Units.Ms(FrameStats.Percentile(c.Sorted, 0.99))}")) + (PartNote.Length > 0 ? $". {PartNote}" : "") + ". Left and right move through the graph.");
        Redraw();
    }

    static ScottPlot.Color ToPlot(Color c, bool pale) => new(c.R, c.G, c.B, (byte)(pale ? 64 : 255));
    protected override void Prepare() => SetAxes(0, right, 0, high * 1.08);

    void At(Point p)
    {
        if (curves.Count == 0 || p.X < Area.Left || p.X > Area.Right) { HideGuide(); return; }
        double x = ValueX(p.X);
        if (percentiles)
        {
            double share = GraphMath.FromNines(x); ShowGuide(p.X);
            ShowTip(p, $"{Numbers.Show(100 * share, share < 0.9 ? "0" : share < 0.99 ? "0.0" : share < 0.999 ? "0.00" : share < 0.9999 ? "0.000" : "0.0000")}% of all frames took at most", curves.Select(c => { double ms = FrameStats.Percentile(c.Sorted, share); return new TipRow(c.Run.Color, c.Run.Name, Units.Ms(ms), Units.Fps(1000 / ms)); }).ToList());
            return;
        }
        int i = Math.Min(curves[0].Curve.X.Length - 1, (int)(x / step)); ShowGuide(PixelX((i + 0.5) * step)); bool last = i == curves[0].Curve.X.Length - 1;
        ShowTip(p, last ? $"{Numbers.Show(i * step, "0.###")} ms and longer" : $"{Numbers.Show(i * step, "0.###")} to {Numbers.Show((i + 1) * step, "0.###")} ms", curves.Select(c => new TipRow(c.Run.Color, c.Run.Name, Units.Percent(c.Curve.Y[i]))).ToList());
    }
}
