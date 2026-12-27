using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Parity;

/// <summary>LatencyMon and cs2-latency over the same seconds. The referee is the number of DPCs that Windows itself counts for each CPU.</summary>
static unsafe class LatencyParity
{
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, uint* data, int size, out int needed);

    /// <summary>The DPCs of each CPU since the start of Windows.</summary>
    static long[] CountedByWindows()
    {
        const int Interrupts = 23, Fields = 6; int n = Environment.ProcessorCount; var a = new uint[n * Fields];
        fixed (uint* p = a) if (NtQuerySystemInformation(Interrupts, p, 4 * a.Length, out _) != 0) throw new InvalidOperationException("Windows did not tell how many DPCs there were");
        return Enumerable.Range(0, n).Select(i => (long)a[Fields * i + 1]).ToArray();
    }

    static double? Find(string text, string line) => Regex.Match(text, $@"(?m)^{Regex.Escape(line)}\s+([\d.]+)\s*$") is { Success: true } m ? Numbers.Read(m.Groups[1].Value) : null;

    /// <summary>The lines of the checklist for one measurement. Returns whether Windows dropped events of ours.</summary>
    static bool Lines(Checklist list, string original, string ours, double seconds, long[]? before, long[]? after)
    {
        string a = File.ReadAllText(original + "-report.txt"), b = File.ReadAllText(ours + "-report.txt"); DpcReport x = DpcReport.Parse(a), y = DpcReport.Parse(b); 
        list.Number("L2", "Measured time, s", x.Seconds, y.Seconds, 0, 1, "s", seconds);
        list.Number("L3", "Longest DPC, µs", x.LongestDpc, y.LongestDpc, 0.05, 2, "µs"); list.Text("L4", "Driver of the longest DPC", x.LongestDriver, y.LongestDriver);
        list.Number("L5", "Time in DPCs, %", x.TotalDpc, y.TotalDpc, 0.05, 0.02, "points"); list.Text("L6", "Driver with the most DPC time", x.TotalDriver, y.TotalDriver);
        list.Number("L7", "Longest ISR, all kinds, µs", x.LongestIsr, y.LongestIsr, 0.05, 2, "µs"); list.Number("L7", "Longest ISR of a line, µs", x.LongestIsr, Find(b, "ISRs of a line only, highest execution time (µs):"), 0.05, 2, "µs");
        for (int c = 0; c < y.Cpus.Count; c++)
        {
            list.Number("L8", $"CPU {c} DPC time, s", x.Cpus.FirstOrDefault(o => o.Cpu == c)?.Seconds, y.Cpus[c].Seconds, 0.05, 0.005, "s");
            list.Number("L13", $"CPU {c} DPC count", Find(a, $"CPU {c} DPC count:"), Find(b, $"CPU {c} DPC count:"), 0.05, 10, "", after == null || before == null ? null : after[c] - before[c]);
            list.Number("L15", $"CPU {c} ISR time, s", Find(a, $"CPU {c} ISR total execution time (s):"), Find(b, $"CPU {c} ISR total execution time (s):"), 0.05, 0.005, "s");
        }
        list.Number("L9", "Hard page faults", x.Faults, y.Faults, 0.05, 5, ""); list.Number("L10", "Interrupt to process, highest, µs", x.Process, y.Process, 0.5, 50, "µs");
        list.Number("L16", "Interrupt to DPC, highest, µs", Find(a, "Highest measured interrupt to DPC latency (µs):"), Find(b, "Highest measured interrupt to DPC latency (µs):"), 0.5, 50, "µs");
        return b.Contains("Windows dropped");
    }

    /// <summary>For two reports of the same run of the game.</summary>
    public static void Compare(string original, string ours, double seconds, string output)
    {
        var list = new Checklist(); bool lost = Lines(list, original, ours, seconds, null, null);
        list.Save(output, "LatencyMon and cs2-latency while CS2 runs", $"{DateTime.Now:yyyy-MM-dd HH:mm}, {Checklist.N(seconds, "0")} s of the flight over Dust2, both at the same time", $"Windows dropped events of ours: {(lost ? "yes" : "no")}");
    }

    public static void Run(string program, string folder, int seconds, int runs)
    {
        var list = new Checklist(); var at = new Installation { OwnLatency = program, Session = "CS2BenchParity", StateFolder = Path.GetTempPath() }; Directory.CreateDirectory(folder); long lost = 0;
        for (int run = 1; run <= runs; run++)
        {
            list.Run = run; string original = Path.Combine(folder, $"latency-{run}-original"), ours = Path.Combine(folder, $"latency-{run}-ours"); using var stop = new StopSignal("CS2Parity-" + Guid.NewGuid().ToString("N")); long[] before, after; double late = 0;
            using (OwnLatency own = OwnLatency.Open(at, ours, stop)) using (LatencyMon latmon = LatencyMon.Open(at, stop))
                try
                {
                    latmon.StartMeasuring(); var t = Stopwatch.StartNew(); own.StartMeasuring(); late = t.Elapsed.TotalMilliseconds; before = CountedByWindows();
                    stop.Wait(1000 * seconds);
                    latmon.StopMeasuring(); after = CountedByWindows(); t.Restart(); own.StopMeasuring();
                    stop.Wait(500); latmon.Save(original); own.Save(ours);
                }
                finally { latmon.Close(); own.Close(); }
            list.Fact("L1", "Answer to a start, ms", "click", Checklist.N(late), "250 ms", late <= 250); if (Lines(list, original, ours, seconds, before, after)) lost++;
        }
        list.Save(Path.Combine(folder, "latency.md"), "LatencyMon and cs2-latency", $"{DateTime.Now:yyyy-MM-dd HH:mm}, {runs} runs of {seconds} s, both at the same time", "Referee for the DPC counts: the counter of Windows itself (SystemInterruptInformation)", $"Runs in which Windows dropped events of ours: {lost}");
    }
}
