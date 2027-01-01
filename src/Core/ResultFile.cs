using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cs2Benchmark.Core;

/// <summary>The newest set of runs, averaged.</summary>
public sealed record NewestScore(string Test, string Label, int Runs, double? AvgFps, double? Low1, double? Low01, double? LatencyMs);

/// <summary>A results file: one line per scored run.</summary>
public static class ResultFile
{
    public static bool SameLabel(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Adds a line. The old file stays complete until the new one is. While another program has it open, this waits up to
    /// five minutes and says so once through <paramref name="say"/>.
    /// </summary>
    public static void AddRow(string file, IEnumerable<KeyValuePair<string, string>> row, Action<string>? say = null, int tries = 300)
    {
        CsvTable table = CsvTable.ReadIfThere(file); string fresh = file + ".new";
        AddLeftBehind(table, fresh);
        table.Add(row);
        table.Write(fresh);
        for (int i = 1; ; i++)
        {
            try { Replace(fresh, file); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i >= tries) throw new IOException($"{file} stayed open in another program. The new row is in {fresh}");
                if (i == 1) say?.Invoke($"{file} is open in another program. Close it to continue");
                Thread.Sleep(1000);
            }
        }
    }

    /// <summary>
    /// Gives a set another name, in the results and for its folder. Returns what is wrong, or null when it worked. The folder goes first, and comes back when the results
    /// cannot be written, so the two always fit together.
    /// </summary>
    public static string? Rename(string root, TestKind test, string old, string name)
    {
        if (BenchPlan.NameProblem(name, test == TestKind.Demo) is string wrong) return wrong + ".";
        string file = BenchPlan.ResultsFile(root, test), fresh = file + ".new", from = BenchPlan.Folder(root, test, old), to = BenchPlan.Folder(root, test, name); bool same = string.Equals(from, to, StringComparison.OrdinalIgnoreCase), moved = false;
        try
        {
            CsvTable table = CsvTable.ReadIfThere(file); AddLeftBehind(table, fresh); string taken = $"The name '{name}' was already used for {test}. Choose another name.";
            if (table.Rows.Any(r => !SameLabel(r["Label"], old) && string.Equals(BenchPlan.SafeLabel(r["Label"]), BenchPlan.SafeLabel(name), StringComparison.OrdinalIgnoreCase)) || !same && (Directory.Exists(to) || File.Exists(to))) return taken;
            List<CsvTable.Row> rows = Runs(table, old); if (rows.Count == 0) return $"There are no results named '{old}' any more.";
            if (!same && Directory.Exists(from)) { Directory.Move(from, to); moved = true; }
            foreach (CsvTable.Row r in rows) r["Label"] = name;
            table.Write(fresh); Replace(fresh, file); return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            string back = ""; if (moved) try { Directory.Move(to, from); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { back = $" The folder is now {to}, rename it back by hand."; }
            try { File.Delete(fresh); } catch (Exception left) when (left is IOException or UnauthorizedAccessException) { }
            return $"It could not be renamed. Close other programs that use its files. {e.Message}{back}";
        }
    }

    /// <summary>The lines of a deleted set, in its folder. Whoever takes the folder out of the Recycle Bin still has its numbers.</summary>
    public const string DeletedRows = "deleted-results.csv";

    /// <summary>
    /// Takes a set out of the results. Its lines are written into its folder first, so they are never only in memory. The folder itself stays: the caller decides what
    /// happens to it. Returns what is wrong, or null when the set is gone from the results.
    /// </summary>
    public static string? Remove(string root, TestKind test, string label)
    {
        string file = BenchPlan.ResultsFile(root, test), fresh = file + ".new";
        try
        {
            CsvTable table = CsvTable.ReadIfThere(file); AddLeftBehind(table, fresh);
            List<CsvTable.Row> rows = Runs(table, label); if (rows.Count == 0) return $"There are no results named '{label}' any more.";
            string folder = BenchPlan.Folder(root, test, rows[0]["Label"]); // as the results spell the name
            if (Directory.Exists(folder)) { var kept = new CsvTable(); foreach (CsvTable.Row r in rows) kept.Add(table.Columns.Select(c => new KeyValuePair<string, string>(c, r[c]))); kept.Write(Path.Combine(folder, DeletedRows)); }
            foreach (CsvTable.Row r in rows) table.Rows.Remove(r);
            table.Write(fresh); Replace(fresh, file); return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(fresh); } catch (Exception left) when (left is IOException or UnauthorizedAccessException) { }
            return $"It could not be deleted. Close other programs that use its files. {e.Message}";
        }
    }

    /// <summary>When a results file stayed open for too long, its new row is still in the file beside it.</summary>
    static void AddLeftBehind(CsvTable table, string fresh)
    {
        if (!File.Exists(fresh)) return;
        string Key(CsvTable.Row r) => $"{r["Label"]}|{r["Run"]}|{r["Date"]}";
        var known = new HashSet<string>(table.Rows.Select(Key), StringComparer.OrdinalIgnoreCase);
        string text = File.ReadAllText(fresh); int whole = text.LastIndexOf('\n') + 1; // a crash can have cut it off
        CsvTable left = CsvTable.Parse(text.Substring(0, whole));
        foreach (CsvTable.Row r in left.Rows) if (r.Count == left.Columns.Count && r["Label"].Length > 0 && known.Add(Key(r))) table.Add(r);
    }

    /// <summary>Puts a finished file in the place of another one, so that there is never half a file.</summary>
    public static void Replace(string fresh, string file)
    {
        if (File.Exists(file)) File.Replace(fresh, file, null); else File.Move(fresh, file);
    }

    /// <summary>The names of all sets, newest first.</summary>
    public static List<string> Labels(CsvTable table) =>
        table.Rows.GroupBy(r => r["Label"], StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Max(r => r["Date"], StringComparer.Ordinal), StringComparer.Ordinal)
            .Select(g => g.First()["Label"]).ToList();

    public static List<CsvTable.Row> Runs(CsvTable table, string label) => table.Rows.Where(r => SameLabel(r["Label"], label)).ToList();

    public static double? Average(IEnumerable<CsvTable.Row> rows, string column)
    {
        var values = rows.Select(r => r.Number(column)).Where(v => v != null).Select(v => v!.Value).ToList();
        return values.Count > 0 ? values.Average() : null;
    }

    /// <summary>The averages of the newest set of all tests, or null when there are no results.</summary>
    public static NewestScore? Newest(IEnumerable<KeyValuePair<string, CsvTable>> tests)
    {
        string? test = null; CsvTable.Row? last = null; CsvTable? from = null;
        foreach (var t in tests)
            foreach (CsvTable.Row r in t.Value.Rows)
                if (last == null || string.CompareOrdinal(r["Date"], last["Date"]) > 0) { test = t.Key; last = r; from = t.Value; }
        if (test == null || last == null || from == null) return null;
        List<CsvTable.Row> rows = Runs(from, last["Label"]);
        return new NewestScore(test, last["Label"], rows.Count, Average(rows, "AvgFps"), Average(rows, "Low1"), Average(rows, "Low01"), Average(rows, "LatencyMs"));
    }

    static string Max(this IEnumerable<CsvTable.Row> rows, Func<CsvTable.Row, string> text, StringComparer order) =>
        rows.Select(text).OrderBy(t => t, order).Last();
}
