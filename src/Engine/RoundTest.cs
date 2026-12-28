using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Measures the rounds of a demo. CS2 is opened once by our own player of demos and waits, paused, before each round. Then the recorder is started, the round is played, and the
/// recording is read and saved while CS2 waits again. So nothing works beside CS2 while a round counts, and a stop costs at most one round.
/// </summary>
sealed class RoundTest : BenchTest
{
    /// <summary>So long a jump in the demo may take. cs2-demo itself gives up a little earlier and says why.</summary>
    const int Jump = 60;
    /// <summary>In seconds. The recording of a demo can end in the middle of a round.</summary>
    const double Shortest = 2;
    const uint Stays = 0x80000000, Awake = 1 | 2; // the PC and its screen
    readonly RecordingSettings own; DemoMatch match = new(); string player = ""; Json.Map? users; IReadOnlyDictionary<int, double> lengths = new Dictionary<int, double>(); IReadOnlyList<int> numbers = Array.Empty<int>(); int reference;
    readonly List<RoundPass> passes = new(); RoundRecipe recipe = new(); int parts; bool copied; readonly BlockingCollection<string> said = new(); string errors = ""; Process? program; GameWatch? game;

    public RoundTest(Installation at, EngineRequest request, Reporter report, StopSignal stop) : base(at, request with { Tools = request.Tools with { Demos = true } }, report, stop) => own = new RecordingSettings(at, true);

    public static IEnumerable<string> OwnProblems(Installation at, EngineRequest request) => DemoTest.OwnProblems(at, request with { Tools = request.Tools with { Demos = true }, OwnResolution = true });

    /// <summary>What a measurement would be made with now. Null when the settings of CS2 or the demo cannot be read.</summary>
    internal static RoundRecipe? RecipeNow(Installation at, string demo, string player, string name, Action<string> say)
    {
        try { if (at.VideoSettings() is not string video) return null; (string game, string driver) = Versions(at, say); return RoundRecipe.For(demo, player, name, File.ReadAllText(video), game, driver); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The set of a test has this. A ranking has its recipe.</summary>
    protected override void SavePc() { }

    protected override void Prepare()
    {
        var manager = new DemoManager(at); Json.Map data = manager.Analyze(request.DemoFile, request.Tools, stop); match = DemoMatch.From(data); DemoChoice choice = request.DemoChoice; users = data.Child("players");
        string wanted = choice.Player.Length > 0 || choice.Decided ? choice.Player : DemoOwner.Find(match, manager.Accounts(), new DemoLibrary(at).All).Player; player = match.Plays(wanted) ? wanted : "";
        lengths = RoundSchedule.Lengths(match, player).Where(l => End(RoundOf(l.Key)) - RoundOf(l.Key).From >= Shortest * match.TickRate).ToDictionary(l => l.Key, l => l.Value); if (lengths.Count == 0) throw new InvalidDataException("This demo has no round that is long enough to be measured");
        numbers = lengths.Keys.ToList(); reference = RoundSchedule.Reference(lengths);
        report.Say($"Measuring {numbers.Count} rounds, seen through the eyes of {(player.Length > 0 ? match.NameOf(player) : "who lives longest in each of them")}"); if (numbers.Count < match.Rounds.Count) report.Say($"  The other {match.Rounds.Count - numbers.Count} are too short{(player.Length > 0 ? $", or {match.NameOf(player)} is not in them" : "")}");
    }

    protected override bool RunAll()
    {
        bool profile = File.Exists(at.DemoProfile), good = false;
        try
        {
            Native.SetThreadExecutionState(Stays | Awake); // nobody touches the PC for the better part of an hour, and with the screen off CS2 would draw nothing
            DemoTest.GiveSettings(at, Path.GetDirectoryName(at.VideoSettings()!)!, true); report.Say($"Playback: {GameSettings.RoundWidth}x{GameSettings.RoundHeight} fullscreen, with a copy of your settings. In it V-Sync, NVIDIA Reflex and the FPS limit are off, and what only costs the graphics card is low");
            Open(); Await("started", 30); Ask(reference, null, at.Times.DemoLoad); int session = GoOn(), planned = RoundSchedule.Left(lengths, passes).Passes; // every start begins with the reference round
            for (int n = 1; RoundSchedule.Next(numbers, reference, passes, session) is (int round, RoundRole role, var until); n++)
            {
                string name = $"Round {round}{role switch { RoundRole.WarmUp => ", to warm the PC up (does not count)", RoundRole.Reference => ", to see whether the PC has changed", RoundRole.Repeat => ", once more", _ => "" }} ..."; if (n <= planned) report.Unit(name); else report.Say(name); // the progress only has room for what was planned
                List<RoundSecond> seconds = Measure(round, role, until, out double middle); passes.Add(new RoundPass(round, passes.Select(p => p.Order).DefaultIfEmpty(0).Max() + 1, role, middle, seconds) { Session = session }); Save(false);
                RankedRound? now = role == RoundRole.WarmUp ? null : RoundRanker.Rank(passes, numbers).First(r => r.Round == round); if (now != null) report.Say($"  {Numbers.Show(now.HeavyMs, "0.00")} ms of CPU time for a frame in its heaviest {RoundRanker.HeavySeconds} s{(now.NoRank.Length > 0 ? $". {now.NoRank}" : "")}");
            }
            Save(true); Close(); good = true; Tell(); return true;
        }
        catch (Exception e) when (e is not StoppedException && passes.Any(p => p.Role == RoundRole.First || p.Role == RoundRole.Repeat)) { throw new InvalidOperationException($"{e.Message}{(e.Message.EndsWith(".", StringComparison.Ordinal) ? "" : ".")} What was measured so far is saved, and the next measurement goes on from there", e); }
        finally
        {
            Native.SetThreadExecutionState(Stays); if (!good) Abort(); game?.Dispose(); program?.Dispose(); foreach (string f in new[] { "pass.csv", "pass.csv.out.txt", "pass.csv.err.txt" }) report.Safely($"deleting {InFolder(f)}", () => SafeFile.Delete(InFolder(f)));
            report.Safely($"deleting the settings of the playback in {at.DemoSettings}", () => DemoTest.DeleteSettings(at)); if (!profile) report.Safely($"deleting {at.DemoProfile}", () => SafeFile.Delete(at.DemoProfile));
            report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore);
        }
    }

    // ---------- CS2 ----------

    void Open()
    {
        int last = match.Rounds.Max(r => (int)End(r));
        program = new Process { StartInfo = new ProcessStartInfo(at.OwnDemo, $"rounds --demo \"{request.DemoFile}\" --to {last} --rate {Numbers.Write(match.TickRate)} --game \"{at.Game}\" --settings \"{at.DemoSettings}\" --width {GameSettings.RoundWidth} --height {GameSettings.RoundHeight} --jump {Jump}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        program.OutputDataReceived += (_, e) => { if (e.Data != null) said.Add(e.Data); }; program.ErrorDataReceived += (_, e) => { if (e.Data != null) errors += e.Data + " "; }; program.Start(); program.BeginOutputReadLine(); program.BeginErrorReadLine();
    }

    void Say(string command) { try { program!.StandardInput.WriteLine(command); program.StandardInput.Flush(); } catch (Exception e) when (e is IOException or InvalidOperationException) { } } // it has just ended, and that is noticed while waiting for its answer

    /// <summary>Waits for a line of cs2-demo, and looks after CS2 meanwhile.</summary>
    /// <param name="counts">A round is being measured, so nothing may take the place of CS2.</param>
    Match Await(string pattern, double seconds, bool counts = false)
    {
        for (var clock = Stopwatch.StartNew(); ;)
        {
            stop.Check(); while (said.TryTake(out string? line, 100)) if (Regex.Match(line, $"^{pattern}\\z") is { Success: true } m) return m;
            if (program!.HasExited) { program.WaitForExit(); while (said.TryTake(out string? line)) if (Regex.Match(line, $"^{pattern}\\z") is { Success: true } m) return m; throw new InvalidOperationException($"cs2-demo did not finish: {(errors.Trim().Length > 0 ? errors.Trim() : "it was closed")}"); }
            Look(counts); if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"CS2 did not answer within {Numbers.Write(Math.Round(seconds))} s, so it was closed. cs2-demo may need an update for the current CS2 version");
        }
    }

    void Look(bool counts)
    {
        if (game == null) { game = GameWatch.Find(at.Times); if (game != null && !copied) { copied = true; own.KeepOwn(report); } return; }
        if (game.HasEnded) return; game.CheckAlive(); game.CloseSteamWindows(); if (game.InFront) return; if (!counts) { game.Show(); return; }
        stop.Wait(300); if (!game.HasEnded && game.Window != IntPtr.Zero && !game.InFront) throw new SpoiledRunException("Another window took over");
    }

    double End(MatchRound r) => match.LastTick > 0 ? Math.Min(r.To, match.LastTick - 0.5 * match.TickRate) : r.To;
    MatchRound RoundOf(int number) => match.Rounds.First(r => r.Number == number);

    /// <summary>Jumps to the beginning of a round. There CS2 waits.</summary>
    void Ask(int round, int? until, double limit)
    {
        MatchRound r = RoundOf(round); double from = Math.Max(1, r.From - RoundLoad.RunIn * match.TickRate), to = Math.Min(End(r), until is int s ? r.From + s * match.TickRate : double.PositiveInfinity); string who = DemoRound.Eyes(match, r, player);
        parts++; Say($"part {Whole(from)}:{Whole(to)}:{Whole(r.From)}:{Whole(users?.Child(who)?.Number("userId") ?? -1)}"); Await($"part {parts} ready tick (\\d+)", limit); waiting = (round, until);
    }
    static string Whole(double tick) => Numbers.Write(Math.Round(tick));
    /// <summary>The round before which CS2 waits now.</summary>
    (int Round, int? Until)? waiting;

    // ---------- measuring ----------

    /// <summary>
    /// Only now it is known which CS2 runs, because Steam can bring a new one when it starts. With the same one, a measurement that was stopped goes on. Returns the how many-th
    /// start of CS2 for this measurement it is.
    /// </summary>
    int GoOn()
    {
        string name = player.Length > 0 ? match.NameOf(player) : ""; recipe = RecipeNow(at, request.DemoFile, player, name, report.Say) ?? throw new InvalidDataException("The demo or cs2_video.txt cannot be read any more");
        if (RoundRanking.Unfinished(request.Root, request.DemoFile, player) is not RoundRanking earlier || !earlier.Numbers.SequenceEqual(numbers) || earlier.Reference != reference) return 1;
        if (earlier.Old(recipe) is string old) { report.Say($"The measurement that was stopped cannot go on. {old}. It begins again"); return 1; }
        passes.AddRange(earlier.Passes); report.Say($"Going on with the measurement that was stopped: {earlier.Progress}"); return passes.Max(p => p.Session) + 1;
    }

    /// <summary>Plays a round and reads its recording. When something was in the way, it is played once more.</summary>
    List<RoundSecond> Measure(int round, RoundRole role, int? until, out double middle)
    {
        for (int i = 1; ; i++)
            try { return Try(round, until, out middle); }
            catch (Exception e) when (i == 1 && !program!.HasExited && (e is SpoiledRunException && game?.HasEnded == false || e is InvalidDataException)) { stop.Check(); report.Say($"  {e.Message.TrimEnd('.')}. Trying once more"); Say("skip"); waiting = null; }
    }

    List<RoundSecond> Try(int round, int? until, out double middle)
    {
        string csv = InFolder("pass.csv"); SafeFile.Delete(csv); if (waiting != (round, until)) Ask(round, until, Jump + 15); waiting = null; Recorder? recorder = null; PartClock part;
        try
        {
            recorder = Recorder.Start(at, request.Tools, csv); for (var clock = Stopwatch.StartNew(); game?.InFront != true; stop.Wait(100)) { Look(false); if (clock.Elapsed.TotalSeconds > at.Times.FocusGrace) throw new SpoiledRunException("CS2 could not be brought to the front"); }
            Say("go"); Match begin = Await($"part {parts} tick (\\d+) clock ([\\d.]+)", 10, true), end = Await($"part {parts} end tick (\\d+) clock ([\\d.]+)", lengths[round] + RoundLoad.RunIn + 20, true);
            part = new PartClock(Numbers.Parse(begin.Groups[1].Value), Numbers.Parse(begin.Groups[2].Value), Numbers.Parse(end.Groups[1].Value), Numbers.Parse(end.Groups[2].Value)); middle = (part.From + part.To) / 2000;
        }
        finally { if (recorder != null) { report.Safely("stopping the recording", recorder.Stop); recorder.Dispose(); } }
        if (recorder.Lost.Length > 0) report.Say($"  {request.Tools.FrameProgram} missed some frames: {recorder.Lost}");
        return RoundLoad.Seconds(FrameLog.Read(csv, FrameLog.CounterTime), part, RoundOf(round).From, match.TickRate);
    }

    void Save(bool finished)
    {
        var ranking = new RoundRanking(recipe, Clock(), finished, numbers, reference, passes);
        for (int i = 1; ; i++) try { ranking.Save(request.Root); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 20) { Thread.Sleep(100); } // a virus scanner looks at it only for a moment
    }

    void Tell()
    {
        IReadOnlyList<RankedRound> all = RoundRanker.Rank(passes, numbers); report.Say("The heaviest rounds, by the CPU time of a frame in their heaviest seconds:");
        foreach (RankedRound r in all.Where(r => r.Rank != null).Take(RoundSchedule.Heaviest)) report.Say($"  {r.Rank}. round {r.Round}: {Numbers.Show(r.HeavyMs, "0.00")} ms, exact to about {Numbers.Show(r.ErrorMs, "0.00")} ms, from second {r.HeavyFrom} on. Its usual frame takes {Numbers.Show(r.UsualMs, "0.00")} ms");
        if (all.Any(r => r.NoRank.Length > 0)) report.Say($"  Without a rank: {string.Join(", ", all.Where(r => r.NoRank.Length > 0).Select(r => $"round {r.Round}"))}. The graphics card was the limit there");
        report.Say($"Saved in {folder}");
    }

    // ---------- the end ----------

    void Close() { Say("quit"); if (!program!.WaitForExit(40000)) throw new TimeoutException("CS2 did not close by itself"); }

    /// <summary>No CS2 ran before, so it is ours to close. cs2-demo ends with it and puts back what CS2 has written into its own folder.</summary>
    void Abort()
    {
        report.Safely("closing CS2", () => Programs.KillAll("cs2")); if (program == null) return;
        report.Safely("stopping cs2-demo", () => { try { for (int i = 0; i < 30 && !program.WaitForExit(1000); i++) Programs.KillAll("cs2"); if (!program.HasExited) { Programs.KillChildren(program); Programs.Kill(program); } } catch (InvalidOperationException) { } /* it never started */ for (int i = 0; i < 100 && Programs.IsRunning("cs2"); i++) Thread.Sleep(100); });
    }
}
