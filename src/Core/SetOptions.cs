using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// The options that measure what a set measured. More runs of it, or a sensor run for it, say nothing when they play something else, so the results of the set count and not what is
/// chosen on the page at that moment.
/// </summary>
public static class SetOptions
{
    /// <summary>The name of the demo as it is in the results, or nothing.</summary>
    public static string DemoOf(IEnumerable<CsvTable.Row> rows) => Newest(rows, "Demo");

    static string Newest(IEnumerable<CsvTable.Row> rows, string column) => rows.Select(r => r[column]).LastOrDefault(v => v.Length > 0) ?? "";

    /// <param name="o">What does not belong to the set: the runs, the programs for sensors and latency, the power plan. For a demo, its file too.</param>
    /// <param name="match">What was read from the demo. The results only have the name of the player.</param>
    public static BenchOptions Like(BenchOptions o, string root, TestKind test, string label, DemoMatch? match = null)
    {
        List<CsvTable.Row> rows = MoreRuns.Rows(root, test, label); o = o with { Dust2 = test == TestKind.Dust2, Demo = test == TestKind.Demo, Label = label }; if (rows.Count == 0) return o;
        if (test == TestKind.Dust2) return Newest(rows, "Resolution").Split('x') is { Length: 2 } size ? o with { Width = size[0], Height = size[1] } : o;
        o = o with { Tools = o.Tools with { Demos = Newest(rows, Comparison.Playback) == new OwnTools { Demos = true }.DemoPlayer }, OwnResolution = bool.TryParse(Newest(rows, "OwnResolution"), out bool own) ? own : o.OwnResolution };
        if (match == null || Numbers.Read(Newest(rows, "Round")) is not double round || round < 1) return o;
        string name = Newest(rows, "Player"), id = o.DemoChoice.Player is { Length: > 0 } now && match.NameOf(now) == name ? now : match.Players.Where(p => p.Value == name).Select(p => p.Key).FirstOrDefault() ?? "";
        return o with { DemoChoice = new DemoChoice { Part = DemoPart.Utility, Round = (int)round, Start = (int)(Numbers.Read(Newest(rows, "StartTick")) ?? 0), Player = id, Why = id.Length > 0 && Newest(rows, "Pov") == "own" ? "as in the earlier runs" : "", Decided = true, AsRanked = PcState.Read(BenchPlan.Folder(root, test, label))?.Of(PcState.DemoSettings) != null } };
    }
}
