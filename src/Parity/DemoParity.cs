using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Parity;

/// <summary>
/// The app's own demo test in the real CS2, in turns with CS Demo Manager and with cs2-demo: the same demo, round and player. The runs cannot be at the same time, so their scores differ by
/// chance too; how much is seen between the runs of the original.
/// </summary>
static class DemoParity
{
    static string Hash(string file) { using var s = SHA256.Create(); return File.Exists(file) ? BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(file))) : "none"; }
    static Dictionary<string, string> State(Installation at)
    {
        string user = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(at.VideoSettings()!)!, "..", "..")); var all = Directory.GetFiles(user, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hash);
        foreach (string f in new[] { Path.Combine(at.Csgo, "gameinfo.gi"), Path.Combine(at.Csgo, "timedemo_profile.csv"), at.DemoManagerSettings }) all[f] = Hash(f); all["csdm folder"] = Directory.Exists(Path.Combine(at.Csgo, "csdm")) ? "there" : "none"; return all;
    }

    public static void Run(string folder, string demo, string tools, int runs)
    {
        var list = new Checklist(); Directory.CreateDirectory(folder); string root = Path.Combine(folder, "results"); Directory.CreateDirectory(root); var at = new Installation { StateFolder = Path.Combine(folder, "state"), OwnDemo = Path.Combine(tools, "cs2-demo.exe") }; Directory.CreateDirectory(at.StateFolder);
        var before = State(at); var scores = new Dictionary<bool, List<CsvTable.Row>> { [false] = new(), [true] = new() }; var said = new List<string>(); using var stop = new StopSignal("CS2Parity-" + Guid.NewGuid().ToString("N"));
        for (int run = 1; run <= runs; run++)
            foreach (bool own in new[] { false, true })
            {
                string label = $"{(own ? "ours" : "original")} {run}"; Console.WriteLine($"== {label}, {DateTime.Now:HH:mm:ss}");
                var request = new EngineRequest { Root = root, Test = TestKind.Demo, Label = label, Runs = 1, DemoFile = demo, OwnResolution = true, Width = 1280, Height = 720, Tools = new OwnTools { Demos = own } };
                EngineExit exit = EngineMain.Run(request, stop, new Reporter(m => { Console.WriteLine($"   {m.Text}"); lock (said) said.Add($"{label}: {m.Kind}: {m.Text}"); }), at); if (exit != EngineExit.Done) throw new InvalidOperationException($"{label} ended with {exit}");
                scores[own].Add(CsvTable.Read(request.Results).Rows.Last()); string log = Path.Combine(request.Folder, "run1.log"); if (own) said.Add($"{label}: {DemoManager.ReadText(log)}");
            }
        CsvTable.Row a = scores[false][0], b = scores[true][0]; foreach (string same in new[] { "StartTick", "Round", "Player", "Pov", "Resolution", "Seconds" }) list.Text(same is "Resolution" ? "D8" : same is "Player" or "Pov" ? "D6" : "D2", same, a[same], b[same]);
        double Mean(bool own, string column) => scores[own].Average(r => r.Number(column) ?? double.NaN); double Spread(string column) { double[] v = scores[false].Select(r => r.Number(column) ?? double.NaN).ToArray(); return (v.Max() - v.Min()) / v.Average(); }
        foreach ((string column, double share) in new[] { ("AvgFps", 0.03), ("P1Fps", 0.05), ("Low1", 0.1), ("MedianMs", 0.03), ("CpuBusyMs", 0.03), ("GpuBusyMs", 0.03), ("LatencyMs", 0.05) }) list.Number("D12", $"{column}, mean of {runs}; the runs of the original differ by {Checklist.N(100 * Spread(column))} %", Mean(false, column), Mean(true, column), share, 0, "");
        var after = State(at); List<string> changed = before.Where(f => !after.TryGetValue(f.Key, out string? h) || h != f.Value).Select(f => Path.GetFileName(f.Key)).Concat(after.Keys.Except(before.Keys).Select(f => "new: " + Path.GetFileName(f))).ToList();
        list.Fact("D10", "Files that are different afterwards", "", changed.Count == 0 ? "none" : string.Join(", ", changed), "none", changed.Count == 0); File.WriteAllLines(Path.Combine(folder, "said.txt"), said);
        list.Save(Path.Combine(folder, "demos.md"), "CS Demo Manager and cs2-demo", $"{DateTime.Now:yyyy-MM-dd HH:mm}, {runs} tests each in the real CS2, in turns, run by the app's own engine");
    }

    /// <summary>The whole app with only our own programs in the real CS2: a Dust2 test with the latency run, and the sensor run.</summary>
    public static void Own(string folder, string tools, string demo)
    {
        Directory.CreateDirectory(folder); string root = Path.Combine(folder, "results"); Directory.CreateDirectory(root); string T(string name) => Path.Combine(tools, name); using var stop = new StopSignal("CS2Parity-" + Guid.NewGuid().ToString("N"));
        var at = new Installation { StateFolder = Path.Combine(folder, "state"), OwnDemo = T("cs2-demo.exe"), OwnFrames = T("cs2-frames.exe"), OwnLatency = T("cs2-latency.exe"), OwnSensors = T("cs2-sensors.exe"), PresentMon = "none", LatencyMon = "none", HwInfo = "none", DemoManager = "none", DemoAnalyzer = "none" }; Directory.CreateDirectory(at.StateFolder); var before = State(at);
        var basis = new EngineRequest { Root = root, Test = TestKind.Dust2, Label = "own", Runs = 1, DemoFile = demo, OwnResolution = true, Width = 1280, Height = 720, Tools = new OwnTools { Latency = true, Sensors = true, Frames = true, Demos = true } };
        foreach (EngineRequest r in new[] { basis with { Details = true }, basis with { HwInfoOnly = true }, basis with { Test = TestKind.Demo } })
        { Console.WriteLine($"== {r.Test}{(r.HwInfoOnly ? ", sensors" : r.Details ? ", with latency" : "")}, {DateTime.Now:HH:mm:ss}"); EngineExit exit = EngineMain.Run(r, stop, new Reporter(m => Console.WriteLine($"   {m.Kind}: {m.Text}")), at); Console.WriteLine($"   ended with {exit}"); if (exit != EngineExit.Done) return; }
        var after = State(at); Console.WriteLine("different afterwards: " + string.Join(", ", before.Where(f => !after.TryGetValue(f.Key, out string? h) || h != f.Value).Select(f => Path.GetFileName(f.Key)).Concat(after.Keys.Except(before.Keys).Select(f => "new: " + Path.GetFileName(f))).DefaultIfEmpty("nothing")));
    }
}
