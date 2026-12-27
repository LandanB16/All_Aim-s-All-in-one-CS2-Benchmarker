using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Only Windows keeps a file from being replaced while it is open.</summary>
public sealed class LockedFileTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();
    static KeyValuePair<string, string>[] Cells(params (string, string)[] cells) => cells.Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2)).ToArray();

    [Fact]
    public void A_row_is_not_lost_when_the_file_stays_open()
    {
        ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "a"), ("Run", "1"))); var said = new List<string>();
        using (new FileStream(tmp["r.csv"], FileMode.Open, FileAccess.Read, FileShare.Read)) // the way Excel holds it, except that it can be read
            Assert.Contains("is in", Assert.Throws<IOException>(() => ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "b"), ("Run", "1")), said.Add, 2)).Message);
        Assert.Single(said); ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "c"), ("Run", "1")));
        Assert.Equal(new[] { "a", "b", "c" }, CsvTable.Read(tmp["r.csv"]).Rows.Select(r => r["Label"])); Assert.False(File.Exists(tmp["r.csv.new"]));
    }
}
