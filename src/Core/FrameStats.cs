using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>The numbers of one measured part. They are rounded the way they are saved.</summary>
public sealed class FrameStats
{
    public int Frames { get; init; }
    public double Seconds { get; init; }
    public double AvgFps { get; init; }
    public double P1Fps { get; init; }
    public double Low1 { get; init; }
    public double Low01 { get; init; }
    public double MedianMs { get; init; }
    public double P99Ms { get; init; }
    public double LongestMs { get; init; }
    public int Over5ms { get; init; }
    public int Over8ms { get; init; }
    public double SlowPercent { get; init; }
    public double StdDevMs { get; init; }
    /// <summary>How much a frame time differs from the one before it, on average. An uneven rhythm is felt even when no single frame is slow.</summary>
    public double ChangeMs { get; init; }
    /// <summary>Null when the recording does not have it. The same goes for the next two.</summary>
    public double? CpuBusyMs { get; init; }
    public double? GpuBusyMs { get; init; }
    public double? GpuBoundPercent { get; init; }
    public double LatencyMs { get; init; }
    public double LatencyP99Ms { get; init; }
    public string PresentMode { get; init; } = "";
    public double ModePercent { get; init; }

    public static FrameStats Measure(Frame[] frames)
    {
        int n = frames.Length;
        if (n < 100) throw new InvalidDataException($"Only {n} frames were recorded in the measured part");

        var times = new double[n]; var latency = new List<double>(n); var modes = new Dictionary<string, int>();
        double sum = 0, cpu = 0, gpu = 0, change = 0; int busy = 0, gpuBound = 0, over5 = 0, over8 = 0;
        for (int i = 0; i < n; i++)
        {
            Frame f = frames[i];
            times[i] = f.FrameTime; sum += f.FrameTime; if (i > 0) change += Math.Abs(f.FrameTime - frames[i - 1].FrameTime);
            modes.TryGetValue(f.Mode, out int m); modes[f.Mode] = m + 1;
            if (f.FrameTime > 5) over5++;
            if (f.FrameTime > 8) over8++;
            if (f.Latency > 0) latency.Add(f.Latency);
            if (!double.IsNaN(f.CpuBusy + f.GpuBusy)) { busy++; cpu += f.CpuBusy; gpu += f.GpuBusy; if (f.GpuBusy > f.CpuBusy) gpuBound++; }
        }
        Array.Sort(times); latency.Sort();

        double median = Percentile(times, 0.5), mean = sum / n, square = 0;
        foreach (double x in times) square += (x - mean) * (x - mean);
        int slow = 0;
        for (int i = n - 1; i >= 0 && times[i] > 2.5 * median; i--) slow++;
        double? PerFrame(double total, int digits) => busy > 0 ? Math.Round(total / busy, digits) : null;
        var mode = modes.OrderByDescending(p => p.Value).First();

        return new FrameStats
        {
            Frames = n, Seconds = Math.Round(sum / 1000, 2),
            AvgFps = Math.Round(1000 * n / sum, 1), P1Fps = Math.Round(1000 / Percentile(times, 0.99), 1),
            Low1 = Math.Round(LowFps(times, 0.01), 1), Low01 = Math.Round(LowFps(times, 0.001), 1),
            MedianMs = Math.Round(median, 3), P99Ms = Math.Round(Percentile(times, 0.99), 3), LongestMs = Math.Round(times[n - 1], 2),
            Over5ms = over5, Over8ms = over8, SlowPercent = Math.Round(100.0 * slow / n, 2), StdDevMs = Math.Round(Math.Sqrt(square / n), 3), ChangeMs = Math.Round(change / (n - 1), 3),
            CpuBusyMs = PerFrame(cpu, 3), GpuBusyMs = PerFrame(gpu, 3), GpuBoundPercent = PerFrame(100.0 * gpuBound, 1),
            LatencyMs = Math.Round(Percentile(latency, 0.5), 2), LatencyP99Ms = Math.Round(Percentile(latency, 0.99), 2),
            PresentMode = mode.Key, ModePercent = Math.Round(100.0 * mode.Value / n, 1)
        };
    }

    /// <summary>The value below which a share of all sorted values lies. NaN when there are none.</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double share)
    {
        if (sorted.Count == 0) return double.NaN;
        double at = (sorted.Count - 1) * share; int low = (int)Math.Floor(at), high = Math.Min(low + 1, sorted.Count - 1);
        return sorted[low] + (sorted[high] - sorted[low]) * (at - low);
    }

    /// <summary>Average FPS of the slowest share of frames. This is CapFrameX's "x% low average".</summary>
    public static double LowFps(IReadOnlyList<double> sorted, double share)
    {
        int k = (int)Math.Max(1, Math.Floor(sorted.Count * share)); double sum = 0;
        for (int i = sorted.Count - k; i < sorted.Count; i++) sum += sorted[i];
        return 1000 * k / sum;
    }

    /// <summary>What the PowerShell version does not have, after the columns that both have.</summary>
    public IEnumerable<KeyValuePair<string, string>> ToAllCells() => ToCells().Append(new(nameof(ChangeMs), Numbers.Write(ChangeMs)));

    /// <summary>The columns of the results file, in their order.</summary>
    public IEnumerable<KeyValuePair<string, string>> ToCells()
    {
        KeyValuePair<string, string> Cell(string name, string value) => new(name, value);
        yield return Cell(nameof(Frames), Frames.ToString(Numbers.Invariant));
        yield return Cell(nameof(Seconds), Numbers.Write(Seconds));
        yield return Cell(nameof(AvgFps), Numbers.Write(AvgFps));
        yield return Cell(nameof(P1Fps), Numbers.Write(P1Fps));
        yield return Cell(nameof(Low1), Numbers.Write(Low1));
        yield return Cell(nameof(Low01), Numbers.Write(Low01));
        yield return Cell(nameof(MedianMs), Numbers.Write(MedianMs));
        yield return Cell(nameof(P99Ms), Numbers.Write(P99Ms));
        yield return Cell(nameof(LongestMs), Numbers.Write(LongestMs));
        yield return Cell(nameof(Over5ms), Over5ms.ToString(Numbers.Invariant));
        yield return Cell(nameof(Over8ms), Over8ms.ToString(Numbers.Invariant));
        yield return Cell(nameof(SlowPercent), Numbers.Write(SlowPercent));
        yield return Cell(nameof(StdDevMs), Numbers.Write(StdDevMs));
        yield return Cell(nameof(CpuBusyMs), Numbers.Write(CpuBusyMs));
        yield return Cell(nameof(GpuBusyMs), Numbers.Write(GpuBusyMs));
        yield return Cell(nameof(GpuBoundPercent), Numbers.Write(GpuBoundPercent));
        yield return Cell(nameof(LatencyMs), Numbers.Write(LatencyMs));
        yield return Cell(nameof(LatencyP99Ms), Numbers.Write(LatencyP99Ms));
        yield return Cell(nameof(PresentMode), PresentMode);
        yield return Cell(nameof(ModePercent), Numbers.Write(ModePercent));
    }
}
