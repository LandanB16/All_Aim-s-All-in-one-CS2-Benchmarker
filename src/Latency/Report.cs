using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace Cs2Benchmark.Latency;

/// <summary>
/// Writes the results. The lines with numbers are built like those of LatencyMon, so that the app reads both.
///   prefix-report.txt      everything, to read
///   prefix-drivers.csv     one line per driver
///   prefix-processes.csv   one line per program with hard page faults
///   prefix-longest.csv     the longest routines and when they were, on the clock of the frame recordings
/// </summary>
sealed class Report
{
    const double LongDpc = 500, LongWait = 1000; const string Line = "________________________________________________________________";
    readonly Measurement m; readonly uint lost; readonly double seconds; readonly List<Driver> drivers; readonly List<FaultedProgram> programs; readonly Work dpc = new(), isr = new();

    public Report(Measurement m, uint lost)
    {
        this.m = m; this.lost = lost; seconds = m.Seconds; drivers = m.Drivers.Append(m.Unknown).Where(d => d.Dpc.Count + d.Isr.Count > 0).OrderByDescending(d => d.Dpc.Total).ThenByDescending(d => d.Isr.Total).ToList();
        programs = m.Programs.Values.Concat(m.Ended).Where(p => p.Faults > 0).OrderByDescending(p => p.Faults).ToList(); foreach (CpuWork c in m.Cpus) { dpc.Add(c.Dpc); isr.Add(c.Isr); }
    }

    static string N(double v, string format = "0.000000") => v.ToString(format, CultureInfo.InvariantCulture);
    static string N(long v) => v.ToString(CultureInfo.InvariantCulture);
    /// <summary>The share of the time of all CPUs.</summary>
    double Percent(double us) => seconds > 0 ? us / 1e4 / seconds / m.Cpus.Length : 0;

    public void Save(string prefix)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(prefix))!; Directory.CreateDirectory(folder); var text = new UTF8Encoding(true);
        File.WriteAllText(prefix + "-report.txt", Text(), text); File.WriteAllLines(prefix + "-drivers.csv", DriverLines(), text); File.WriteAllLines(prefix + "-processes.csv", ProgramLines(), text); File.WriteAllLines(prefix + "-longest.csv", LongestLines(), text);
    }

    // ---------- tables ----------

    static string Csv(params string[] cells) => string.Join(",", cells.Select(c => c.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? $"\"{c.Replace("\"", "\"\"")}\"" : c));

    IEnumerable<string> DriverLines()
    {
        yield return "Driver,Description,Company,Version,DpcCount,DpcLongestUs,DpcTotalMs,DpcPercent,IsrCount,IsrLongestUs,IsrTotalMs,IsrPercent,Path";
        foreach (Driver d in drivers) { var (what, who, version) = About(d); yield return Csv(d.File, what, who, version, N(d.Dpc.Count), N(d.Dpc.Longest, "0.###"), N(d.Dpc.Total / 1000), N(Percent(d.Dpc.Total)), N(d.Isr.Count), N(d.Isr.Longest, "0.###"), N(d.Isr.Total / 1000), N(Percent(d.Isr.Total)), RealPath(d.Path)); }
    }

    IEnumerable<string> ProgramLines()
    {
        yield return "Process,Id,HardPageFaults,LongestMs,TotalMs";
        foreach (FaultedProgram p in programs) yield return Csv(p.Name, p.Id == uint.MaxValue ? "" : N(p.Id), N(p.Faults), N(p.Longest / 1000, "0.###"), N(p.Total / 1000, "0.###"));
    }

    IEnumerable<string> LongestLines()
    {
        yield return "CounterMs,SecondsIn,Us,Kind,Driver,Cpu";
        double from = m.From * 1000.0 / Stopwatch.Frequency; foreach (LongRoutine l in m.Longest) yield return Csv(N(l.At, "0.0000"), N((l.At - from) / 1000, "0.0000"), N(l.Us, "0.###"), l.Isr ? "ISR" : "DPC", l.Driver, N(l.Cpu));
    }

    /// <summary>Windows writes "\SystemRoot\..." and "\??\C:\...".</summary>
    static string RealPath(string path)
    {
        if (path.StartsWith(@"\??\", StringComparison.Ordinal)) return path.Substring(4);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) return Path.Combine(windows, path.Substring(12));
        int at = path.IndexOf(@"\Windows\", StringComparison.OrdinalIgnoreCase); return path.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase) && at >= 0 ? Path.Combine(windows, path.Substring(at + 9)) : path;
    }

    static (string What, string Who, string Version) About(Driver d)
    {
        try { string path = RealPath(d.Path); if (path.Length == 0 || !File.Exists(path)) return ("", "", ""); FileVersionInfo i = FileVersionInfo.GetVersionInfo(path); return (i.FileDescription?.Trim() ?? "", i.CompanyName?.Trim() ?? "", $"{i.FileMajorPart}.{i.FileMinorPart}.{i.FileBuildPart}.{i.FilePrivatePart}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return ("", "", ""); } // only the description is missing
    }

    // ---------- the text ----------

    string Text()
    {
        var s = new StringBuilder(); void Say(string line = "") => s.Append(line).Append("\r\n"); void Head(string name) { Say(); Say(Line); Say(name); Say(Line); } void Row(string name, string value) => Say(name.PadRight(54) + "  " + value);
        string Name(Driver? d) { if (d == null) return "none"; var (what, who, _) = About(d); return what.Length > 0 ? $"{d.File} - {what}{(who.Length > 0 ? ", " + who : "")}" : d.File; }
        TimeSpan t = TimeSpan.FromSeconds(Math.Floor(seconds + 0.05)); // Windows wakes a program a little early or late
        Say("CS2 Benchmark latency report"); Head("CONCLUSION"); Say(Verdict());
        Say($"CS2 Benchmark has been analyzing your system for  {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}  (hh:mm:ss) on all processors.");
        if (lost > 0) Say($"Windows dropped {lost} events, so the numbers are too low.");
        Head("SYSTEM"); foreach (var (name, value) in PcFacts()) Row(name + ":", value);

        Head("FROM AN INTERRUPT TO A PROGRAM"); Say("A thread with the priority of programs for sound sleeps on a timer. Measured is the time from the interrupt of the clock that ends its sleep until it runs."); Say();
        if (m.ToProgram.Count > 0)
        {
            Row("Highest measured interrupt to process latency (µs):", N(m.ToProgram.Highest, "0.00")); Row("Average measured interrupt to process latency (µs):", N(m.ToProgram.Average)); Say();
            Row("Highest measured interrupt to DPC latency (µs):", N(m.ToDpc.Highest, "0.00")); Row("Average measured interrupt to DPC latency (µs):", N(m.ToDpc.Average));
        }
        else Say("Windows did not report the interrupts of its clock, so these times are not known.");

        Head("ISRs"); WorkRows(isr, "ISR", d => d.Isr);
        Say(); Row("ISRs of a line only, highest execution time (µs):", N(m.LineIsr.Longest)); Row("ISRs of a line only, count:", N(m.LineIsr.Count)); Say("Most devices send their interrupts as messages. LatencyMon counts only those of a line.");
        Head("DPCs"); WorkRows(dpc, "DPC", d => d.Dpc);

        Head("DRIVERS"); Say($"{"Driver",-24}{"DPCs",10}{"longest µs",12}{"total ms",12}{"ISRs",10}{"longest µs",12}{"total ms",12}  Description");
        foreach (Driver d in drivers) Say($"{d.File,-24}{N(d.Dpc.Count),10}{N(d.Dpc.Longest, "0.0"),12}{N(d.Dpc.Total / 1000, "0.000"),12}{N(d.Isr.Count),10}{N(d.Isr.Longest, "0.0"),12}{N(d.Isr.Total / 1000, "0.000"),12}  {About(d).What}");

        Head("LONGEST ROUTINES"); double from = m.From * 1000.0 / Stopwatch.Frequency; foreach (LongRoutine l in m.Longest.Take(10)) Say($"{N(l.Us, "0.0"),9} µs  {(l.Isr ? "ISR" : "DPC")}  {l.Driver,-24} CPU {l.Cpu,-3} {N((l.At - from) / 1000, "0.000")} s after the start");

        Head("HARD PAGE FAULTS"); Say("A program needed memory that had to be read from the drive first, and stood still until then."); Say();
        Row("Total number of hard pagefaults", N(programs.Sum(p => p.Faults))); Row("Number of processes hit:", N(programs.Count)); if (programs.Count > 0) { Row("Process with highest pagefault count:", programs[0].Name); Row("Hard pagefault count of hardest hit process:", N(programs[0].Faults)); }
        if (programs.Count > 0) { Say(); foreach (FaultedProgram p in programs.Take(20)) Say($"{N(p.Faults),9}  {p.Name,-32} longest {N(p.Longest / 1000, "0.00")} ms"); }

        Head("CPUs");
        for (int i = 0; i < m.Cpus.Length; i++)
        {
            CpuWork c = m.Cpus[i]; Row($"CPU {i} ISR highest execution time (µs):", N(c.Isr.Longest)); Row($"CPU {i} ISR total execution time (s):", N(c.Isr.Total / 1e6)); Row($"CPU {i} ISR count:", N(c.Isr.Count));
            Row($"CPU {i} DPC highest execution time (µs):", N(c.Dpc.Longest)); Row($"CPU {i} DPC total execution time (s):", N(c.Dpc.Total / 1e6)); Row($"CPU {i} DPC count:", N(c.Dpc.Count)); Say(Line);
        }
        return s.ToString();

        void WorkRows(Work all, string kind, Func<Driver, Work> of)
        {
            Driver? longest = drivers.Where(d => of(d).Count > 0).OrderByDescending(d => of(d).Longest).FirstOrDefault(), most = drivers.Where(d => of(d).Count > 0).OrderByDescending(d => of(d).Total).FirstOrDefault();
            Row($"Highest {kind} routine execution time (µs):", N(all.Longest)); Row($"Driver with highest {kind} routine execution time:", Name(longest)); Say();
            Row($"Highest reported total {kind} routine time (%):", N(most == null ? 0 : Percent(of(most).Total))); Row(kind == "DPC" ? "Driver with highest DPC total execution time:" : "Driver with highest ISR total time:", Name(most)); Say();
            Row($"Total time spent in {kind}s (%)", N(Percent(all.Total))); Say(); double low = 0;
            for (int i = 0; i < all.Groups.Length; i++) { Row($"{kind} count (execution time {(i == 0 ? $"<{Work.Limits[0]}" : i == Work.Limits.Length ? $">={low}" : $"{low}-{Work.Limits[i]}")} µs):", N(all.Groups[i])); if (i < Work.Limits.Length) low = Work.Limits[i]; }
        }
    }

    public string Verdict()
    {
        if (seconds <= 0) return "Nothing was measured.";
        var bad = new List<string>(); LongRoutine? worst = m.Longest.Count > 0 ? m.Longest[0] : null;
        if (worst is { } w && w.Us >= LongDpc) bad.Add($"a routine of {w.Driver} kept CPU {w.Cpu} busy for {N(w.Us, "0")} µs");
        if (m.ToProgram.Highest >= LongWait) bad.Add($"a program had to wait {N(m.ToProgram.Highest, "0")} µs for its turn");
        return bad.Count == 0 ? $"No driver blocked a CPU for {LongDpc} µs or longer, so drivers are not a likely cause of stutter." : $"This can cause a stutter: {string.Join(", and ", bad)}.";
    }

    IEnumerable<(string Name, string Value)> PcFacts()
    {
        using RegistryKey? w = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"), c = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"), b = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        int.TryParse($"{w?.GetValue("CurrentBuildNumber")}", out int build); string name = $"{w?.GetValue("ProductName")}"; if (build >= 22000) name = name.Replace("Windows 10", "Windows 11"); // Windows 11 still calls itself 10 there
        yield return ("Windows", $"{name} {w?.GetValue("DisplayVersion")}, build {build}.{w?.GetValue("UBR")}"); yield return ("Board", $"{b?.GetValue("BaseBoardManufacturer")} {b?.GetValue("BaseBoardProduct")}, BIOS {b?.GetValue("BIOSVersion")}");
        yield return ("CPU", $"{$"{c?.GetValue("ProcessorNameString")}".Trim()}, {c?.GetValue("~MHz")} MHz"); yield return ("Logical processors", N(m.Cpus.Length));
        var memory = new Native.Memory(); memory.Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(memory); if (Native.GlobalMemoryStatusEx(ref memory)) yield return ("RAM", $"{memory.Total / 1048576} MB");
    }

    /// <summary>A short summary for the console.</summary>
    public IEnumerable<string> Summary()
    {
        yield return Verdict(); Driver? most = drivers.FirstOrDefault();
        yield return $"Longest DPC {N(dpc.Longest, "0.0")} µs, longest ISR {N(isr.Longest, "0.0")} µs, {N(Percent(dpc.Total), "0.000")} % of the time in DPCs{(most != null ? $", most of it in {most.File}" : "")}";
        yield return $"Longest wait of a program {N(m.ToProgram.Highest, "0.0")} µs, {N(programs.Sum(p => p.Faults))} hard page faults"; if (lost > 0) yield return $"Windows dropped {lost} events, so the numbers are too low";
    }
}
