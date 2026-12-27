using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The test itself. The window starts its own program a second time with "--engine", so that nothing of the window is loaded while CS2 is
/// measured. What happens is written to the output, one message per line.
/// </summary>
public static class EngineMain
{
    public const string Switch = "--engine";

    /// <param name="requestFile">A file with the <see cref="EngineRequest"/>.</param>
    /// <param name="stopName">The name of the <see cref="StopSignal"/>.</param>
    public static int Run(string requestFile, string stopName, Installation? at = null)
    {
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var report = new Reporter(m => { lock (output) output.WriteLine(m.ToLine()); });
        try
        {
            using var stop = new StopSignal(stopName);
            Efficiency.Quiet(true);
            return (int)Run(EngineRequest.Parse(File.ReadAllText(requestFile)), stop, report, at);
        }
        catch (Exception e) { report.Error(e.Message); return (int)EngineExit.Failed; }
    }

    internal static EngineExit Run(EngineRequest request, StopSignal stop, Reporter report, Installation? installation = null)
    {
        Installation at = installation ?? Installation.For(request.Root);
        try
        {
            List<string> problems = BenchTest.Problems(at, request); // something can have changed since the window checked it
            if (problems.Count > 0) { report.Error(string.Join("\n", problems)); return EngineExit.Failed; }
            BenchTest test = request.Test == TestKind.Dust2 ? new Dust2Test(at, request, report, stop) : new DemoTest(at, request, report, stop);
            return test.Run() ? EngineExit.Done : EngineExit.ExtraRunFailed;
        }
        catch (StoppedException) { return EngineExit.Stopped; }
        catch (Exception e) { report.Error(e.Message); return EngineExit.Failed; }
    }
}

/// <summary>What the window needs to know before it starts a test.</summary>
public static class EngineChecks
{
    public static List<string> Problems(EngineRequest request) => BenchTest.Problems(Installation.For(request.Root), request);

    /// <summary>Puts back the settings of other programs when an earlier test was interrupted. Returns what was done.</summary>
    public static List<string> Repair(string root)
    {
        Installation at = Installation.For(root); var said = new List<string>(); var report = new Reporter(m => said.Add(m.Text));
        report.Safely("putting back your HWiNFO64 settings", () => { if (new HwInfo(at, report).Repair() is string s) said.Add(s); });
        report.Safely("putting back your CS Demo Manager settings", () => { if (new DemoManager(at).Repair() is string s) said.Add(s); });
        return said;
    }

    public static string NewestDemo() => DemoManager.NewestDemo();
}
