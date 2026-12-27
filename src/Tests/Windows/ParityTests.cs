using System.Diagnostics;
using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Both versions of the app must come to exactly the same numbers. The PowerShell version is the reference.</summary>
public class ParityTests
{
    /// <summary>The folder of the repository, or null when the tests run somewhere else.</summary>
    internal static string? Repository()
    {
        for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "lib", "BenchCommon.psm1"))) return d.FullName;
        return null;
    }

    [WindowsFact(NeedsPowerShell = true)]
    public void All_numbers_are_those_of_the_PowerShell_version()
    {
        string repo = Repository() ?? throw new InvalidOperationException("The PowerShell version was not found above the tests");
        using var tmp = new TempFolder();
        for (int i = 1; i <= 3; i++) { Recordings.Save(tmp[$"dust2-before-{i}.csv"], Recordings.Dust2(i)); Recordings.Save(tmp[$"dust2-after-{i}.csv"], Recordings.Dust2(i + 10, 1.06)); }
        File.Copy(Path.Combine(repo, "xme", "Cs2 Benchmark backup before the update", "dust2_results.csv"), tmp["real_results.csv"]);
        SensorLog(tmp["ps-hw-full.csv"]); File.Copy(tmp["ps-hw-full.csv"], tmp["cs-hw-full.csv"]);

        var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(repo, "src", "Tests", "Windows", "Reference.ps1")}\" -Lib \"{Path.Combine(repo, "lib")}\" -Folder \"{tmp.Path}\"") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true })!;
        string errors = p.StandardError.ReadToEnd(); p.WaitForExit(); Assert.True(p.ExitCode == 0, errors);

        string[] expected = File.ReadAllLines(tmp["reference.txt"]), actual = Calculate(tmp).ToArray();
        Assert.True(expected.Length > 300);
        for (int i = 0; i < Math.Min(expected.Length, actual.Length); i++) Assert.Equal(expected[i], actual[i]);
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(File.ReadAllText(tmp["reference_results.csv"]), File.ReadAllText(tmp["cs_results.csv"]));
        Assert.Equal(File.ReadAllText(tmp["ps-hw-summary.csv"]), File.ReadAllText(tmp["cs-hw-summary.csv"]));
        Assert.Equal(File.ReadAllBytes(tmp["ps-hw.csv"]), File.ReadAllBytes(tmp["cs-hw.csv"]));
    }

    static void SensorLog(string file)
    {
        var r = new Random(4); var text = new List<string> { "Date,Time,\"Core 0 Clock [MHz]\",\"Core 1 Clock [MHz]\",\"Core 0 T0 Effective Clock [MHz]\",\"Core 1 T0 Effective Clock [MHz]\",\"Core 0 T0 C0 Residency [%]\",\"Core 1 T0 C0 Residency [%]\",\"CPU (Tctl/Tdie) [\u00B0C]\",\"Limit [Yes/No]\",\"Errors []\"," };
        string N(double v) => Numbers.Show(v, "0.###");
        for (int i = 0; i < 60; i++)
        {
            var t = new DateTime(2026, 12, 25, 9, 0, 0).AddMilliseconds(250 * i); double a = 20 + 80 * r.NextDouble(), b = 20 + 80 * r.NextDouble();
            text.Add(string.Join(",", $"{t.Day}.{t.Month}.{t.Year}", $"{t.Hour}:{t.Minute}:{t.Second}.{t:fff}", N(5000 + r.Next(50)), N(5100), N(50 * a), N(46 * b), N(a), N(b), N(60 + 20 * r.NextDouble()), r.Next(2) == 0 ? "Yes" : "No", i == 9 ? "" : "0") + ",");
        }
        text.Add(",,CPU,CPU,CPU,CPU,CPU,CPU,CPU [#0],GPU,Windows,");
        File.WriteAllLines(file, text, System.Text.Encoding.GetEncoding(1252));
    }

    static IEnumerable<string> Calculate(TempFolder tmp)
    {
        string Value(object? v) => v switch { null => "", double d => d.ToString("R", Numbers.Invariant), _ => v.ToString()! };
        // a cell is written in the way of the results file, which is what PowerShell calculated from the same rounded number
        string Cell(string v) => Numbers.Read(v) is double d && v.Contains('.') ? d.ToString("R", Numbers.Invariant) : v;
        foreach (string file in Directory.GetFiles(tmp.Path, "dust2-*.csv").OrderBy(f => f))
        {
            string name = Path.GetFileNameWithoutExtension(file); Frame[] all = FrameLog.Read(file); Frame start = MeasuredPart.StartFrame(all, 5012200); FrameStats s = FrameStats.Measure(MeasuredPart.AfterStartFrame(start).Cut(all));
            yield return $"{name} start|{Value(start.FrameTime)}";
            foreach (var c in s.ToCells()) yield return $"{name} {c.Key}|{Cell(c.Value)}";
            var row = new Dictionary<string, string> { ["Label"] = name.Split('-')[1], ["Run"] = name.Split('-')[2], ["Date"] = $"2026-0{(name.Contains("after") ? 2 : 1)}-0{name.Split('-')[2]}T10:00:00", ["Resolution"] = "1280x720", ["StartFrameMs"] = Numbers.Write(Math.Round(start.FrameTime, 2)) };
            ResultFile.AddRow(tmp["cs_results.csv"], row.Concat(s.ToCells()));
            foreach (var c in FrameStats.Measure(MeasuredPart.FromEnd(all, 60, 3).Cut(all)).ToCells()) yield return $"{name} demo {c.Key}|{Cell(c.Value)}";
        }
        foreach ((string file, string source) in new[] { ("reference_results.csv", "cs_results.csv"), ("real_results.csv", "real_results.csv") })
        {
            CsvTable table = CsvTable.Read(tmp[source]); List<string> names = ResultFile.Labels(table); yield return $"{file} labels|{string.Join(",", names)}";
            (string before, string after) = Comparison.DefaultPair(names)!.Value; yield return $"{file} pair|{before}>{after}";
            foreach (string view in Comparison.AllViews.Take(3))
            {
                List<ComparedValue> rows = Comparison.OfScores(table, before, after, view);
                foreach (ComparedValue r in rows)
                {
                    yield return $"{file} {view} {r.Name} before|{Value(r.Before)}"; yield return $"{file} {view} {r.Name} after|{Value(r.After)}"; yield return $"{file} {view} {r.Name} percent|{Value(r.Percent)}";
                    yield return $"{file} {view} {r.Name} verdict|{r.Verdict} {(r.Tone == Tone.None ? "" : r.Tone.ToString())}";
                }
                yield return $"{file} {view} scale|{Value(Comparison.BarScale(rows))}";
                foreach (Suggestion a in Advice.ForScores(rows, Comparison.OtherChanges(table, before, after))) yield return $"{file} {view} advice|{a.Problem}";
            }
            yield return $"{file} note|{Comparison.Note(table, before, after)}";
        }
        HwSummary.Save(tmp["cs-hw"], new DateTime(2026, 12, 25, 9, 0, 1), new DateTime(2026, 12, 25, 9, 0, 11));
        foreach (CoreSpeed c in CoreSpeed.From(HwLog.Read(tmp["cs-hw.csv"]))) { yield return $"core {c.Core}|{Value(c.Percent)}"; yield return $"core {c.Core} awake|{Value(c.Awake)}"; }
    }
}
