using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Cs2Benchmark.Core;

/// <summary>Lowest, average and highest value of a sensor, and how many values it has. NaN when it has none.</summary>
public readonly record struct SensorStats(double Min, double Average, double Max, int Readings);

/// <summary>A sensor log written by HWiNFO64, or by our own program in the same format. Values[column][row], missing values are NaN, Yes and No are 100 and 0.</summary>
public sealed class HwLog
{
    public string[] Names { get; private set; } = Array.Empty<string>();
    public string[] Devices { get; private set; } = Array.Empty<string>();
    public DateTime[] Times { get; private set; } = Array.Empty<DateTime>();
    public double[][] Values { get; private set; } = Array.Empty<double[]>();

    static readonly string[] Formats = { "d.M.yyyy H:m:s.fff", "d.M.yyyy H:m:s" };
    static readonly Lazy<Encoding> Ansi = new(() => Encoding.GetEncoding(1252));

    static List<string> Split(string line)
    {
        var cells = new List<string>(); var cell = new StringBuilder(); bool quoted = false;
        foreach (char c in line)
        {
            if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }
        if (cell.Length > 0) cells.Add(cell.ToString()); // HWiNFO64 ends each line with a comma
        return cells;
    }

    static bool TimeOf(string line, out DateTime time)
    {
        time = DateTime.MinValue;
        int a = line.IndexOf(','), b = a < 0 ? -1 : line.IndexOf(',', a + 1);
        return b > 0 && DateTime.TryParseExact(line.Substring(0, a) + " " + line.Substring(a + 1, b - a - 1), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    static double Number(string s) => s switch
    {
        "Yes" => 100,
        "No" => 0,
        _ => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN
    };

    /// <summary>Also reads a file that is open in another program.</summary>
    static IEnumerable<string> Lines(string path)
    {
        using var r = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Ansi.Value);
        while (r.ReadLine() is string line) yield return line;
    }

    public static HwLog Read(string path)
    {
        var times = new List<DateTime>(); var rows = new List<List<string>>(); List<string>? names = null, devices = null;
        foreach (string line in Lines(path))
        {
            if (TimeOf(line, out DateTime t)) { times.Add(t); rows.Add(Split(line)); }
            else if (names == null && line.StartsWith("Date,Time,", StringComparison.Ordinal)) names = Split(line);
            else if (line.StartsWith(",,", StringComparison.Ordinal)) devices = Split(line); // the last line: the device of each column
        }
        if (names == null) throw new InvalidDataException("This is not a log of sensors: " + path);
        int n = names.Count - 2;
        var log = new HwLog { Names = new string[n], Devices = new string[n], Times = times.ToArray(), Values = new double[n][] };
        for (int i = 0; i < n; i++)
        {
            log.Names[i] = names[i + 2];
            log.Devices[i] = devices != null && devices.Count == names.Count ? devices[i + 2] : "";
            log.Values[i] = new double[rows.Count];
            for (int r = 0; r < rows.Count; r++) log.Values[i][r] = i + 2 < rows[r].Count ? Number(rows[r][i + 2]) : double.NaN;
        }
        return log;
    }

    /// <summary>Copies only the lines between two times, in HWiNFO64's own format. Returns how many there are.</summary>
    public static int Cut(string source, string target, DateTime from, DateTime to)
    {
        int n = 0;
        using var w = new StreamWriter(target, false, Ansi.Value);
        foreach (string line in Lines(source))
        {
            if (!TimeOf(line, out DateTime t)) w.WriteLine(line);
            else if (t >= from && t <= to) { w.WriteLine(line); n++; }
        }
        return n;
    }

    public SensorStats Stats(int column)
    {
        double min = double.MaxValue, max = double.MinValue, sum = 0; int n = 0;
        foreach (double v in Values[column]) if (!double.IsNaN(v)) { n++; sum += v; if (v < min) min = v; if (v > max) max = v; }
        return n == 0 ? new SensorStats(double.NaN, double.NaN, double.NaN, 0) : new SensorStats(min, sum / n, max, n);
    }

    /// <summary>Typical time between two lines in milliseconds.</summary>
    public double Interval()
    {
        if (Times.Length < 2) return double.NaN;
        var d = new double[Times.Length - 1];
        for (int i = 0; i < d.Length; i++) d[i] = (Times[i + 1] - Times[i]).TotalMilliseconds;
        Array.Sort(d);
        return d[d.Length / 2];
    }
}
