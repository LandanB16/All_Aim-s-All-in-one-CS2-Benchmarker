using System;
using System.Globalization;

namespace Cs2Benchmark.Core;

/// <summary>Reads and writes numbers the same way on every PC, whatever its language is.</summary>
public static class Numbers
{
    public static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>A number from a file, or null when it is missing or damaged.</summary>
    public static double? Read(string? text) =>
        double.TryParse(text, NumberStyles.Float, Invariant, out double n) && !double.IsNaN(n) && !double.IsInfinity(n) ? n : null;

    public static double Parse(string text) => double.Parse(text, NumberStyles.Float, Invariant);

    public static string Write(double value) => value.ToString(Invariant);

    public static string Write(double? value) => value is double v ? Write(v) : "";

    /// <summary>Text for people, always with a decimal point: the benchmark speaks English on every PC.</summary>
    public static string Show(double value, string format) => value.ToString(format, Invariant);

    /// <summary>A change in percent, with its sign.</summary>
    public static string ShowPercent(double percent)
    {
        if (percent > 9999) return "> 9999 %";
        return Math.Abs(percent) >= 1000 ? Show(percent, "+0' %';-0' %'") : Show(percent, "+0.0' %';-0.0' %';0.0' %'");
    }
}
