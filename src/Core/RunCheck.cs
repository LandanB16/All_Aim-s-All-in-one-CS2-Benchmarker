using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>Finds a run that does not fit to the others of its set, for example because Windows installed an update meanwhile.</summary>
public static class RunCheck
{
    /// <summary>Runs of the same setup usually differ by less than this, in percent. The 1% low differs more than the average.</summary>
    static readonly (string Column, string Name, double Usual)[] Checked = { ("AvgFps", "average FPS", 1.5), ("Low1", "1% low", 4) };

    /// <summary>
    /// A sentence about the run that stands out most, or null. It has to be further from the middle of the others than is usual, and also much further than they are from each other. With two
    /// runs nobody can say which one is wrong.
    /// </summary>
    public static string? Odd(IReadOnlyList<CsvTable.Row> runs) => Find(runs)?.Text;

    /// <summary>The run that <see cref="Odd"/> speaks of.</summary>
    public static (CsvTable.Row Run, string Text)? Find(IReadOnlyList<CsvTable.Row> runs)
    {
        if (runs.Count < 3) return null;
        foreach ((string column, string name, double usual) in Checked)
        {
            if (runs.Any(r => r.Number(column) is not > 0)) continue;
            (CsvTable.Row, string)? found = null; double most = 0;
            foreach (CsvTable.Row run in runs)
            {
                List<double> others = runs.Where(r => r != run).Select(r => r.Number(column)!.Value).ToList(); double middle = others.Average(), away = 100 * (run.Number(column)!.Value - middle) / middle, apart = 100 * (others.Max() - others.Min()) / middle;
                if (Math.Abs(away) > Math.Max(usual, 3 * apart) && Math.Abs(away) > most) { most = Math.Abs(away); found = (run, $"Run {run["Run"]} of {run["Label"]} stands out: its {name} is {Numbers.Show(most, "0.0")}% {(away < 0 ? "below" : "above")} the others. Something may have disturbed it, so repeat this set if you need a small difference."); }
            }
            if (found != null) return found;
        }
        return null;
    }
}
