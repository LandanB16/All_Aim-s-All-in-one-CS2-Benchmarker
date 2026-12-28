using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cs2Benchmark.StandIns;

/// <summary>PresentMon: writes a recording when its session is stopped. The frame at the start of the flight is a long one.</summary>
static class FrameRecorder
{
    public static int Run(string[] args)
    {
        using var end = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + Program.Value(args, "--session_name") + "-standin");
        if (args.Contains("--terminate_existing_session")) { end.Set(); return 0; }
        end.Reset(); double start = Program.Counter;
        if (Program.Behaves("loses frames")) Console.Error.WriteLine("warning: 7 ETW events were lost.");
        if (args.Contains("--output_stdout"))
        {
            Console.WriteLine("Application,ProcessID,SwapChainAddress,MsBetweenPresents,MsPCLatency"); // while the game runs, a line for each frame
            while (!end.WaitOne(20)) { for (int i = 0; i < 10; i++) Console.WriteLine("cs2.exe,1,0x1,2.0000,9.5000"); Console.Out.Flush(); }
            return 0;
        }
        end.WaitOne(120000); double stop = Program.Counter;

        string flight = Path.Combine(Program.Home, "flight.txt"); double long1 = File.Exists(flight) ? double.Parse(File.ReadAllText(flight), CultureInfo.InvariantCulture) : -1; var r = new Random(5); bool done = false;
        using var w = new StreamWriter(Program.Value(args, "--output_file"));
        w.WriteLine("Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,CPUStartQPCTimeInMs,MsBetweenPresents,MsCPUBusy,MsGPUBusy,MsPCLatency");
        string playing = Path.Combine(Program.Home, "playing.txt"); // a part of a demo whose ticks are known. "load.txt" has the CPU time from a tick on, line by line
        if (File.Exists(playing))
        {
            double[] part = File.ReadAllText(playing).Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray(); File.Delete(playing); double[][] load = File.ReadAllLines(Path.Combine(Program.Home, "load.txt")).Select(l => l.Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray()).ToArray();
            for (double at = part[2]; at < part[3];)
            {
                double tick = part[0] + (at - part[2]) / 1000 * part[1], cpu = load.Where(l => l[0] <= tick).Select(l => l[1]).DefaultIfEmpty(2).Last() * (0.95 + 0.1 * r.NextDouble());
                w.WriteLine(string.Format(CultureInfo.InvariantCulture, "cs2.exe,1,0x1,DXGI,0,512,1,Hardware: Independent Flip,{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000}", at, cpu * 1.05, cpu, 1.0, cpu + 1)); at += cpu * 1.05;
            }
            return 0;
        }
        for (double at = start; at < stop;)
        {
            double ft = 1.5 + r.NextDouble(); if (!done && long1 > 0 && at >= long1) { ft = 22.5; done = true; }
            at += ft; w.WriteLine(string.Format(CultureInfo.InvariantCulture, "cs2.exe,1,0x1,DXGI,0,512,1,Hardware: Independent Flip,{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000}", at, ft, ft * 0.9, ft * 0.6, ft + 1));
        }
        return 0;
    }
}

/// <summary>The analyzer of CS Demo Manager: a demo with one round.</summary>
static class Analyzer
{
    public static int Run(string[] args)
    {
        if (Program.Behaves("slow reading")) System.Threading.Thread.Sleep(800);
        string ready = Path.ChangeExtension(Program.Value(args, "-demo-path"), ".json"); if (File.Exists(ready)) { File.Copy(ready, Path.Combine(Program.Value(args, "-output"), "demo.json")); return 0; }
        File.WriteAllText(Path.Combine(Program.Value(args, "-output"), "demo.json"), "{\"tickrate\":64,\"players\":{\"76561198000000011\":{\"name\":\"me\"}},\"rounds\":[{\"number\":3,\"freezeTimeEndTick\":30000,\"endTick\":36400,\"teamAEconomyType\":\"full\",\"teamBEconomyType\":\"full\"}],\"kills\":[]}");
        return 0;
    }
}
