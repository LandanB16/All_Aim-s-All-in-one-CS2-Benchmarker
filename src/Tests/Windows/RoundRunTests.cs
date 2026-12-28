using System.IO;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Whole measurements of the rounds of a demo with stand-in programs, from the start of CS2 to the saved file. The CPU times come from the stand-in recorder, so the right ranking is known.</summary>
public class RoundRunTests
{
    const string Me = "76561198000000011";
    static int Begin(int round) => 10000 * round;

    /// <summary>Four rounds of 30 s. In each, ten seconds are heavier: the second round is the heaviest, then the fourth, the first and the third.</summary>
    static StandIns Pc(string behavior = "")
    {
        StandIns pc = new StandIns(behavior).WithoutManager(); string rounds = string.Join(",", Enumerable.Range(1, 4).Select(n => $$"""{"number":{{n}},"freezeTimeEndTick":{{Begin(n)}},"endTick":{{Begin(n) + 30 * 64}},"teamASide":2,"teamAEconomyType":"full","teamBEconomyType":"full"}"""));
        pc.Folder.Write("my demo.json", $$$"""{"game":"CS2","mapName":"de_test","tickrate":64,"tickCount":60000,"players":{"{{{Me}}}":{"name":"me","userId":4},"76561198000000012":{"name":"other","userId":5}},"rounds":[{{{rounds}}}],"kills":null,"shots":null}""");
        double[] heavy = { 2.5, 3.2, 2.2, 2.8 }; pc.Folder.Write("load.txt", string.Join("\n", Enumerable.Range(1, 4).SelectMany(n => new[] { $"{Begin(n) - 200} 2", $"{Begin(n) + 64 * (5 + n)} {Numbers.Write(heavy[n - 1])}", $"{Begin(n) + 64 * (15 + n)} 2" }))); return pc;
    }

    static EngineRequest Request(StandIns pc) => BenchPlan.MakeRanking(new BenchOptions { DemoFile = pc.Folder["my demo.dem"], DemoChoice = new DemoChoice { Player = Me, Why = "me", Decided = true } }, pc.Folder["results"], DemoMatch.From((Json.Map)Json.Parse(File.ReadAllText(pc.Folder["my demo.json"]))!)).Request;
    static RoundRanking? Saved(StandIns pc) => RoundRanking.Load(pc.Folder["results"], pc.Folder["my demo.dem"], Me);
    static string[] Remote(StandIns pc) => File.ReadAllLines(pc.Folder["remote.txt"]);

    /// <summary>Waits until so many rounds were told to begin. The stand-in writes that down.</summary>
    static void WaitForPlayback(StandIns pc, int count)
    {
        for (int i = 0; i < 3000; i++, Thread.Sleep(20))
        {
            if (!File.Exists(pc.Folder["remote.txt"])) continue; using var r = new StreamReader(new FileStream(pc.Folder["remote.txt"], FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); if (r.ReadToEnd().Split('\n').Count(l => l == "go") >= count) return;
        }
    }

    [Fact]
    public void A_ranking_from_its_start_to_the_test_of_the_heaviest_round()
    {
        using StandIns pc = Pc("loses frames"); EngineRequest request = Request(pc); Assert.Empty(BenchTest.Problems(pc.At, request)); Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); pc.AssertCleanedUp();
        RoundRanking r = Saved(pc)!; Assert.True(r.Finished); Assert.Equal(new[] { 2, 4, 1, 3 }, r.Rounds.Select(x => x.Round)); Assert.Equal(new int?[] { 1, 2, 3, 4 }, r.Rounds.Select(x => x.Rank)); Assert.Equal(new[] { 7, 9, 6, 8 }, r.Rounds.Select(x => x.HeavyFrom)); Assert.InRange(r.Heaviest!.HeavyMs, 3.1, 3.3); Assert.All(r.Rounds, x => Assert.True(x.Passes >= 3)); Assert.InRange(r.Heaviest.UsualMs, 1.9, 2.1);
        Assert.Equal((Me, "me", "1.42.0.2", 1280, 720, "0"), (r.Recipe.Player, r.Recipe.PlayerName, r.Recipe.Game, r.Recipe.Width, r.Recipe.Height, r.Recipe.Settings["V-Sync"])); Assert.Null(r.Old(RoundTest.RecipeNow(pc.At, request.DemoFile, Me, "me", _ => { })!));

        string[] told = File.ReadAllLines(pc.Folder["watched.txt"]), remote = Remote(pc); Assert.StartsWith($"rounds --demo {request.DemoFile} --to {Begin(4) + 30 * 64} --rate 64 --game {pc.At.Game} --settings {pc.At.DemoSettings} --width 1280 --height 720", Assert.Single(told)); // CS2 was started once
        Assert.Equal($"part {Begin(1) - 192}:{Begin(1) + 30 * 64}:{Begin(1)}:4", remote[0]); Assert.Equal((RoundRole.WarmUp, RoundRole.Reference), (r.Passes[0].Role, r.Passes[1].Role)); Assert.Equal("go", remote[^1]); Assert.Contains($"part {Begin(2) - 192}:{Begin(2) + 64 * 19}:{Begin(2)}:4", remote); /* a repeat ends after the heaviest seconds */ Assert.Equal(r.Passes.Count, remote.Count(l => l == "go"));
        string used = File.ReadAllText(pc.Folder["settings-in-use.txt"]); foreach (string line in new[] { "\"setting.mat_vsync\"\t\t\"0\"", "\"setting.r_low_latency\"\t\t\"0\"", "\"setting.defaultres\" \"1280\"" }) Assert.Contains(line, used); Assert.InRange(pc.Said.Count(m => m.Kind == MessageKind.Unit), 12, BenchPlan.MakeRanking(new BenchOptions { DemoFile = "none" }, "", DemoMatch.From((Json.Map)Json.Parse(File.ReadAllText(pc.Folder["my demo.json"]))!)).Units);
        Assert.Contains("1. round 2: 3.", pc.Log); Assert.Contains("cs2-frames missed some frames", pc.Log.Replace("PresentMon", "cs2-frames")); Assert.Equal(new[] { Path.GetFileName(Directory.GetFiles(request.Folder).Single()) }, Directory.GetFileSystemEntries(request.Folder).Select(Path.GetFileName));

        // the test takes this round, the minute (here two seconds) around its heaviest seconds, and the same settings
        pc.Said.Clear(); File.Delete(pc.Folder["settings-in-use.txt"]); EngineRequest test = pc.Request(TestKind.Demo) with { Tools = new OwnTools { Demos = true }, DemoChoice = new DemoChoice { Player = Me, Why = "me", Decided = true } }; Assert.True(pc.Run(test) == EngineExit.Done, pc.Log); CsvTable.Row row = Assert.Single(CsvTable.Read(pc.Result("results.csv")).Rows);
        Assert.Equal(("2", $"{Begin(2) + 64 * (7 + 4 - 1)}", "1280x720", "False"), (row["Round"], row["StartTick"], row["Resolution"], row["OwnResolution"])); Assert.Contains("Demo: Round 2 is number 1 of 4 measured rounds", pc.Log); Assert.Contains("with the settings of the measured rounds", pc.Log); Assert.Contains("\"setting.mat_vsync\"\t\t\"0\"", File.ReadAllText(pc.Folder["settings-in-use.txt"])); Assert.Equal("those of the measured rounds, 1280x720", PcState.Read(test.Folder)!.Values.Single(v => v.Key == "demo settings").Value); Assert.DoesNotContain("measured before", pc.Log);
        // after an update it is still the same round, and the test says so. Without the settings of the ranking it is a normal demo test
        pc.Said.Clear(); File.Delete(pc.Folder["settings-in-use.txt"]); File.WriteAllText(Path.Combine(pc.At.Csgo, "steam.inf"), "PatchVersion=1.43\n"); Assert.True(pc.Run(test with { Label = "b", DemoChoice = test.DemoChoice with { AsRanked = false } }) == EngineExit.Done, pc.Log); Assert.Equal(row["StartTick"], CsvTable.Read(pc.Result("results.csv")).Rows[1]["StartTick"]); Assert.Contains("Changed since: CS2 (1.42.0.2, now 1.43)", pc.Log); Assert.DoesNotContain("mat_vsync", File.ReadAllText(pc.Folder["settings-in-use.txt"])); pc.AssertCleanedUp(problems: 1); // the stand-in recorder loses frames, and that is said about a scored run
    }

    [Fact]
    public void A_ranking_that_was_stopped_keeps_its_rounds_and_goes_on()
    {
        using StandIns pc = Pc(); EngineRequest request = Request(pc); ThreadPool.QueueUserWorkItem(_ => { WaitForPlayback(pc, 4); using var window = new StopSignal(pc.At.Session); window.Stop(true); });
        Assert.True(pc.Run(request) == EngineExit.Stopped, pc.Log); pc.AssertCleanedUp(); RoundRanking r = Saved(pc)!; Assert.False(r.Finished); Assert.InRange(r.Passes.Count, 3, 4); int there = r.Passes.Count; Assert.Contains("of 4 rounds were measured", r.Progress); Assert.Contains(r.Rounds, x => x.NoRank == "Not measured yet");
        pc.Said.Clear(); Assert.True(pc.Run(request) == EngineExit.Done, pc.Log); Assert.Contains("Going on with the measurement that was stopped", pc.Log); r = Saved(pc)!; Assert.True(r.Finished); Assert.Equal(new[] { 2, 4, 1, 3 }, r.Rounds.Select(x => x.Round)); Assert.Equal((RoundRole.WarmUp, 2, 1), (r.Passes[there].Role, r.Passes[there].Session, r.Passes[0].Session)); Assert.Equal(3, r.Passes.Count(p => p.Role == RoundRole.First)); pc.AssertCleanedUp();
    }

    /// <summary>One is spoiled by another window, and of the other one nothing was recorded.</summary>
    [Fact]
    public void A_spoiled_round_is_played_once_more_in_the_same_game()
    {
        using StandIns pc = Pc("hides in a round, records nothing"); Assert.True(pc.Run(Request(pc)) == EngineExit.Done, pc.Log); Assert.True(pc.Log.Contains("Another window took over. Trying once more"), pc.Log); Assert.Contains("No frames were recorded in this part. Trying once more", pc.Log); Assert.Single(File.ReadAllLines(pc.Folder["watched.txt"]));
        RoundRanking r = Saved(pc)!; Assert.True(r.Finished); Assert.Equal(new[] { 2, 4, 1, 3 }, r.Rounds.Select(x => x.Round)); Assert.Equal(r.Passes.Count + 2, Remote(pc).Count(l => l.StartsWith("part ", StringComparison.Ordinal))); pc.AssertCleanedUp();
    }

    [Theory]
    [InlineData("jump never arrives", "cs2-demo did not finish: CS2 did not get to tick")]
    [InlineData("crashes", "cs2-demo did not finish: CS2 was closed before part")]
    public void A_ranking_that_fails_says_why_and_leaves_nothing_behind(string behavior, string message)
    {
        using StandIns pc = Pc(behavior); if (behavior == "crashes") ThreadPool.QueueUserWorkItem(_ => { WaitForPlayback(pc, 4); Programs.KillAll("cs2"); });
        Assert.True(pc.Run(Request(pc)) == EngineExit.Failed, pc.Log); Assert.Contains(message, pc.Log); if (behavior == "crashes") { Assert.Contains("What was measured so far is saved, and the next measurement goes on from there", pc.Log); Assert.False(Saved(pc)!.Finished); } pc.AssertCleanedUp();
    }

    [Fact]
    public void What_is_missing_for_a_ranking_is_said_before_it_starts()
    {
        using StandIns pc = Pc(); EngineRequest request = Request(pc); File.Delete(pc.At.OwnDemo); File.Delete(pc.At.PresentMon); File.Delete(pc.VideoFile); List<string> problems = BenchTest.Problems(pc.At, request); Assert.Contains($"Not found: {pc.At.OwnDemo}", problems); Assert.Contains("cs2_video.txt was not found. Start CS2 once", problems); Assert.Contains(problems, p => p.Contains("PresentMon.exe")); Assert.Equal(3, problems.Count);
        Assert.Equal(EngineExit.Failed, pc.Run(request)); Assert.False(File.Exists(pc.Folder["watched.txt"])); File.WriteAllText(pc.VideoFile, StandIns.Video);
    }
}
