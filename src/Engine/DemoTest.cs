using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Plays the same part of the same demo several times through CS Demo Manager, which starts CS2 with -insecure. The demo ends on a fixed tick, so
/// the measured part is counted back from the end.
/// </summary>
sealed class DemoTest : BenchTest
{
    readonly DemoManager manager; readonly RecordingSettings own; DemoRound pick = new(); string arguments = ""; bool copied;

    public DemoTest(Installation at, EngineRequest request, Reporter report, StopSignal stop) : base(at, request, report, stop) { manager = new DemoManager(at); own = new RecordingSettings(at, true); }

    public static IEnumerable<string> OwnProblems(Installation at, EngineRequest request)
    {
        foreach (string f in new[] { at.DemoManager, at.DemoAnalyzer, at.DemoManagerSettings, request.DemoFile }) if (!File.Exists(f)) yield return $"Not found: {f}";
        if (DemoManager.PathProblem(request.DemoFile) is string where) yield return where;
        if (File.Exists(at.DemoManagerBackup)) yield return $"An earlier test was interrupted. Your original CS Demo Manager settings are in {at.DemoManagerBackup}. Close this window and open it again, which puts them back";
        if (new RecordingSettings(at, true) is { IsPending: true } earlier) yield return earlier.Pending;
        if (!request.OwnResolution) yield break;
        if (at.VideoSettings() == null) yield return "cs2_video.txt was not found";
        else if (File.Exists(at.DemoManagerSettings) && OwnSize(at) is not (_, not null)) yield return "Could not read the resolution or the CS Demo Manager playback settings";
    }

    /// <summary>The own resolution of the user, and CS Demo Manager's settings with it. The settings are null when something could not be read.</summary>
    static (string Size, string? Settings) OwnSize(Installation at)
    {
        string video = at.VideoSettings()!, w = FileValue(video, WidthPattern), h = FileValue(video, HeightPattern);
        return ($"{w}x{h}", w.Length > 0 && h.Length > 0 ? DemoManager.WithSize(File.ReadAllText(at.DemoManagerSettings), w, h) : null);
    }

    protected override bool RunAll()
    {
        string size = ""; bool changed = false;
        try
        {
            if (request.OwnResolution)
            {
                (size, string? settings) = OwnSize(at); if (settings == null) throw new InvalidDataException("Could not read the CS Demo Manager playback settings");
                changed = true; manager.UseSettings(settings); report.Say($"Playback: {size} fullscreen (temporary)");
            }
            return RunDemo(size);
        }
        finally
        {
            // CS Demo Manager also says that all is well when it could not remove its plugin, for example because a virus scanner was looking at it
            report.Safely("removing the plugin of CS Demo Manager from CS2", () => { if (!manager.RemovePlugin(at.Times.PluginHeld)) throw new InvalidOperationException("it is still installed. Play any demo in CS Demo Manager and close CS2 normally, which removes it"); });
            if (changed) report.Safely($"putting back the CS Demo Manager settings (copy: {at.DemoManagerBackup})", manager.RestoreSettings); report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore);
        }
    }

    protected override void Prepare()
    {
        Timing t = at.Times; int seconds = (int)Math.Ceiling(t.DemoMeasured);
        Json.Map data = manager.Analyze(request.DemoFile, stop); DemoMatch match = DemoMatch.From(data); DemoChoice choice = request.DemoChoice;
        DemoOwner owner = choice.Decided ? new DemoOwner(choice.Why.Length > 0 ? choice.Player : "", choice.Why) : DemoOwner.Find(match, manager.Accounts(), new DemoLibrary(at).All); string player = choice.Player.Length > 0 ? choice.Player : owner.Player; bool isUser = player.Length > 0 && player == owner.Player;
        int warmUp = (int)Math.Ceiling(t.DemoWarmUp), tail = (int)Math.Ceiling(t.DemoTail), needed = warmUp + seconds + tail + 1;
        if (match.LastTick > 0 && match.LastTick < needed * match.TickRate) throw new InvalidDataException($"This demo is too short. A test needs {needed} s of it");
        pick = choice.Part == DemoPart.FullBuy ? DemoRound.Select(data, player, seconds, warmUp, tail) : DemoRound.SelectUtility(match, player, isUser, choice.Round, seconds, warmUp, tail); if (!isUser) pick = pick with { Own = false }; // a player whom the user chose is not the user
        foreach (string line in pick.Describe(seconds, match.TickRate)) report.Say(line);
        if (pick.Own) report.Say($"  {match.NameOf(player)} is taken for you: {owner.Why}");
        int quit = pick.StartTick + (int)((t.DemoWarmUp + t.DemoMeasured + t.DemoTail) * match.TickRate);
        arguments = Arguments(request.DemoFile, pick, data, quit);
        if (pick.Player.Length > 0) manager.AddDemo(request.DemoFile, stop);
    }

    internal static string Arguments(string demo, DemoRound pick, Json.Map data, int quit)
    {
        string all = $"watch \"{demo}\" --tick {pick.StartTick} --exec \"{quit}:quit\"{(pick.Player.Length > 0 ? $" --focus-player {pick.Player}" : "")}";
        // CS2 knows a player by a number that is one more than the one in the demo. With these two commands CS Demo Manager shows a player too
        return data.Child("players")?.Child(pick.Player)?.Number("userId") is double user ? all + string.Concat(pick.ViewTicks.Select(t => $" --exec \"{t}:spec_mode 1\" --exec \"{t}:spec_player {Numbers.Write(user + 1)}\"")) : all;
    }

    bool RunDemo(string size)
    {
        Timing t = at.Times;
        if (request.HwInfoOnly)
        {
            report.Unit($"{request.Tools.SensorProgram} run (not scored) ...");
            Playback p = WithRetry(() => SensorLog.During(InFolder("hwinfo-full.csv"), () => Play("hwinfo-run", null, 0)), "hwinfo-full.csv", "hwinfo-run.csv");
            Frame[] all = Read(p); SaveSensors(new HwInfoRun(Part(all).Cut(all)));
            return true;
        }

        double played = 0; var lengths = new List<double>();
        for (int i = 1; i <= request.Runs; i++)
        {
            report.Unit($"Run {i} of {request.Runs} ...");
            Playback p = WithRetry(() => Play($"run{i}", null, 0), $"run{i}.csv"); played = p.Played; CheckLost(i, p.Recorder.Lost);
            Frame[] all = Read(p); MeasuredPart part = Part(all); FrameStats s = FrameStats.Measure(part.Cut(all)); part.Save(p.Csv); lengths.Add((all[^1].Time - all[0].Time) / 1000); (string game, string driver) = Versions(); // only now, because Steam can install an update before it starts CS2
            SaveRow(new[]
            {
                Cell("Label", request.Label), Cell("Run", Numbers.Write(i)), Cell("Date", Clock()), Cell("Demo", Path.GetFileName(request.DemoFile)), Cell("StartTick", Numbers.Write(pick.StartTick)), Cell("Seconds", Numbers.Write(t.DemoMeasured)),
                Cell("OwnResolution", request.OwnResolution.ToString()), Cell("Resolution", size), Cell("Round", Numbers.Write(pick.Round)), Cell("Pov", pick.Own ? "own" : "other"), Cell("Player", pick.PlayerName), Cell("SteamWindows", "closed"), Cell("Game", game), Cell("Driver", driver)
            }.Concat(s.ToCells().Where(c => c.Key != nameof(FrameStats.Seconds)))); // Seconds is the planned length
            report.Scored(Summary(s));
            stop.Wait((int)(1000 * t.BetweenRuns));
        }
        double spread = lengths.Max() - lengths.Min();
        if (spread > 15) report.Say($"  The runs differ by {Numbers.Show(spread, "0")} s in length. If CS2 was closed early, that run scored another part of the demo");

        bool good = true;
        if (request.Details)
        {
            report.Unit($"{request.Tools.LatencyProgram} run ...");
            good = Extra(() =>
            {
                using ILatencyMonitor latency = OpenMonitor("latencymon");
                try
                {
                    WithRetry(() => Play("latencymon", latency, played), "latencymon.csv"); stop.Wait(1000);
                    latency.Save(InFolder("latencymon")); LatencyMon.CheckTime(InFolder("latencymon"), t.DemoMeasured, report);
                }
                finally { report.Safely($"closing {request.Tools.LatencyProgram}", latency.Close); }
            });
        }
        report.Say($"Saved in {folder}");
        return good;
    }

    sealed record Playback(string Csv, double Played, double Ended, Recorder Recorder);

    MeasuredPart Part(Frame[] all) => MeasuredPart.FromEnd(all, at.Times.DemoMeasured, at.Times.DemoTail);

    /// <summary>The measured part is counted back from the end, so a recording that stopped early would score another part.</summary>
    static Frame[] Read(Playback p)
    {
        Frame[] all = FrameLog.Read(p.Csv, FrameLog.CounterTime);
        if (all.Length > 0 && p.Ended - all[^1].Time > 10000) throw new InvalidDataException("The recording stopped before CS2 did");
        return all;
    }

    /// <summary>
    /// Plays the demo once. With a latency monitor, <paramref name="expected"/> is how long CS2 ran in the previous playback. That tells when the measured
    /// part starts and ends.
    /// </summary>
    Playback Play(string name, ILatencyMonitor? latency, double expected)
    {
        latency?.Prepare();
        Timing t = at.Times; double limit = t.DemoLoad + t.DemoWarmUp + t.DemoMeasured + t.DemoTail, gameAt = 0; double? focusAt = null; bool done = false, measured = false;
        string csv = InFolder($"{name}.csv"), output = InFolder($"{name}.log"), errors = InFolder($"{name}.err.log");
        Recorder? recorder = null; Process? player = null; GameWatch? game = null; Stopwatch clock = Stopwatch.StartNew(), search = Stopwatch.StartNew();
        try
        {
            recorder = Recorder.Start(at, request.Tools, csv);
            player = Programs.StartHidden(at.DemoManager, arguments, output, errors);
            while (!player.HasExited)
            {
                stop.Wait(200); double now = clock.Elapsed.TotalSeconds;
                if (game == null) { if (search.ElapsedMilliseconds >= 400) { game = GameWatch.Find(t); gameAt = now; search.Restart(); if (game != null && !copied) { copied = true; own.KeepOwn(report); } } }
                else if (!game.HasEnded)
                {
                    game.CheckAlive(); game.CloseSteamWindows();
                    if (game.InFront) focusAt ??= now;
                    else if (focusAt == null || now - gameAt < t.FocusGrace) { focusAt = null; game.Show(); } // no harm while loading
                    else
                    {
                        // When CS2 quits, its window is gone a moment before the program ends. That is not a lost focus.
                        stop.Wait(500);
                        if (!game.HasEnded && game.Window != IntPtr.Zero && !game.InFront) throw new SpoiledRunException("Another window took over during the test");
                    }
                }
                double played = game != null ? now - gameAt : 0;
                if (latency != null && !measured && played >= expected - t.DemoTail) { latency.StopMeasuring(); measured = true; }
                else if (latency != null && !measured && played >= expected - t.DemoMeasured - t.DemoTail) latency.StartOnce();
                if (now > limit) throw new TimeoutException($"CS2 did not quit by itself within {Numbers.Write(limit)} s, so it was closed. CS Demo Manager's plugin may need an update for the current CS2 version.");
            }
            double ended = Recorder.Counter, total = clock.Elapsed.TotalSeconds; latency?.StopMeasuring();
            // older versions of the command return 0 even when it fails, so its success message is looked for
            string said = $"{DemoManager.ReadText(output)} {DemoManager.ReadText(errors)}".Trim();
            if (said.IndexOf("Counter-Strike closed", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidOperationException($"CS Demo Manager did not finish the playback: {said}");
            if (focusAt == null || focusAt > total - t.DemoMeasured - t.DemoTail) throw new SpoiledRunException("CS2 was not in front during the whole measured part");
            if (game?.Tries > 0) report.Say("  CS2 started behind another window and was brought to the front");
            done = true;
            return new Playback(csv, total - gameAt, ended, recorder);
        }
        finally
        {
            if (!done) Abort(latency, player);
            if (recorder != null) { report.Safely("stopping the recording", recorder.Stop); recorder.Dispose(); }
            game?.Dispose(); player?.Dispose();
        }
    }

    /// <summary>No CS2 or demo playback ran before the test, so these are ours to close.</summary>
    void Abort(ILatencyMonitor? latency, Process? player)
    {
        if (latency != null) report.Safely($"stopping {request.Tools.LatencyProgram}", latency.StopMeasuring);
        report.Safely("closing CS2", () => Programs.KillAll("cs2"));
        // CS Demo Manager's background program removes its plugin once the game has closed, so the whole process tree is never ended. Normally
        // the command ends by itself now. If not, only the command itself is stopped.
        if (player != null) report.Safely("stopping CS Demo Manager", () =>
        {
            for (int i = 0; i < 30 && !player.WaitForExit(1000); i++) Programs.KillAll("cs2");
            if (!player.HasExited) { Programs.KillChildren(player); Programs.Kill(player); }
            for (int i = 0; i < 15 && manager.PluginIsInstalled(); i++) Thread.Sleep(1000);
            if (!manager.RemovePlugin(at.Times.PluginHeld)) throw new InvalidOperationException("its plugin is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it");
        });
    }
}
