using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>What both tests have in common: repeating a spoiled run, saving the results, and putting CS2's video settings back.</summary>
abstract class BenchTest
{
    protected readonly Installation at; protected readonly EngineRequest request; protected readonly Reporter report; protected readonly StopSignal stop; protected readonly string folder;

    protected BenchTest(Installation at, EngineRequest request, Reporter report, StopSignal stop)
    {
        this.at = at; this.request = request; this.report = report; this.stop = stop; folder = request.Folder;
    }

    protected string InFolder(string name) => Path.Combine(folder, name);

    /// <summary>Everything that would keep a test from starting. Nothing is changed.</summary>
    public static List<string> Problems(Installation at, EngineRequest request)
    {
        var problems = new List<string>();
        void Need(string file, string more = "") { if (!File.Exists(file)) problems.Add($"Not found: {file}{more}"); }
        Need(at.PresentMon, " (it comes with CapFrameX)");
        if (request.Details) Need(at.LatencyMon);
        if (Programs.IsRunning("cs2")) problems.Add("CS2 is already running. Close it first");
        if (Programs.IsRunning("LatMon")) problems.Add("LatencyMon is already open. Close it first");
        if (Programs.IsRunning("HWiNFO64")) problems.Add("HWiNFO64 is already open and would slow the test down. Close it first");
        if (!Programs.IsRunning("steam")) problems.Add("Steam is not running");
        if (File.Exists(request.Results))
            try { using FileStream f = File.Open(request.Results, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add($"{request.Results} is open in another program. Close it first"); }
        if (request.HwInfoOnly) problems.AddRange(HwInfo.Problems(at));
        if (request.HwInfoOnly ? File.Exists(Path.Combine(request.Folder, "hwinfo.csv")) : Directory.Exists(request.Folder)) problems.Add($"The name '{request.Label}' was already used. Choose another one");
        problems.AddRange(request.Test == TestKind.Dust2 ? Dust2Test.OwnProblems(at) : DemoTest.OwnProblems(at, request));
        return problems;
    }

    /// <summary>Runs all of it. Returns false when only the extra run after the scored ones failed.</summary>
    public bool Run()
    {
        Directory.CreateDirectory(folder);
        string? video = at.VideoSettings(); byte[]? original = video != null ? File.ReadAllBytes(video) : null;
        string copy = InFolder((request.HwInfoOnly ? "hwinfo-" : "") + "cs2_video-backup.txt");
        if (original != null) File.WriteAllBytes(copy, original);
        try { return RunAll(); }
        finally
        {
            if (video != null && original != null)
                report.Safely($"putting back your video settings (copy: {copy})", () =>
                {
                    if (File.Exists(video) && File.ReadAllBytes(video).SequenceEqual(original)) return;
                    File.WriteAllBytes(video, original); report.Say("CS2 had changed your video settings file. It was put back.");
                });
        }
    }

    protected abstract bool RunAll();

    /// <summary>Runs a test. If another window or a freeze spoiled it, it is repeated once.</summary>
    internal static T WithRetry<T>(Func<T> test, StopSignal stop, Reporter report, double pause, params string[] leftovers)
    {
        stop.Check();
        try { return test(); }
        catch (SpoiledRunException e)
        {
            stop.Check();
            report.Say($"  {e.Message}. Trying once more"); stop.Wait((int)(1000 * pause));
            foreach (string old in leftovers) if (File.Exists(old)) File.Delete(old);
            return test();
        }
    }

    protected T WithRetry<T>(Func<T> test, params string[] leftovers) => WithRetry(test, stop, report, at.Times.BetweenRuns, leftovers.Select(InFolder).ToArray());

    /// <summary>The extra run after the scored ones. They are already saved, so only this part can fail.</summary>
    protected bool Extra(Action run)
    {
        try { run(); return true; }
        catch (StoppedException) { throw; }
        catch (Exception e) { report.Say($"  This run failed: {e.Message}"); return false; }
    }

    protected void SaveSensors(HwInfoRun run)
    {
        HwSummary h = HwSummary.Save(InFolder("hwinfo"), Recorder.ToClock(run.Frames[0].Time), Recorder.ToClock(run.Frames[^1].Time));
        foreach (string line in h.Lines()) report.Say("  " + line);
        report.Say($"  {Numbers.Write(FrameStats.Measure(run.Frames).AvgFps)} FPS average while HWiNFO64 was running"); report.Say($"Saved in {folder}");
    }
    protected readonly record struct HwInfoRun(Frame[] Frames);

    protected static KeyValuePair<string, string> Cell(string name, string value) => new(name, value);

    protected void SaveRow(IEnumerable<KeyValuePair<string, string>> row) => ResultFile.AddRow(request.Results, row, text => report.Say("  " + text));

    protected static string Summary(FrameStats s) =>
        $"  {Numbers.Write(s.AvgFps)} FPS average, {Numbers.Write(s.Low1)} 1% low, {Numbers.Write(s.Low01)} 0.1% low, longest frame {Numbers.Write(s.LongestMs)} ms";

    protected static string Clock() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", Numbers.Invariant);

    /// <summary>The version of CS2 and of the graphics driver. They are saved, because they can explain a change.</summary>
    protected (string Game, string Driver) Versions()
    {
        string info = Path.Combine(at.Csgo, "steam.inf"), game = File.Exists(info) ? Regex.Match(File.ReadAllText(info), @"PatchVersion=(\S+)").Groups[1].Value : "", driver = "";
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, DriverVersion FROM Win32_VideoController");
            foreach (ManagementBaseObject card in search.Get())
                using (card)
                    if (Regex.IsMatch($"{card["Name"]}", "NVIDIA|AMD|Radeon|Intel", RegexOptions.IgnoreCase)) { driver = $"{card["DriverVersion"]}"; break; }
        }
        catch (Exception e) { report.Say($"The version of the graphics driver could not be read: {e.Message}"); } // the results are right without it
        return (game, driver);
    }

    protected static string FileValue(string file, string pattern) => Regex.Match(File.ReadAllText(file), pattern).Groups[1].Value;
    protected const string WidthPattern = "\"setting\\.defaultres\"\\s+\"(\\d+)\"", HeightPattern = "\"setting\\.defaultresheight\"\\s+\"(\\d+)\"";
}
