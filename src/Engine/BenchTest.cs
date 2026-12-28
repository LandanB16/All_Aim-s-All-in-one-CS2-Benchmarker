using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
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

    /// <summary>Steam was told to start CS2, and it did not open. It can still do that after the test.</summary>
    protected bool MayStillOpen;

    /// <summary>Everything that would keep a test from starting. Nothing is changed.</summary>
    public static List<string> Problems(Installation at, EngineRequest request)
    {
        var problems = new List<string>();
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) problems.Add("The benchmark needs administrator rights to record frames. Close it and start it as administrator");
        if (Directory.Exists(at.VideoBackup)) problems.Add(VideoSettings.Pending(at)); if (DemoVideo.StillRuns(at) is string video) problems.Add(video); // making the video file would cost FPS
        void Need(string file, string more = "") { if (!File.Exists(file)) problems.Add($"Not found: {file}{more}"); }
        Need(at.Recorder(request.Tools), request.Tools.Frames ? "" : " (it comes with CapFrameX)");
        if (request.Details) Need(request.Tools.Latency ? at.OwnLatency : at.LatencyMon);
        if (Programs.IsRunning("cs2")) problems.Add("CS2 is already running. Close it first");
        if (Programs.IsRunning("LatMon")) problems.Add("LatencyMon is already open. Close it first");
        if (Programs.IsRunning("HWiNFO64")) problems.Add("HWiNFO64 is already open and would slow the test down. Close it first");
        if (!Programs.IsRunning("steam")) problems.Add("Steam is not running");
        if (File.Exists(request.Results))
            try { using FileStream f = File.Open(request.Results, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add($"{request.Results} is open in another program. Close it first"); }
        if (request.HighPower && new PowerPlan(at).Problem is string plan) problems.Add(plan);
        if (request.HwInfoOnly) problems.AddRange(request.Tools.Sensors ? OwnSensors.Problems(at) : HwInfo.Problems(at));
        if (request.Ranking) { problems.AddRange(RoundTest.OwnProblems(at, request)); return problems; } // it has no name that could be used already
        if ((request.Append || request.HwInfoOnly) && AppendProblem(request) is string other) problems.Add(other); // the sensors of something else say nothing about a set
        if (request.HwInfoOnly || !request.Append) if (request.HwInfoOnly ? File.Exists(Path.Combine(request.Folder, "hwinfo.csv")) : Directory.Exists(request.Folder)) problems.Add($"The name '{request.Label}' was already used. Choose another one");
        problems.AddRange(request.Test == TestKind.Dust2 ? Dust2Test.OwnProblems(at) : DemoTest.OwnProblems(at, request));
        return problems;
    }

    static string? AppendProblem(EngineRequest request)
    {
        try { return BenchPlan.AppendProblem(request) ?? (request.HwInfoOnly || Directory.Exists(request.Folder) || MoreRuns.Rows(request.Root, request.Test, request.Label).Count > 0 ? null : $"There is no test named '{request.Label}' that runs could be added to"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"The results could not be read, so no runs can be added: {e.Message}"; }
    }

    /// <summary>The number of the first run of this test. It is above 1 when runs are added to a set.</summary>
    protected int First { get; private set; } = 1;
    List<CsvTable.Row> earlier = new(); readonly HashSet<string> different = new();

    /// <summary>Runs all of it. Returns false when only the extra run after the scored ones failed.</summary>
    public bool Run()
    {
        Prepare();
        if (request.Append && !request.HwInfoOnly)
        {
            earlier = MoreRuns.Rows(request.Root, request.Test, request.Label); First = MoreRuns.Next(request.Root, request.Test, request.Label);
            report.Say($"'{request.Label}' has {earlier.Count} {(earlier.Count == 1 ? "run" : "runs")} already, and {(request.Runs == 1 ? "one more is" : $"{request.Runs} more are")} added. They are numbered from {First} on");
        }
        Directory.CreateDirectory(folder);
        var video = new VideoSettings(at); video.Keep(); var power = new PowerPlan(at);
        try { if (request.HighPower) report.Say(power.Use()); SavePc(); return RunAll(); }
        finally { if (request.HighPower) report.Safely("putting back your power plan", () => power.Restore()); report.Safely($"putting back your CS2 video settings (copy: {at.VideoBackup})", () => { if (video.Restore(MayStillOpen)) report.Say("CS2 had changed your video settings file. It was put back."); }); }
    }

    /// <summary>The folder with the settings that CS2 gets in this test. Null when it is not known.</summary>
    protected virtual string? SettingsFolder => SettingsFolderOf(at, request.Test, false);
    /// <param name="ranked">A round that was measured is tested with the settings of the user, and not with those that demos are played with otherwise.</param>
    protected static string? SettingsFolderOf(Installation at, TestKind test, bool ranked) => test == TestKind.Demo && !ranked ? DemoTest.PlaybackSettings(at) : at.VideoSettings() is string file ? Path.GetDirectoryName(file) : null;

    /// <summary>How the PC is set up now for this test, with the versions of the driver and of CS2, which the results have for each run.</summary>
    /// <param name="like">A state that was saved with a set. The same settings are read as for that one.</param>
    internal static PcState Today(Installation at, TestKind test, PcState? like = null)
    {
        PcState now = PcInfo.Read(SettingsFolderOf(at, test, like?.Of(PcState.DemoSettings) != null)); (string game, string driver) = Versions(at, _ => { }); now.Add(PcState.Driver, driver); now.Add(PcState.Game, game); return now;
    }

    /// <summary>What this test does differently, so that a comparison can name it.</summary>
    protected virtual void AddTo(PcState state) { }

    /// <summary>How the PC is set up, for the comparisons. A sensor run that was added later does not change what is known about the scored runs.</summary>
    protected virtual void SavePc()
    {
        bool more = request.Append && !request.HwInfoOnly; if (!more && File.Exists(InFolder(PcState.FileName))) return;
        try { PcState state = PcInfo.Read(SettingsFolder); AddTo(state); if (!more) state.Save(folder); else if (PcState.Keep(folder, state, First, RunCatalog.NumbersOf(earlier).ToList()) is string changed) report.Say($"  This PC is not set up as in the earlier runs: {changed}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { report.Say($"How this PC is set up could not be saved, so Compare cannot name it: {e.Message}"); } // the results are right without it
    }

    /// <summary>Says which of the scored runs does not fit to the others. It still counts, because only the user knows what happened.</summary>
    protected void SayOdd()
    {
        if (RunCheck.Odd(ResultFile.Runs(CsvTable.ReadIfThere(request.Results), request.Label)) is string odd) report.Say($"  {odd}");
    }

    /// <summary>What can fail before anything is changed. The folder with the name of the test does not exist yet, so the name can be used again.</summary>
    protected virtual void Prepare() { }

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

    /// <summary>A run that counts needs all of its frames. The runs that are repeated anyway, or are not scored, do not.</summary>
    protected void CheckLost(int run, string lost) { if (lost.Length > 0) report.Problem($"{request.Tools.FrameProgram} missed some frames in run {run}, so do not trust its numbers: {lost}"); }

    /// <summary>LatencyMon or our own program, whichever the user chose. Ours has to know where its files go before it starts.</summary>
    protected ILatencyMonitor OpenMonitor(string prefix) => request.Tools.Latency ? OwnLatency.Open(at, InFolder(prefix), stop) : LatencyMon.Open(at, stop);

    /// <summary>HWiNFO64 or our own program, whichever the user chose.</summary>
    protected ISensorLog SensorLog => request.Tools.Sensors ? new OwnSensors(at, report, stop) : new HwInfo(at, report, stop);

    /// <summary>The extra run after the scored ones. They are already saved, so only this part can fail.</summary>
    protected bool Extra(Action run)
    {
        try { run(); return true; }
        catch (StoppedException) { throw; }
        catch (Exception e) { report.Say($"  This run failed: {e.Message}"); SaveError(folder, e); return false; }
    }

    /// <summary>Keeps everything that is known about an error, for whoever wants to find its cause.</summary>
    public static void SaveError(string folder, Exception error)
    {
        try { Directory.CreateDirectory(folder); File.AppendAllText(Path.Combine(folder, "error.txt"), $"{Clock()} {error}\r\n\r\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the user has already been told about the error itself
    }

    protected void SaveSensors(HwInfoRun run)
    {
        HwSummary h = HwSummary.Save(InFolder("hwinfo"), Recorder.ToClock(run.Frames[0].Time), Recorder.ToClock(run.Frames[^1].Time), request.Tools.SensorProgram);
        foreach (string line in h.Lines()) report.Say("  " + line);
        report.Say($"  {Numbers.Write(FrameStats.Measure(run.Frames).AvgFps)} FPS average while {request.Tools.SensorProgram} was running"); report.Say($"Saved in {folder}");
    }
    protected readonly record struct HwInfoRun(Frame[] Frames);

    protected static KeyValuePair<string, string> Cell(string name, string value) => new(name, value);

    protected void SaveRow(IEnumerable<KeyValuePair<string, string>> row) => ResultFile.AddRow(request.Results, row, text => report.Say("  " + text));

    /// <summary>Saves a scored run. When runs are added, it is said what is not as in the earlier ones.</summary>
    protected void SaveRun(IReadOnlyList<KeyValuePair<string, string>> row)
    {
        SaveRow(row); if (earlier.Count == 0) return; var now = new CsvTable().Add(row);
        List<string> said = MoreRuns.Different(earlier, now).Where(different.Add).ToList(); if (said.Count > 0) report.Say($"  Not as in the earlier runs of this set: {string.Join("; ", said)}");
    }

    protected static string Summary(FrameStats s) =>
        $"  {Numbers.Write(s.AvgFps)} FPS average, {Numbers.Write(s.Low1)} 1% low, {Numbers.Write(s.Low01)} 0.1% low, longest frame {Numbers.Write(s.LongestMs)} ms";

    protected static string Clock() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", Numbers.Invariant);

    /// <summary>The version of CS2 and of the graphics driver. They are saved, because they can explain a change.</summary>
    protected (string Game, string Driver) Versions() => Versions(at, report.Say);
    internal static (string Game, string Driver) Versions(Installation at, Action<string> say)
    {
        string info = Path.Combine(at.Csgo, "steam.inf"), game = File.Exists(info) ? Regex.Match(File.ReadAllText(info), @"PatchVersion=(\S+)").Groups[1].Value : "", driver = "";
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, DriverVersion, AdapterRAM FROM Win32_VideoController"); var cards = new List<(string, string, double)>();
            foreach (ManagementBaseObject card in search.Get()) using (card) cards.Add(($"{card["Name"]}", $"{card["DriverVersion"]}", Convert.ToDouble(card["AdapterRAM"] ?? 0)));
            driver = DriverOf(cards);
        }
        catch (Exception e) { say($"The version of the graphics driver could not be read: {e.Message}"); } // the results are right without it
        return (game, driver);
    }

    /// <summary>A PC can have a second graphics chip in its processor, and Windows can list that one first. CS2 runs on the card with the most memory.</summary>
    internal static string DriverOf(IEnumerable<(string Name, string Driver, double Memory)> cards) =>
        cards.Where(c => Regex.IsMatch(c.Name, "NVIDIA|AMD|Radeon|Intel", RegexOptions.IgnoreCase)).OrderByDescending(c => c.Memory).Select(c => c.Driver).FirstOrDefault() ?? "";

    protected static string FileValue(string file, string pattern) => Regex.Match(File.ReadAllText(file), pattern).Groups[1].Value;
    internal const string WidthPattern = "\"setting\\.defaultres\"\\s+\"(\\d+)\"", HeightPattern = "\"setting\\.defaultresheight\"\\s+\"(\\d+)\"";
}
