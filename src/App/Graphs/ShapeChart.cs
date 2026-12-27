using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using Color = System.Windows.Media.Color;

namespace Cs2Benchmark.App.Graphs;

/// <summary>How often each frame time happened, as steps with a light fill, so that several runs can lie over each other.</summary>
sealed class Steps : IPlottable
{
    readonly Curve curve; readonly double step; readonly SKColor color;
    public Steps(Curve curve, double step, Color color) { this.curve = curve; this.step = step; this.color = color.ToSKColor(); }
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
        using var fill = new SKPaint { IsAntialias = true, Color = color.WithAlpha(52) }; using var stroke = new SKPaint { IsAntialias = true, Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeJoin = SKStrokeJoin.Round };
        rp.Canvas.DrawPath(area, fill); rp.Canvas.DrawPath(line, stroke); rp.CanvasState.Restore();
    }
}

/// <summary>The spread and the percentiles. They always show the whole measured part.</summary>
sealed class ShapeChart : Chart
{
    readonly GraphState state; readonly bool percentiles; readonly List<(ShownRun Run, Curve Curve)> curves = new(); double step = 0.1, right = 1, high = 1, keyAt;

    public ShapeChart(GraphState state, bool percentiles)
    {
        this.state = state; this.percentiles = percentiles; Cursor = Cursors.Cross;
        Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##") + (percentiles ? "" : " %"), MinimumTickSpacing = 26 };
        Plot.Axes.Bottom.TickGenerator = percentiles ? new ScottPlot.TickGenerators.NumericManual(GraphMath.NinesTicks.Select(t => t.Position).ToArray(), GraphMath.NinesTicks.Select(t => t.Label + " %").ToArray())
            : new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##") + " ms", MinimumTickSpacing = 60 };
        MouseMove += delegate { At(Mouse.GetPosition(this)); }; MouseLeave += delegate { HideGuide(); }; LostKeyboardFocus += delegate { HideGuide(); }; MouseLeftButtonDown += delegate { Focus(); };
        KeyDown += (_, e) => { if (e.Key is not (Key.Left or Key.Right)) return; e.Handled = true; keyAt = Math.Max(0, Math.Min(right, keyAt + (e.Key == Key.Left ? -1 : 1) * (percentiles ? right / 60 : step))); At(new Point(PixelX(keyAt) + 0.5, Area.Top + Area.Height / 2)); };
        Loaded += delegate { state.RunsChanged += Rebuild; Rebuild(); }; Unloaded += delegate { state.RunsChanged -= Rebuild; Plot.Clear(); curves.Clear(); }; // a page that is not shown keeps no recordings
    }

    void Rebuild()
    {
        Plot.Clear(); curves.Clear(); HideGuide();
        if (percentiles)
        {
            foreach (ShownRun r in state.Runs) curves.Add((r, GraphMath.Percentiles(r.Data.Sorted)));
            right = curves.Count > 0 ? Math.Max(1, curves.Max(c => c.Curve.X.LastOrDefault())) : 1; high = curves.Count > 0 ? Math.Max(0.1, curves.Max(c => c.Curve.Y.LastOrDefault())) : 1;
            foreach (var c in curves) { var line = Plot.Add.ScatterLine(c.Curve.X, c.Curve.Y, ToPlot(c.Run.Color)); line.LineWidth = 2; }
        }
        else
        {
            double top = state.Runs.Count > 0 ? state.Runs.Max(r => r.Data.Count > 0 ? FrameStats.Percentile(r.Data.Sorted, 0.997) : 0) * 1.1 : 1; step = GraphMath.NiceStep(top, 70); right = Math.Max(step, Math.Ceiling(top / step) * step);
            foreach (ShownRun r in state.Runs) curves.Add((r, GraphMath.Spread(r.Data.Sorted, step, right)));
            high = curves.Count > 0 ? Math.Max(0.1, curves.Max(c => c.Curve.Y.Max())) : 1; foreach (var c in curves) Plot.PlottableList.Add(new Steps(c.Curve, step, c.Run.Color));
        }
        Describe(PanelText.Title(percentiles ? PanelKind.Percentiles : PanelKind.Spread), string.Join(". ", state.Runs.Select(r => $"{r.Name}: half of all frames take up to {Units.Ms(r.Data.Median)}, 99 percent up to {Units.Ms(FrameStats.Percentile(r.Data.Sorted, 0.99))}")) + ". Left and right move through the graph.");
        Redraw();
    }

    static ScottPlot.Color ToPlot(Color c) => new(c.R, c.G, c.B);
    protected override void Prepare() => SetAxes(0, right, 0, high * 1.08);

    void At(Point p)
    {
        if (curves.Count == 0 || p.X < Area.Left || p.X > Area.Right) { HideGuide(); return; }
        double x = ValueX(p.X);
        if (percentiles)
        {
            double share = GraphMath.FromNines(x); ShowGuide(p.X);
            ShowTip(p, $"{Numbers.Show(100 * share, share < 0.9 ? "0" : share < 0.99 ? "0.0" : share < 0.999 ? "0.00" : share < 0.9999 ? "0.000" : "0.0000")}% of all frames took at most", curves.Select(c => { double ms = FrameStats.Percentile(c.Run.Data.Sorted, share); return new TipRow(c.Run.Color, c.Run.Name, Units.Ms(ms), Units.Fps(1000 / ms)); }).ToList());
            return;
        }
        int i = Math.Min(curves[0].Curve.X.Length - 1, (int)(x / step)); ShowGuide(PixelX((i + 0.5) * step)); bool last = i == curves[0].Curve.X.Length - 1;
        ShowTip(p, last ? $"{Numbers.Show(i * step, "0.###")} ms and longer" : $"{Numbers.Show(i * step, "0.###")} to {Numbers.Show((i + 1) * step, "0.###")} ms", curves.Select(c => new TipRow(c.Run.Color, c.Run.Name, Units.Percent(c.Curve.Y[i]))).ToList());
    }
}
