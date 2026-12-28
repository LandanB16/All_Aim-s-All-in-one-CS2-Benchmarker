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
/// Plays the same part of the same demo several times through CS Demo Manager or our own program, which start CS2 with -insecure. The demo ends on a fixed
/// tick, so the measured part is counted back from the end.
/// </summary>
sealed class DemoTest : BenchTest
{
    readonly DemoManager manager; readonly RecordingSettings own, played; DemoRound pick = new(); string arguments = ""; (string Width, string Height) ownSize; bool copied, asRanked;

    public DemoTest(Installation at, EngineRequest request, Reporter report, StopSignal stop) : base(at, request, report, stop) { manager = new DemoManager(at); own = new RecordingSettings(at, true); played = new RecordingSettings(at); }

    public static IEnumerable<string> OwnProblems(Installation at, EngineRequest request)
    {
        bool ours = request.Tools.Demos; // then CS Demo Manager does not have to be installed
        foreach (string f in ours ? new[] { at.OwnDemo, request.DemoFile } : new[] { at.DemoManager, at.DemoAnalyzer, at.DemoManagerSettings, request.DemoFile }) if (!File.Exists(f)) yield return $"Not found: {f}";
        if (DemoManager.PathProblem(request.DemoFile) is string where) yield return where; if (request.Tools.Demos && request.DemoFile.Contains(";")) yield return "The console of CS2 ends a command at a semicolon, so it cannot play a demo with one in its name or folder. Rename it";
        if (ours && new DemoManager(at).PluginProblem is string plugin) yield return plugin;
        if (!ours && File.Exists(at.DemoManagerBackup)) yield return $"An earlier test was interrupted. Your original CS Demo Manager settings are in {at.DemoManagerBackup}. Close this window and open it again, which puts them back";
        foreach (bool user in ours ? new[] { true } : new[] { false, true }) if (new RecordingSettings(at, user) is { IsPending: true } earlier) yield return earlier.Pending;
        if (ours)
        {
            if (at.VideoSettings() == null) yield return "cs2_video.txt was not found. Start CS2 once";
            else if (PlayerSize(at, request.OwnResolution) == null) yield return "Could not read the resolution in cs2_video.txt";
            yield break;
        }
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

    /// <summary>The size at which our own program plays: that of the user, or the one that is set in CS Demo Manager when it is wanted and there. Null when none can be read.</summary>
    internal static (string Width, string Height)? PlayerSize(Installation at, bool ownResolution)
    {
        if (!ownResolution && new DemoManager(at).PlaybackSize() is (int wide, int high)) return (Numbers.Write(wide), Numbers.Write(high));
        string video = at.VideoSettings()!, w = FileValue(video, WidthPattern), h = FileValue(video, HeightPattern); return w.Length > 0 && h.Length > 0 ? (w, h) : null;
    }

    protected override bool RunAll()
    {
        if (request.Tools.Demos) return RunWithOwnPlayer(); string size = ""; bool changed = false;
        try
        {
            if (request.OwnResolution)
            {
                (size, string? settings) = OwnSize(at); if (settings == null) throw new InvalidDataException("Could not read the CS Demo Manager playback settings");
                changed = true; manager.UseSettings(settings); report.Say($"Playback: {size} fullscreen (temporary)");
            }
            played.Keep(at.RecordingFolder); return RunDemo(size); // CS2 saves there that it had no limit of the FPS
        }
        finally
        {
            // CS Demo Manager also says that all is well when it could not remove its plugin, for example because a virus scanner was looking at it
            report.Safely("removing the plugin of CS Demo Manager from CS2", () => { if (!manager.RemovePlugin(at.Times.PluginHeld)) throw new InvalidOperationException("it is still installed. Play any demo in CS Demo Manager and close CS2 normally, which removes it"); });
            if (changed) report.Safely($"putting back the CS Demo Manager settings (copy: {at.DemoManagerBackup})", manager.RestoreSettings);
            report.Safely($"putting back the settings of CS Demo Manager's CS2 (copy: {at.RecordingBackup})", played.Restore); report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore);
        }
    }

    /// <summary>
    /// Our own program installs nothing into CS2, and nothing of CS Demo Manager is touched. CS2 gets a copy of the settings in a folder of its own, so what it
    /// saves there goes away with it.
    /// </summary>
    bool RunWithOwnPlayer()
    {
        string size = $"{ownSize.Width}x{ownSize.Height}"; (string from, string whose) = asRanked ? (Path.GetDirectoryName(at.VideoSettings()!)!, "the settings of the measured rounds") : SettingsForDemos(at); bool profile = File.Exists(at.DemoProfile);
        try
        {
            GiveSettings(at, from, asRanked);
            report.Say($"Playback: {size} fullscreen, with {whose}"); return RunDemo(size);
        }
        finally
        {
            report.Safely($"deleting the settings of the playback in {at.DemoSettings}", () => DeleteSettings(at));
            if (!profile) report.Safely($"deleting {at.DemoProfile}", () => SafeFile.Delete(at.DemoProfile)); // cs2-demo does that itself, but not when it was ended by force
            report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore);
        }
    }

    /// <summary>Copies the settings for a CS2 that is only there to play a demo. What the user has is only read.</summary>
    /// <param name="onlyCpu">The copy is changed so that CS2 waits for nothing but the CPU, as when the rounds are measured.</param>
    internal static void GiveSettings(Installation at, string from, bool onlyCpu)
    {
        DeleteSettings(at);
        foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            byte[] content = SafeFile.Read(f); if (onlyCpu && Path.GetFileName(f).Equals("cs2_video.txt", StringComparison.OrdinalIgnoreCase)) content = new System.Text.UTF8Encoding(false).GetBytes(GameSettings.ForRounds(System.Text.Encoding.UTF8.GetString(content)));
            SafeFile.WriteNew(Path.Combine(at.DemoSettings, "cfg", f.Substring(from.Length).TrimStart('\\', '/')), content);
        }
    }

    protected override void AddTo(PcState state) { if (asRanked) state.Add(PcState.DemoSettings, "those of the measured rounds, 1280x720"); }

    /// <summary>
    /// CS Demo Manager's CS2 has settings of its own, with other graphics. All demo tests so far were measured with them, so our own program uses them too. Without them
    /// it takes those of the user.
    /// </summary>
    internal static (string Folder, string Whose) SettingsForDemos(Installation at) => File.Exists(Path.Combine(at.RecordingFolder, "cs2_video.txt")) ? (at.RecordingFolder, "the graphics settings that CS Demo Manager uses") : (Path.GetDirectoryName(at.VideoSettings()!)!, "your own graphics settings");

    internal static string? PlaybackSettings(Installation at) => at.VideoSettings() == null && !File.Exists(Path.Combine(at.RecordingFolder, "cs2_video.txt")) ? null : SettingsForDemos(at).Folder;
    protected override string? SettingsFolder => SettingsFolderOf(at, TestKind.Demo, asRanked);

    /// <summary>The settings that our own program gives to CS2 are only a copy. It is also deleted at the next start of the window, when a test was interrupted.</summary>
    internal static void DeleteSettings(Installation at) { if (Directory.Exists(at.DemoSettings)) SafeFile.Discard(at.DemoSettings); }

    protected override void Prepare()
    {
        Timing t = at.Times; int seconds = (int)Math.Ceiling(t.DemoMeasured);
        Json.Map data = manager.Analyze(request.DemoFile, request.Tools, stop); DemoMatch match = DemoMatch.From(data); DemoChoice choice = request.DemoChoice;
        DemoOwner owner = choice.Decided ? new DemoOwner(choice.Why.Length > 0 ? choice.Player : "", choice.Why) : DemoOwner.Find(match, manager.Accounts(), new DemoLibrary(at).All); string player = choice.Player.Length > 0 ? choice.Player : owner.Player; bool isUser = player.Length > 0 && player == owner.Player;
        int warmUp = (int)Math.Ceiling(t.DemoWarmUp), tail = (int)Math.Ceiling(t.DemoTail), needed = warmUp + seconds + tail + 1;
        if (match.LastTick > 0 && match.LastTick < needed * match.TickRate) throw new InvalidDataException($"This demo is too short. A test needs {needed} s of it");
        RoundRanking? ranking = choice.Part == DemoPart.Utility ? RoundRanking.Load(request.Root, request.DemoFile, match.Plays(player) ? player : "") : null;
        pick = choice.Part == DemoPart.FullBuy ? DemoRound.Select(data, player, seconds, warmUp, tail) : DemoRound.SelectUtility(match, player, isUser, choice.Round, seconds, warmUp, tail, ranking, choice.Start); if (!isUser) pick = pick with { Own = false }; // a player whom the user chose is not the user
        foreach (string line in pick.Describe(seconds, match.TickRate)) report.Say(line);
        if (pick.Own) report.Say($"  {match.NameOf(player)} is taken for you: {owner.Why}");
        // runs and sensors for a set that exists are played as the set was, also when its rounds were measured later or through other eyes
        bool? set = request.Append || request.HwInfoOnly ? PcState.Read(folder) is PcState s ? s.Of(PcState.DemoSettings) != null : request.Append ? false : null : null;
        asRanked = request.Tools.Demos && (set ?? (choice.AsRanked && pick.Ranked != null)); if (pick.Ranked != null) UseRanking(ranking!, choice);
        int quit = pick.StartTick + (int)((t.DemoWarmUp + t.DemoMeasured + t.DemoTail) * match.TickRate);
        if (request.Tools.Demos) { ownSize = asRanked ? (Numbers.Write(GameSettings.RoundWidth), Numbers.Write(GameSettings.RoundHeight)) : PlayerSize(at, request.OwnResolution) ?? throw new InvalidDataException("Could not read the resolution in cs2_video.txt"); RefuseOtherPart(); arguments = OwnArguments(at, request.DemoFile, pick, data, match.TickRate, quit, ownSize); return; }
        RefuseOtherPart(); arguments = Arguments(request.DemoFile, pick, data, quit);
        if (pick.Player.Length > 0) manager.AddDemo(request.DemoFile, stop);
    }

    /// <summary>What the results say about the measured part. The size is empty when CS Demo Manager plays at its own.</summary>
    IReadOnlyList<KeyValuePair<string, string>> Measured(string size) => new[] { Cell("Demo", Path.GetFileName(request.DemoFile)), Cell("StartTick", Numbers.Write(pick.StartTick)), Cell("Seconds", Numbers.Write(at.Times.DemoMeasured)), Cell("OwnResolution", (request.OwnResolution && !asRanked).ToString()), Cell("Resolution", size), Cell("Round", Numbers.Write(pick.Round)), Cell("Pov", pick.Own ? "own" : "other"), Cell("Player", pick.PlayerName), Cell(Comparison.Playback, request.Tools.DemoPlayer) };

    /// <summary>Runs are only added to a set that played the same part. Only now it is known which one that is.</summary>
    void RefuseOtherPart()
    {
        if (!request.Append && !request.HwInfoOnly) return;
        string size = request.Tools.Demos ? $"{ownSize.Width}x{ownSize.Height}" : request.OwnResolution ? OwnSize(at).Size : "";
        if (MoreRuns.Problem(request.Root, request.Test, request.Label, Measured(size), request.FormerNames.Split('|')) is string other) throw new InvalidDataException(other);
    }

    /// <summary>The round is tested as it was measured. When something changed since then, it stays the same round: only the same part of a demo can show what a change does.</summary>
    void UseRanking(RoundRanking ranking, DemoChoice choice)
    {
        if (!ranking.Finished) report.Say($"  The measurement of the rounds was stopped: {ranking.Progress}");
        if (RoundTest.RecipeNow(at, request.DemoFile, ranking.Recipe.Player, ranking.Recipe.PlayerName, report.Say) is RoundRecipe now && ranking.Old(now) is string old) report.Say($"  The rounds were measured before. {old}. This test takes the same round, so it can be compared with earlier ones. Measure the rounds again to see whether it is still the heaviest");
        if (choice.AsRanked && !request.Tools.Demos) report.Say("  CS Demo Manager plays with its own settings, so this test does not have those of the measured rounds. Our own demo player can use them"); else if (asRanked && request.OwnResolution) report.Say("  It is played at the size of the measured rounds, not at your own resolution");
    }

    internal static string Arguments(string demo, DemoRound pick, Json.Map data, int quit)
    {
        // CS2 is only listening once the demo plays. It is told twice, because it can jump over a tick when it has just loaded
        string free = string.Concat(new[] { 32, 128 }.Select(t => $" --exec \"{pick.StartTick + t}:{GameSettings.NoFpsLimit}\"")), all = $"watch \"{demo}\" --tick {pick.StartTick} --exec \"{quit}:quit\"{free}{(pick.Player.Length > 0 ? $" --focus-player {pick.Player}" : "")}";
        // CS2 knows a player by a number that is one more than the one in the demo. With these two commands CS Demo Manager shows a player too
        return data.Child("players")?.Child(pick.Player)?.Number("userId") is double user ? all + string.Concat(pick.ViewTicks.Select(t => $" --exec \"{t}:spec_mode 1\" --exec \"{t}:spec_player {Numbers.Write(user + 1)}\"")) : all;
    }

    /// <summary>The same for our own program. It closes the game itself, and it takes the number of a player as it is in the demo.</summary>
    internal static string OwnArguments(Installation at, string demo, DemoRound pick, Json.Map data, double rate, int quit, (string Width, string Height) size) =>
        $"play --demo \"{demo}\" --from {pick.StartTick} --to {quit} --rate {Numbers.Write(rate)} --game \"{at.Game}\" --settings \"{at.DemoSettings}\" --width {size.Width} --height {size.Height}"
        + (data.Child("players")?.Child(pick.Player)?.Number("userId") is double user ? $" --player {Numbers.Write(user)}" : "") + string.Concat(pick.ViewTicks.Select(t => $" --view {t}"));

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
        for (int i = First; i < First + request.Runs; i++)
        {
            report.Unit($"Run {i - First + 1} of {request.Runs} ...");
            Playback p = WithRetry(() => Play($"run{i}", null, 0), $"run{i}.csv"); played = p.Played; CheckLost(i, p.Recorder.Lost);
            Frame[] all = Read(p); MeasuredPart part = Part(all); FrameStats s = FrameStats.Measure(part.Cut(all)); part.Save(p.Csv); lengths.Add((all[^1].Time - all[0].Time) / 1000); (string game, string driver) = Versions(); // only now, because Steam can install an update before it starts CS2
            SaveRun(new[] { Cell("Label", request.Label), Cell("Run", Numbers.Write(i)), Cell("Date", Clock()) }.Concat(Measured(size)).Concat(new[]
            {
                Cell("SteamWindows", "closed"), Cell(Comparison.FpsMax, GameSettings.NoFpsLimitValue), Cell("Game", game), Cell("Driver", driver)
            }).Concat(s.ToAllCells().Where(c => c.Key != nameof(FrameStats.Seconds))).ToList()); // Seconds is the planned length
            report.Scored(Summary(s));
            stop.Wait((int)(1000 * t.BetweenRuns));
        }
        double spread = lengths.Max() - lengths.Min();
        SayOdd(); if (spread > 15) report.Say($"  The runs differ by {Numbers.Show(spread, "0")} s in length. If CS2 was closed early, that run scored another part of the demo");

        bool good = true; int free = MoreRuns.FreeLatencyRun(folder, "latencymon") - 1;
        for (int i = 1; request.Details && i <= request.LatencyRuns; i++)
        {
            string name = BenchPlan.LatencyRunName(i + free, "latencymon"), prefix = i + free == 1 ? name : $"{name}-latencymon";
            report.Unit($"{request.Tools.LatencyProgram} run{(request.LatencyRuns > 1 ? $" {i} of {request.LatencyRuns}" : "")} ...");
            good &= Extra(() =>
            {
                using ILatencyMonitor latency = OpenMonitor(prefix);
                try
                {
                    WithRetry(() => Play(name, latency, played), $"{name}.csv"); stop.Wait(1000);
                    latency.Save(InFolder(prefix)); LatencyMon.CheckTime(InFolder(prefix), t.DemoMeasured, report);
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
            player = Programs.StartHidden(request.Tools.Demos ? at.OwnDemo : at.DemoManager, arguments, output, errors);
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
                if (now > limit) throw new TimeoutException($"CS2 did not quit by itself within {Numbers.Write(limit)} s, so it was closed. {(request.Tools.Demos ? "cs2-demo" : "CS Demo Manager's plugin")} may need an update for the current CS2 version.");
            }
            double ended = Recorder.Counter, total = clock.Elapsed.TotalSeconds; latency?.StopMeasuring();
            // older versions of the command return 0 even when it fails, so its success message is looked for
            string said = $"{DemoManager.ReadText(output)} {DemoManager.ReadText(errors)}".Trim();
            if (said.IndexOf("Counter-Strike closed", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidOperationException($"{request.Tools.DemoProgram} did not finish the playback: {said}");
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
        // CS Demo Manager's background program removes its plugin once the game has closed, and our own program puts back what CS2 has written, so the whole
        // process tree is never ended. Normally the command ends by itself now. If not, only the command itself is stopped.
        if (player != null) report.Safely($"stopping {request.Tools.DemoProgram}", () =>
        {
            for (int i = 0; i < 30 && !player.WaitForExit(1000); i++) Programs.KillAll("cs2");
            if (!player.HasExited) { Programs.KillChildren(player); Programs.Kill(player); }
            if (request.Tools.Demos) { for (int i = 0; i < 100 && Programs.IsRunning("cs2"); i++) Thread.Sleep(100); return; } // it has no plugin, but as long as CS2 is there its settings cannot be deleted
            for (int i = 0; i < 15 && manager.PluginIsInstalled(); i++) Thread.Sleep(1000);
            if (!manager.RemovePlugin(at.Times.PluginHeld)) throw new InvalidOperationException("its plugin is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it");
        });
    }
}
