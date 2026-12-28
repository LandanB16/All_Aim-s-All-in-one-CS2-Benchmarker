using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What most likely made a frame as long as it was.</summary>
public enum FrameLimit { Unknown, Cpu, Gpu, Waiting }

/// <summary>Everything that is known about one frame.</summary>
public sealed record FrameDetails(int Index, double Seconds, double FrameMs, double CpuMs, double GpuMs, double LatencyMs, double UsualMs)
{
    const double MostOfIt = 0.7;

    /// <summary>How many times longer than the frames around it.</summary>
    public double Times => UsualMs > 0 ? FrameMs / UsualMs : double.NaN;

    public FrameLimit Limit =>
        double.IsNaN(CpuMs) || double.IsNaN(GpuMs) ? FrameLimit.Unknown
        : Math.Max(CpuMs, GpuMs) < MostOfIt * FrameMs ? FrameLimit.Waiting
        : GpuMs > CpuMs ? FrameLimit.Gpu : FrameLimit.Cpu;

    public string Reason => Limit switch
    {
        FrameLimit.Gpu => "The graphics card was the limit. It worked for most of this frame.",
        FrameLimit.Cpu => "The processor was the limit. It worked for most of this frame.",
        FrameLimit.Waiting => "Neither processor nor graphics card worked for most of it. Something else held it up, for example a driver, Windows or another program.",
        _ => "This recording does not say how long the processor and the graphics card worked."
    };
}

/// <summary>The numbers of a part of a run, from its frames. NaN where the part has no frames.</summary>
public sealed record PartStats(int Frames, double Seconds, double AvgFps, double Low1, double Low01, double MedianMs, double LongestMs, int Stutters);

/// <summary>The measured part of one run, ready to be drawn. Times are in seconds from its beginning.</summary>
public sealed class RunData
{
    public SavedRun Run { get; }
    /// <summary>False when the measured part could not be found for certain.</summary>
    public bool Certain { get; }
    public double[] Seconds { get; }
    public double[] FrameMs { get; }
    public double[] CpuMs { get; }
    public double[] GpuMs { get; }
    public double[] LatencyMs { get; }
    /// <summary>All frame times, shortest first.</summary>
    public double[] Sorted { get; }
    public double Median { get; }
    public double Length => Seconds.Length > 0 ? Seconds[Seconds.Length - 1] : 0;
    public int Count => FrameMs.Length;

    public RunData(SavedRun run, Frame[] frames, bool certain)
    {
        Run = run; Certain = certain;
        double start = frames.Length > 0 ? frames[0].Time : 0;
        Seconds = Array.ConvertAll(frames, f => (f.Time - start) / 1000);
        FrameMs = Array.ConvertAll(frames, f => f.FrameTime);
        CpuMs = Array.ConvertAll(frames, f => f.CpuBusy);
        GpuMs = Array.ConvertAll(frames, f => f.GpuBusy);
        LatencyMs = Array.ConvertAll(frames, f => f.Latency > 0 ? f.Latency : double.NaN);
        Sorted = (double[])FrameMs.Clone(); Array.Sort(Sorted);
        Median = FrameStats.Percentile(Sorted, 0.5);
    }

    public static RunData Load(SavedRun run)
    {
        Frame[] all = FrameLog.Read(run.Recording);
        MeasuredPart part = MeasuredPart.Find(run.Recording, all, run.Test == TestKind.Dust2, run.Row);
        return new RunData(run, part.Cut(all), part.Certain);
    }

    /// <summary>The frame that is shown at a moment, or -1 when there are none.</summary>
    public int IndexAt(double second)
    {
        if (Seconds.Length == 0) return -1;
        int i = Array.BinarySearch(Seconds, second); if (i >= 0) return i;
        i = ~i;
        if (i == 0) return 0;
        if (i == Seconds.Length) return i - 1;
        return second - Seconds[i - 1] <= Seconds[i] - second ? i - 1 : i;
    }

    /// <summary>The longest frame between two moments, so that a click near a stutter finds it. -1 when there are none.</summary>
    public int LongestBetween(double from, double to) => HighestBetween(FrameMs, from, to);

    /// <summary>The frame with the highest of these values between two moments. -1 when there are none.</summary>
    public int HighestBetween(double[] values, double from, double to)
    {
        int best = -1;
        for (int i = FirstFrom(from); i < Seconds.Length && Seconds[i] <= to; i++) if (!double.IsNaN(values[i]) && (best < 0 || values[i] > values[best])) best = i;
        return best;
    }

    /// <summary>Average and highest value between two moments. NaN when there are none.</summary>
    public (double Mean, double Highest, int Count) Between(double[] values, double from, double to)
    {
        double sum = 0, high = double.NaN; int n = 0;
        for (int i = FirstFrom(from); i < Seconds.Length && Seconds[i] <= to; i++) { double v = values[i]; if (double.IsNaN(v)) continue; sum += v; n++; if (!(v <= high)) high = v; }
        return n == 0 ? (double.NaN, double.NaN, 0) : (sum / n, high, n);
    }

    /// <summary>The frame times between two moments, shortest first. For the whole run this is <see cref="Sorted"/> itself.</summary>
    public double[] SortedBetween(double from, double to)
    {
        int first = FirstFrom(from), after = AfterLast(to); if (first <= 0 && after >= FrameMs.Length) return Sorted;
        var part = new double[Math.Max(0, after - first)]; Array.Copy(FrameMs, first, part, 0, part.Length); Array.Sort(part); return part;
    }

    /// <summary>The numbers of the frames between two moments, calculated like those of a whole run. Stutters are counted like <see cref="Stutters"/> counts them.</summary>
    public PartStats Part(double from, double to, double stutterMs)
    {
        double[] sorted = SortedBetween(from, to); int n = sorted.Length; if (n == 0) return new PartStats(0, 0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 0);
        double sum = 0; foreach (double v in sorted) sum += v;
        int stutters = 0; foreach (int i in Stutters(stutterMs, int.MaxValue)) if (Seconds[i] >= from && Seconds[i] <= to) stutters++;
        return new PartStats(n, sum / 1000, 1000 * n / sum, FrameStats.LowFps(sorted, 0.01), FrameStats.LowFps(sorted, 0.001), FrameStats.Percentile(sorted, 0.5), sorted[n - 1], stutters);
    }

    /// <summary>The first frame after a moment.</summary>
    int AfterLast(double second) { int i = FirstFrom(second); while (i < Seconds.Length && Seconds[i] <= second) i++; return i; }

    int FirstFrom(double second) { int i = Array.BinarySearch(Seconds, second); return i >= 0 ? i : ~i; }

    public FrameDetails Details(int index)
    {
        // what is usual at this moment: the middle of the frames up to half a second before and after it
        int from = FirstFrom(Seconds[index] - 0.5), to = FirstFrom(Seconds[index] + 0.5);
        var near = new double[Math.Max(1, to - from)];
        Array.Copy(FrameMs, Math.Min(from, FrameMs.Length - near.Length), near, 0, near.Length);
        Array.Sort(near);
        return new FrameDetails(index, Seconds[index], FrameMs[index], CpuMs[index], GpuMs[index], LatencyMs[index], FrameStats.Percentile(near, 0.5));
    }

    /// <summary>
    /// The longest frames over a limit, longest first. Long frames that follow each other closely are one stutter, and only the longest of them counts.
    /// </summary>
    public List<int> Stutters(double limitMs, int most)
    {
        const double Apart = 0.05; // seconds
        var peaks = new List<int>(); int before = -1;
        for (int i = 0; i < FrameMs.Length; i++)
        {
            if (!(FrameMs[i] > limitMs)) continue;
            int last = peaks.Count - 1;
            // The time of a frame can be its beginning or its end, so the longer one of the two does not count as distance.
            if (last >= 0 && Seconds[i] - Seconds[before] - Math.Max(FrameMs[i], FrameMs[before]) / 1000 < Apart) { if (FrameMs[i] > FrameMs[peaks[last]]) peaks[last] = i; }
            else peaks.Add(i);
            before = i;
        }
        return peaks.OrderByDescending(i => FrameMs[i]).Take(most).ToList();
    }
}
