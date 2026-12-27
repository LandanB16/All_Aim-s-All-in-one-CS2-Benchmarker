using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Parity;

/// <summary>HWiNFO64 and cs2-sensors over the same seconds, while a changing load runs. HWiNFO64 is controlled the way the app does it, and gets its own settings back.</summary>
static class SensorParity
{
    /// <summary>The values that the app looks for by their name, with the difference that docs/roadmap.md allows.</summary>
    static readonly (string Id, string Name, double Share, double Least)[] Wanted =
    {
        ("H3", "Core Clocks (avg)", 0.01, 0), ("H4", "Total CPU Usage", 0, 3), ("H5", "CPU (Tctl/Tdie)", 0, 1.5), ("H6", "CPU Package Power", 0.03, 0), ("H7", "GPU Clock", 0.01, 0), ("H8", "GPU Core Load", 0, 3), ("H9", "GPU Temperature", 0, 1), ("H10", "GPU Power", 0.03, 0)
    };

    static (string Name, string Unit) Split(string head) { int i = head.LastIndexOf('['); return i > 0 ? (head.Substring(0, i).Trim(), head.Substring(i + 1).TrimEnd(']')) : (head, ""); }
    static byte[] Settings(Installation at)
    {
        string file = Path.GetTempFileName(); using (Process p = Programs.StartHidden("reg.exe", $"export \"HKCU\\{at.HwInfoKey}\" \"{file}\" /y")) p.WaitForExit(30000);
        try { return File.ReadAllBytes(at.HwInfoSettings).Concat(File.ReadAllBytes(file)).ToArray(); } finally { File.Delete(file); }
    }

    /// <summary>Half of the CPUs work in turns of 200 ms, more of them every 10 seconds, so the values move and are not only those of a PC that sleeps.</summary>
    static void Load(CancellationToken stop)
    {
        int cpus = Environment.ProcessorCount; var clock = Stopwatch.StartNew();
        for (int i = 0; i < cpus; i++) { int me = i; new Thread(() => { double x = me; while (!stop.IsCancellationRequested) { if (me < (int)(clock.Elapsed.TotalSeconds / 10) % cpus + 1 && clock.ElapsedMilliseconds / 200 % 2 == me % 2) for (int k = 0; k < 100000; k++) x = Math.Sqrt(x + k); else Thread.Sleep(5); } GC.KeepAlive(x); }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); }
    }

    /// <summary>The lines of the checklist for one period. The table with all values is only made when there is a place for it.</summary>
    static void Lines(Checklist list, string original, string ours, DateTime from, DateTime to, double seconds, StringBuilder? table)
    {
        HwLog.Cut(original, original + ".cut", from, to); HwLog.Cut(ours, ours + ".cut", from, to); HwLog x = HwLog.Read(original + ".cut"), y = HwLog.Read(ours + ".cut"); File.Delete(original + ".cut"); File.Delete(ours + ".cut");
        int Find(HwLog log, string name) => Array.FindIndex(log.Names, n => Split(n).Name == name); double Average(HwLog log, string name) => Find(log, name) is >= 0 and int i ? log.Stats(i).Average : double.NaN;
        list.Number("H1", "Time between two lines, ms", x.Interval(), y.Interval(), 0, 15, "ms", 250); double covered = 100 * (y.Times[^1] - y.Times[0]).TotalSeconds / seconds; list.Fact("H1", "Part of the time that is covered, %", Checklist.N(100 * (x.Times[^1] - x.Times[0]).TotalSeconds / seconds), Checklist.N(covered), "95 %", covered >= 95);
        foreach (var w in Wanted) list.Number(w.Id, w.Name, Average(x, w.Name), Average(y, w.Name), w.Share, w.Least, w.Share > 0 ? "" : "units");
        for (int c = 0; c < Environment.ProcessorCount; c++)
        {
            list.Number("H11", $"Core {c} Usage", Average(x, $"Core {c} Usage"), Average(y, $"Core {c} Usage"), 0, 3, "points"); int clock = Array.FindIndex(x.Names, n => n.StartsWith($"Core {c} Clock", StringComparison.Ordinal));
            list.Number("H12", $"Core {c} Clock", clock < 0 ? null : x.Stats(clock).Average, Average(y, $"Core {c} Clock"), 0.01, 0, ""); 
            foreach (var (id, what, share, least) in new[] { ("H13", "Effective Clock", 0.02, 0.0), ("H14", "C0 Residency", 0.0, 3.0) }) { int i = Array.FindIndex(x.Names, n => n.StartsWith($"Core {c} ", StringComparison.Ordinal) && Split(n).Name.EndsWith(what, StringComparison.Ordinal)); list.Number(id, $"Core {c} {what}", i < 0 ? null : x.Stats(i).Average, Average(y, $"Core {c} {what}"), share, least, share > 0 ? "" : "points"); }
        }
        List<CoreSpeed> s = CoreSpeed.From(x), t = CoreSpeed.From(y); foreach (CoreSpeed c in s) list.Number("H15", $"{c.Core}, clock really reached, %", c.Percent, t.FirstOrDefault(o => o.Core == c.Core)?.Percent, 0, 1, "points");
        if (table == null) return;
        table.Append($"\n## Every value of HWiNFO64 ({x.Names.Length}) and ours ({y.Names.Length})\n\n| Device | HWiNFO64 | Average | Ours, same name | Average |\n|---|---|---|---|---|\n"); var used = new HashSet<int>();
        for (int i = 0; i < x.Names.Length; i++) { var (name, unit) = Split(x.Names[i]); int j = Array.FindIndex(y.Names, n => Split(n) is var o && o.Name == name && o.Unit == unit); if (j >= 0) used.Add(j); table.Append($"| {x.Devices[i]} | {x.Names[i]} | {Checklist.N(x.Stats(i).Average)} | {(j >= 0 ? "yes" : "")} | {(j >= 0 ? Checklist.N(y.Stats(j).Average) : "")} |\n"); }
        table.Append("\nOnly in ours:\n\n| Device | Name | Average |\n|---|---|---|\n"); for (int j = 0; j < y.Names.Length; j++) if (!used.Contains(j)) table.Append($"| {y.Devices[j]} | {y.Names[j]} | {Checklist.N(y.Stats(j).Average)} |\n");
    }

    /// <summary>For two logs of the same run of the game.</summary>
    public static void Compare(string original, string ours, DateTime from, DateTime to, string output)
    {
        var list = new Checklist(); var table = new StringBuilder(); double seconds = (to - from).TotalSeconds; Lines(list, original, ours, from, to, seconds, table);
        list.Save(output, "HWiNFO64 and cs2-sensors while CS2 runs", $"{from:yyyy-MM-dd HH:mm}, {Checklist.N(seconds, "0")} s of the flight over Dust2, both at the same time"); File.AppendAllText(output, table.ToString(), new UTF8Encoding(false));
    }

    public static void Run(string program, string folder, int seconds, int runs, bool load)
    {
        var list = new Checklist(); Directory.CreateDirectory(folder); var at = new Installation { StateFolder = Path.Combine(folder, "state") }; Directory.CreateDirectory(at.StateFolder); byte[] before = Settings(at); var table = new StringBuilder(); double cpuOurs = 0, cpuTheirs = 0;
        for (int run = 1; run <= runs; run++)
        {
            list.Run = run; string original = Path.Combine(folder, $"sensors-{run}-original.csv"), ours = Path.Combine(folder, $"sensors-{run}-ours.csv"); DateTime from = default, to = default; using var stop = new CancellationTokenSource();
            new HwInfo(at, new Reporter(m => Console.WriteLine(m.Text))).During(original, () =>
            {
                var start = new ProcessStartInfo(program, $"--control --output \"{ours}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }; using Process p = Process.Start(start)!;
                if (p.StandardOutput.ReadLine() != "logging") throw new InvalidOperationException("cs2-sensors did not start"); if (load) Load(stop.Token); Thread.Sleep(1500);
                using Process theirs = Programs.Find("HWiNFO64")!; double a = p.TotalProcessorTime.TotalSeconds, b = theirs.TotalProcessorTime.TotalSeconds; from = DateTime.Now; Thread.Sleep(1000 * seconds); to = DateTime.Now; cpuOurs += p.TotalProcessorTime.TotalSeconds - a; cpuTheirs += theirs.TotalProcessorTime.TotalSeconds - b;
                p.StandardInput.WriteLine("stop"); if (!p.WaitForExit(10000)) throw new TimeoutException("cs2-sensors did not end"); stop.Cancel(); return 0;
            });
            Lines(list, original, ours, from, to, seconds, run > 1 ? null : table);
        }
        bool restored = Settings(at).SequenceEqual(before); list.Fact("H2", "HWiNFO64 has its own settings again", "", restored ? "yes" : "NO", "same", restored);
        list.Save(Path.Combine(folder, "sensors.md"), "HWiNFO64 and cs2-sensors", $"{DateTime.Now:yyyy-MM-dd HH:mm}, {runs} runs of {seconds} s, both at the same time{(load ? ", with a changing load on the CPU" : "")}", $"CPU time while logging: HWiNFO64 {Checklist.N(100 * cpuTheirs / runs / seconds)} % of one core, ours {Checklist.N(100 * cpuOurs / runs / seconds)} %");
        File.AppendAllText(Path.Combine(folder, "sensors.md"), table.ToString(), new UTF8Encoding(false));
    }
}
