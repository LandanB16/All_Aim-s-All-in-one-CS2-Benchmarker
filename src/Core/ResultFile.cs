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
