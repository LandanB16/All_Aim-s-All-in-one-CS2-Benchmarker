using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>
/// Every run of two sets as a dot on one line, in percent around the average of the baseline. Better is always at the right. Behind them, in the grain of the clouds, is the range in which the
/// real change lies: when it crosses the line in the middle, the change can also be none.
/// </summary>
sealed class RunDots : FrameworkElement
{
    /// <summary>The scales that are used, in percent to each side. Always the same few, so that two pictures can be compared.</summary>
    public static readonly IReadOnlyList<double> Spans = new double[] { 2, 5, 10, 20, 50 };
    static readonly Brush Grain = MakeGrain(Look.Color("After"));

    public RunDots() { Height = 22; UseLayoutRounding = true; SnapsToDevicePixels = true; RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified); }

    IReadOnlyList<double> before = Array.Empty<double>(), after = Array.Empty<double>(); (double From, double To)? range; double span = 20;

    /// <summary>All in percent of the baseline, and above 0 when it is better.</summary>
    public void Show(IReadOnlyList<double> before, IReadOnlyList<double> after, (double From, double To)? range, double span) { this.before = before; this.after = after; this.range = range; this.span = span; InvalidateVisual(); }

    /// <summary>The smallest scale on which the largest of these changes still has room to its side.</summary>
    public static double SpanFor(IEnumerable<double> changes) { double most = changes.Select(Math.Abs).DefaultIfEmpty(0).Max() * 1.25; return Spans.FirstOrDefault(s => s >= most) is double s and > 0 ? s : Spans[Spans.Count - 1]; }

    /// <summary>The values of the runs in percent of the average before, with better at the right.</summary>
    public static IReadOnlyList<double> InPercent(IEnumerable<double> values, double middle, bool higherIsBetter) => middle == 0 ? Array.Empty<double>() : values.Select(v => (higherIsBetter ? 1 : -1) * (v - middle) / Math.Abs(middle) * 100).ToList();

    double At(double percent) => Math.Round(ActualWidth / 2 + Math.Max(-1, Math.Min(1, percent / span)) * (ActualWidth / 2 - 7));

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, m = Math.Floor(ActualHeight / 2); if (w < 20) return;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); d.DrawRectangle(Look.Brush("Line"), null, new Rect(0, m, w, 1));
        if (range is (double a, double b))
        {
            double x0 = At(Math.Min(a, b)), x1 = At(Math.Max(a, b)); d.DrawRectangle(Grain, null, new Rect(x0, m - 3, Math.Max(1, x1 - x0), 7));
            foreach ((double value, double x) in new[] { (Math.Min(a, b), x0), (Math.Max(a, b), x1) }) if (Math.Abs(value) <= span) d.DrawRectangle(Look.Brush("After"), null, new Rect(x, m - 5, 1, 11)); // an end outside of the scale stays open
        }
        d.DrawRectangle(Look.Brush("Muted"), null, new Rect(Math.Round(w / 2), m - 8, 1, 17));
        foreach ((IReadOnlyList<double> runs, string color) in new[] { (before, "Before"), (after, "After") }) foreach (double v in runs) Dot(d, v, m + 0.5, Look.Brush(color));
    }

    /// <summary>A run outside of the scale is an arrow at its end, because its place would be wrong.</summary>
    void Dot(DrawingContext d, double value, double y, Brush color)
    {
        double x = At(value) + 0.5; if (Math.Abs(value) <= span) { d.DrawEllipse(Look.Brush("Void"), null, new Point(x, y), 5, 5); d.DrawEllipse(color, null, new Point(x, y), 3.6, 3.6); return; }
        double s = Math.Sign(value); var g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(new Point(x + 5 * s, y), true, true); c.LineTo(new Point(x - 2 * s, y - 4.5), true, false); c.LineTo(new Point(x - 2 * s, y + 4.5), true, false); }
        g.Freeze(); d.DrawGeometry(color, new Pen(Look.Brush("Void"), 1), g);
    }

    /// <summary>What the picture says, for a screen reader and for whoever cannot tell the colors apart.</summary>
    public string Said => string.Join(". ", new[] { Runs("Before", before), Runs("After", after), range is (double a, double b) ? $"The real change is between {Numbers.ShowPercent(Math.Min(a, b))} and {Numbers.ShowPercent(Math.Max(a, b))}" : "" }.Where(t => t.Length > 0));
    static string Runs(string name, IReadOnlyList<double> runs) => runs.Count == 0 ? "" : $"{name}: {string.Join(", ", runs.Select(Numbers.ShowPercent))}";
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer : FrameworkElementAutomationPeer { public Peer(RunDots of) : base(of) { } protected override string GetNameCore() => ((RunDots)Owner).Said; protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image; protected override string GetClassNameCore() => nameof(RunDots); }

    /// <summary>Dots by chance, a third of all, as the clouds are made of. The picture repeats after 64 of them, which nobody sees in a band this thin.</summary>
    static Brush MakeGrain(Color c)
    {
        const int Wide = 64, High = 7; var p = new byte[Wide * High * 4]; var r = new Random(5);
        for (int i = 0; i < p.Length; i += 4) if (r.NextDouble() < 0.36) { p[i] = (byte)(c.B * 0.68); p[i + 1] = (byte)(c.G * 0.68); p[i + 2] = (byte)(c.R * 0.68); p[i + 3] = 173; }
        var picture = System.Windows.Media.Imaging.BitmapSource.Create(Wide, High, 96, 96, PixelFormats.Pbgra32, null, p, Wide * 4); picture.Freeze();
        var b = new ImageBrush(picture) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Wide, High) }; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.NearestNeighbor); b.Freeze(); return b;
    }
}
