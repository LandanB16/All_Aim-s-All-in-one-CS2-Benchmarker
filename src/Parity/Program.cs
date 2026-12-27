using System;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Parity;

static class Program
{
    static int Main(string[] args)
    {
        string Value(string name, string usual) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : usual; }
        int seconds = int.Parse(Value("--seconds", "60")), runs = int.Parse(Value("--runs", "3")); string folder = Path.GetFullPath(Value("--folder", "parity"));
        switch (args.FirstOrDefault())
        {
            case "latency": LatencyParity.Run(Value("--program", "cs2-latency.exe"), folder, seconds, runs); return 0;
            case "sensors": SensorParity.Run(Path.GetFullPath(Value("--program", "cs2-sensors.exe")), folder, seconds, runs, !args.Contains("--idle")); return 0;
            case "frames": FrameParity.Compare(Path.GetFullPath(Value("--original", "")), Path.GetFullPath(Value("--ours", "")), Path.Combine(folder, "frames.md")); return 0;
            case "game": GameParity.Run(folder, Path.GetFullPath(Value("--frames", "cs2-frames.exe")), Path.GetFullPath(Value("--latency", "cs2-latency.exe")), Path.GetFullPath(Value("--sensors", "cs2-sensors.exe")), !args.Contains("--no-sensors"), !args.Contains("--no-latency")); return 0;
            case "demos": DemoParity.Run(folder, Path.GetFullPath(Value("--demo", "")), Path.GetFullPath(Value("--tools", "")), runs); return 0;
            case "own": DemoParity.Own(folder, Path.GetFullPath(Value("--tools", "")), Path.GetFullPath(Value("--demo", ""))); return 0;
            default: Console.WriteLine("cs2-parity latency --program <cs2-latency.exe> [--seconds 60] [--runs 3] [--folder parity]\ncs2-parity sensors --program <cs2-sensors.exe> [--seconds 60] [--runs 1] [--folder parity] [--idle]\ncs2-parity frames --original <csv> --ours <csv> [--folder parity]\ncs2-parity game --frames <exe> --latency <exe> --sensors <exe> [--folder parity] [--no-sensors] [--no-latency]   starts the real CS2\ncs2-parity demos --demo <file> --tools <folder> [--runs 3] [--folder parity]   starts the real CS2, in turns with both\ncs2-parity own --demo <file> --tools <folder> [--folder parity]   the whole app with our programs in the real CS2"); return 2;
        }
    }
}
