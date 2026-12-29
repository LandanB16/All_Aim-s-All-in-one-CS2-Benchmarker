using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Cuts a log of HWiNFO64 or of our own program to the measured part and calculates the lowest, average and highest value of every sensor.
///   prefix-full.csv     everything that was logged, with the loading time
///   prefix.csv          only the measured part, in HWiNFO64's format
///   prefix-summary.csv  one line per sensor, and which program made the log
/// </summary>
public sealed record HwSummary(int Sensors, int Readings, double IntervalMs, CsvTable Table)
{
    public const string HwInfo = "HWiNFO64", Own = "cs2-sensors";

    /// <param name="program">What made the log: <see cref="HwInfo"/> or <see cref="Own"/>. Without it the summary does not say, as those from before there was our own program.</param>
    public static HwSummary Save(string prefix, DateTime from, DateTime to, string? program = null)
    {
        string cut = prefix + ".csv", by = program ?? HwInfo; double seconds = (to - from).TotalSeconds;
        int n = HwLog.Cut(prefix + "-full.csv", cut, from, to);
        if (n < 10) { File.Delete(cut); throw new InvalidDataException($"{by} logged only {n} lines in the measured part"); }
        HwLog log = HwLog.Read(cut);
        double usual = log.Interval() / 1000, covered = 0; int missing = 0; for (int i = 1; i < log.Times.Length; i++) { double gap = (log.Times[i] - log.Times[i - 1]).TotalSeconds; covered += gap > 4 * usual ? usual : gap; missing += Math.Max(0, (int)Math.Round(gap / usual) - 1); } // a hole in the middle is not covered either
        if (covered < 0.95 * seconds) { File.Delete(cut); throw new InvalidDataException($"{by} only logged {Numbers.Write(Math.Round(covered))} of {Numbers.Write(Math.Round(seconds))} s of the measured part"); }

        var table = new CsvTable();
        for (int i = 0; i < log.Names.Length; i++)
        {
            SensorStats s = log.Stats(i); (string name, string unit) = SplitUnit(log.Names[i]);
            string Value(double x) => double.IsNaN(x) ? "" : Numbers.Write(Math.Round(x, 3));
            KeyValuePair<string, string> Cell(string column, string value) => new(column, value);
            table.Add(new[]
            {
                Cell("Device", log.Devices[i]), Cell("Sensor", name), Cell("Unit", unit == "Yes/No" ? "% of the time" : unit),
                Cell("Min", Value(s.Min)), Cell("Average", Value(s.Average)), Cell("Max", Value(s.Max)),
                Cell("Readings", s.Readings.ToString(Numbers.Invariant)), Cell("Column", i.ToString(Numbers.Invariant))
            }.Concat(program != null ? new[] { Cell("Program", program) } : Array.Empty<KeyValuePair<string, string>>()));
        }
        table.Write(prefix + "-summary.csv");
        return new HwSummary(log.Names.Length, n, Math.Round(log.Interval()), table) { Missing = missing };
    }

    /// <summary>"GPU Power [W]" is the sensor "GPU Power" with the unit "W".</summary>
    public static (string Name, string Unit) SplitUnit(string name)
    {
        int open = name.LastIndexOf('[');
        return open >= 0 && name.EndsWith("]", StringComparison.Ordinal) ? (name.Substring(0, open).TrimEnd(), name.Substring(open + 1, name.Length - open - 2)) : (name, "");
    }

    /// <summary>The program that made the log of a summary. The ones that do not say it are from HWiNFO64.</summary>
    public static string ProgramOf(CsvTable summary) => summary.Rows.Select(r => r["Program"]).FirstOrDefault(p => p.Length > 0) ?? HwInfo;

    /// <summary>What one has to know when two different programs made the logs of a comparison. Empty when it was the same one.</summary>
    public static string Mixed(string before, string after) => before == after ? "" : $"{before} logged before and {after} after: the values are of the same kind, but {HwInfo} reads the time awake and the effective clock only at moments, while {Own} counts them over the whole time, so core stretching cannot be compared.";

    /// <summary>Lines of the measured part that were left out.</summary>
    public int Missing { get; private init; }

    /// <summary>The numbers most people look for first. All others are in the summary file.</summary>
    public IEnumerable<string> Lines()
    {
        yield return $"{ProgramOf(Table)} logged {Sensors} values, {Readings} times, one line every {Numbers.Write(IntervalMs)} ms{(Missing > 0 ? $". {Missing} {(Missing == 1 ? "line is" : "lines are")} missing, because reading took too long" : "")}";
        foreach (string k in new[] { "Core Clocks (avg)", "Total CPU Usage", "CPU (Tctl/Tdie)", "CPU Package Power", "GPU Clock", "GPU Core Load", "GPU Temperature", "GPU Power" })
        {
            CsvTable.Row? r = Table.Rows.FirstOrDefault(x => x["Sensor"] == k);
            if (r != null) yield return $"{k,-20} average {r["Average"],8} {r["Unit"],-4} highest {r["Max"],8}";
        }
    }

    /// <summary>How busy each core was, from a summary file. Null when it does not say.</summary>
    public static IReadOnlyDictionary<int, double>? CoreUsage(string folder)
    {
        string file = Path.Combine(folder, "hwinfo-summary.csv");
        if (!File.Exists(file)) return null;
        var usage = new Dictionary<int, double>();
        foreach (CsvTable.Row r in CsvTable.Read(file).Rows)
        {
            string[] words = r["Sensor"].Split(' ');
            if (words.Length == 3 && words[0] == "Core" && words[2] == "Usage" && int.TryParse(words[1], out int core) && r.Number("Average") is double average) usage[core] = average;
        }
        return usage.Count > 0 ? usage : null;
    }
}
