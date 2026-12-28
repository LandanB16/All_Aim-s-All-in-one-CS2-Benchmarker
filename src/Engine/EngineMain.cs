using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// <param name="window">The number of the process that started this one. The test ends with it.</param>
    public static int Run(string requestFile, string stopName, string window)
    {
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var report = new Reporter(m =>
        {
            try { lock (output) output.WriteLine(m.ToLine()); }
            catch (IOException) { } // the window is gone, and so is everybody who could read this. The test is being stopped for the same reason
        });
        try
        {
            using var stop = new StopSignal(stopName, Process.GetProcessById(int.Parse(window, Numbers.Invariant)));
            Efficiency.Quiet(true);
            return (int)Run(EngineRequest.Parse(File.ReadAllText(requestFile)), stop, report);
        }
        catch (Exception e) { report.Error(e.Message); return (int)EngineExit.Failed; }
    }

    internal static EngineExit Run(EngineRequest request, StopSignal stop, Reporter report, Installation? installation = null)
    {
        Installation at = installation ?? Installation.For(request.Root);
        using TestMark? mark = TestMark.Take(20); if (mark == null) { report.Error("Another test still runs or is being ended"); return EngineExit.Failed; }
        try
        {
            List<string> problems = BenchTest.Problems(at, request); // something can have changed since the window checked it
            if (problems.Count > 0) { report.Error(string.Join("\n", problems)); return EngineExit.Failed; }
            BenchTest test = request.Ranking ? new RoundTest(at, request, report, stop) : request.Test == TestKind.Dust2 ? new Dust2Test(at, request, report, stop) : new DemoTest(at, request, report, stop);
            return test.Run() ? EngineExit.Done : EngineExit.ExtraRunFailed;
        }
        catch (StoppedException) { return EngineExit.Stopped; }
        catch (Exception e) { report.Error(e.Message); BenchTest.SaveError(Directory.Exists(request.Folder) ? request.Folder : at.StateFolder, e); return EngineExit.Failed; }
    }
}

/// <summary>What the window needs to know before it starts a test.</summary>
public static class EngineChecks
{
    public static List<string> Problems(EngineRequest request) => BenchTest.Problems(Installation.For(request.Root), request);

    /// <summary>How the PC is set up at this moment, for <see cref="BaselineAge"/> and <see cref="Turns.Doubt"/>. It asks Windows and takes a moment, so do not call it on the thread of the window.</summary>
    /// <param name="like">A state that was saved with a set, so that the same settings are read as for that one.</param>
    public static PcState Today(string root, TestKind test, PcState? like = null) => BenchTest.Today(Installation.For(root), test, like);

    /// <summary>Puts back the settings of other programs when an earlier test was interrupted. Returns what was done.</summary>
    public static List<string> Repair(string root) => Repair(Installation.For(root), 60);

    /// <summary>For a test that was ended from outside. No CS2 ran before it, so the one that is left belongs to it, and the settings can only come back without it.</summary>
    public static List<string> CloseGameAndRepair(string root)
    {
        Programs.KillAll("cs2"); for (int i = 0; i < 100 && Programs.IsRunning("cs2"); i++) System.Threading.Thread.Sleep(100);
        return Repair(root);
    }

    internal static List<string> Repair(Installation at, double wait)
    {
        var said = new List<string>(); var report = new Reporter(m => said.Add(m.Text));
        void Step(string what, Func<string?> step) => report.Safely(what, () => { if (step() is string s) said.Add(s); });
        using TestMark? mark = TestMark.Take(wait); if (mark == null) { said.Add("An earlier test still runs. Wait until it has ended, then open this window again"); return said; }
        if (DemoVideo.StillRuns(at) is string busy) { said.Add(busy); return said; } // it needs everything as it is, and puts it back when it is over
        Step("putting back your CS2 video settings", new VideoSettings(at).Repair);
        Step("deleting the start commands of a test", () => { SafeFile.Delete(at.StartCommands); return null; });
        Step("putting back your power plan", new PowerPlan(at).Repair);
        Step("putting back the settings of CS Demo Manager's CS2", new RecordingSettings(at).Repair);
        Step("putting back your own CS2 settings", new RecordingSettings(at, true).Repair);
        Step("looking after an interrupted recording", () => DemoVideo.Repair(at));
        Step("removing the plugin of CS Demo Manager from CS2", new DemoManager(at).RepairPlugin);
        Step("putting back your HWiNFO64 settings", new HwInfo(at, report).Repair);
        Step("putting back your CS Demo Manager settings", new DemoManager(at).Repair);
        Step("ending the trace of an interrupted test", () => OwnLatency.EndOld(at));
        Step("deleting the settings of an interrupted demo playback", () => { if (!Programs.IsRunning("cs2")) DemoTest.DeleteSettings(at); return null; }); // while CS2 runs, it can still use them
        return said;
    }

    /// <summary>What the rounds of any demo would be measured with now, to see with <see cref="RoundRanking.Old"/> whether a ranking is old. Null when it cannot be read. It asks Windows for the driver, so never call it from the window's own thread.</summary>
    public static RoundRecipe? RecipeNow(string root)
    {
        Installation at = Installation.For(root); try { if (at.VideoSettings() is not string video) return null; (string game, string driver) = BenchTest.Versions(at, _ => { }); return RoundRecipe.OfPc(File.ReadAllText(video), game, driver); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string NewestDemo() => DemoManager.NewestDemo();
    /// <summary>Why CS2 cannot play a demo from this place, or null.</summary>
    public static string? DemoPathProblem(string demo) => DemoManager.PathProblem(demo);
    /// <summary>What the user has to do with such a demo, in a few words.</summary>
    public static string DemoPathHelp(string demo) => DemoManager.NameIsWrong(demo) ? "Rename this demo first" : "Move this demo first";
}
