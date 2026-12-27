using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What the overlay shows. Null for what is not known.</summary>
public sealed record LiveReading(double? LatencyMs, double? Fps, double? Cpu, double? Gpu)
{
    public IEnumerable<(string Name, string Value)> Lines()
    {
        static string Show(double? v, string unit) => v is double n ? $"{Numbers.Show(n, unit == "ms" && n < 10 ? "0.0" : "0")}{(unit.Length > 0 ? " " + unit : "")}" : "-";
        yield return ("Latency", Show(LatencyMs, "ms")); yield return ("CPU", Show(Cpu, "%")); yield return ("GPU", Show(Gpu, "%")); yield return ("FPS", Show(Fps, ""));
    }
}

/// <summary>Reads the lines of PresentMon while they are written, and gives the averages of the last second.</summary>
public sealed class LiveFrames
{
    const double Span = 1000; // ms
    readonly Queue<(double Time, double? Latency)> frames = new(); double length; int time = -1, latency = -1, columns; double heard = double.MinValue;

    /// <param name="now">In seconds of any clock.</param>
    public void Add(string line, double now)
    {
        string[] cells = line.Split(',');
        if (time < 0) { time = Array.IndexOf(cells, "MsBetweenPresents"); latency = Array.IndexOf(cells, "MsPCLatency"); columns = cells.Length; return; } // what PresentMon says before its table has no such column
        if (cells.Length != columns || Numbers.Read(cells[time]) is not double ms || ms <= 0) return;
        frames.Enqueue((ms, latency >= 0 && Numbers.Read(cells[latency]) is double l && l > 0 ? l : null)); length += ms; heard = now;
        while (frames.Count > 1 && length - frames.Peek().Time >= Span) length -= frames.Dequeue().Time;
    }

    /// <summary>Both are null when no frame has come for two seconds.</summary>
    public (double? Fps, double? LatencyMs) Read(double now)
    {
        if (frames.Count == 0 || now - heard > 2) { frames.Clear(); length = 0; return (null, null); }
        List<double> known = frames.Where(f => f.Latency != null).Select(f => f.Latency!.Value).ToList(); return (1000 * frames.Count / length, known.Count > 0 ? known.Average() : null);
    }
}

/// <summary>How busy the graphics card is, as the Task Manager counts it: the busiest of its engines, with all programs together.</summary>
public static class GpuLoad
{
    /// <param name="counters">The names of Windows, such as "pid_12_luid_0x0_0x1_phys_0_eng_3_engtype_3D", and their percent.</param>
    public static double? Of(IEnumerable<(string Name, double Percent)> counters)
    {
        List<double> engines = counters.Where(c => c.Name.IndexOf("_luid_", StringComparison.Ordinal) >= 0).GroupBy(c => c.Name.Substring(c.Name.IndexOf("_luid_", StringComparison.Ordinal))).Select(g => g.Sum(c => c.Percent)).ToList();
        return engines.Count > 0 ? Math.Min(100, engines.Max()) : null;
    }
}
