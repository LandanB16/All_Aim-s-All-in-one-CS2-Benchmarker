using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Looks in the sensor logs of two sets for what can explain a loss: heat, a power limit or a lower clock that was not there before. The log is from a run of its own with the same
/// name, so this is a likely reason and not a proof.
/// </summary>
public static class Causes
{
    const double Points = 5, Slower = 0.98; // percent of the time, and the part of the clock that is left
    static bool Has(string name, string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <returns>Null when nothing got worse, when a log is missing, or when the logs show no reason.</returns>
    public static Suggestion? Of(IReadOnlyList<ComparedValue> rows, CsvTable before, CsvTable after)
    {
        if (rows.All(r => r.Tone != Tone.Loss) || before.Rows.Count == 0 || after.Rows.Count == 0 || HwSummary.ProgramOf(before) != HwSummary.ProgramOf(after)) return null; // two programs do not name the sensors the same
        static string Key(CsvTable.Row r) => $"{r["Device"]}|{r["Sensor"]}|{r["Unit"]}";
        Dictionary<string, CsvTable.Row> then = before.Rows.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        List<(CsvTable.Row Old, CsvTable.Row New)> pairs = after.Rows.GroupBy(Key).Where(g => then.ContainsKey(g.Key)).Select(g => (then[g.Key], g.First())).ToList();
        bool Bad(string name) => rows.Any(r => r.Name == name && r.Tone == Tone.Loss);
        bool More(CsvTable.Row old, CsvTable.Row now) => now.Number("Average") - old.Number("Average") >= Points;
        string Share(CsvTable.Row r) => $"{Numbers.Show(r.Number("Average") ?? 0, "0")} %";
        static string Part(string name) => Has(name, "GPU") || Has(name, "Performance Limit") ? "graphics card" : "processor";

        foreach ((CsvTable.Row old, CsvTable.Row now) in pairs)
        {
            string name = now["Sensor"], unit = now["Unit"]; if (Has(name, "Drive") || Has(name, "SPD") || Has(name, "DIMM")) continue; // these do not make frames slower
            SensorLimits? Limit(CsvTable.Row r) => SensorLimits.Of(name, unit, r.Number("Min"), r.Number("Average"), r.Number("Max"));
            if (Limit(now) is not SensorLimits hot || (unit == "% of the time" ? !More(old, now) : Limit(old) != null)) continue;
            return new($"Heat is a likely reason. In the sensor run of the newer set, {name}: {hot.Why}. That was not so before.", $"Check the cooling and the fan curve of the {Part(name)}, let the PC cool down, and test again.");
        }
        foreach ((CsvTable.Row old, CsvTable.Row now) in pairs)
        {
            string name = now["Sensor"];
            if (now["Unit"] == "% of the time" && Has(name, "Performance Limit") && Has(name, "Power") && More(old, now)) return new($"The power limit is a likely reason. In the sensor run of the newer set, the graphics card was held back by it for {Share(now)} of the time, before for {Share(old)}.", "Raise the power limit of the graphics card, or lower its voltage a little, and test again.");
            if (now["Unit"] == "%" && name == "CPU PPT Limit" && now.Number("Average") >= 98 && old.Number("Average") < 95) return new($"The power limit is a likely reason. In the sensor run of the newer set, the processor used {Share(now)} of the power it may take, before {Share(old)}.", "Check the power limits (PPT) in the BIOS, and close background apps. Then test again.");
        }
        foreach ((string sensor, string time, string part) in new[] { ("GPU Clock", "GPU time per frame", "graphics card"), ("Core Clocks (avg)", "CPU time per frame", "processor") })
        {
            (CsvTable.Row? old, CsvTable.Row? now) = pairs.FirstOrDefault(p => p.New["Sensor"].Equals(sensor, StringComparison.OrdinalIgnoreCase));
            if (Bad(time) && old?.Number("Average") is double a && now?.Number("Average") is double b && a > 0 && b < Slower * a) return new($"The {part} ran slower in the sensor run of the newer set: {Numbers.Show(b, "0")} instead of {Numbers.Show(a, "0")} MHz. No heat or power limit was reached.", $"Check the overclock, undervolt and power plan that belong to the {part}, and test again.");
        }
        return null;
    }
}
