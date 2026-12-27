using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Cs2Benchmark.Latency;

static class Program
{
    const string Help = """
        Measures how long drivers keep the CPUs busy (DPCs and ISRs), hard page faults, and how long a program waits for its turn. Needs administrator rights.

          cs2-latency --seconds 60 --output C:\results\pc      measures for a minute and writes C:\results\pc-report.txt and three tables
          cs2-latency --live                                   shows the values every second until a key is pressed

          --seconds N       how long to measure. Without it, until a key is pressed
          --output PREFIX   where the report and the tables go. Without it, only a summary is shown
          --live            shows the values while it measures
          --control         takes the commands start, stop, save and quit from its input, one per line. The benchmark uses this
          --session NAME    the name of the tracing session, when two of them run at once
          --stop-session    only ends a session that was left behind
        """;
    const uint Kinds = Native.Processes | Native.Threads | Native.Images | Native.Dpcs | Native.Interrupts | Native.HardFaults | Native.Switches | Native.Readied;
    const int WarmUp = 1000; // milliseconds in which Windows lists the drivers and programs that are already there

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? Value(string name) { int i = Array.IndexOf(args, name); return i < 0 ? null : i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{name} needs a value"); }
        try
        {
            string[] known = { "--seconds", "--output", "--live", "--control", "--session", "--stop-session" }; if (args.Length == 0 || args.Contains("--help") || args.Contains("-h")) { Console.WriteLine(Help); return 0; }
            if (args.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal) && !known.Contains(a)) is string wrong) throw new ArgumentException($"Unknown option {wrong}. --help shows all of them");
            string session = Value("--session") ?? "CS2BenchLatency", output = Value("--output") ?? "";
            if (args.Contains("--stop-session")) { Console.WriteLine(KernelTrace.StopOld(session) ? "The session was ended" : "There was no session"); return 0; }
            double seconds = Value("--seconds") is string s ? double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v <= 86400 ? v : throw new ArgumentException("--seconds needs a number between 0 and 86400") : 0;
            return args.Contains("--control") ? Controlled(session, output) : Once(session, output, seconds, args.Contains("--live"));
        }
        catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception or TimeoutException) { Console.Error.WriteLine(e.Message); return e is ArgumentException ? 2 : 1; }
    }

    /// <summary>A trace and what it adds up. One of these is one measurement.</summary>
    sealed unsafe class Run : IDisposable
    {
        public readonly Measurement Data = new(Native.CpuCount); readonly Probe probe = new(); readonly KernelTrace trace; readonly Native.ConsoleHandler closing;
        public Run(string session)
        {
            Data.Watch(probe); try { trace = new KernelTrace(session, Kinds, Data.Read); } catch { probe.Dispose(); throw; }
            closing = what => { if (what >= 2) try { KernelTrace.StopOld(session); } catch (Exception e) when (e is UnauthorizedAccessException or System.ComponentModel.Win32Exception) { } return false; }; // the window is closed or the user signs out: Windows ends this program at once, but would leave the trace running
            Native.SetConsoleCtrlHandler(closing, true);
        }
        public Report Finish() { trace.Stop(); if (trace.Error is Exception e) throw new IOException($"The trace could not be read completely: {e.Message}", e); return new Report(Data, trace.Lost); }
        public void Dispose() { Native.SetConsoleCtrlHandler(closing, false); trace.Dispose(); probe.Dispose(); }
    }

    static int Once(string session, string output, double seconds, bool live)
    {
        using var stop = new ManualResetEventSlim(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); }; // the session would stay behind
        using var run = new Run(session); stop.Wait(WarmUp); run.Data.Begin(Stopwatch.GetTimestamp()); var clock = Stopwatch.StartNew(); bool keys = seconds == 0 && !Console.IsInputRedirected;
        if (seconds == 0) Console.WriteLine(keys ? "Measuring. Any key stops it" : "Measuring. Ctrl+C stops it");
        while (!stop.IsSet && (seconds == 0 || clock.Elapsed.TotalSeconds < seconds))
        {
            stop.Wait(seconds == 0 ? 200 : (int)Math.Max(1, Math.Min(200, 1000 * (seconds - clock.Elapsed.TotalSeconds)))); if (keys && Console.KeyAvailable) { Console.ReadKey(true); break; }
            if (live && clock.ElapsedMilliseconds / 1000 != (clock.ElapsedMilliseconds - 200) / 1000) Console.WriteLine(run.Data.Now());
        }
        run.Data.End(Stopwatch.GetTimestamp()); Report r = run.Finish(); if (output.Length > 0) r.Save(output); foreach (string line in r.Summary()) Console.WriteLine(line); if (output.Length > 0) Console.WriteLine($"Saved in {output}-report.txt"); return 0;
    }

    /// <summary>Every command is answered with one line. The end of the input is the end of the program that sends them, and stops everything.</summary>
    static int Controlled(string session, string output)
    {
        // when Windows is set to UTF-8, .NET puts a mark before the first command, and only this reader leaves it out
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var run = new Run(session); Thread.Sleep(WarmUp); Report? done = null; bool started = false; Console.WriteLine("ready");
        while (input.ReadLine() is string command)
            switch (command.Trim())
            {
                case "start": if (started) { Console.WriteLine("error it was already started"); break; } run.Data.Begin(Stopwatch.GetTimestamp()); started = true; Console.WriteLine("started"); break;
                case "stop": if (!started || done != null) { Console.WriteLine("error it does not measure"); break; } run.Data.End(Stopwatch.GetTimestamp()); Console.WriteLine("stopped"); done = run.Finish(); break;
                case "save": if (done == null) { Console.WriteLine("error nothing was measured yet"); break; } try { done.Save(output); Console.WriteLine("saved"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Console.WriteLine($"error {e.Message}"); } break;
                case "quit": return 0;
                default: Console.WriteLine("error unknown command"); break;
            }
        return 0;
    }
}
