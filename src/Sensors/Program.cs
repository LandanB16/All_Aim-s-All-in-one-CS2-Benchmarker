using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Cs2Benchmark.Sensors;

static class Program
{
    const string Help = """
        Logs every sensor of this PC in the format of HWiNFO64. Needs administrator rights and the driver PawnIO.

          cs2-sensors --output C:\results\sensors.csv --seconds 60      logs for a minute
          cs2-sensors --list                                            shows every sensor and its value now

          --output FILE     the log
          --seconds N       how long. Without it, until Ctrl+C is pressed
          --interval N      milliseconds between two lines, 250 without it, at least 100
          --control         logs until the line "stop" or the end of its input. The benchmark uses this
          --list            shows the sensors and ends
        """;

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false); CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string? Value(string name) { int i = Array.IndexOf(args, name); return i < 0 ? null : i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{name} needs a value"); }
        double Number(string name, double usual, double least, double most) => Value(name) is not string s ? usual : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= least && v <= most ? v : throw new ArgumentException($"{name} needs a number between {least} and {most}");
        try
        {
            string[] known = { "--output", "--seconds", "--interval", "--control", "--list" }; if (args.Length == 0 || args.Contains("--help") || args.Contains("-h")) { Console.WriteLine(Help); return 0; }
            if (args.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal) && !known.Contains(a)) is string wrong) throw new ArgumentException($"Unknown option {wrong}. --help shows all of them");
            int interval = (int)Number("--interval", 250, 100, 60000); double seconds = Number("--seconds", 0, 1, 86400); string? file = Value("--output"); bool control = args.Contains("--control"), list = args.Contains("--list");
            if (!list && string.IsNullOrEmpty(file)) throw new ArgumentException("--output is missing");
            using var logger = new Logger(); if (logger.Warning.Length > 0) Console.Error.WriteLine(logger.Warning);
            if (list) { foreach (Column c in logger.Columns) Console.WriteLine($"{c.Device,-52} {c.Name,-44} {c.Cell(),12} {c.Unit}"); Console.WriteLine($"{logger.Columns.Count} sensors"); return 0; }
            using var stop = new ManualResetEvent(false); Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };
            if (control) new Thread(() => { while (Console.ReadLine() is string l && l.Trim() != "stop") { } stop.Set(); }) { IsBackground = true }.Start(); // the end of the input is the end of the program that wants the log
            using Timer? end = !control && seconds > 0 ? new Timer(_ => stop.Set(), null, (int)(1000 * seconds) + interval / 2, Timeout.Infinite) : null; // kept, or .NET would tidy it up before its time
            logger.Write(Path.GetFullPath(file!), interval, stop, () => { if (control) Console.WriteLine("logging"); });
            if (control && logger.Missed > 0) Console.Error.WriteLine($"{logger.Missed} lines are missing, because a reading took longer than {interval} ms");
            Console.WriteLine(control ? "stopped" : $"{logger.Columns.Count} sensors, {logger.Lines} lines{(logger.Missed > 0 ? $", {logger.Missed} left out because a reading took longer than {interval} ms" : "")}. CPU time used: {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:0.0} s"); return 0;
        }
        catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException or IOException) { Console.Error.WriteLine(e.Message); return e is ArgumentException ? 2 : 1; }
    }
}
