using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Parity;

/// <summary>
/// Compares two recordings of the same frames, one by CapFrameX's PresentMon and one by ours. A frame is found again by its start on the counter of the PC, which both write. Windows stamps every event once for each session, so the times differ by some ten-thousandths of a millisecond. The first and
/// the last second are left out, because the two programs do not begin and end together.
/// </summary>
static class FrameParity
{

    static (string[] Head, List<string[]> Rows) Read(string file)
    {
        using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); string[] head = (r.ReadLine() ?? "").TrimStart('\uFEFF').Split(','); var rows = new List<string[]>();
        while (r.ReadLine() is string line) { string[] c = line.Split(','); if (c.Length == head.Length) rows.Add(c); } return (head, rows);
    }

    public static void Compare(string original, string ours, string output)
    {
        var (h1, a) = Read(original); var (h2, b) = Read(ours); var list = new Checklist(); int T(string[] h) => Array.IndexOf(h, "CPUStartQPCTimeInMs"); double V(string s) => double.TryParse(s, System.Globalization.NumberStyles.Float, Numbers.Invariant, out double v) ? v : double.NaN;
        list.Fact("P10", "Columns", string.Join(" ", h1), string.Join(" ", h2), "same list", h1.SequenceEqual(h2)); int t1 = T(h1), t2 = T(h2);
        double from = Math.Max(V(a[0][t1]), V(b[0][t2])) + 1000, to = Math.Min(V(a[^1][t1]), V(b[^1][t2])) - 1000; a = a.Where(r => V(r[t1]) >= from && V(r[t1]) <= to).ToList(); b = b.Where(r => V(r[t2]) >= from && V(r[t2]) <= to).ToList();
        int chain1 = Array.IndexOf(h1, "SwapChainAddress"), chain2 = Array.IndexOf(h2, "SwapChainAddress"); const double Near = 0.01; var chains = b.GroupBy(r => r[chain2]).ToDictionary(g => g.Key, g => g.OrderBy(r => V(r[t2])).ToList());
        var pairs = new List<(string[] A, string[] B)>(); foreach (var same in a.GroupBy(r => r[chain1])) { if (!chains.TryGetValue(same.Key, out var other)) continue; int k = 0; foreach (string[] r in same.OrderBy(r => V(r[t1]))) { double t = V(r[t1]); while (k < other.Count && V(other[k][t2]) < t - Near) k++; if (k < other.Count && V(other[k][t2]) <= t + Near) pairs.Add((r, other[k++])); } }
        double share = 100.0 * pairs.Count / Math.Max(a.Count, b.Count);
        list.Fact("P1", "Frames in both files", $"{a.Count}", $"{b.Count}, {Checklist.N(share, "0.000")} % found again", "99.9 %", share >= 99.9);
        foreach (string column in h1.Where(c => h2.Contains(c) && c is not ("TimeInMs" or "AnimationTime"))) // these two count from the start of the recording
        {
            int i = Array.IndexOf(h1, column), j = Array.IndexOf(h2, column); double allowed = column is "CPUStartQPCTimeInMs" or "MsBetweenPresents" ? 0.001 : 0.01, worst = 0; int equal = 0;
            foreach (var (x, y) in pairs) { if (x[i] == y[j]) { equal++; continue; } double d = Math.Abs(V(x[i]) - V(y[j])); if (d <= allowed) equal++; if (d > worst) worst = d; }
            double part = pairs.Count > 0 ? 100.0 * equal / pairs.Count : 0; string id = column switch { "CPUStartQPCTimeInMs" => "P2", "MsBetweenPresents" => "P3", "MsCPUBusy" or "MsGPUBusy" => "P4", "MsPCLatency" => "P5", "SwapChainAddress" or "PresentMode" => "P6", _ => "P10" };
            list.Fact(id, column, "", $"{Checklist.N(part, "0.000")} % the same{(worst > 0 ? $", largest difference {Checklist.N(worst)}" : "")}", id is "P10" ? "99.9 %, 0.01" : $"99.9 %, {Checklist.N(allowed)}", part >= 99.9);
        }
        Frame[] f = FrameLog.Window(FrameLog.Read(original), from, to), g = FrameLog.Window(FrameLog.Read(ours), from, to); var s = FrameStats.Measure(f).ToCells().ToList(); var u = FrameStats.Measure(g).ToCells().ToDictionary(c => c.Key, c => c.Value);
        foreach (var c in s) { double x = V(c.Value), y = V(u[c.Key]); if (double.IsNaN(x)) list.Text("P7", c.Key, c.Value, u[c.Key]); else list.Number("P7", c.Key, x, y, 0.001, 0, ""); }
        list.Save(output, "PresentMon of CapFrameX and cs2-frames", $"{DateTime.Now:yyyy-MM-dd HH:mm}, both recorded the same {Checklist.N((to - from) / 1000, "0")} s");
    }
}
