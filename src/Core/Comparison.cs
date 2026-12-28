using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

public enum Tone { None, Win, Loss }

/// <summary>One value of two sets, side by side.</summary>
public sealed class ComparedValue
{
    public ComparedValue(string name, string unit, double? before, double? after, string verdict = "", string device = "", bool main = true)
    {
        Name = name; Unit = unit; Before = before; After = after; Verdict = verdict; Device = device; Main = main;
    }

    public string Name { get; }
    public string Unit { get; }
    public double? Before { get; }
    public double? After { get; }
    public string Verdict { get; }
    public string Device { get; }
    /// <summary>Whether it belongs into the graph when nothing is searched for.</summary>
    public bool Main { get; }

    public double? Difference => After - Before;
    /// <summary>A change from zero has no percentage.</summary>
    public double? Percent => Before is double b && After is double a ? a == b ? 0 : b == 0 ? null : (a - b) / Math.Abs(b) * 100 : null;
    /// <summary>Between which values the real difference is, in 95 of 100 cases. Null with one run only, and for what is no value of the results.</summary>
    public (double From, double To)? Real { get; init; }
    /// <summary>The same in percent. Null too when there is no percentage.</summary>
    public (double From, double To)? Range => Real is (double from, double to) && Before is double b && b != 0 ? (100 * from / Math.Abs(b), 100 * to / Math.Abs(b)) : null;
    /// <summary>The single runs are apart, both sets have at least 3, and the range leaves out zero.</summary>
    public bool Certain { get; init; }
    bool CanBeNone => Real is (double from, double to) && from <= 0 && to >= 0;
    /// <summary>A clear change of an FPS value or a time that is still too small to notice while playing.</summary>
    public bool Tiny => Tone != Tone.None && Unit is "FPS" or "ms" && Percent is double p && Math.Abs(p) < Certainty.Noticed;
    /// <summary>The verdict as it is shown. The verdict itself stays the same as in the PowerShell version.</summary>
    public string Shown => Tone != Tone.None && CanBeNone ? $"{Verdict}, not certain" : Tiny ? $"{Verdict}, but tiny" : Verdict;
    public Tone Tone => Verdict.StartsWith("Better", StringComparison.Ordinal) ? Tone.Win : Verdict.StartsWith("Worse", StringComparison.Ordinal) ? Tone.Loss : Tone.None;
}

/// <summary>A number of the results file. <paramref name="HigherIsBetter"/> is null when neither is.</summary>
public sealed record Stat(string Column, string Name, string Unit, bool? HigherIsBetter);

/// <summary>Compares two sets of runs: the average of every number, the difference and the change in percent.</summary>
public static class Comparison
{
    public const string TooClose = "Too close to call";
    public const string OverviewView = "Overview", StretchView = "Core stretching", DpcView = "DPC and cores", SensorView = "All sensor values";

    public static readonly IReadOnlyList<Stat> Stats = new[]
    {
        new Stat("AvgFps", "Average FPS", "FPS", true), new Stat("P1Fps", "1st percentile FPS", "FPS", true), new Stat("Low1", "1% low", "FPS", true), new Stat("Low01", "0.1% low", "FPS", true),
        new Stat("MedianMs", "Median frame time", "ms", false), new Stat("P99Ms", "99th percentile frame time", "ms", false), new Stat("LongestMs", "Longest frame", "ms", false), new Stat("StartFrameMs", "Start frame", "ms", false),
        new Stat("Over5ms", "Frames over 5 ms", "", false), new Stat("Over8ms", "Frames over 8 ms", "", false), new Stat("SlowPercent", "Slow frames (over 2.5x median)", "%", false),
        new Stat("CpuBusyMs", "CPU time per frame", "ms", false), new Stat("GpuBusyMs", "GPU time per frame", "ms", false), new Stat("LatencyMs", "Latency", "ms", false), new Stat("LatencyP99Ms", "99th percentile latency", "ms", false),
        new Stat("GpuBoundPercent", "Frames limited by the GPU", "%", null), new Stat("StdDevMs", "Frame time variation (std. dev.)", "ms", false), new Stat("PaceMs", "99th percentile minus median", "ms", false), new Stat("ChangeMs", "Change from frame to frame", "ms", false)
    };

    /// <summary>What each view shows. The other views get their numbers from the sensor log and the latency monitor.</summary>
    static readonly IReadOnlyDictionary<string, string[]> ScoreViews = new Dictionary<string, string[]>
    {
        [OverviewView] = new[] { "AvgFps", "P1Fps", "Low1", "Low01", "MedianMs", "P99Ms", "LongestMs", "StartFrameMs", "Over5ms", "CpuBusyMs", "GpuBusyMs", "LatencyMs", "LatencyP99Ms" },
        ["Latency"] = new[] { "LatencyMs", "LatencyP99Ms", "LongestMs", "Over5ms", "Over8ms", "SlowPercent" },
        ["CPU and frame pacing"] = new[] { "CpuBusyMs", "GpuBusyMs", "GpuBoundPercent", "StdDevMs", "PaceMs", "ChangeMs" }
    };
    /// <summary>Whether a view shows numbers of the results file. Only for these there is <see cref="OfScores"/>.</summary>
    public static bool IsScoreView(string view) => ScoreViews.ContainsKey(view);
    public static readonly IReadOnlyList<string> AllViews = new[] { OverviewView, "Latency", "CPU and frame pacing", StretchView, DpcView, SensorView };

    static readonly (string Column, string Name)[] Conditions =
    {
        ("Resolution", "resolution"), ("Game", "CS2 version"), ("Driver", "graphics driver"), ("Map", "map version"), ("Demo", "demo"), ("StartTick", "start of the demo part"),
        ("Round", "demo round"), ("Pov", "point of view"), ("Player", "watched player"), (Playback, "demo player"), ("SteamWindows", "Steam windows"), ("Seconds", "length"), ("PresentMode", "present mode"), (FpsMax, "fps_max")
    };
    internal static IEnumerable<string> ConditionColumns => Conditions.Select(c => c.Column);
    internal static string ConditionName(string column) => Conditions.First(c => c.Column.Equals(column, StringComparison.OrdinalIgnoreCase)).Name;
    /// <summary>The values that most people look for first.</summary>
    public static bool IsMainSensor(string name) => MainSensors.Contains(name, StringComparer.OrdinalIgnoreCase);
    static readonly string[] MainSensors =
    {
        "Core Clocks (avg)", "Total CPU Usage", "Max CPU/Thread Usage", "CPU (Tctl/Tdie)", "CPU Package Power", "GPU Clock", "GPU Core Load", "GPU Temperature", "GPU Hot Spot Temperature", "GPU Power", "Physical Memory Used"
    };

    /// <summary>A number of a run. The pace is worked out here, so it also exists for results from before the variation was saved.</summary>
    public static double? ValueOf(CsvTable.Row row, string column) =>
        column == "PaceMs" ? row.Number("P99Ms") - row.Number("MedianMs") : row.Number(column);

    /// <summary>Two runs of the same setup are never exactly equal. If the runs of both sets overlap, the difference may be chance.</summary>
    public static List<ComparedValue> OfScores(CsvTable table, string before, string after, string view = OverviewView)
    {
        if (!ScoreViews.TryGetValue(view, out string[]? columns)) throw new ArgumentException($"'{view}' does not show numbers of the results file", nameof(view));
        return columns.Select(column => OfScore(table, before, after, column)).Where(v => v != null).Select(v => v!).ToList();
    }

    /// <summary>One number of the results file, or null when one of the sets does not have it.</summary>
    public static ComparedValue? OfScore(CsvTable table, string before, string after, string column)
    {
        Stat stat = Stats.First(s => s.Column == column); List<double> va = Values(ResultFile.Runs(table, before), column), vb = Values(ResultFile.Runs(table, after), column);
        if (va.Count == 0 || vb.Count == 0) return null;
        double ma = va.Average(), mb = vb.Average();
        string verdict = ma == mb ? "Same"
            : va.Max() >= vb.Min() && vb.Max() >= va.Min() ? TooClose
            : stat.HigherIsBetter is not bool higher ? "Changed"
            : (mb > ma) == higher ? "Better" : "Worse";
        if (verdict is "Better" or "Worse" && Math.Min(va.Count, vb.Count) < 2) verdict += " (one run only)";
        (double From, double To)? real = Certainty.Between(va, vb);
        return new ComparedValue(stat.Name, stat.Unit, ma, mb, verdict) { Real = real, Certain = verdict is "Better" or "Worse" or "Changed" && Math.Min(va.Count, vb.Count) >= 3 && real is (double from, double to) && (from > 0 || to < 0) };
    }

    internal static List<double> Values(IEnumerable<CsvTable.Row> rows, string column) => rows.Select(r => ValueOf(r, column)).Where(v => v != null).Select(v => v!.Value).ToList();

    /// <summary>What else was different between the two sets, because that can explain a change too.</summary>
    public const string Playback = "Playback", FpsMax = "FpsMax";
    public static List<string> OtherChanges(CsvTable table, string before, string after)
    {
        List<CsvTable.Row> a = ResultFile.Runs(table, before), b = ResultFile.Runs(table, after);
        var result = new List<string>();
        foreach ((string column, string name) in Conditions)
        {
            if (!table.HasColumn(column)) continue;
            string x = Describe(a, column), y = Describe(b, column);
            if (!string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) result.Add($"{name} ({x}, then {y})");
        }
        return result;
    }

    static string Describe(IEnumerable<CsvTable.Row> rows, string column) => string.Join(", ", rows.Select(r =>
    {
        string text = r[column];
        if (text.Length == 0) return column == Playback ? OwnTools.CsDemoManager : "not recorded"; // older results do not say it, but there was only one
        return column == "Seconds" && Numbers.Read(text) is double s ? Numbers.Write(Math.Round(s)) : text;
    }).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase));

    /// <summary>A comparison as text, to send to somebody. The table is aligned with spaces, because it is mostly pasted into a chat.</summary>
    public static string ToText(string title, IEnumerable<string?> lines, IReadOnlyList<ComparedValue> values)
    {
        string Show(double? v, string unit) => v is double n ? Numbers.ShowValue(n, unit) : "-";
        List<string[]> cells = values.Select(v => new[] { v.Unit.Length == 0 || v.Name.IndexOf(v.Unit, StringComparison.Ordinal) >= 0 ? v.Name : $"{v.Name} ({v.Unit})", Show(v.Before, v.Unit), Show(v.After, v.Unit), v.Percent is double p ? Numbers.ShowPercent(p) : "", v.Shown }).Prepend(new[] { "Value", "Before", "After", "Change", "Result" }).ToList();
        int[] wide = Enumerable.Range(0, 5).Select(i => cells.Max(c => c[i].Length)).ToArray();
        IEnumerable<string> table = values.Count == 0 ? Array.Empty<string>() : cells.Select(c => string.Join("  ", c.Select((t, i) => i is 0 or 4 ? t.PadRight(wide[i]) : t.PadLeft(wide[i]))).TrimEnd()).Prepend("");
        return string.Join("\r\n", lines.Where(l => !string.IsNullOrEmpty(l)).Select(l => l!.Replace("\n", "\r\n")).Prepend(title).Concat(table)) + "\r\n";
    }

    public static string Note(CsvTable table, string before, string after)
    {
        int a = ResultFile.Runs(table, before).Count, b = ResultFile.Runs(table, after).Count;
        double one = Math.Min(a, b) < 2 ? 0 : OneInChance(a, b); // with a single run nearly every value looks different, and the result says it already
        return $"Average of {a} {(a == 1 ? "run" : "runs")} before and {b} after." + (one is > 0 and < 100 ? $" Even without a real change, about 1 in {Numbers.Show(Math.Round(one), "0")} values would be called better or worse, so look at several together." : "") + (Math.Min(a, b) < 3 ? " Use at least 3 runs each for a reliable answer." : "");
    }

    /// <summary>
    /// How rarely chance alone keeps the runs of two equal sets apart: once in so many values. Every order of the runs is equally likely then, and only two of them have all runs
    /// of one set above all of the other.
    /// </summary>
    public static double OneInChance(int before, int after)
    {
        double orders = 1; for (int i = 1; i <= after; i++) orders = orders * (before + i) / i;
        return orders / 2;
    }

    /// <summary>What went the other way than the answer says. Null when nothing did.</summary>
    public static string? Exceptions(IReadOnlyList<ComparedValue> rows)
    {
        Tone first = rows.FirstOrDefault(r => r.Tone != Tone.None && r.Percent != null)?.Tone ?? Tone.None; List<string> other = rows.Where(r => first != Tone.None && r.Tone != Tone.None && r.Tone != first).Select(r => Small(r.Name)).ToList();
        return other.Count == 0 ? null : $"{(first == Tone.Win ? "Worse" : "Better")}: {string.Join(", ", other)}.";
    }

    /// <summary>Said when every clear change is too small to notice, or null.</summary>
    public static string? AllTiny(IReadOnlyList<ComparedValue> rows) => rows.Any(r => r.Tiny) && rows.All(r => r.Tone == Tone.None || r.Tiny) ? $"Every clear change is under {Numbers.Show(Certainty.Noticed, "0")}%, which hardly anybody notices while playing." : null;

    /// <summary>What a run that stands out does to the answer: the average FPS is judged once more without it. Null when no run stands out.</summary>
    public static string? WithoutOdd(CsvTable table, string before, string after)
    {
        List<CsvTable.Row> odd = new[] { before, after }.Select(l => RunCheck.Find(ResultFile.Runs(table, l))?.Run).Where(r => r != null).Select(r => r!).ToList(); if (odd.Count == 0) return null;
        List<double> Left(string label) => Values(ResultFile.Runs(table, label).Where(r => !odd.Contains(r)), "AvgFps"); var rest = new CsvTable();
        foreach (string label in new[] { before, after }) foreach (double v in Left(label)) rest.Add(new KeyValuePair<string, string>[] { new("Label", label), new("AvgFps", Numbers.Write(v)) });
        if (OfScore(table, before, after, "AvgFps") is not ComparedValue all || OfScore(rest, before, after, "AvgFps") is not ComparedValue left) return null;
        string without = odd.Count == 1 ? "Without it" : "Without these runs"; return all.Verdict == left.Verdict ? $"{without} the answer for the average FPS stays the same." : $"{without} the answer for the average FPS would be \"{left.Verdict}\" ({Numbers.ShowPercent(left.Percent ?? 0)}) instead of \"{all.Verdict}\".";
    }

    /// <summary>A name inside of a sentence. CPU stays CPU.</summary>
    static string Small(string name) => name.Length > 1 && char.IsUpper(name[1]) ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);

    /// <summary>The answer in one line, for the views of the results. Null when there is nothing to compare.</summary>
    public static string? Headline(IReadOnlyList<ComparedValue> rows, string after)
    {
        if (rows.Count == 0) return null;
        List<ComparedValue> clear = rows.Where(r => r.Tone != Tone.None && r.Percent != null).ToList(); if (clear.Count == 0) return rows.Any(r => r.Tone != Tone.None) ? $"{after} has more slow frames" : "No clear difference";
        bool fps = clear[0].Unit == "FPS"; /* the FPS come first, so without a clear one of them nothing is faster */ Tone first = clear[0].Tone; string word = first == Tone.Win ? fps ? "faster" : "better" : fps ? "slower" : "worse";
        return $"{after} is {word}: {string.Join(", ", clear.Where(r => r.Tone == first).OrderBy(r => r.Name switch { "Average FPS" => 0, "1% low" => 1, _ => 2 }).Take(2).Select(r => $"{Small(r.Name)} {Numbers.ShowPercent(r.Percent!.Value)}"))}";
    }

    /// <summary>
    /// The averages of two sensor logs. Some names appear twice for one device, so those are matched by their order. Two different programs do not call the devices the
    /// same, so there only the names count, and one that several devices have is left out: nothing says which of them belong together.
    /// </summary>
    public static List<ComparedValue> OfSensors(CsvTable before, CsvTable after)
    {
        bool devices = HwSummary.ProgramOf(before) == HwSummary.ProgramOf(after); List<(string Key, CsvTable.Row Row)> a = Keyed(before, devices);
        var b = Keyed(after, devices).ToDictionary(p => p.Key, p => p.Row, StringComparer.OrdinalIgnoreCase);
        var first = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var result = new List<ComparedValue>();
        foreach ((string key, CsvTable.Row row) in a)
        {
            if (!b.TryGetValue(key, out CsvTable.Row? other)) continue;
            bool main = MainSensors.Contains(row["Sensor"], StringComparer.OrdinalIgnoreCase) && first.Add(row["Sensor"]);
            result.Add(new ComparedValue(row["Sensor"], row["Unit"], row.Number("Average"), other.Number("Average"), "", row["Device"], main));
        }
        return result;
    }

    static List<(string Key, CsvTable.Row Row)> Keyed(CsvTable table, bool devices)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var result = new List<(string, CsvTable.Row)>();
        foreach (CsvTable.Row r in table.Rows)
        {
            string key = $"{(devices ? r["Device"] : "")}|{r["Sensor"]}|{r["Unit"]}";
            seen.TryGetValue(key, out int n); seen[key] = ++n;
            result.Add(($"{key}|{n}", r));
        }
        return devices ? result : result.Where(r => seen[r.Item1.Substring(0, r.Item1.LastIndexOf('|'))] == 1).ToList();
    }

    /// <summary>What to compare first: the newest set with its own "before", with "baseline", or with the one before it. The names have the newest set first.</summary>
    public static (string Before, string After)? DefaultPair(IReadOnlyList<string> names)
    {
        if (names.Count == 0) return null;
        // both sides of a change that was measured before and after belong together
        foreach (string after in names) if (names.FirstOrDefault(n => IsBefore(n, after)) is string side && (names[0] == after || names[0] == side)) return (side, after);
        List<string> others = names.Where(n => !ResultFile.SameLabel(n, "baseline")).ToList();
        string? baseline = names.FirstOrDefault(n => ResultFile.SameLabel(n, "baseline"));
        if (baseline != null && others.Count > 0) return (baseline, others[0]);
        return others.Count > 1 ? (others[1], others[0]) : (names[0], names[0]);
    }

    static bool IsBefore(string name, string after) => name.StartsWith(after + " before", StringComparison.OrdinalIgnoreCase) && name.Substring(after.Length + " before".Length) is string end && (end.Length == 0 || end[0] == ' ' && int.TryParse(end.Substring(1), out _));

    // ---------- bars ----------

    /// <summary>
    /// The percentage at which a bar has its full length. Small counts and results that may be chance do not decide it, because one
    /// frame more or less can be 100 % and would make all other bars invisible.
    /// </summary>
    public static double BarScale(IReadOnlyList<ComparedValue> rows)
    {
        List<ComparedValue> use = rows.Where(r => r.Unit.Length > 0 && r.Verdict != TooClose).ToList();
        if (use.Count == 0) use = rows.ToList();
        double top = use.Count > 0 ? use.Max(r => Math.Abs(r.Percent ?? 0)) : 0;
        return Math.Max(1, Math.Min(100, top));
    }

    public static double BarShare(double percent, double scale) => Math.Min(1, Math.Abs(percent) / scale);
}
