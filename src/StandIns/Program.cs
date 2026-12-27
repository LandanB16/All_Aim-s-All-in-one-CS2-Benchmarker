using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Cs2Benchmark.StandIns;

/// <summary>
/// One program that plays the part its file name says. What it should do is in "behavior.txt" in the folder of the stand-in Steam, whose path is
/// in the environment variable CS2BENCH_STANDIN.
/// </summary>
static class Program
{
    public static string Home => Environment.GetEnvironmentVariable("CS2BENCH_STANDIN") ?? AppDomain.CurrentDomain.BaseDirectory;
    public static double Counter => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    public static bool Behaves(string what) { string f = Path.Combine(Home, "behavior.txt"); return File.Exists(f) && File.ReadAllText(f).Contains(what); }

    /// <summary>Something that only happens the first time.</summary>
    public static bool Once(string what)
    {
        string f = Path.Combine(Home, what + ".done");
        if (!Behaves(what) || File.Exists(f)) return false;
        File.WriteAllText(f, ""); return true;
    }

    [STAThread]
    static int Main(string[] args)
    {
        string name = Path.GetFileNameWithoutExtension(Application.ExecutablePath).ToLowerInvariant();
        try
        {
            switch (name)
            {
                case "steam": return Steam(args);
                case "cs2": Application.Run(new Game(args)); return 0;
                case "latmon": Application.Run(new LatencyMonitor()); return 0;
                case "cs2-latency": return CommandMonitor.Run(args);
                case "hwinfo64": Application.Run(new SensorMonitor()); return 0;
                case "cs2-sensors": return CommandSensors.Run(args);
                case "csda": return Analyzer.Run(args);
                case "cs2-demo": return DemoPlayer.Run(args);
                case "ffmpeg": return Join(args);
                case "csdmvideo": return VideoMaker.Run(args);
                case "someapp": Application.Run(new Form { Text = "Some app" }); return 0;
                default: return FrameRecorder.Run(args);
            }
        }
        catch (Exception e) { File.AppendAllText(Path.Combine(Home, "standin-errors.txt"), $"{name}: {e}\r\n"); return 99; }
    }

    static int Steam(string[] args)
    {
        if (args.Contains("-applaunch")) { File.AppendAllText(Path.Combine(Home, "launches.txt"), string.Join(" ", args) + "\r\n"); Process.Start(Path.Combine(Home, "cs2.exe"), "dust2"); return 0; }
        System.Threading.Thread.Sleep(180000); // the Steam that is already running; the test ends it
        return 0;
    }

    /// <summary>FFmpeg, which joins the videos in a list.</summary>
    static int Join(string[] args)
    {
        if (Behaves("cannot join")) { Console.Error.WriteLine("Conversion failed!"); return 1; }
        File.WriteAllText(args.Last(), string.Join(" + ", File.ReadAllLines(Value(args, "-i")).Select(l => File.ReadAllText(l.Substring(6, l.Length - 7))))); return 0;
    }

    public static string Value(string[] args, string name) => args[Array.IndexOf(args, name) + 1];
}
