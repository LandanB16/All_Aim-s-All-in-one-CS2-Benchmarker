using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What earlier tests say about the demos on this PC.</summary>
public static class DemoDrops
{
    /// <summary>For each demo that was tested, by its file name: how many percent the 1% low was below the average, over all of its runs.</summary>
    public static Dictionary<string, double> Measured(CsvTable results)
    {
        var drops = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var demo in results.Rows.Where(r => r["Demo"].Length > 0).GroupBy(r => r["Demo"], StringComparer.OrdinalIgnoreCase))
        {
            double[] all = demo.Where(r => r.Number("AvgFps") > 0 && r.Number("Low1") != null).Select(r => 100 * (1 - r.Number("Low1")!.Value / r.Number("AvgFps")!.Value)).ToArray();
            if (all.Length > 0) drops[demo.Key] = all.Average();
        }
        return drops;
    }
}
