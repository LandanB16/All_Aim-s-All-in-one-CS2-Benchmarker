using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>A short suggestion: what the numbers show, and what to do about it.</summary>
public sealed record Suggestion(string Problem, string Todo);

public static class Advice
{
    const int Most = 3;
    internal const string Keep = "Keep this change.";
    const double Stretched = 97; // percent
    const char Micro = '\u00B5';

    /// <summary>For the views of the results. <paramref name="changes"/> is what else was different between the two sets.</summary>
    public static List<Suggestion> ForScores(IReadOnlyList<ComparedValue> rows, IReadOnlyList<string> changes)
    {
        var list = new List<Suggestion>();
        if (rows.Count == 0) return list;
        ComparedValue? Row(string name) => rows.FirstOrDefault(r => r.Name == name);
        bool Bad(string name) => Row(name)?.Tone == Tone.Loss;
        string Say(string name) { ComparedValue r = Row(name)!; double a = r.Before ?? 0, b = r.After ?? 0; bool Whole(double v) => Numbers.Show(v, "0.##").IndexOf('.') < 0; string digits = Whole(a) && Whole(b) ? "0" : "0.00"; /* rounded only once, by the format: Math.Round would make 2.245 to 2.24 */ return $"{name}: {Numbers.Show(a, digits)} to {Numbers.Show(b, digits)} {r.Unit}".Trim(); }

        if (changes.Count > 0 && rows.Any(r => r.Tone != Tone.None))
            list.Add(new Suggestion(changes.Count == 1 ? $"The {changes[0]} changed too." : $"More than your own change was different: {string.Join("; ", changes)}.", changes.Count == 1 ? "If this is what you changed on purpose, you see its result here. If not, repeat the older set under the same conditions." : "Repeat the older set under the same conditions. Until then you cannot tell which change caused the difference."));

        if (Bad("Latency"))
            list.Add(new Suggestion($"{Say("Latency")}.", Bad("GPU time per frame")
                ? "The GPU needs longer per frame too. Lower the resolution or the graphics settings first."
                : "Check that NVIDIA Reflex, or Anti-Lag 2 on an AMD card, is on and that no overlay or frame limit was added, then look at CPU and frame pacing."));
        else if (Bad("99th percentile latency"))
            list.Add(new Suggestion($"{Say("99th percentile latency")}, while the usual latency is about the same.", "These are single delays. Look at DPC and cores, and close background apps before the next test."));

        if (Bad("CPU time per frame") && Bad("GPU time per frame"))
            list.Add(new Suggestion($"CPU and GPU both need longer per frame ({Say("CPU time per frame")}).", $"Something slows down the whole PC. Compare clocks and temperatures under {Comparison.SensorView}."));
        else if (Bad("CPU time per frame"))
            list.Add(new Suggestion($"{Say("CPU time per frame")}.", "Close background apps, then look at Core stretching to see whether the cores keep their speed."));
        else if (Bad("GPU time per frame"))
            list.Add(new Suggestion($"{Say("GPU time per frame")}.", $"Compare GPU clock, power and temperature under {Comparison.SensorView}."));

        string? spike = new[] { "Frames over 8 ms", "Frames over 5 ms", "Longest frame", "Frame time variation (std. dev.)", "99th percentile minus median", "0.1% low" }.FirstOrDefault(Bad);
        if (spike != null)
            list.Add(new Suggestion($"More stutter. {Say(spike)}.", "Open both sets under Graphs. Spikes at the same place in every run come from the game, others from background programs or drivers."));

        if (list.Count == 0)
        {
            List<ComparedValue> good = rows.Where(r => r.Tone == Tone.Win).ToList(); ComparedValue? bad = rows.FirstOrDefault(r => r.Tone == Tone.Loss); // such as the FPS, which have no advice of their own above
            if (bad != null) list.Add(new Suggestion($"Worse. {Say(bad.Name)}.", "Undo this change, or repeat both sets to be sure."));
            else if (good.Count > 0) list.Add(new Suggestion($"Better in {good.Count} of {rows.Count} values, worse in none. {Say(good[0].Name)}.", Keep));
            else if (rows.Any(r => r.Verdict == Comparison.TooClose)) list.Add(new Suggestion("No clear difference between the two sets.", "Decide by something else, or repeat both with at least 3 runs."));
        }
        return list.Take(Most).ToList();
    }

    /// <summary>The same with what the single runs and the sensor logs say. A reason comes right after what else was different, and a close result says what would settle it.</summary>
    public static List<Suggestion> ForSets(IReadOnlyList<ComparedValue> rows, IReadOnlyList<string> changes, Suggestion? cause, Suggestion? close)
    {
        List<Suggestion> list = ForScores(rows, changes);
        if (cause != null) list.Insert(changes.Count > 0 && list.Count > 0 ? 1 : 0, cause);
        if (close != null && rows.All(r => r.Tone == Tone.None)) { list.Clear(); list.Add(close); }
        return list.Take(Most).ToList();
    }

    public static List<Suggestion> ForStretching(IReadOnlyList<CoreSpeed> after)
    {
        if (after.Count == 0) return new();
        List<CoreSpeed> low = after.Where(c => c.Percent < Stretched).OrderBy(c => c.Percent).ToList();
        if (low.Count == 0)
            return new() { new Suggestion($"No clock stretching. The slowest core reaches {Numbers.Show(after.Min(c => c.Percent), "0.0")} % of its reported clock.", "Nothing. A low effective clock alone is normal, because cores sleep between frames.") };
        return new() { new Suggestion($"{low.Count} of {after.Count} cores are stretching. {low[0].Core} reaches only {Numbers.Show(low[0].Percent, "0.0")} % of its reported clock.", "Make the undervolt (Curve Optimizer) of these cores smaller, and check CPU temperature and power limits. Then test again.") };
    }

    /// <param name="usage">How busy each core was in percent, if its sensors were logged.</param>
    public static List<Suggestion> ForDpcs(DpcReport before, DpcReport after, IReadOnlyDictionary<int, double>? usage)
    {
        if (after.LongestDpc == null) return new() { new Suggestion($"The report of {after.Program} has no DPC times, so it says nothing about them.", $"Run the test with {after.Program} again.") };
        if (usage != null && !after.Cpus.All(c => usage.ContainsKey(c.Cpu))) usage = null; // then the numbers are not those of the CPUs, or some are not known
        var list = new List<Suggestion>(); string device = DeviceOf(after.TotalDriver);
        if (after.LongestDpc >= 500)
        {
            string of = DeviceOf(after.LongestDriver);
            list.Add(new Suggestion($"A DPC of {after.LongestDriver} took {Numbers.Show(after.LongestDpc!.Value, "0")} {Micro}s, which can cause a stutter.", $"Update or roll back the driver of the {(of.Length > 0 ? of : "device this driver belongs to")}."));
        }
        if (after.TopShare >= 70 && after.TopLoad >= 5)
        {
            CpuDpc? free = after.Cpus.Where(c => c.Cpu != after.TopCpu && c.Cpu != 0)
                .OrderBy(c => usage != null && usage.TryGetValue(c.Cpu, out double u) ? u : 0).ThenBy(c => c.Seconds).FirstOrDefault();
            list.Add(new Suggestion(
                $"CPU {after.TopCpu} does {Numbers.Show(after.TopShare, "0")} % of all DPC work, {Numbers.Show(after.TopLoad, "0.0")} % of its time. Most comes from {after.TotalDriver}{(device.Length > 0 ? $" ({device})" : "")}.",
                device.Length > 0 && free != null
                    ? $"Try moving the interrupts of the {device} to CPU {free.Cpu}{(usage != null ? ", the least busy core" : "")}, with its interrupt affinity. Test again and undo it if it is not better."
                    : "Find the device of this driver and try another core for its interrupts. Test again and undo it if it is not better."));
        }
        if (before.Program == after.Program && before.TotalDpc > 0 && after.TotalDpc >= 1.5 * before.TotalDpc && after.TotalDpc >= 1) // two different programs do not count the same
            list.Add(new Suggestion($"Time in DPCs grew from {Numbers.Show(before.TotalDpc!.Value, "0.0")} to {Numbers.Show(after.TotalDpc!.Value, "0.0")} %.", $"Undo what changed between the two tests, first at the {(device.Length > 0 ? device : $"driver {after.TotalDriver}")}."));
        if (list.Count == 0)
            list.Add(new Suggestion($"DPC work is low and spread well. The longest took {Numbers.Show(after.LongestDpc ?? 0, "0")} {Micro}s.", "Leave the core affinity as it is."));
        return list.Take(Most).ToList();
    }

    static readonly (Regex Driver, string Device)[] Devices =
    {
        (Pattern(@"dxgkrnl|nvlddmkm|amdkmdag|igdkmd\w*|dxgmms\d"), "graphics card"),
        (Pattern(@"ndis|tcpip|netio|rt(?!core|kvhd)\w*|e\d\w+|netwtw\w*|afd"), "network adapter"), // Realtek, but not its sound driver and not RTCore64 of MSI Afterburner
        (Pattern(@"usbxhci|ucx01000|usbhub3?|wdf01000|hidusb|hidclass"), "USB controller"),
        (Pattern(@"storport|stornvme|nvme\w*|iastor\w*"), "drive"),
        (Pattern(@"hdaudbus|portcls|hdaudio|rtkvhd64|usbaudio2?"), "audio device")
    };
    static Regex Pattern(string names) => new($@"^({names})\.sys$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The device a driver belongs to, or nothing when it is not known.</summary>
    public static string DeviceOf(string driver)
    {
        foreach ((Regex name, string device) in Devices) if (name.IsMatch(driver)) return device;
        return "";
    }
}
