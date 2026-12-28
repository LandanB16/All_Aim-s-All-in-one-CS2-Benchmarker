using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>
/// Runs that are added to a set that exists. They only belong to it when they measure the same thing, and they never take the number of another run, because a run finds its
/// recording by its number.
/// </summary>
public static class MoreRuns
{
    /// <summary>What must be equal. With another version of CS2 or of the driver the runs can be added, and it is said.</summary>
    static readonly HashSet<string> MustBeEqual = new(StringComparer.OrdinalIgnoreCase) { "Resolution", "Demo", "StartTick", "Seconds", "Round", "Player", Comparison.Playback };

    /// <summary>The finished runs of a set, also one whose row still waits beside a results file that was open for too long.</summary>
    public static List<CsvTable.Row> Rows(string root, TestKind test, string label) => ResultFile.Runs(ResultFile.ReadWhole(BenchPlan.ResultsFile(root, test)), label);

    /// <summary>The number of the next run. A recording without a row is from a run that was stopped, or somebody deleted its row. It stays, so a gap is possible.</summary>
    public static int Next(string root, TestKind test, string label)
    {
        string folder = BenchPlan.Folder(root, test, label); IEnumerable<int> files = Directory.Exists(folder) ? Directory.GetFiles(folder, "run*.csv").Select(f => Regex.Match(Path.GetFileName(f), @"^run(\d{1,6})\.csv$", RegexOptions.IgnoreCase)).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, Numbers.Invariant)) : Array.Empty<int>();
        return RunCatalog.NumbersOf(Rows(root, test, label)).Concat(files).Where(n => n is > 0 and < 1000000).DefaultIfEmpty(0).Max() + 1;
    }

    /// <param name="formerNames">Other names that the demo had.</param>
    /// <summary>Why runs that are made with these values cannot be added, or null. A value that the set does not have is no reason, except the resolution of Dust2 and the demo: without them nobody knows what was measured.</summary>
    public static string? Problem(string root, TestKind test, string label, IEnumerable<KeyValuePair<string, string>> now, IReadOnlyCollection<string>? formerNames = null)
    {
        List<CsvTable.Row> all = ResultFile.ReadWhole(BenchPlan.ResultsFile(root, test)).Rows, rows = all.Where(r => ResultFile.SameLabel(r["Label"], label)).ToList();
        if (rows.Count == 0 && all.FirstOrDefault(r => BenchPlan.SameFolder(r["Label"], label)) is CsvTable.Row other) return $"No runs can be added to '{label}' for {test}, because '{other["Label"]}' has the same folder";
        CsvTable.Row fresh = new CsvTable().Add(now);
        foreach (string column in fresh.Keys.Where(MustBeEqual.Contains))
            foreach (CsvTable.Row r in rows)
            {
                string was = Shown(r, column), here = Shown(fresh, column), why = $"No runs can be added to '{label}' for {test}, because its {Comparison.ConditionName(column)}";
                if (was.Length == 0 && column == (test == TestKind.Dust2 ? "Resolution" : "Demo")) return $"{why} is not recorded";
                if (was.Length > 0 && here.Length > 0 && !Equal(was, here) && !(column == "Demo" && formerNames?.Contains(was, StringComparer.OrdinalIgnoreCase) == true)) return $"{why} is {was} and this test has {here}. The runs would not measure the same";
            }
        return null;
    }

    /// <summary>What an empty cell means, where that is known: older results had only one demo player, and that one can play at a size of its own.</summary>
    static string Shown(CsvTable.Row r, string column) => r[column].Length > 0 ? r[column] : column == Comparison.Playback ? OwnTools.CsDemoManager : column == "Resolution" && r["OwnResolution"].Equals("False", StringComparison.OrdinalIgnoreCase) ? "that of CS Demo Manager" : "";

    static bool Equal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || Numbers.Read(a) is double x && x == Numbers.Read(b);

    /// <summary>What else is not as in the earlier runs, such as "graphics driver (32.0.15.9186, now 32.0.15.9200)". Only what is known of both counts.</summary>
    public static List<string> Different(IReadOnlyList<CsvTable.Row> earlier, CsvTable.Row now) => Comparison.ConditionColumns.Where(c => now[c].Length > 0)
        .Select(c => (Column: c, Was: earlier.Select(r => r[c]).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList())).Where(c => c.Was.Count > 0 && !c.Was.Any(w => Equal(w, now[c.Column]))).Select(c => $"{Comparison.ConditionName(c.Column)} ({string.Join(", ", c.Was)}, now {now[c.Column]})").ToList();

    /// <summary>The first extra run whose files are not there yet, so that those of an earlier one stay. Compare averages all of them.</summary>
    public static int FreeLatencyRun(string folder, string first)
    {
        if (!Directory.Exists(folder)) return 1;
        for (int i = 1; ; i++) { string name = BenchPlan.LatencyRunName(i, first); if (Directory.GetFiles(folder).All(f => !Regex.IsMatch(Path.GetFileName(f), $@"^{name}[.\-]", RegexOptions.IgnoreCase))) return i; }
    }
}
