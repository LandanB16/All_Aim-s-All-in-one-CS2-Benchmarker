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
        if (percent > 9999) return "> 9,999%";
        return Math.Abs(percent) >= 1000 ? Show(percent, "+#,0'%';\u2212#,0'%'") : Show(percent, "+0.0'%';\u22120.0'%';0.0'%'");
    }

    /// <summary>A value with as many digits as somebody can use: FPS with one, milliseconds with up to three.</summary>
    public static string ShowValue(double value, string unit) => Show(value, Digits(value, unit));

    /// <summary>A difference between two values, with its sign and the same digits as the values.</summary>
    public static string ShowDifference(double difference, double value, string unit) { string d = Digits(value, unit); return Show(difference, $"+{d};\u2212{d};0"); }

    static string Digits(double value, string unit) => unit switch
    {
        // the same number of digits in the whole column
        "FPS" => "#,0.0", "ms" when Math.Abs(value) < 1000 => "0.000", "%" or "" when Math.Abs(value) < 1000 => "0.00",
        _ => Math.Abs(value) switch { >= 1000 => "#,0", >= 100 => "0.0", >= 10 or 0 => "0.00", _ => "0.000" }
    };
}
