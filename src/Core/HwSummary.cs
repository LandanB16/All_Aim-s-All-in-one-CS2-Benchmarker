using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Cuts a log of HWiNFO64 to the measured part and calculates the lowest, average and highest value of every sensor.
///   prefix-full.csv     everything HWiNFO64 logged, with the loading time
///   prefix.csv          only the measured part, in HWiNFO64's format
///   prefix-summary.csv  one line per sensor
/// </summary>
public sealed record HwSummary(int Sensors, int Readings, double IntervalMs, CsvTable Table)
{
    public static HwSummary Save(string prefix, DateTime from, DateTime to)
    {
        string cut = prefix + ".csv"; double seconds = (to - from).TotalSeconds;
        int n = HwLog.Cut(prefix + "-full.csv", cut, from, to);
        if (n < 10) { File.Delete(cut); throw new InvalidDataException($"HWiNFO64 logged only {n} lines in the measured part"); }
        HwLog log = HwLog.Read(cut);
        double covered = (log.Times[log.Times.Length - 1] - log.Times[0]).TotalSeconds;
        if (covered < 0.95 * seconds) { File.Delete(cut); throw new InvalidDataException($"HWiNFO64 only logged {Numbers.Write(Math.Round(covered))} of {Numbers.Write(Math.Round(seconds))} s of the measured part"); }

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
            });
        }
        table.Write(prefix + "-summary.csv");
        return new HwSummary(log.Names.Length, n, Math.Round(log.Interval()), table);
    }

    /// <summary>"GPU Power [W]" is the sensor "GPU Power" with the unit "W".</summary>
    static (string Name, string Unit) SplitUnit(string name)
    {
        int open = name.LastIndexOf('[');
        return open >= 0 && name.EndsWith("]", StringComparison.Ordinal) ? (name.Substring(0, open).TrimEnd(), name.Substring(open + 1, name.Length - open - 2)) : (name, "");
    }

    /// <summary>The numbers most people look for first. All others are in the summary file.</summary>
    public IEnumerable<string> Lines()
    {
        yield return $"HWiNFO64 logged {Sensors} values, {Readings} times, one line every {Numbers.Write(IntervalMs)} ms";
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
