using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;
using Xunit;

namespace Cs2Benchmark.Tests;

/// <summary>The data is a real Premier match on Mirage, read with csda 1.16.2. Its players have other names and numbers here.</summary>
public sealed class DemoTests
{
    internal static readonly string RealMatch = Path.Combine(AppContext.BaseDirectory, "Data", "real-match.json");
    static readonly DemoMatch Real = DemoMatch.From((Json.Map)Json.Parse(File.ReadAllText(RealMatch))!);
    static string Player(int n) => Real.Players.First(p => p.Value == $"Player {n}").Key;

    static Effect E(Grenade kind, double from, double to) => new(kind, 64 * from, 64 * to);
    /// <summary>Times in seconds. The freeze time ends at 0.</summary>
    static MatchRound R(int number, double length, int buyT, int buyCt, params Effect[] effects) => new() { Number = number, From = 0, To = 64 * length, BuyT = buyT, BuyCt = buyCt, EconomyT = "full", EconomyCt = "semi", Effects = effects };
    static DemoMatch M(params MatchRound[] rounds) => new() { Map = "de_test", Rounds = rounds, Players = new Dictionary<string, string> { ["1"] = "me", ["2"] = "other" } };

    // ---------- reading ----------

    /// <summary>The peaks were calculated a second time by another program, which looked at every single tick.</summary>
    [Fact]
    public void The_real_match_has_the_most_grenades_at_once_in_round_9()
    {
        List<UtilityScore> all = UtilityScore.Rate(Real, "");
        Assert.Equal(new[] { 1.5, 3.0, 6.5, 4.5, 7.3, 6.5, 4.0, 4.8, 8.0 }, all.Select(s => Math.Round(s.Peak, 1)));
        UtilityScore best = UtilityScore.Best(all, Real.TickRate, 60, 3); Assert.Equal((9, 95, "5 smokes, 2 fires and 2 HE"), (best.Round.Number, best.Score, best.Grenades()));
        Assert.Equal((21.5, 27950, 16000, "full", "semi"), (Math.Round(best.PeakSeconds(64), 1), best.Round.BuyT, best.Round.BuyCt, best.Round.EconomyT, best.Round.EconomyCt));
        Assert.Equal(("de_mirage", 10, ""), (Real.Map, Real.Players.Count, Real.Recorder)); Assert.Equal(48, Real.Rounds.Sum(r => r.Effects.Count(e => e.Kind == Grenade.Flash))); // listed twice in the file
    }

    [Fact]
    public void A_smoke_puts_a_fire_out_and_keeps_another_one_from_burning()
    {
        static string G(string id, int tick, int x, string name = "") => new Json.Map { ["tick"] = tick, ["roundNumber"] = 1, ["projectileId"] = id, ["x"] = x, ["y"] = 0, ["grenadeName"] = name }.ToText();
        string smokes = string.Join(",", G("s1", 640, 0), G("s2", 1920, 1000));
        string gone = string.Join(",", G("s1", 1000, 0, "Smoke Grenade"), G("m1", 448, 100, "Molotov"), G("m2", 700, 50, "Incendiary Grenade"), G("m3", 700, 160, "Molotov"));
        DemoMatch m = DemoMatch.From((Json.Map)Json.Parse("""
            {"mapName":"de_test","tickrate":64,"type":"POV","clientName":"me","players":{"1":{"name":"me"}},"rounds":[{"number":1,"freezeTimeEndTick":0,"endTick":6400,"teamASide":3,"teamBSide":2,"teamAEquipmentValue":5,"teamBEquipmentValue":7,"teamAEconomyType":"eco","teamBEconomyType":"full"}],
            """ + $"\"smokesStart\":[{smokes}],\"grenadeProjectilesDestroy\":[{gone}]}}")!);
        Assert.Equal(new[] { new Effect(Grenade.Fire, 448, 640), new Effect(Grenade.Smoke, 640, 1000), new Effect(Grenade.Fire, 700, 700 + 448), new Effect(Grenade.Smoke, 1920, 1920 + 22 * 64) }, m.Rounds[0].Effects);
        Assert.Equal((7, 5, "full", "eco", "me"), (m.Rounds[0].BuyT, m.Rounds[0].BuyCt, m.Rounds[0].EconomyT, m.Rounds[0].EconomyCt, m.Recorder));
    }

    [Fact]
    public void What_is_kept_gives_the_same_scores()
    {
        DemoMatch again = DemoMatch.FromJson((Json.Map)Json.Parse(Real.ToJson().ToText())!);
        foreach (string p in Real.Players.Keys) Assert.Equal(UtilityScore.Rate(Real, p).Select(s => (s.Score, s.PeakTick, s.ViewEnds, s.Grenades())), UtilityScore.Rate(again, p).Select(s => (s.Score, s.PeakTick, s.ViewEnds, s.Grenades())));
        Assert.Equal(Real.Rounds.SelectMany(r => r.Kills), again.Rounds.SelectMany(r => r.Kills)); Assert.Equal(Real.Players, again.Players);
        Assert.Throws<FormatException>(() => DemoMatch.FromJson((Json.Map)Json.Parse("""{"Map":"de_test"}""")!));
    }

    // ---------- the score ----------

    [Fact]
    public void The_score_compares_the_peak_and_the_buys_of_each_side()
    {
        // one smoke and one fire together weigh 2, two smokes with an HE 2.5
        DemoMatch m = M(R(1, 100, 20000, 10000, E(Grenade.Smoke, 10, 32), E(Grenade.Fire, 20, 27)), R(2, 100, 10000, 20000, E(Grenade.Smoke, 40, 62), E(Grenade.Smoke, 50, 72), E(Grenade.He, 55, 56.5)), R(3, 100, 20000, 20000));
        List<UtilityScore> all = UtilityScore.Rate(m, "1");
        Assert.Equal(new[] { 2, 2.5, 0 }, all.Select(s => s.Peak)); Assert.Equal(new[] { 20.0, 55, 0 }, all.Select(s => s.PeakSeconds(64)));
        Assert.Equal(new[] { 79, 94, 25 }, all.Select(s => s.Score)); // 75 x 2 / 2.5 + 25 x 0.75, 75 + 25 x 0.75, 0 + 25
        Assert.Equal(new double?[] { 2 / 1.25, 2.5, 0 }, all.Select(s => s.TimesNormal)); Assert.Equal("no grenades", all[2].Grenades());
        Assert.Equal(0, UtilityScore.Rate(M(R(1, 100, 0, 0)), "")[0].Score); // nothing to compare with
    }

    [Fact]
    public void Only_what_happens_while_the_player_lives_counts()
    {
        MatchRound r = R(1, 100, 1, 1, E(Grenade.Smoke, 10, 32), E(Grenade.Smoke, 50, 72), E(Grenade.Fire, 51, 58)) with { Deaths = new Dictionary<string, double> { ["1"] = 64 * 40 } };
        Assert.Equal((1, 10, false), (UtilityScore.Rate(M(r), "1")[0].Peak, UtilityScore.Rate(M(r), "1")[0].PeakSeconds(64), UtilityScore.Rate(M(r), "1")[0].Survives));
        Assert.Equal((2, 51, true), (UtilityScore.Rate(M(r), "2")[0].Peak, UtilityScore.Rate(M(r), "2")[0].PeakSeconds(64), UtilityScore.Rate(M(r), "2")[0].Survives));
    }

    [Fact]
    public void The_measured_minute_holds_the_peak()
    {
        foreach (string p in Real.Players.Keys.Append(""))
            foreach (UtilityScore s in UtilityScore.Rate(Real, p))
            {
                double at = s.Window(64, 60, 3); Assert.InRange(s.PeakTick, at, at + 55 * 64); Assert.InRange(at, s.Round.From, Math.Max(s.Round.From, s.Round.To - 63 * 64));
            }
        UtilityScore late = UtilityScore.Rate(M(R(1, 115, 1, 1, E(Grenade.Smoke, 100, 122))), "")[0]; Assert.Equal(52, late.Window(64, 60, 3) / 64); // as early as the whole smoke before the end is in it
    }

    [Fact]
    public void The_measured_part_is_described()
    {
        DemoRound me = DemoRound.SelectUtility(Real, Player(1), true, 0, 60, 10, 3); Assert.Equal((9, "Player 1", true), (me.Round, me.PlayerName, me.Own));
        Assert.Equal("5 smokes, 2 fires and 2 HE at once, 21 s into round 9. Score 95: 1.7 times a normal round of this match; T full buy $27,950, CT half buy $16,000", me.DescribeUtility(64));
        DemoRound chosen = DemoRound.SelectUtility(Real, "", false, 6, 60, 10, 3); Assert.Equal((6, false), (chosen.Round, chosen.Own)); Assert.NotEqual("", chosen.Player);
        Assert.Equal($"  You did not play in this demo, so it is seen from the view of {chosen.PlayerName}", chosen.Describe(60).Last()); // nobody chose the player
        Assert.Equal("  Seen from the view of Player 2", DemoRound.SelectUtility(Real, Player(2), false, 6, 60, 10, 3).Describe(60).Last()); // the user chose somebody else
        Assert.Throws<InvalidDataException>(() => DemoRound.SelectUtility(Real, "", false, 77, 60, 10, 3));
    }

    // ---------- the owner ----------

    [Fact]
    public void The_owner_is_found_by_the_best_evidence()
    {
        DemoMatch With(string recorder, params string[] players) => new() { Recorder = recorder, Players = players.ToDictionary(p => p, p => "name " + p), Rounds = new[] { R(1, 100, 1, 1) } };
        DemoMatch demo = With("name 3", "1", "2", "3"); DemoMatch[] none = Array.Empty<DemoMatch>();
        Assert.Equal(new DemoOwner("2", "signed in to Steam"), DemoOwner.Find(demo, new[] { "2", "1" }, none));
        Assert.Equal(new DemoOwner("1", "another Steam account on this PC"), DemoOwner.Find(demo, new[] { "9", "1" }, none));
        Assert.Equal(new DemoOwner("3", "recorded this demo"), DemoOwner.Find(demo, new[] { "9" }, none));
        DemoMatch[] library = { With("", "1", "2"), With("", "1", "4"), With("", "1", "2"), With("", "5", "6") };
        Assert.Equal(new DemoOwner("1", "in 3 of your 4 demos"), DemoOwner.Find(library[0], Array.Empty<string>(), library));
        Assert.Same(DemoOwner.Nobody, DemoOwner.Find(library[0], Array.Empty<string>(), library.Take(2).ToArray())); // too few demos
        Assert.Same(DemoOwner.Nobody, DemoOwner.Find(library[0], Array.Empty<string>(), new[] { library[0], library[2], With("", "1", "2") })); // two friends
    }

    // ---------- videos ----------

    [Fact]
    public void The_parts_of_a_video()
    {
        MatchRound a = R(1, 60, 1, 1) with { From = 6400, To = 6400 + 60 * 64, Kills = new[] { ("1", 6400 + 640.0), ("1", 6400 + 800.0), ("2", 6400 + 900.0), ("1", 6400 + 2560.0) }, Deaths = new Dictionary<string, double> { ["1"] = 6400 + 2624 } }, b = R(2, 50, 1, 1) with { From = 20000, To = 23200 };
        DemoMatch m = M(a, b);
        Assert.Equal(new[] { (20000 - 192, 23200 + 192) }, VideoRequest.PartsOf(m, VideoPart.Round, 2, "1"));
        Assert.Equal(new[] { (6400 + 640 - 320, 6400 + 800 + 192), (6400 + 2560 - 320, 6400 + 2560 + 192) }, VideoRequest.PartsOf(m, VideoPart.Kills, 0, "1")); // two kills in 2.5 s are one part
        Assert.Equal(new[] { (6400 - 192, 6400 + 2624 + 192), (20000 - 192, 23200 + 192) }, VideoRequest.PartsOf(m, VideoPart.Lives, 0, "1"));
        Assert.Equal(new[] { (6400 - 192, 23200 + 192) }, VideoRequest.PartsOf(m, VideoPart.Match, 0, "1")); Assert.Empty(VideoRequest.PartsOf(m, VideoPart.Round, 9, "1"));
    }

    /// <summary>CS Demo Manager removes comments with these two patterns before it reads the file, and does not look whether they are inside a text.</summary>
    [Fact]
    public void Signs_that_look_like_comments_survive()
    {
        var r = new VideoRequest
        {
            DemoFile = @"C:\my #1 demos\a//b.dem", Folder = @"C:\out", Name = "clip", Player = "76561190000000001", PlayerName = "me /* # */ \"x\"", Parts = new[] { (100, 200), (300, 400) }, ConfigFile = "autoexec.cfg",
            Commands = "cl_crosshaircolor 1\r\n\r\n// a note\r\n  viewmodel_fov 68  "
        };
        string text = Regex.Replace(Regex.Replace(r.ToConfig(), "(#.*)", ""), @"//.*|/\*[\s\S]*?\*/", "").Trim(); var m = (Json.Map)Json.Parse(text)!;
        Assert.Equal((r.DemoFile, true, 60.0), (m.Text("demoPath"), m.Flag("concatenateSequences"), m.Number("framerate"))); Json.Map s = m.Items("sequences").Maps.Last();
        Assert.Equal((300.0, "exec autoexec\ncl_crosshaircolor 1\nviewmodel_fov 68"), (s.Number("startTick"), s.Text("cfg"))); Assert.Equal((r.PlayerName, r.Player, 300.0), (s.Items("playerCameras").Maps.First().Text("playerName"), s.Items("playerCameras").Maps.First().Text("playerSteamId"), s.Items("playerCameras").Maps.First().Number("tick")));
    }

    // ---------- Leetify ----------

    [Fact]
    public void Leetify_says_which_match_had_the_most_grenades()
    {
        static string Match(string id, string end, string map, int smokes) => $$"""{"id":"{{id}}","finished_at":"{{end}}","map_name":"{{map}}","team_scores":[{"team_number":2,"score":13},{"team_number":3,"score":7}],"stats":[{"smoke_thrown":{{smokes}},"molotov_thrown":3,"he_thrown":2,"flashbang_thrown":5},{"smoke_thrown":4,"molotov_thrown":null}]}""";
        List<LeetifyMatch> all = LeetifyMatch.Read($"[{Match("a b", "2026-12-20T20:00:00.000Z", "de_mirage", 6)},{Match("c", "2026-12-21T20:00:00Z", "de_mirage", 26)},{{\"id\":\"no scores\",\"stats\":[]}}]");
        Assert.Equal(2, all.Count); Assert.Equal((20, 1.0, 2, "https://leetify.com/app/match-details/a%20b"), (all[0].Grenades, all[0].PerRound, all[0].Players, all[0].Link));
        DateTime At(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);
        Assert.Equal("c", LeetifyMatch.Of(all, "de_mirage", At(21, 21))?.Id); Assert.Equal("a b", LeetifyMatch.Of(all, "de_mirage", At(21, 19))?.Id); Assert.Null(LeetifyMatch.Of(all, "de_nuke", At(21, 21))); Assert.Null(LeetifyMatch.Of(all, "de_mirage", At(25, 0)));
        Assert.Throws<FormatException>(() => LeetifyMatch.Read("{}"));
    }

    [Fact]
    public void The_choice_reaches_the_test()
    {
        EngineRequest r = EngineRequest.Parse(new EngineRequest { Test = TestKind.Demo, DemoChoice = new DemoChoice { Part = DemoPart.FullBuy, Round = 7, Player = "76561190000000001" } }.ToText());
        Assert.Equal((DemoPart.FullBuy, 7, "76561190000000001"), (r.DemoChoice.Part, r.DemoChoice.Round, r.DemoChoice.Player)); Assert.Equal(DemoPart.Utility, new BenchOptions().DemoChoice.Part);
    }
}
