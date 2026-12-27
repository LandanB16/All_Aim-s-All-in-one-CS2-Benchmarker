using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public sealed record CpuDpc(int Cpu, double Seconds);

/// <summary>What the report of LatencyMon says, or that of our own program. LatencyMon names only the worst driver, not all of them.</summary>
public sealed class DpcReport
{
    public const string LatencyMon = "LatencyMon", Own = "cs2-latency";

    /// <summary>The program that wrote it: <see cref="LatencyMon"/> or <see cref="Own"/>.</summary>
    public string Program { get; private init; } = LatencyMon;
    /// <summary>How long it measured.</summary>
    public int Seconds { get; private init; }
    public IReadOnlyList<CpuDpc> Cpus { get; private init; } = Array.Empty<CpuDpc>();
    public int? TopCpu { get; private init; }
    /// <summary>The share of all DPC work that the busiest core did, and how much of its own time that was. Both in percent.</summary>
    public double TopShare { get; private init; }
    public double TopLoad { get; private init; }
    public double? LongestDpc { get; private init; }
    public string LongestDriver { get; private init; } = "";
    public double? TotalDpc { get; private init; }
    public string TotalDriver { get; private init; } = "";
    public double? LongestIsr { get; private init; }
    public double? Process { get; private init; }
    public double? Faults { get; private init; }

    /// <summary>How many runs these are the averages of, and the longest DPC of all of them.</summary>
    public int Runs { get; private init; } = 1;
    public double? HighestDpc { get; private init; }

    public static DpcReport Read(string file) => Parse(File.ReadAllText(file));

    /// <summary>The averages of several runs. The drivers are those of the run with the highest value.</summary>
    public static DpcReport Average(IReadOnlyList<DpcReport> all)
    {
        if (all.Count == 1) return all[0];
        double? Mean(Func<DpcReport, double?> of) { double[] v = all.Select(of).OfType<double>().ToArray(); return v.Length > 0 ? v.Average() : null; } DpcReport Worst(Func<DpcReport, double?> of) => all.OrderByDescending(r => of(r) ?? -1).First();
        List<CpuDpc> cpus = all.SelectMany(r => r.Cpus).GroupBy(c => c.Cpu).OrderBy(g => g.Key).Select(g => new CpuDpc(g.Key, g.Average(c => c.Seconds))).ToList(); int seconds = (int)Math.Round(all.Average(r => r.Seconds)); var (top, share, load) = Busiest(cpus, seconds); DpcReport longest = Worst(r => r.LongestDpc);
        return new DpcReport
        {
            Program = all[0].Program, Runs = all.Count, Seconds = seconds, Cpus = cpus, TopCpu = top, TopShare = share, TopLoad = load, LongestDpc = Mean(r => r.LongestDpc), HighestDpc = longest.LongestDpc, LongestDriver = longest.LongestDriver,
            TotalDpc = Mean(r => r.TotalDpc), TotalDriver = Worst(r => r.TotalDpc).TotalDriver, LongestIsr = Mean(r => r.LongestIsr), Process = Mean(r => r.Process), Faults = Mean(r => r.Faults)
        };
    }

    static (int? Cpu, double Share, double Load) Busiest(IReadOnlyList<CpuDpc> cpus, int seconds)
    {
        double sum = cpus.Sum(c => c.Seconds); CpuDpc? top = cpus.OrderByDescending(c => c.Seconds).FirstOrDefault(); return (top?.Cpu, top != null && sum > 0 ? 100 * top.Seconds / sum : 0, top != null && seconds > 0 ? 100 * top.Seconds / seconds : 0);
    }

    public static DpcReport Parse(string text)
    {
        text = Regex.Replace(text, @"(?<=\d),(?=\d)", "."); // LatencyMon writes its numbers with the decimal sign of Windows
        double? Number(string start) { Match m = Regex.Match(text, $@"(?m)^{start}[^:\r\n]*?:?\s{{2,}}([\d.]+)\s*$"); return m.Success ? Numbers.Read(m.Groups[1].Value) : null; }
        string Driver(string start) { Match m = Regex.Match(text, $@"(?m)^{start}\s*:\s*(\S+\.\w+)"); return m.Success ? m.Groups[1].Value : ""; }
        int seconds = MeasuredSeconds(text);
        List<CpuDpc> cpus = Regex.Matches(text, @"(?m)^CPU (\d+) DPC total execution time \(s\):\s*([\d.]+)").Cast<Match>()
            .Select(m => new CpuDpc(int.Parse(m.Groups[1].Value, Numbers.Invariant), Numbers.Read(m.Groups[2].Value) ?? 0)).ToList();
        var (top, share, load) = Busiest(cpus, seconds); double? longest = Number("Highest DPC routine execution time");
        return new DpcReport
        {
            Program = ProgramOf(text), Seconds = seconds, Cpus = cpus, TopCpu = top, TopShare = share, TopLoad = load,
            LongestDpc = longest, HighestDpc = longest, LongestDriver = Driver("Driver with highest DPC routine execution time"),
            TotalDpc = Number("Total time spent in DPCs"), TotalDriver = Driver("Driver with highest DPC total execution time"),
            LongestIsr = Number("Highest ISR routine execution time"), Process = Number("Highest measured interrupt to process latency"), Faults = Number("Total number of hard pagefaults")
        };
    }

    /// <summary>How many events Windows dropped while our own program measured. LatencyMon does not say it.</summary>
    public static long Dropped(string text) => Regex.Match(text, @"(?m)^Windows dropped (\d+) events") is { Success: true } m && long.TryParse(m.Groups[1].Value, out long n) ? n : 0;

    /// <summary>Our own program says in the first line that it wrote the report.</summary>
    public static string ProgramOf(string text) => text.StartsWith("CS2 Benchmark latency report", StringComparison.Ordinal) ? Own : LatencyMon;

    /// <summary>Both programs write how long they measured into their report. 0 when it does not say.</summary>
    public static int MeasuredSeconds(string text)
    {
        Match t = Regex.Match(text, @"analyzing your system for\s+(\d+):(\d+):(\d+)");
        int Part(int i) => int.Parse(t.Groups[i].Value, Numbers.Invariant);
        return t.Success ? Part(1) * 3600 + Part(2) * 60 + Part(3) : 0;
    }

    public static List<ComparedValue> Compare(DpcReport before, DpcReport after)
    {
        const string us = "\u00B5s";
        var result = new List<ComparedValue>
        {
            new("Longest DPC", us, before.LongestDpc, after.LongestDpc), new("Time in DPCs, all cores", "%", before.TotalDpc, after.TotalDpc),
            new("Longest interrupt (ISR)", us, before.LongestIsr, after.LongestIsr), new("Longest wait of a program", us, before.Process, after.Process)
        };
        if (before.Seconds > 0 && after.Seconds > 0)
            foreach (CpuDpc c in before.Cpus)
                if (after.Cpus.FirstOrDefault(o => o.Cpu == c.Cpu) is CpuDpc other)
                    result.Add(new ComparedValue($"CPU {c.Cpu}, time in DPCs", "%", 100 * c.Seconds / before.Seconds, 100 * other.Seconds / after.Seconds));
        result.Add(new ComparedValue("Hard page faults", "", before.Faults, after.Faults, main: false));
        return result;
    }

    /// <summary>What one has to know to read the comparison.</summary>
    public static string Note(DpcReport before, DpcReport after)
    {
        string drivers = $"Longest DPC: {before.LongestDriver}, then {after.LongestDriver}. Most DPC time: {before.TotalDriver}, then {after.TotalDriver}.";
        if (before.Program != after.Program) return $"The numbers cannot be compared, because {before.Program} measured before and {after.Program} after, and {LatencyMon} misses many DPCs and ignores interrupts that are sent as messages. {drivers}";
        string highest = after.Runs > 1 && after.HighestDpc is double h ? $"The longest DPC of all newer runs was {Numbers.Show(h, "0")} \u00B5s. " : "";
        return $"{(before.Runs == 1 && after.Runs == 1 ? $"One {after.Program} run each" : $"Averages of {before.Runs} {after.Program} run{(before.Runs == 1 ? "" : "s")} before and {after.Runs} after")}, so small differences can be chance. {highest}{drivers}{(after.Program == LatencyMon ? " The report names only these drivers." : "")}";
    }
}
