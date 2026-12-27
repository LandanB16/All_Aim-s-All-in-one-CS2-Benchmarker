using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>Points of a line or a row of bars.</summary>
public sealed record Curve(double[] X, double[] Y);

public static class GraphMath
{
    /// <summary>
    /// FPS along the way: the frames of the last <paramref name="window"/> seconds divided by the time they took. One point every tenth of a second.
    /// </summary>
    public static Curve Fps(RunData run, double window)
    {
        const double Step = 0.1;
        int n = run.Count; var x = new List<double>(); var y = new List<double>();
        int from = 0, to = 0; double sum = 0;
        for (double at = window / 2; at <= run.Length - window / 2 + 1e-9; at += Step)
        {
            while (to < n && run.Seconds[to] <= at + window / 2) sum += run.FrameMs[to++];
            while (from < to && run.Seconds[from] < at - window / 2) sum -= run.FrameMs[from++];
            if (to > from && sum > 0) { x.Add(at); y.Add(1000.0 * (to - from) / sum); }
        }
        return new Curve(x.ToArray(), y.ToArray());
    }

    /// <summary>
    /// The average of a value in steps of time, so that a line of a hundred thousand frames can be read. Steps without a value are left out.
    /// </summary>
    public static Curve Average(double[] seconds, double[] values, double step)
    {
        if (!(step > 0)) throw new ArgumentOutOfRangeException(nameof(step));
        var x = new List<double>(); var y = new List<double>(); long group = long.MinValue; double sum = 0; int n = 0;
        void Finish() { if (n > 0) { x.Add((group + 0.5) * step); y.Add(sum / n); } sum = 0; n = 0; }
        for (int i = 0; i < seconds.Length; i++)
        {
            long at = (long)Math.Floor(seconds[i] / step); // a whole number, so that rounding can never leave a frame between two steps
            if (at != group) { Finish(); group = at; }
            if (!double.IsNaN(values[i])) { sum += values[i]; n++; }
        }
        Finish();
        return new Curve(x.ToArray(), y.ToArray());
    }

    /// <summary>
    /// Lowest, highest and average value for each column of pixels between two moments. A hundred thousand frames do not fit into a thousand pixels: drawn
    /// one by one they would only be a solid block. Columns without a frame are NaN.
    /// </summary>
    public static (double[] Low, double[] High, double[] Mean) Columns(double[] seconds, double[] values, double from, double to, int columns)
    {
        double[] low = Empty(columns), high = Empty(columns), mean = Empty(columns); var count = new int[columns]; var sum = new double[columns];
        if (!(to > from) || columns < 1) return (low, high, mean);
        int i = Array.BinarySearch(seconds, from); if (i < 0) i = ~i;
        for (; i < seconds.Length && seconds[i] <= to; i++)
        {
            double v = values[i]; if (double.IsNaN(v)) continue;
            int c = Math.Min(columns - 1, (int)((seconds[i] - from) / (to - from) * columns));
            if (count[c]++ == 0) { low[c] = high[c] = v; } else { if (v < low[c]) low[c] = v; if (v > high[c]) high[c] = v; }
            sum[c] += v;
        }
        for (int c = 0; c < columns; c++) if (count[c] > 0) mean[c] = sum[c] / count[c];
        return (low, high, mean);
    }

    static double[] Empty(int n) { var a = new double[n]; for (int i = 0; i < n; i++) a[i] = double.NaN; return a; }

    /// <summary>A width for the bars of the spread that people would choose, so that about <paramref name="bars"/> of them fit below <paramref name="top"/>.</summary>
    public static double NiceStep(double top, int bars)
    {
        double raw = top / Math.Max(1, bars); if (!(raw > 0)) return 0.1;
        double unit = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (double k in new[] { 1, 2, 2.5, 5, 10 }) if (k * unit >= raw * 0.999) return k * unit;
        return 10 * unit;
    }

    /// <summary>How many percent of all frames have a frame time within each step. The last step also has everything above it.</summary>
    public static Curve Spread(double[] sorted, double step, double top)
    {
        int bars = Math.Max(1, (int)Math.Ceiling(top / step - 1e-9)); var x = new double[bars]; var y = new double[bars];
        for (int i = 0; i < bars; i++) x[i] = (i + 0.5) * step;
        foreach (double v in sorted) y[Math.Min(bars - 1, Math.Max(0, (int)(v / step)))]++;
        if (sorted.Length > 0) for (int i = 0; i < bars; i++) y[i] = 100 * y[i] / sorted.Length;
        return new Curve(x, y);
    }

    // ---------- percentiles ----------

    /// <summary>
    /// Where a percentile stands on an axis that gives 90, 99, 99.9 and 99.99 % the same distance from each other. The slowest frames are what
    /// this graph is about, and on a normal axis they would all be in its last pixel.
    /// </summary>
    public static double Nines(double share) => -Math.Log10(Math.Max(1e-9, 1 - share));

    public static double FromNines(double position) => 1 - Math.Pow(10, -position);

    public static readonly (double Position, string Label)[] NinesTicks =
        new[] { (0.5, "50"), (0.9, "90"), (0.99, "99"), (0.999, "99.9"), (0.9999, "99.99") }.Select(t => (Nines(t.Item1), t.Item2)).ToArray();

    /// <summary>The frame time of each percentile, up to the last one that at least one whole frame stands for.</summary>
    public static Curve Percentiles(double[] sorted, int points = 240)
    {
        if (sorted.Length == 0) return new Curve(Array.Empty<double>(), Array.Empty<double>());
        double top = Nines(1 - 1.0 / Math.Max(2, sorted.Length)); var x = new double[points]; var y = new double[points];
        for (int i = 0; i < points; i++) { x[i] = top * i / (points - 1); y[i] = FrameStats.Percentile(sorted, FromNines(x[i])); }
        return new Curve(x, y);
    }
}
