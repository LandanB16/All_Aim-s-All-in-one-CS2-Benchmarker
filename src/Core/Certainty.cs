using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Says how large a difference between two sets can really be, and how many runs would settle it. The verdicts stay as they are: they only ask whether the single runs overlap, and
/// with more runs they overlap sooner, so "Too close to call" never goes away by repeating. The averages do get more exact.
/// </summary>
public static class Certainty
{
    /// <summary>More runs than this nobody makes for one setting.</summary>
    const int Worth = 10, Most = 30;
    /// <summary>Less than this many percent nobody notices while playing. A rule of thumb, not a measured limit.</summary>
    public const double Noticed = 2;
    static readonly double[] Student = { 12.706, 4.303, 3.182, 2.776, 2.571, 2.447, 2.365, 2.306, 2.262, 2.228, 2.201, 2.179, 2.160, 2.145, 2.131, 2.120, 2.110, 2.101, 2.093, 2.086, 2.080, 2.074, 2.069, 2.064, 2.060, 2.056, 2.052, 2.048, 2.045, 2.042 };

    /// <summary>How many standard errors around an average hold the real value in 95 of 100 cases.</summary>
    static double Wide(double freedom) => freedom <= Student.Length ? Student[Math.Max(1, (int)freedom) - 1] : 1.96 + 2.4 / freedom;

    static double Variance(IReadOnlyList<double> values) { double middle = values.Average(); return values.Sum(v => (v - middle) * (v - middle)) / (values.Count - 1); }

    /// <summary>Between which two values the real difference of the averages lies, in 95 of 100 cases (Welch). Null with a single run, because that says nothing about how much runs differ.</summary>
    public static (double From, double To)? Between(IReadOnlyList<double> before, IReadOnlyList<double> after)
    {
        if (before.Count < 2 || after.Count < 2) return null;
        double a = Variance(before) / before.Count, b = Variance(after) / after.Count, change = after.Average() - before.Average(); if (a + b == 0) return (change, change);
        double half = Wide((a + b) * (a + b) / (a * a / (before.Count - 1) + b * b / (after.Count - 1))) * Math.Sqrt(a + b);
        return (change - half, change + half);
    }

    /// <summary>How many runs of each set would show a difference of this size in 4 of 5 cases. Null when even 30 would not.</summary>
    public static int? RunsFor(IReadOnlyList<double> before, IReadOnlyList<double> after)
    {
        double change = Math.Abs(after.Average() - before.Average()), noise = Math.Sqrt((Variance(before) + Variance(after)) / 2);
        for (int n = 2; n <= Most; n++) if ((Wide(2 * n - 2) + 0.84) * noise * Math.Sqrt(2.0 / n) <= change) return n;
        return null;
    }

    /// <summary>What to do about an average FPS that is too close to call. Null when it is clear, or when there are too few runs to know how much they differ.</summary>
    public static Suggestion? OfClose(CsvTable table, string before, string after)
    {
        if (Comparison.OfScore(table, before, after, "AvgFps") is not { Verdict: Comparison.TooClose }) return null;
        List<double> a = Comparison.Values(ResultFile.Runs(table, before), "AvgFps"), b = Comparison.Values(ResultFile.Runs(table, after), "AvgFps"); double middle = a.Average();
        if (a.Count < 3 || b.Count < 3 || middle <= 0 || Between(a, b) is not (double from, double to)) return null;
        from = 100 * from / middle; to = 100 * to / middle; string range = $"between {Numbers.ShowPercent(from)} and {Numbers.ShowPercent(to)}";
        if (from > 0 || to < 0) return new($"The single runs overlap, but the averages do differ: the average FPS changed by {range}.", Math.Max(Math.Abs(from), Math.Abs(to)) < Noticed ? "The change is real, but too small to notice. Decide by something else." : $"The change is probably real. {(from > 0 ? "Keep it" : "Undo it")}, unless other values say otherwise.");
        return new($"No clear difference: the real change of the average FPS is {range}.",
            Settle(a, b));
    }

    /// <summary>What would settle a difference whose range has zero in it. Both sets need at least 2 runs.</summary>
    internal static string Settle(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        double middle = a.Average(); (double from, double to) = Between(a, b)!.Value; int? runs = RunsFor(a, b); string have = a.Count == b.Count ? $"{a.Count}" : $"{a.Count} and {b.Count}";
        return Math.Max(Math.Abs(from), Math.Abs(to)) * 100 / middle < Noticed ? "Nobody would notice so little, so more runs are not worth it. Decide by something else."
            : runs <= Worth && runs > Math.Min(a.Count, b.Count) ? $"About {runs} runs of each set would settle it. You have {have}."
            : $"The runs of one set differ too much from each other for so small a change. Close background apps and let the PC cool down, then repeat both sets. More runs alone would take {(runs is int n && n > Worth ? $"about {n}" : runs == null ? $"over {Most}" : "a few more")} of each.";
    }
}
