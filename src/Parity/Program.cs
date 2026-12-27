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
            default: Console.WriteLine("cs2-parity latency --program <cs2-latency.exe> [--seconds 60] [--runs 3] [--folder parity]"); return 2;
        }
    }
}
