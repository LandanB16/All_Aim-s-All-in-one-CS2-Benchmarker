using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>A frame that took much longer than usual, and the longest driver routine that ran during it, if it is one of those that cs2-latency lists.</summary>
/// <param name="Seconds">After the latency monitor began to measure.</param>
public sealed record SlowFrame(double Seconds, double FrameMs, double UsualMs, string Driver, double Us)
{
    /// <summary>A routine that took only a small part of the extra time did not make the frame slow, even when both were at the same moment.</summary>
    public bool ByDriver => Us / 1000 >= 0.5 * (FrameMs - UsualMs);
}

/// <summary>
/// Puts the longest driver routines beside the frames of the same run. cs2-latency writes when each of them was, on the clock of the frame recording. LatencyMon does not say it.
/// </summary>
public static class DriverDelays
{
    const double Slow = 2, Block = 500; // times the usual length, and the milliseconds in which it is looked for

    /// <param name="longest">The table that cs2-latency writes.</param>
    /// <param name="seconds">How long it measured.</param>
    public static List<SlowFrame> Of(CsvTable longest, Frame[] recording, double seconds)
    {
        var routines = longest.Rows.Select(r => (At: r.Number("CounterMs"), In: r.Number("SecondsIn"), Us: r.Number("Us"), Driver: r["Driver"])).Where(r => r.At != null && r.In != null && r.Us != null).Select(r => (At: r.At!.Value, In: r.In!.Value, Us: r.Us!.Value, r.Driver)).ToList();
        if (routines.Count == 0) return new();
        double from = routines[0].At - 1000 * routines[0].In; Frame[] frames = FrameLog.Window(recording, from, from + 1000 * seconds); var usual = new Dictionary<int, double>();
        foreach (var block in frames.GroupBy(f => (int)((f.Time - from) / Block))) { double[] near = block.Select(f => f.FrameTime).ToArray(); Array.Sort(near); usual[block.Key] = FrameStats.Percentile(near, 0.5); }
        var slow = new List<SlowFrame>();
        for (int i = 0; i < frames.Length; i++)
        {
            Frame f = frames[i]; double normal = usual[(int)((f.Time - from) / Block)], end = i + 1 < frames.Length ? frames[i + 1].Time : f.Time + f.FrameTime; if (!(f.FrameTime >= Slow * normal)) continue;
            var during = routines.Where(r => r.At < end && r.At + r.Us / 1000 > f.Time).OrderByDescending(r => r.Us).FirstOrDefault(); slow.Add(new((f.Time - from) / 1000, f.FrameTime, normal, during.Driver ?? "", during.Us));
        }
        return slow;
    }

    public static string Say(IReadOnlyList<SlowFrame> slow)
    {
        if (slow.Count == 0) return "No frame of the latency run took twice as long as usual.";
        List<SlowFrame> held = slow.Where(s => s.ByDriver).OrderByDescending(s => s.Us).ToList(); string all = slow.Count == 1 ? "The only frame that took twice as long as usual" : $"{(held.Count == 0 ? "None" : Numbers.Write(held.Count))} of the {slow.Count} frames that took twice as long as usual";
        if (held.Count == 0) return slow.Count == 1 ? $"{all} was not held up by a long driver routine." : $"{all} was held up by a long driver routine, so look for another reason.";
        SlowFrame w = held[0]; string worst = $"{Numbers.Show(w.Seconds, "0.0")} s after the start, {w.Driver} kept a core busy for {Numbers.Show(w.Us, "0")} \u00B5s, and the frame of that moment took {Numbers.Show(w.FrameMs, "0.0")} ms instead of {Numbers.Show(w.UsualMs, "0.0")}.";
        return $"{all} had a long driver routine at the same moment. {(held.Count > 1 ? "The longest: " : "")}{worst}";
    }

    /// <summary>What the files beside the reports of a set say. Null when they are from LatencyMon or when the frames of these runs are gone.</summary>
    public static string? Beside(IEnumerable<string> reports) { List<List<SlowFrame>> all = reports.Select(In).OfType<List<SlowFrame>>().ToList(); return all.Count == 0 ? null : Say(all.SelectMany(s => s).ToList()); }

    static List<SlowFrame>? In(string report)
    {
        const string End = "-report.txt", Monitor = "-latencymon"; string prefix = report.Substring(0, report.Length - End.Length), table = prefix + "-longest.csv", frames = (prefix.EndsWith(Monitor, StringComparison.Ordinal) ? prefix.Substring(0, prefix.Length - Monitor.Length) : prefix) + ".csv";
        if (!File.Exists(table) || !File.Exists(frames)) return null; int seconds = DpcReport.Read(report).Seconds; CsvTable longest = CsvTable.Read(table); if (seconds <= 0 || longest.Rows.Count == 0) return null;
        try { Frame[] all = FrameLog.Read(frames, FrameLog.CounterTime); return Of(longest, all, seconds); } catch (InvalidDataException) { return null; } // the report is still good without it
    }
}
