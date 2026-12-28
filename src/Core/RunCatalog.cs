using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>One scored run, and where its recording is.</summary>
public sealed record SavedRun(TestKind Test, string Label, int Number, CsvTable.Row Row, string Recording)
{
    public bool HasRecording => File.Exists(Recording);
    public string Name => $"{Label}, run {Number}";
    public string Key => $"{Test}|{Label}|{Number}";
}

/// <summary>All runs with the same name.</summary>
public sealed record RunSet(TestKind Test, string Label, IReadOnlyList<SavedRun> Runs)
{
    public string Newest => Runs.Count > 0 ? Runs.Max(r => r.Row["Date"]) ?? "" : "";
}

public static class RunCatalog
{
    /// <summary>The number of each run of a set. A row without one, for example after somebody edited the file, counts by its place.</summary>
    public static IEnumerable<int> NumbersOf(IEnumerable<CsvTable.Row> rows) => rows.Select((row, i) => (int)(row.Number("Run") ?? i + 1));

    /// <summary>All sets of a test, newest first.</summary>
    public static List<RunSet> Load(string root, TestKind test) => From(CsvTable.ReadIfThere(BenchPlan.ResultsFile(root, test)), root, test);

    public static List<RunSet> From(CsvTable table, string root, TestKind test) => ResultFile.Labels(table).Select(label =>
    {
        string folder = BenchPlan.Folder(root, test, label);
        List<CsvTable.Row> rows = ResultFile.Runs(table, label);
        return new RunSet(test, label, rows.Zip(NumbersOf(rows), (row, number) => new SavedRun(test, label, number, row, Path.Combine(folder, $"run{number}.csv"))).ToList());
    }).ToList();
}
