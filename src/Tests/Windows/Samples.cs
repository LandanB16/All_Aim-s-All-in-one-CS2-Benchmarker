using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>A folder with made-up results of three sets, to look at the window with.</summary>
static class Samples
{
    public static void Make(string root) => Make(root, ("baseline", 1.0, 3, "2026-12-26T18"), ("undervolt -20", 1.045, 3, "2026-12-26T19"), ("driver 591.86", 0.955, 2, "2026-12-26T21"));

    /// <summary>Two sets. They are made once and copied for each test, because writing half a million frames takes a while.</summary>
    public static void Few(string root)
    {
        Make(few.Value.Path, ("baseline", 1.0, 3, "2026-12-26T18"), ("tuned", 1.045, 2, "2026-12-26T19"));
        foreach (string file in Directory.GetFiles(few.Value.Path, "*", SearchOption.AllDirectories)) { string to = Path.Combine(root, file.Substring(few.Value.Path.Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(file, to); }
    }
    static readonly Lazy<TempFolder> few = new(() => { var t = new TempFolder(); AppDomain.CurrentDomain.ProcessExit += delegate { t.Dispose(); }; return t; });

    static void Make(string root, params (string, double, int, string)[] sets)
    {
        if (File.Exists(Path.Combine(root, "dust2_results.csv"))) return;
        Directory.CreateDirectory(root); int seed = 40;
        foreach ((string label, double speed, int runs, string day) in sets)
        {
            string folder = BenchPlan.Folder(root, TestKind.Dust2, label);
            for (int run = 1; run <= runs; run++)
            {
                string file = Path.Combine(folder, $"run{run}.csv"); Frame[] frames = Recordings.Dust2(++seed, speed * (1 + run * 0.002)); Recordings.Save(file, frames); Frame[] all = FrameLog.Read(file); Frame start = MeasuredPart.StartFrame(all, 5_012_200); MeasuredPart part = MeasuredPart.AfterStartFrame(start); part.Save(file);
                var row = new[] { ("Label", label), ("Run", run.ToString()), ("Date", $"{day}:{run * 3:00}:12"), ("Resolution", "1280x960"), ("StartFrameMs", Numbers.Write(Math.Round(start.FrameTime, 2))) }.Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2));
                ResultFile.AddRow(Path.Combine(root, "dust2_results.csv"), row.Concat(FrameStats.Measure(part.Cut(all)).ToCells()).Append(new KeyValuePair<string, string>("Driver", label.StartsWith("driver") ? "32.0.15.9186" : "32.0.15.9100")));
            }
            Sensors(folder, seed, speed);
            File.WriteAllText(Path.Combine(folder, "details-latencymon-report.txt"), "LatencyMon has been analyzing your system for  00:01:50  (hh:mm:ss) on all processors.\r\nHighest measured interrupt to process latency (\u00B5s):   212.40\r\n" + $"Highest ISR routine execution time (\u00B5s):              41.2\r\nHighest DPC routine execution time (\u00B5s):              {Numbers.Show(180 / speed, "0.0")}\r\nDriver with highest DPC routine execution time:       nvlddmkm.sys - NVIDIA\r\nDriver with highest DPC total execution time:         dxgkrnl.sys - DirectX\r\nTotal time spent in DPCs (%)                          {Numbers.Show(1.4 / speed, "0.00")}\r\nTotal number of hard pagefaults                       12\r\n" + string.Concat(Enumerable.Range(0, 8).Select(i => $"CPU {i} DPC total execution time (s):                   {Numbers.Show(i == 1 ? 7.9 : 0.1 * i, "0.00")}\r\n")));
        }
    }

    static void Sensors(string folder, int seed, double speed)
    {
        var r = new Random(seed); var parts = new List<(string Device, string Name, double Middle, double Range)>();
        for (int i = 0; i < 8; i++) { parts.Add(("CPU [#0]: AMD Ryzen 7", $"Core {i} Clock [MHz]", 5180 * speed, 60.0)); parts.Add(("CPU [#0]: AMD Ryzen 7", $"Core {i} T0 Effective Clock [MHz]", 5180 * speed * 0.62 * (i == 5 && speed > 1 ? 0.9 : 0.99), 40.0)); parts.Add(("CPU [#0]: AMD Ryzen 7", $"Core {i} T0 C0 Residency [%]", 62.0, 0.01)); parts.Add(("CPU [#0]: AMD Ryzen 7", $"Core {i} Usage [%]", 30.0 + 6 * i, 20.0)); }
        parts.AddRange(new[] { ("CPU [#0]: AMD Ryzen 7", "Core Clocks (avg) [MHz]", 5170 * speed, 40.0), ("CPU [#0]: AMD Ryzen 7", "CPU (Tctl/Tdie) [\u00B0C]", 71 / speed, 6.0), ("CPU [#0]: AMD Ryzen 7", "CPU Package Power [W]", 82 / speed, 14.0), ("GPU [#0]: NVIDIA GeForce", "GPU Temperature [\u00B0C]", 58.0, 4.0), ("GPU [#0]: NVIDIA GeForce", "GPU Power [W]", 164.0, 30.0), ("GPU [#0]: NVIDIA GeForce", "GPU Clock [MHz]", 2745.0, 30.0), ("GPU [#0]: NVIDIA GeForce", "GPU Core Load [%]", 66.0, 20.0), ("System", "Physical Memory Used [MB]", 11240.0, 120.0) });
        var text = new List<string> { "Date,Time," + string.Concat(parts.Select(p => $"\"{p.Name}\",")) }; var began = new DateTime(2026, 12, 26, 20, 0, 0); double drift = 0;
        for (int i = 0; i < 440; i++) { DateTime t = began.AddMilliseconds(250 * i); drift = drift * 0.97 + (r.NextDouble() - 0.5) * 0.4; text.Add($"{t.Day}.{t.Month}.{t.Year},{t.Hour}:{t.Minute}:{t.Second}.{t:fff}," + string.Concat(parts.Select(p => Numbers.Show(p.Middle + p.Range * (drift + 0.3 * (r.NextDouble() - 0.5)), "0.###") + ","))); }
        text.Add(",," + string.Concat(parts.Select(p => p.Device + ","))); File.WriteAllLines(Path.Combine(folder, "hwinfo-full.csv"), text, System.Text.Encoding.GetEncoding(1252)); HwSummary.Save(Path.Combine(folder, "hwinfo"), began, began.AddSeconds(109.75));
    }
}
