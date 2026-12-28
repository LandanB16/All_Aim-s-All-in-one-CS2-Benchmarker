using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Starts the workshop map "CS2 FPS BENCHMARK DUST2" straight from Steam. Each run is a fresh start of the game. When the camera flight starts,
/// the map's script loads the whole flight at once, which makes one long frame. That frame is reported separately. Measuring begins half a
/// second after it.
/// </summary>
sealed class Dust2Test : BenchTest
{
    readonly string launch, size; readonly RecordingSettings own; bool copied, limitSaid;

    public Dust2Test(Installation at, EngineRequest request, Reporter report, StopSignal stop) : base(at, request, report, stop)
    {
        own = new RecordingSettings(at, true); size = $"{request.Width}x{request.Height}";
        string video = at.VideoSettings() ?? throw new FileNotFoundException("cs2_video.txt was not found. Start CS2 once");
        string usual = $"{FileValue(video, WidthPattern)}x{FileValue(video, HeightPattern)}";
        launch = $"-applaunch 730 -condebug{(usual != size ? $" -fullscreen -w {request.Width} -h {request.Height}" : "")} +exec {Path.GetFileNameWithoutExtension(at.StartCommands)} +map_workshop {Installation.MapId} de_dust2";
        report.Say($"Your saved resolution is {usual}, the test runs at {size}");
    }

    public static IEnumerable<string> OwnProblems(Installation at)
    {
        foreach (string file in new[] { at.Steam, Path.Combine(at.Csgo, "steam.inf") }) if (!File.Exists(file)) yield return $"Not found: {file}";
        if (new DemoManager(at).PluginProblem is string plugin) yield return plugin;
        if (!File.Exists(at.MapData)) yield return $"The map is not installed. Subscribe to it: https://steamcommunity.com/sharedfiles/filedetails/?id={Installation.MapId}";
        if (at.VideoSettings() == null) yield return "cs2_video.txt was not found. Start CS2 once";
        if (new RecordingSettings(at, true) is { IsPending: true } earlier) yield return earlier.Pending;
    }

    sealed record Result(Frame[] Frames, FrameStats Stats, Frame StartFrame, string Lost);

    /// <summary>
    /// CS2 has no limit of the FPS during the test. It saves that when it closes, so the settings of the user are copied before and put back afterwards. The command is in a
    /// file, because CS2 could take a -1 in its start options for another option.
    /// </summary>
    protected override bool RunAll()
    {
        try { SafeFile.WriteNew(at.StartCommands, System.Text.Encoding.ASCII.GetBytes($"{GameSettings.NoFpsLimit}\r\nfps_max\r\n")); return RunRuns(); } // the second line makes CS2 say what it took
        finally
        {
            report.Safely($"deleting {at.StartCommands}", () => SafeFile.Delete(at.StartCommands));
            report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", () => { if (own.IsPending && Programs.IsRunning("cs2")) throw new InvalidOperationException("CS2 still runs. Close it, then open this window again"); own.Restore(); }); // it writes them when it closes
        }
    }

    bool RunRuns()
    {
        if (request.HwInfoOnly)
        {
            report.Unit($"{request.Tools.SensorProgram} run (not scored) ...");
            Result r = WithRetry(() => SensorLog.During(InFolder("hwinfo-full.csv"), () => Once("hwinfo-run", false)), "hwinfo-full.csv", "hwinfo-run.csv");
            SaveSensors(new HwInfoRun(r.Frames));
            return true;
        }

        if (request.WarmUp)
        {
            report.Unit("Warm-up run (not scored) ...");
            string name = First == 1 ? "warmup" : $"warmup{First}"; /* the one of the earlier runs stays */ report.Say($"  {Numbers.Write(WithRetry(() => Once(name, false), $"{name}.csv").Stats.AvgFps)} FPS average while the PC warms up"); stop.Wait((int)(1000 * at.Times.BetweenRuns));
        }
        for (int i = First; i < First + request.Runs; i++)
        {
            report.Unit($"Run {i - First + 1} of {request.Runs} ...");
            Result r = WithRetry(() => Once($"run{i}", false), $"run{i}.csv"); CheckLost(i, r.Lost); string startFrame = Numbers.Write(Math.Round(r.StartFrame.FrameTime, 2));
            (string game, string driver) = Versions(); string map = FileValue(at.MapData, "\"publish_time\"\\s+\"(\\d+)\""); // only now, because Steam can install an update before it starts CS2
            SaveRun(new[] { Cell("Label", request.Label), Cell("Run", Numbers.Write(i)), Cell("Date", Clock()), Cell("Resolution", size), Cell("StartFrameMs", startFrame) }
                .Concat(r.Stats.ToAllCells()).Concat(new[] { Cell("SteamWindows", "closed"), Cell(Comparison.FpsMax, GameSettings.NoFpsLimitValue), Cell("Game", game), Cell("Driver", driver), Cell("Map", map) }).ToList());
            report.Scored($"{Summary(r.Stats)}, start frame {startFrame} ms");
            stop.Wait((int)(1000 * at.Times.BetweenRuns));
        }
        SayOdd();

        bool good = true; int free = MoreRuns.FreeLatencyRun(folder, "details") - 1;
        for (int i = 1; request.Details && i <= request.LatencyRuns; i++)
        {
            string name = BenchPlan.LatencyRunName(i + free, "details"); report.Unit($"Detail run{(request.LatencyRuns > 1 ? $" {i} of {request.LatencyRuns}" : "")} (not scored) ...");
            good &= Extra(() => report.Say($"  {Numbers.Write(WithRetry(() => Once(name, true), $"{name}.csv", $"{name}-gpu.csv").Stats.AvgFps)} FPS average with the extra tools running"));
        }
        report.Say($"Saved in {folder}");
        return good;
    }

    /// <summary>One start of the game. With details, a latency monitor and the sensors of the graphics card are recorded too.</summary>
    Result Once(string name, bool details)
    {
        stop.Check();
        // CS2 writes its console log again from the start in every run. An old, longer log would make the reader skip the start of this run, so
        // the start would never be seen. CS2 makes it again.
        bool logExisted = File.Exists(at.ConsoleLog); if (logExisted) File.Delete(at.ConsoleLog);
        var log = new LogReader(at.ConsoleLog); string csv = InFolder($"{name}.csv"), lost = ""; double start;
        using (var run = new Parts())
            try
            {
                run.Recorder = Recorder.Start(at, request.Tools, csv);
                if (details) run.Monitor = OpenMonitor($"{name}-latencymon");
                stop.Check();
                using (Process.Start(new ProcessStartInfo(at.Steam, launch) { UseShellExecute = false })) run.Launched = true;
                start = Follow(run, log, name, details);
                if (run.Game!.Tries > 0) report.Say("  CS2 started behind another window and was brought to the front");
                if (run.Monitor != null)
                    try { run.Monitor.Save(InFolder($"{name}-latencymon")); LatencyMon.CheckTime(InFolder($"{name}-latencymon"), at.Times.Dust2Measured, report); }
                    catch (Exception e) when (e is not StoppedException) { report.Problem($"Problem while saving the {request.Tools.LatencyProgram} results: {e.Message}"); } // the frames of this run are still good
            }
            finally { CleanUp(run, log, name, logExisted); lost = run.Recorder?.Lost ?? ""; }

        string rendered = ConsoleLog.RenderSize(log.Lines);
        if (rendered != size) throw new InvalidDataException($"CS2 ran at {rendered} instead of {size}");
        if (!limitSaid && GameSettings.FpsLimitIn(log.Lines) is string limit)
        {
            limitSaid = true; report.Say($"  {(limit == GameSettings.NoFpsLimitValue ? "CS2 runs with" : $"CS2 was told {GameSettings.NoFpsLimit} and made it")} fps_max {limit}");
        }
        Frame[] all = FrameLog.Read(csv, FrameLog.CounterTime);
        Frame first = MeasuredPart.StartFrame(all, start);
        if (first.FrameTime < 8) report.Say($"  The usual long start frame is missing (longest: {Numbers.Write(Math.Round(first.FrameTime, 1))} ms). The measured part can be up to 0.7 s off");
        MeasuredPart part = MeasuredPart.AfterStartFrame(first, at.Times.Dust2Measured); Frame[] frames = part.Cut(all);
        MeasuredPart.CheckCoverage(frames, at.Times.Dust2Measured); part.Save(csv);
        List<VProfPart> timing = VProfPart.Parse(log.Lines); if (timing.Count > 0) VProfPart.ToTable(timing).Write(InFolder($"{name}-vprof.csv"));
        return new Result(frames, FrameStats.Measure(frames), first, lost);
    }

    /// <summary>What runs during one run and has to be ended afterwards.</summary>
    sealed class Parts : IDisposable
    {
        public Recorder? Recorder; public ILatencyMonitor? Monitor; public GameWatch? Game; public Process? CardLog; public bool Launched;
        public void Dispose() { Recorder?.Dispose(); Monitor?.Dispose(); Game?.Dispose(); CardLog?.Dispose(); }
    }

    /// <summary>Waits until the flight is over. Returns the time at which it began.</summary>
    double Follow(Parts run, LogReader log, string name, bool details)
    {
        Timing t = at.Times; var steps = new RunSteps(); Stopwatch clock = Stopwatch.StartNew(); Stopwatch? flight = null, search = null; double start = 0; bool ended = false;
        while (!ended)
        {
            stop.Wait(flight != null ? 500 : 25); // the start has to be noticed quickly, afterwards there is time
            if (run.Game == null)
            {
                if (search == null || search.ElapsedMilliseconds >= 250) { run.Game = GameWatch.Find(t); if (run.Game != null && !copied) { copied = true; own.KeepOwn(report); } search = Stopwatch.StartNew(); } // looking through all programs is not needed more often
            }
            else if (run.Game.HasEnded) throw new InvalidOperationException("CS2 closed before the benchmark finished");
            else { run.Game.CheckAlive(); if (flight == null) run.Game.Show(); run.Game.CloseSteamWindows(); }

            foreach (string line in log.ReadNew())
                switch (steps.Read(line))
                {
                    case RunStep.Flight:
                        start = Recorder.Counter; flight = Stopwatch.StartNew(); run.Monitor?.StartMeasuring();
                        if (details) run.CardLog = StartCardLog(name);
                        break;
                    case RunStep.End: ended = true; break;
                }

            double seconds = flight?.Elapsed.TotalSeconds ?? 0;
            if (seconds > t.Dust2Measured) run.Monitor?.StopMeasuring();
            // CS2 pauses and slows to a few FPS when another window takes over, so such a run is worthless.
            if (flight != null && seconds < t.Dust2Measured && run.Game?.InFront == false) throw new SpoiledRunException("Another window took over during the test");
            if (flight == null && clock.Elapsed.TotalSeconds > t.Dust2Load) throw new TimeoutException($"The benchmark did not start within {Numbers.Write(t.Dust2Load)} s");
            if (seconds > t.Dust2Finish) throw new TimeoutException($"The benchmark did not finish within {Numbers.Write(t.Dust2Finish)} s");
        }
        if (run.Game == null) throw new InvalidOperationException("CS2 was not found while its log was written");
        return start;
    }

    /// <summary>The clocks, power and temperature of an NVIDIA card, once a second. Null when there is no such card.</summary>
    Process? StartCardLog(string name)
    {
        string tool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"); if (!File.Exists(tool)) return null;
        return Programs.StartHidden(tool, "--query-gpu=timestamp,pstate,clocks.gr,clocks.mem,power.draw,temperature.gpu,utilization.gpu --format=csv,nounits -l 1", InFolder($"{name}-gpu.csv"), InFolder($"{name}-gpu.err.txt"));
    }

    void CleanUp(Parts run, LogReader log, string name, bool logExisted)
    {
        if (run.CardLog != null) report.Safely("stopping the log of the graphics card", () =>
        {
            Programs.Kill(run.CardLog); run.CardLog.WaitForExit(5000);
            var errors = new FileInfo(InFolder($"{name}-gpu.err.txt")); if (errors.Exists && errors.Length == 0) errors.Delete();
        });
        if (run.Monitor != null) report.Safely($"closing {request.Tools.LatencyProgram}", run.Monitor.Close);
        report.Safely("closing CS2", () =>
        {
            // Steam was told to start CS2. If that has not happened yet, wait for it, or it would open after the test has ended.
            bool started = !run.Launched || run.Game != null;
            for (int i = 0; !started && i < 120; i++) { started = Programs.IsRunning("cs2"); if (!started) System.Threading.Thread.Sleep(500); }
            if (!copied && Programs.IsRunning("cs2")) { copied = true; own.KeepOwn(report); } // it was stopped before CS2 was found, and CS2 saves its settings when it closes
            MayStillOpen = !started; CloseGame(at, stop);
            if (!started) throw new TimeoutException("Steam was told to start CS2, but it has not opened within a minute. If it opens later, close it yourself");
        });
        if (run.Recorder != null) report.Safely("stopping the recording", run.Recorder.Stop);
        report.Safely("saving the console log", () =>
        {
            log.ReadNew(); File.WriteAllLines(InFolder($"{name}-console.txt"), log.Lines);
            if (!logExisted && File.Exists(at.ConsoleLog)) File.Delete(at.ConsoleLog);
        });
    }

    /// <summary>No CS2 was running before this run, so any CS2 is ours to close.</summary>
    static void CloseGame(Installation at, StopSignal stop)
    {
        var left = new List<string>();
        foreach (Process game in Process.GetProcessesByName("cs2"))
            using (game)
            {
                if (!Programs.Hold(game)) continue;
                IntPtr window = stop.ByInput ? IntPtr.Zero : WindowTools.MainWindow(game.Id);
                if (window != IntPtr.Zero) { WindowTools.Close(window); if (game.WaitForExit((int)(1000 * at.Times.CloseGame))) continue; }
                Programs.Kill(game);
                if (!game.WaitForExit(5000)) left.Add(game.Id.ToString(Numbers.Invariant));
            }
        if (left.Count > 0) throw new InvalidOperationException("it did not end. Close it yourself in the Task Manager");
    }
}
