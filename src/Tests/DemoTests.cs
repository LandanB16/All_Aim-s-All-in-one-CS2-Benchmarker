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

    /// <summary>
    /// A match of 14 rounds from the test data of CS Demo Manager's analyzer, reduced to what is read here and with other names. Player 4 left it after round 6, and
    /// the sides change after round 12.
    /// </summary>
    static readonly Json.Map LeftData = (Json.Map)Json.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "left-match.json")))!;
    static readonly DemoMatch Left = DemoMatch.From(LeftData); static readonly string Gone = Left.Players.First(p => p.Value == "Player 4").Key;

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
        UtilityScore best = UtilityScore.Best(all, Real.TickRate, 60, 3); Assert.Equal((9, 1, "5 smokes, 2 fires and 2 HE"), (best.Round.Number, best.Forecast.Rank, best.Grenades()));
        Assert.Equal((21.5, 27950, 16000, "full", "semi"), (Math.Round(best.PeakSeconds(64), 1), best.Round.BuyT, best.Round.BuyCt, best.Round.EconomyT, best.Round.EconomyCt));
        Assert.Equal(("de_mirage", 10, ""), (Real.Map, Real.Players.Count, Real.Recorder)); Assert.Equal(48, Real.Rounds.Sum(r => r.Effects.Count(e => e.Kind == Grenade.Flash))); // listed twice in the file
    }

    /// <summary>The Go tests of cs2-demo check that it writes this. A player has the number 0, a list is missing, and who was in a round is only there once.</summary>
    [Fact]
    public void Our_own_program_is_read_like_CS_Demo_Manager()
    {
        var data = (Json.Map)Json.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "own-demo.json")))!; DemoMatch m = DemoMatch.From(data); const string Me = "76561190000000201", Other = "76561190000000202";
        Assert.Equal(("de_test", 64.0, 14000, "me", 2), (m.Map, m.TickRate, m.LastTick, m.Recorder, m.Rounds.Count)); Assert.Equal(new Dictionary<string, string> { [Me] = "me", [Other] = "J\u00fcrgen <3" }, m.Players); MatchRound a = m.Rounds[0], b = m.Rounds[1];
        Assert.Equal((640.0, 6400.0, 27950, 4000, "full", "pistol"), (a.From, a.To, a.BuyT, a.BuyCt, a.EconomyT, a.EconomyCt)); Assert.Equal((5, 6, "eco", "force-buy"), (b.BuyT, b.BuyCt, b.EconomyT, b.EconomyCt)); // the sides change
        Assert.Equal((Me, 3000.0), Assert.Single(a.Kills)); Assert.Equal(new Dictionary<string, double> { [Other] = 3000 }, a.Deaths); Assert.Equal((true, true, true, false), (a.Has(Me), a.Has(Other), b.Has(Me), b.Has(Other)));
        Assert.Equal(new[] { new Effect(Grenade.Smoke, 1000, 2000), new Effect(Grenade.He, 1100, 1196), new Effect(Grenade.Fire, 1200, 1648) }, a.Effects); Assert.Equal(new Effect(Grenade.Flash, 8000, 8064), Assert.Single(b.Effects)); Assert.Equal(0, data.Child("players")!.Child(Other)!.Number("userId"));
    }

    [Fact]
    public void A_smoke_puts_a_fire_out_and_keeps_another_one_from_burning()
    {
        static string G(string id, int tick, int x, string name = "", int z = 0) => new Json.Map { ["tick"] = tick, ["roundNumber"] = 1, ["projectileId"] = id, ["x"] = x, ["y"] = 0, ["z"] = z, ["grenadeName"] = name }.ToText();
        string smokes = string.Join(",", G("s1", 640, 0), G("s2", 1920, 1000));
        string gone = string.Join(",", G("s1", 1000, 0, "Smoke Grenade"), G("m1", 448, 100, "Molotov"), G("m2", 700, 50, "Incendiary Grenade"), G("m3", 700, 160, "Molotov"), G("m4", 900, 500, "Incendiary Grenade"), G("m5", 901, 0, "Molotov", 300)); // the last one is on the floor above
        DemoMatch m = DemoMatch.From((Json.Map)Json.Parse("""
            {"mapName":"de_test","tickrate":64,"type":"POV","clientName":"me","players":{"1":{"name":"me"}},"rounds":[{"number":1,"freezeTimeEndTick":0,"endTick":6400,"teamASide":3,"teamBSide":2,"teamAEquipmentValue":5,"teamBEquipmentValue":7,"teamAEconomyType":"eco","teamBEconomyType":"full"}],
            """ + $"\"smokesStart\":[{smokes}],\"grenadeProjectilesDestroy\":[{gone}]}}")!);
        Assert.Equal(new[] { new Effect(Grenade.Fire, 448, 640), new Effect(Grenade.Smoke, 640, 1000), new Effect(Grenade.Fire, 700, 700 + 448), new Effect(Grenade.Fire, 900, 900 + 352), new Effect(Grenade.Fire, 901, 901 + 448), new Effect(Grenade.Smoke, 1920, 1920 + 22 * 64) }, m.Rounds[0].Effects);
        Assert.Equal((7, 5, "full", "eco", "me"), (m.Rounds[0].BuyT, m.Rounds[0].BuyCt, m.Rounds[0].EconomyT, m.Rounds[0].EconomyCt, m.Recorder));
    }

    [Fact]
    public void What_is_kept_gives_the_same_rounds()
    {
        DemoMatch again = DemoMatch.FromJson((Json.Map)Json.Parse(Real.ToJson().ToText())!);
        foreach (string p in Real.Players.Keys) Assert.Equal(UtilityScore.Rate(Real, p).Select(s => (s.Forecast.Load, s.PeakTick, s.ViewEnds, s.Grenades())), UtilityScore.Rate(again, p).Select(s => (s.Forecast.Load, s.PeakTick, s.ViewEnds, s.Grenades())));
        Assert.Equal(Real.Rounds.SelectMany(r => r.Kills), again.Rounds.SelectMany(r => r.Kills)); Assert.Equal(Real.Players, again.Players);
        Assert.Throws<FormatException>(() => DemoMatch.FromJson((Json.Map)Json.Parse("""{"Map":"de_test"}""")!));
    }

    // ---------- the grenades and the choice ----------

    [Fact]
    public void The_peak_is_compared_with_the_other_rounds()
    {
        // one smoke and one fire together weigh 2, two smokes with an HE 2.5
        DemoMatch m = M(R(1, 100, 20000, 10000, E(Grenade.Smoke, 10, 32), E(Grenade.Fire, 20, 27)), R(2, 100, 10000, 20000, E(Grenade.Smoke, 40, 62), E(Grenade.Smoke, 50, 72), E(Grenade.He, 55, 56.5)), R(3, 100, 20000, 20000));
        List<UtilityScore> all = UtilityScore.Rate(m, "1");
        Assert.Equal(new[] { 2, 2.5, 0 }, all.Select(s => s.Peak)); Assert.Equal(new[] { 20.0, 55, 0 }, all.Select(s => s.PeakSeconds(64)));
        Assert.Equal(new double?[] { 2 / 1.25, 2.5, 0 }, all.Select(s => s.TimesNormal)); Assert.Equal("no grenades", all[2].Grenades());
        Assert.Null(UtilityScore.Rate(M(R(1, 100, 0, 0)), "")[0].TimesNormal); // nothing to compare with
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

    /// <summary>A round of 80 s ends its last window at 17 s, but the hardest moment is 75 s in. The part then goes on after the round.</summary>
    [Fact]
    public void A_late_peak_is_measured_too()
    {
        DemoMatch m = M(R(1, 80, 1, 1, E(Grenade.Smoke, 20, 42), E(Grenade.Smoke, 74, 96), E(Grenade.Fire, 75, 82))); UtilityScore s = UtilityScore.Rate(m, "")[0]; Assert.Equal(75, s.PeakSeconds(64));
        DemoRound d = DemoRound.SelectUtility(m, "", false, 0, 60, 10, 3); Assert.Equal((20, 0), (d.Into, d.Over)); Assert.Contains("75 s into round 1", d.DescribePeak(64)); // from 20 to 80 s
        m = M(R(1, 80, 1, 1, E(Grenade.Smoke, 77, 99), E(Grenade.Fire, 78, 85))); d = DemoRound.SelectUtility(m, "", false, 0, 60, 10, 3); Assert.Equal((23, 3), (d.Into, d.Over));
        Assert.Contains("The last 3 s are after its end", string.Join("\n", d.Describe(60)));
    }

    /// <summary>The playback cannot begin before the demo does, so the measured part comes later.</summary>
    [Fact]
    public void A_demo_that_begins_with_the_round_is_measured_from_its_warm_up_on()
    {
        DemoRound d = DemoRound.SelectUtility(M(R(1, 100, 1, 1, E(Grenade.Smoke, 12, 34), E(Grenade.Smoke, 13, 35))), "", false, 0, 60, 10, 3); Assert.Equal((1, 10), (d.StartTick, Math.Round(d.Into)));
    }

    /// <summary>Who dies early sees somebody else for the rest of the minute. A round that is a little easier is then the better one.</summary>
    [Fact]
    public void A_round_with_an_early_death_is_not_chosen_when_another_one_is_nearly_as_hard()
    {
        Effect[] six = Enumerable.Range(0, 6).Select(i => E(Grenade.Smoke, 5 + i, 27 + i)).ToArray(), four = six.Take(4).ToArray();
        MatchRound hard = R(1, 100, 1, 1, six), dies = hard with { Deaths = new Dictionary<string, double> { ["1"] = 64 * 13 } }, safe = R(2, 100, 1, 1, four);
        int Choice(params MatchRound[] r) => UtilityScore.Best(UtilityScore.Rate(M(r), "1"), 64, 60, 3).Round.Number;
        Assert.Equal(1, Choice(hard, safe)); Assert.Equal(2, Choice(dies, safe)); Assert.Equal(1, Choice(dies, R(2, 100, 1, 1, six.Take(1).ToArray())));
    }

    /// <summary>The kill that ends a round has the same tick as its end, and some die in the seconds after it.</summary>
    [Fact]
    public void A_death_at_the_end_of_the_round_is_a_death()
    {
        MatchRound r = R(1, 50, 1, 1, E(Grenade.Smoke, 10, 32)) with { From = 6400, To = 6400 + 50 * 64, Deaths = new Dictionary<string, double> { ["1"] = 6400 + 50 * 64, ["2"] = 6400 + 54 * 64 } }; r = r with { Effects = r.Effects.Select(e => e with { From = e.From + 6400, To = e.To + 6400 }).ToList() };
        UtilityScore me = UtilityScore.Rate(M(r), "1")[0]; Assert.Equal((false, r.To, r.To), (me.Survives, me.Dies, me.ViewEnds)); Assert.Equal("You die 50 s into the test", DemoRound.SelectUtility(M(r), "1", true, 0, 60, 10, 3).DescribeDeath(60));
        Assert.Equal("other dies 54 s into the test", DemoRound.SelectUtility(M(r), "", false, 0, 60, 10, 3).DescribeDeath(60)); // nobody was chosen, so it is the one who lives longest
        DemoMatch three = M(r) with { Players = new Dictionary<string, string> { ["1"] = "me", ["2"] = "other", ["3"] = "lives" } }; Assert.Equal(("3", ""), (DemoRound.SelectUtility(three, "", false, 0, 60, 10, 3).Player, DemoRound.SelectUtility(three, "", false, 0, 60, 10, 3).DescribeDeath(60)));
    }

    /// <summary>The player can still be dead from the round before when the playback begins, and CS2 is told only once whom to show.</summary>
    [Fact]
    public void A_playback_that_begins_before_the_round_goes_back_to_the_player()
    {
        MatchRound r = R(1, 100, 1, 1, E(Grenade.Smoke, 110, 132)) with { From = 6400, To = 12800 }; DemoRound d = DemoRound.SelectUtility(M(r), "1", true, 0, 60, 10, 3); Assert.Equal(6400 - 640, d.StartTick); Assert.Equal(new[] { 6400 - 192 }, d.ViewTicks);
        d = DemoRound.SelectUtility(M(r with { Effects = new[] { E(Grenade.Smoke, 150, 172) } }), "1", true, 0, 60, 10, 3); Assert.True(d.StartTick >= 6400 - 192); Assert.Empty(d.ViewTicks);
        // the last round is over so soon that the measuring begins before it. The player is shown from its first moment on
        d = DemoRound.SelectUtility(M(r with { To = 6400 + 40 * 64 }) with { LastTick = 6400 + 50 * 64 }, "1", true, 0, 60, 10, 3); int measured = d.StartTick + 640; Assert.True(measured < 6400 - 192); Assert.Equal(new[] { measured, 6400 - 192 }, d.ViewTicks);
    }

    [Fact]
    public void The_reason_for_another_round_than_the_hardest_one_is_given()
    {
        Effect[] six = Enumerable.Range(0, 6).Select(i => E(Grenade.Smoke, 5 + i, 27 + i)).ToArray(); MatchRound dies = R(1, 100, 1, 1, six) with { Deaths = new Dictionary<string, double> { ["1"] = 64 * 13 } }, safe = R(2, 100, 1, 1, six.Take(3).ToArray()), small = R(1, 14, 1, 1, six);
        string Why(string name, params MatchRound[] all) { List<UtilityScore> s = UtilityScore.Rate(M(all), "1"); return UtilityScore.WhyNotHighest(s, UtilityScore.Best(s, 64, 60, 3), 64, name); }
        Assert.Equal("Round 1 is predicted to be heavier, but you die 13 s into it", Why("", dies, safe)); Assert.Equal("Round 1 is predicted to be heavier, but me dies 13 s into it", Why("me", dies, safe)); Assert.Equal("Round 1 is predicted to be heavier, but it is over after 14 s", Why("", small, safe)); Assert.Equal("", Why("", R(1, 100, 1, 1, six), safe));
    }

    /// <summary>Who leaves while the others buy is still in the list of that round. Without a death, such a round would always look like the best one.</summary>
    [Fact]
    public void Who_left_at_the_beginning_of_a_round_was_not_in_it()
    {
        static Json.Map Data(string shots) => (Json.Map)Json.Parse($$$"""{"tickrate":64,"players":{"1":{"name":"stays"},"2":{"name":"quiet"},"3":{"name":"leaves"}},"rounds":[{"number":1,"freezeTimeEndTick":64,"endTick":6400},{"number":2,"freezeTimeEndTick":7000,"endTick":12000},{"number":3,"freezeTimeEndTick":13000,"endTick":19000}],"kills":[],"damages":[{"roundNumber":1,"attackerSteamId":"1","victimSteamId":"3"}],{{{shots}}}"playerEconomies":[{"roundNumber":1,"steamId":"1"},{"roundNumber":1,"steamId":"2"},{"roundNumber":1,"steamId":"3"},{"roundNumber":2,"steamId":"1"},{"roundNumber":2,"steamId":"2"},{"roundNumber":2,"steamId":"3"},{"roundNumber":3,"steamId":"1"},{"roundNumber":3,"steamId":"2"}]}""")!;
        string Rounds(DemoMatch m, string id) => string.Join(" ", m.Rounds.Where(r => r.Has(id)).Select(r => r.Number)); DemoMatch match = DemoMatch.From(Data("\"shots\":[{\"roundNumber\":1,\"playerSteamId\":\"1\"}],"));
        Assert.Equal(("1 2 3", "1 2 3", "1"), (Rounds(match, "1"), Rounds(match, "2"), Rounds(match, "3"))); Assert.Equal("1 2", Rounds(DemoMatch.From(Data("")), "3")); // without the shots nobody can tell
    }

    [Fact]
    public void The_last_test_is_remembered()
    {
        var t = new LastTest { Dust2 = false, Demo = true, File = @"C:\demos\a.dem", Part = DemoPart.FullBuy, Round = 7, Player = "76561190000000001", PlayerName = "me", OwnResolution = false, Width = 1920, Height = 1080, Runs = 5 }; Assert.Equal(t, AppSettings.Parse(new AppSettings { Testing = t }.ToText()).Testing);
        Assert.Equal(new LastTest(), AppSettings.Parse("{}").Testing); Assert.Equal(new LastTest(), AppSettings.Parse("{\"Testing\":{\"Round\":-4,\"Part\":\"new\",\"Width\":0,\"Height\":1e9,\"Runs\":99}}").Testing);
    }

    /// <summary>CS Demo Manager also lists who only watched or left before the first round.</summary>
    [Fact]
    public void Somebody_who_is_in_no_round_has_no_view()
    {
        DemoMatch m = M(R(1, 100, 1, 1, E(Grenade.Smoke, 10, 32)) with { Present = new[] { "2" } }, R(2, 100, 1, 1, E(Grenade.Smoke, 10, 32), E(Grenade.Fire, 12, 19)) with { Present = new[] { "2" } });
        List<UtilityScore> all = UtilityScore.Rate(m, "1"); Assert.All(all, s => Assert.True(s.Plays)); Assert.Equal(new[] { 1.0, 2 }, all.Select(s => s.Peak));
        DemoRound d = DemoRound.SelectUtility(m, "1", true, 0, 60, 10, 3); Assert.Equal((2, "2", false), (d.Round, d.Player, d.Own)); Assert.Equal("  me is not in this round, so it is seen from the view of other", d.Describe(60).Last());
    }

    /// <summary>Who has left never dies, so without a look at who is there these rounds would come first.</summary>
    [Fact]
    public void A_full_buy_is_seen_by_somebody_who_is_there()
    {
        DemoRound own = DemoRound.Select(LeftData, Gone, 60, 10, 3); Assert.InRange(own.Round, 1, 6); Assert.Equal((Gone, true), (own.Player, own.Own));
        DemoRound any = DemoRound.Select(LeftData, "", 60, 10, 3); Assert.True(Left.Rounds.Single(r => r.Number == any.Round).Has(any.Player));
        var never = (Json.Map)Json.Parse(LeftData.ToText())!; ((Json.Map)never.Child("players")!)["77"] = new Json.Map { ["name"] = "watcher" }; DemoRound d = DemoRound.Select(never, "77", 60, 10, 3); Assert.False(d.Own); Assert.NotEqual("77", d.Player);
    }

    [Fact]
    public void The_measured_part_is_described()
    {
        DemoRound me = DemoRound.SelectUtility(Real, Player(1), true, 9, 60, 10, 3); Assert.Equal((9, "Player 1", true), (me.Round, me.PlayerName, me.Own));
        Assert.Equal("5 smokes, 2 fires and 2 HE at once, 21 s into round 9. Predicted, not measured. That is 1.7 times the grenades of a normal round of this match; T full buy $27,950, CT half buy $16,000", me.DescribeUtility(64));
        DemoRound chosen = DemoRound.SelectUtility(Real, "", false, 6, 60, 10, 3); Assert.Equal((6, false), (chosen.Round, chosen.Own)); Assert.NotEqual("", chosen.Player);
        Assert.Equal($"  You did not play in this demo, so it is seen from the view of {chosen.PlayerName}", chosen.Describe(60).Last()); // nobody chose the player
        Assert.Equal("  Seen from the view of Player 2", DemoRound.SelectUtility(Real, Player(2), false, 6, 60, 10, 3).Describe(60).Last()); // the user chose somebody else
        Assert.Throws<InvalidDataException>(() => DemoRound.SelectUtility(Real, "", false, 77, 60, 10, 3));
    }

    [Fact]
    public void Somebody_who_has_left_is_in_no_later_round()
    {
        Assert.All(Left.Rounds, r => Assert.Equal(r.Number <= 6, r.Has(Gone))); Assert.All(Left.Rounds, r => Assert.Equal(r.Number <= 6 ? 10 : 9, Left.Players.Keys.Count(r.Has))); Assert.All(Real.Rounds, r => Assert.True(r.Has("anybody"))); // nothing is known about who was there
        List<UtilityScore> all = UtilityScore.Rate(Left, Gone); Assert.All(all.Skip(6), s => Assert.Equal((false, null, 0.0, false), (s.Plays, s.Forecast.Rank, s.Peak, s.Survives))); Assert.InRange(UtilityScore.Best(all, 64, 60, 3).Round.Number, 1, 6);
        Assert.Equal(all.Take(6).Select(s => s.Peak).OrderByDescending(p => p).First(), all.Max(s => s.Peak)); Assert.All(all.Take(6), s => Assert.True(s.TimesNormal is > 0 or null || s.Peak == 0));
        DemoRound own = DemoRound.SelectUtility(Left, Gone, true, 0, 60, 10, 3); Assert.InRange(own.Round, 1, 6); Assert.Equal(Gone, own.Player);
        DemoRound later = DemoRound.SelectUtility(Left, Gone, true, 9, 60, 10, 3); Assert.NotEqual(Gone, later.Player); Assert.False(later.Own); Assert.Contains("Player 4 is not in this round, so it is seen from the view of " + later.PlayerName, string.Join("\n", later.Describe(60)));
        Assert.All(Left.Rounds.Where(r => r.Number > 6), r => Assert.NotEqual(Gone, DemoRound.SelectUtility(Left, "", false, r.Number, 60, 10, 3).Player));
        List<(int From, int To)> lives = VideoRequest.PartsOf(Left, VideoPart.Lives, 0, Gone); Assert.Equal(6, lives.Count); Assert.Empty(VideoRequest.PartsOf(Left, VideoPart.Round, 9, Gone));
        DemoMatch again = DemoMatch.FromJson((Json.Map)Json.Parse(Left.ToJson().ToText())!); Assert.All(again.Rounds, r => Assert.Equal(r.Number <= 6, r.Has(Gone))); Assert.Equal((77823, 77823), (Left.LastTick, again.LastTick));
    }

    /// <summary>The buys are added up from the players here, which is another way than the one of the app. In the last round the analyzer itself gives two different sums.</summary>
    [Fact]
    public void The_buys_belong_to_the_right_side_after_the_change()
    {
        Assert.Equal(14, Left.Rounds.Count);
        foreach (MatchRound r in Left.Rounds.Where(r => r.Number < 14)) foreach ((int side, int buy) in new[] { (2, r.BuyT), (3, r.BuyCt) }) Assert.Equal(LeftData.Items("playerEconomies").Maps.Where(e => e.Number("roundNumber") == r.Number && e.Number("playerSide") == side).Sum(e => e.Number("equipmentValue")), buy);
    }

    [Fact]
    public void Demos_that_cannot_be_used_are_refused()
    {
        static Json.Map With(string key, object value) { var m = (Json.Map)Json.Parse(File.ReadAllText(RealMatch))!; m[key] = value; return m; }
        Assert.Contains("CS:GO", Assert.Throws<InvalidDataException>(() => DemoMatch.From(With("game", "CSGO"))).Message); Assert.Equal(9, DemoMatch.From(With("game", "CS2")).Rounds.Count);
        Assert.Contains("no complete round", Assert.Throws<InvalidDataException>(() => DemoMatch.From(With("rounds", new Json.List()))).Message);
        var kept = (Json.Map)Json.Parse(Real.ToJson().ToText())!; kept["Rounds"] = new Json.List(); Assert.Throws<FormatException>(() => DemoMatch.FromJson(kept)); // a damaged file
    }

    [Fact]
    public void The_first_death_counts_and_loose_grenades_are_all_counted()
    {
        DemoMatch m = DemoMatch.From((Json.Map)Json.Parse("""
            {"mapName":"de_test","tickrate":64,"players":{"1":{"name":"me"},"2":{"name":"other"}},"rounds":[{"number":1,"freezeTimeEndTick":0,"endTick":6400,"teamASide":2,"teamBSide":3}],
             "kills":[{"tick":900,"roundNumber":1,"killerSteamId":"2","victimSteamId":"1"},{"tick":3000,"roundNumber":1,"killerSteamId":"2","victimSteamId":"1"}],
             "heGrenadesExplode":[{"tick":100,"roundNumber":1,"projectileId":"0"},{"tick":110,"roundNumber":1,"projectileId":"0"},{"tick":120,"roundNumber":1,"projectileId":"7"},{"tick":120,"roundNumber":1,"projectileId":"7"}]}
            """)!);
        Assert.Equal(900, m.Rounds[0].Deaths["1"]); Assert.Equal(3, m.Rounds[0].Effects.Count); // who takes over a bot can die twice, and 0 is no number of a grenade
    }

    [Fact]
    public void What_is_said_about_short_rounds_and_deaths_is_true()
    {
        static string Said(MatchRound r, string player, bool own) => string.Join("\n", DemoRound.SelectUtility(M(Later(r)), player, own, 0, 60, 10, 3).Describe(60));
        static MatchRound Later(MatchRound r) => r with { From = r.From + 1280, To = r.To + 1280, Effects = r.Effects.Select(e => e with { From = e.From + 1280, To = e.To + 1280 }).ToList(), Deaths = r.Deaths.ToDictionary(d => d.Key, d => d.Value + 1280) }; // a warm-up fits before it
        MatchRound short61 = R(1, 61, 1, 1, E(Grenade.Smoke, 10, 32)), short50 = R(1, 50, 1, 1, E(Grenade.Smoke, 10, 32));
        Assert.DoesNotContain("too short", Said(short61, "1", true)); Assert.Contains("The last 10 s are after its end", Said(short50, "1", true)); // the seconds behind the measured part do not matter
        Dictionary<string, double> At(double s) => new() { ["1"] = 64 * s };
        DemoRound early = DemoRound.SelectUtility(M(Later(R(1, 100, 1, 1, E(Grenade.Smoke, 10, 32)) with { Deaths = At(25) })), "1", true, 0, 60, 10, 3); Assert.Equal(("You die 25 s into the test", "The test starts when the players can move"), (early.DescribeDeath(60), early.DescribeStart()));
        Assert.Equal("", (early with { Dies = false }).DescribeDeath(60)); Assert.EndsWith(". Its last 10 s are after the end of the round", DemoRound.SelectUtility(M(Later(short50)), "1", true, 0, 60, 10, 3).DescribeStart());
        Assert.Contains("You die 48.5 s into the measured part, then CS2 shows another player", Said(short50 with { Deaths = At(48.5) }, "1", true)); Assert.DoesNotContain("die", Said(short50, "1", true));
        Assert.Contains("Seen from the view of other. other dies 25 s into the measured part, then CS2 shows another player", Said(R(1, 100, 1, 1, E(Grenade.Smoke, 10, 32)) with { Deaths = new Dictionary<string, double> { ["2"] = 64 * 25 } }, "2", false));
        Assert.Contains("No grenades to be seen in round 1. Predicted, not measured; T full buy", Said(R(1, 100, 1, 1), "1", true)); Assert.DoesNotContain("0 times", Said(R(1, 100, 1, 1), "1", true));
    }

    // ---------- the owner ----------

    [Fact]
    public void The_owner_is_found_by_the_best_evidence()
    {
        DemoMatch With(string recorder, params string[] players) => new() { Recorder = recorder, Players = players.ToDictionary(p => p, p => "name " + p), Rounds = new[] { R(1, 100, 1, 1) } };
        DemoMatch demo = With("name 3", "1", "2", "3"); DemoMatch[] none = Array.Empty<DemoMatch>();
        Assert.Equal(new DemoOwner("2", "last Steam login on this PC"), DemoOwner.Find(demo, new[] { "2", "1" }, none));
        Assert.Equal(new DemoOwner("1", "another Steam login on this PC"), DemoOwner.Find(demo, new[] { "9", "1" }, none));
        Assert.Equal(new DemoOwner("3", "you recorded this demo"), DemoOwner.Find(demo, new[] { "9" }, none));
        DemoMatch watched = demo with { Rounds = new[] { R(1, 100, 1, 1) with { Present = new[] { "1" } } } }; Assert.Equal("1", DemoOwner.Find(watched, new[] { "2", "1" }, none).Player); Assert.Same(DemoOwner.Nobody, DemoOwner.Find(watched, new[] { "2" }, none)); // who only watched has no view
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

    /// <summary>After a death CS2 shows somebody else and stays there, so in a long part it has to be told in each round to go back.</summary>
    [Fact]
    public void Every_round_of_a_long_part_goes_back_to_the_player()
    {
        static int[] Cameras(VideoPart part, string player) => ((Json.Map)Json.Parse(new VideoRequest { Player = player, Parts = VideoRequest.PartsOf(Left, part, 3, player), Views = VideoRequest.ViewsOf(Left, player) }.ToConfig("x"))!).Items("sequences").Maps.SelectMany(s => s.Items("playerCameras").Maps).Select(c => (int)c.Number("tick")!.Value).ToArray();
        int[] all = Left.Rounds.Select(r => (int)r.From - 192).ToArray(); string other = Left.Players.Keys.First(p => p != Gone && Left.Rounds.All(r => r.Has(p)));
        Assert.Equal(all, Cameras(VideoPart.Match, other)); Assert.Equal(all.Take(6), Cameras(VideoPart.Match, Gone)); Assert.Equal(all, Cameras(VideoPart.Lives, other)); Assert.Equal(all[2], Assert.Single(Cameras(VideoPart.Round, other))); Assert.Empty(VideoRequest.ViewsOf(Left, ""));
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
        string text = Regex.Replace(Regex.Replace(r.ToConfig(r.Folder), "(#.*)", ""), @"//.*|/\*[\s\S]*?\*/", "").Trim(); var m = (Json.Map)Json.Parse(text)!;
        Assert.Equal((r.DemoFile, true, 60.0), (m.Text("demoPath"), m.Flag("concatenateSequences"), m.Number("framerate"))); Json.Map s = m.Items("sequences").Maps.Last();
        Assert.Equal((300.0, "exec autoexec\nvolume 1\nfps_max -1\ncl_crosshaircolor 1\nviewmodel_fov 68"), (s.Number("startTick"), Regex.Replace(s.Text("cfg")!, @"(?m)^(cl_hud_telemetry|cl_draw_only|spec_show).*\n", ""))); Assert.Equal((r.PlayerName, r.Player, 300.0), (s.Items("playerCameras").Maps.First().Text("playerName"), s.Items("playerCameras").Maps.First().Text("playerSteamId"), s.Items("playerCameras").Maps.First().Number("tick")));
    }

    [Fact]
    public void Pieces_begin_at_a_round()
    {
        VideoRequest Of(int rounds, params (int, int)[] parts) { var o = new VideoOptions(); Assert.Null(o.Set(VideoOptions.RoundsPerPiece, $"{rounds}")); return new() { Recorder = VideoRecorder.Game, Options = o, Parts = parts, RoundStarts = new[] { 1000, 2000, 3000, 4000, 5000 } }; }
        static string Text(VideoRequest r) => string.Join(" | ", r.Pieces().Select(p => string.Join(" ", p.Select(t => $"{t.From}-{t.To}"))));
        Assert.Equal("1000-3000 | 3000-5000 | 5000-6000", Text(Of(2, (1000, 6000)))); Assert.Equal("1000-6000", Text(Of(0, (1000, 6000)))); Assert.Equal("1000-6000", Text(Of(2, (1000, 6000)) with { Recorder = VideoRecorder.Hlae })); Assert.Equal("1000-6000", Text(Of(9, (1000, 6000))));
        // only rounds with a part count, a part can hold the end of one round and the start of the next, and nothing gets lost
        Assert.Equal("1100-1300 3100-3200 | 4100-4200 5100-5300", Text(Of(2, (1100, 1300), (3100, 3200), (4100, 4200), (5100, 5300)))); Assert.Equal("1900-2000 | 2000-2300", Text(Of(1, (1900, 2300)))); Assert.Equal("1000-2030", Text(Of(1, (1000, 2030))));
        VideoRequest all = Of(1, (1000, 6000)); Assert.Equal((Of(0, (1000, 6000)) with { }).RawBytes(64) / 5, all.RawBytes(64), 3);
    }

    [Fact]
    public void Only_changed_options_are_kept_and_the_rest_follows_CS_Demo_Manager()
    {
        var manager = (Json.Map)Json.Parse("""{"video":{"trueView":true,"ffmpegSettings":{"constantRateFactor":18,"videoContainer":"mkv","videoCodec":"libx265","audioCodec":"flac","outputParameters":""},"hlae":{"configFolderEnabled":true,"configFolderPath":"D:\\cfg","parameters":"-novid"}},"other":1}""")!;
        var o = new VideoOptions(manager); Assert.Equal(("mkv", "18", "true", @"D:\cfg", "-novid", 0), (o[VideoOptions.Container], o[VideoOptions.Quality], o[VideoOptions.TrueView], o[VideoOptions.HlaeFolder], o[VideoOptions.HlaeParameters], o.Changes)); Assert.Null(o.ManagerSettings()); Assert.Equal("", o.FileSettings(60).Text("outputParameters"));
        Assert.Null(o.Set(VideoOptions.Quality, "20,5")); Assert.Null(o.Set(VideoOptions.Codec, "libx265")); Assert.Equal(1, o.Changes); Assert.Equal("-crf 20.5 -pix_fmt yuv420p", o.FileSettings(60).Text("outputParameters")); Assert.Contains("from 0 to 63", o.Set(VideoOptions.Quality, "70")); Assert.Contains("not possible", o.Set(VideoOptions.Extra, "-vf \"a\"")); Assert.Equal("20.5", o[VideoOptions.Quality]);
        VideoOptions again = VideoOptions.From((Json.Map)Json.Parse(o.ToJson().ToText())!, null); Assert.Equal(("20.5", "mp4"), (again[VideoOptions.Quality], again[VideoOptions.Container])); Assert.Equal(0, VideoOptions.From((Json.Map)Json.Parse("""{"unknown":"1","recordingOutput":"nothing","bitrate":"-5"}""")!, null).Changes);
        o.Set(VideoOptions.HlaeFolder, ""); Json.Map told = o.ManagerSettings()!; Assert.Equal((false, "", "-novid", 1.0), (told.Child("video")!.Child("hlae")!.Flag("configFolderEnabled"), told.Child("video")!.Child("hlae")!.Text("configFolderPath"), told.Child("video")!.Child("hlae")!.Text("parameters"), told.Number("other"))); Assert.True(manager.Child("video")!.Child("hlae")!.Flag("configFolderEnabled"));
        o.Set(VideoOptions.Quality, "18"); Assert.False(o.IsChanged(VideoOptions.Quality));
    }

    /// <summary>1280 x 960 on a 16:9 screen is what many play. The bars and the size as it was recorded can be chosen.</summary>
    [Theory]
    [InlineData(1280, 960, "stretch", 1706, 960, "scale=1706:960:flags=lanczos,setsar=1")]
    [InlineData(1440, 1080, "stretch", 1920, 1080, "scale=1920:1080:flags=lanczos,setsar=1")]
    [InlineData(1280, 1024, "bars", 1820, 1024, "pad=1820:1024:270:0,setsar=1")]
    [InlineData(1680, 1050, "bars", 1866, 1050, "pad=1866:1050:93:0,setsar=1")]
    [InlineData(1281, 961, "bars", 1708, 962, "scale=1282:962:flags=lanczos,pad=1708:962:213:0,setsar=1")]
    [InlineData(2560, 1080, "stretch", 2560, 1440, "pad=2560:1440:0:180,setsar=1")] // nobody plays this stretched
    [InlineData(1280, 960, "recorded", 1280, 960, "")]
    [InlineData(1920, 1080, "stretch", 1920, 1080, "")]
    [InlineData(1366, 768, "bars", 1366, 768, "")] // as near to 16:9 as it gets
    public void A_video_is_made_16_to_9(int width, int height, string shape, int finalWidth, int finalHeight, string filter)
    {
        var o = new VideoOptions(); Assert.Equal("stretch", o[VideoOptions.Shape]); Assert.Null(o.Set(VideoOptions.Shape, shape)); Assert.Equal((finalWidth, finalHeight), o.FinalSize(width, height)); string Told() => o.FileSettings(60, width, height).Text("outputParameters")!; Assert.Equal(filter.Length == 0 ? "" : $"-pix_fmt yuv420p -crf 23 -vf {filter}", Told());
        o.Set(VideoOptions.Extra, "-vf hflip -maxrate 30M"); Assert.Equal($"-crf 23 -pix_fmt yuv420p -vf hflip{(filter.Length == 0 ? "" : "," + filter)} -maxrate 30M", Told()); Assert.DoesNotContain("scale", o.FileSettings(60).Text("outputParameters")); // FFmpeg only takes the last -vf, so there is one
        o.Set(VideoOptions.Encoder, "VirtualDub"); Assert.Equal((width, height), o.FinalSize(width, height));
    }

    /// <summary>What was set in CS Demo Manager stays, and the shape comes to it.</summary>
    [Fact]
    public void The_shape_does_not_replace_the_parameters_of_CS_Demo_Manager()
    {
        var o = new VideoOptions((Json.Map)Json.Parse("""{"video":{"ffmpegSettings":{"outputParameters":"-b:v 20M"}}}""")!); Assert.Equal("-b:v 20M", o.FileSettings(60, 1920, 1080).Text("outputParameters")); Assert.Equal("-b:v 20M -vf scale=1706:960:flags=lanczos,setsar=1", o.FileSettings(60, 1280, 960).Text("outputParameters"));
        var r = new VideoRequest { Width = 1280, Height = 960, Parts = new[] { (0, 640) } }; Assert.Equal((1706, 960), r.FinalSize); var told = (Json.Map)Json.Parse(r.ToConfig("x"))!; Assert.Equal((1280.0, 960.0), (told.Number("width"), told.Number("height"))); // CS2 itself runs as it is played
    }

    [Theory]
    [InlineData("libx264", "slow", "film", "-preset slow -tune film -crf 20 -pix_fmt yuv420p")]
    [InlineData("libsvtav1", "6", "", "-preset 6 -crf 20 -pix_fmt yuv420p")]
    [InlineData("libvpx-vp9", "2", "", "-cpu-used 2 -crf 20 -b:v 0 -pix_fmt yuv420p")]
    [InlineData("hevc_nvenc", "p7", "hq", "-preset p7 -tune hq -rc vbr -cq 20 -b:v 0 -pix_fmt yuv420p")]
    [InlineData("h264_amf", "quality", "", "-quality quality -rc cqp -qp_i 20 -qp_p 20 -pix_fmt yuv420p")]
    [InlineData("h264_qsv", "slow", "", "-preset slow -global_quality 20 -pix_fmt yuv420p")]
    [InlineData("prores_ks", "3", "", "-profile:v 3 -pix_fmt yuv422p10le")]
    [InlineData("ffv1", "", "", "-pix_fmt yuv420p")]
    public void Every_codec_is_told_in_its_own_way(string codec, string preset, string tune, string expected)
    {
        var o = new VideoOptions(); foreach ((string key, string value) in new[] { (VideoOptions.Codec, codec), (VideoOptions.Quality, "20"), (VideoOptions.Preset, preset), (VideoOptions.Tune, tune) }) Assert.Null(o.Set(key, value)); Assert.Equal(expected, o.Parameters(60));
        o.Set(VideoOptions.Codec, "libx264"); o.Set(VideoOptions.Preset, ""); o.Set(VideoOptions.Tune, ""); o.Set(VideoOptions.Rate, "bitrate"); o.Set(VideoOptions.Bitrate, "12.5"); o.Set(VideoOptions.Keyframes, "0.5"); o.Set(VideoOptions.BFrames, "0"); o.Set(VideoOptions.Extra, "-vf hflip"); Assert.Equal("-b:v 12500k -maxrate 12500k -bufsize 25000k -g 30 -bf 0 -pix_fmt yuv420p -vf hflip", o.Parameters(60));
    }

    [Fact]
    public void A_file_type_that_cannot_hold_the_codec_is_named()
    {
        string? Of(string type, string codec, string sound = "aac") { var o = new VideoOptions(); o.Set(VideoOptions.Container, type); o.Set(VideoOptions.Codec, codec); o.Set(VideoOptions.AudioCodec, sound); return o.Problem; }
        Assert.Null(Of("mp4", "libx265")); Assert.Null(Of("mov", "prores_ks")); Assert.Equal("MP4 files cannot hold ProRes (for editing). Choose the file type MKV or MOV, or another codec", Of("mp4", "prores_ks")); Assert.StartsWith("MOV files cannot hold AV1.", Of("mov", "libsvtav1")); Assert.StartsWith("AVI files cannot hold Opus.", Of("avi", "libx264", "libopus"));
    }

    [Fact]
    public void Every_option_says_what_it_does()
    {
        Assert.All(VideoOptions.All, o => { Assert.InRange(o.Help.Length, 40, 420); Assert.EndsWith(".", o.Help); }); Assert.Equal(VideoOptions.All.Count, VideoOptions.All.Select(o => o.Key).Distinct().Count()); var plain = new VideoOptions(); Assert.All(VideoOptions.All, o => { if (o.Kind == OptionKind.Choice) Assert.Contains(plain.Choices(o.Key), c => c.Value == plain[o.Key]); });
        var r = new VideoRequest { Parts = new[] { (100, 200) }, Players = new[] { new PlayerLook("1", "me"), new PlayerLook("2", "you") } }; Json.List Players(VideoRequest v) => ((Json.Map)Json.Parse(v.ToConfig("x"))!).Items("sequences").Maps.Single().Items("playersOptions"); Assert.Empty(Players(r));
        Json.List two = Players(r with { Players = new[] { new PlayerLook("1", "me") { Highlight = true }, new PlayerLook("2", "you") { Name = "enemy" } } }); Assert.Equal(new[] { "me", "enemy" }, two.Maps.Select(m => m.Text("playerName"))); Assert.Equal(new bool?[] { true, false }, two.Maps.Select(m => m.Flag("highlightKill")));
    }

    /// <summary>A setting that nobody explains is found here, and so is a question mark that asks for nothing.</summary>
    [Fact]
    public void Every_setting_in_the_app_has_a_question_mark()
    {
        string pages = Path.Combine(Path.GetDirectoryName(Here())!, "..", "App", "Pages"); static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file; if (!Directory.Exists(pages)) return; // built somewhere else
        string all = string.Concat(Directory.GetFiles(pages).Concat(Directory.GetFiles(Path.Combine(pages, "..", "Parts"))).Select(File.ReadAllText)); string[] asked = Regex.Matches(all, "Help\\.(?:Topic=|SetTopic\\(\\w+, )\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToArray(); Assert.All(asked, t => Guide.Of(t));
        Assert.Empty(Guide.All.Where(e => e.Page != Guide.Options && !e.Topic.StartsWith("Value.") && !asked.Contains(e.Topic)).Select(e => e.Topic)); Assert.Equal(Guide.All.Count, Guide.All.Select(e => e.Topic).Distinct().Count()); Assert.All(Guide.All, e => Assert.InRange(e.Text.Length, 40, 460));
        // these are explained by the head above them, the text beside them or the page they are on
        string[] together = { "Fps", "Recorder", "Runs", "Pieces", "Before", "After", "Tests", "Sky", "HighPower", "OwnLatency", "OwnSensors", "OwnFrames", "OwnDemos", "Forgiven", "EndSound", "WatchOverlay", "WatchWarn", "WatchOffered", "ShowLatency", "ShowCPU", "ShowGPU", "ShowFPS", "UseLeetify", "LatencyRuns", "ProShown", "ProWeb", "ProAds", "ProCookies", "ProTables" };
        Assert.Empty(Regex.Matches(all, "<(?:CheckBox|RadioButton|ComboBox) x:Name=\"(\\w+)\"(?! theme:Help)").Cast<Match>().Select(m => m.Groups[1].Value).Except(together));
        Assert.Contains(Guide.Find("stutter dpc"), e => e.Topic == "Value.Dpc"); Assert.Empty(Guide.Find("no such words")); Assert.Equal(Guide.All.Count, Guide.Find(" ").Count);
    }

    [Fact]
    public void The_last_part_ends_before_the_demo_does()
    {
        DemoMatch m = M(R(1, 60, 1, 1) with { From = 1000, To = 5000 }) with { LastTick = 5100 }; Assert.Equal(new[] { (1000 - 192, 5100 - 80) }, VideoRequest.PartsOf(m, VideoPart.Round, 1, "1")); // CS2 gets its command to quit 64 ticks later
        Assert.Equal(new[] { (1000 - 192, 5000 + 192) }, VideoRequest.PartsOf(m with { LastTick = 0 }, VideoPart.Round, 1, "1")); Assert.Empty(VideoRequest.PartsOf(m with { LastTick = 800 }, VideoPart.Round, 1, "1"));
    }

    [Fact]
    public void A_test_ends_before_the_demo_does()
    {
        DemoMatch m = M(R(1, 100, 1, 1), R(2, 35, 1, 1, E(Grenade.Smoke, 110, 130)) with { From = 6400, To = 6400 + 35 * 64 }) with { LastTick = 6400 + 40 * 64 };
        DemoRound d = DemoRound.SelectUtility(m, "1", true, 2, 60, 10, 3); Assert.InRange(m.LastTick - (d.StartTick + 73 * 64), 31, 33); Assert.Contains("Measuring starts 23", string.Join("\n", d.Describe(60))); Assert.Contains("before the freeze time ends", string.Join("\n", d.Describe(60)));
        Assert.Equal(6400 - 640, DemoRound.SelectUtility(m with { LastTick = 0 }, "1", true, 2, 60, 10, 3).StartTick);
    }

    /// <summary>The last round can be the one with the full buy, and the demo is over a few seconds after it. CS2 never hears its command to quit then, and the test fails.</summary>
    [Fact]
    public void A_full_buy_is_measured_before_the_demo_ends()
    {
        const int From = 8000, End = From + 60 * 64; // the player dies in the first round and lives through the last one
        static Json.Map Data(int last, string buy) => (Json.Map)Json.Parse($$$"""{"tickrate":64,"tickCount":{{{last}}},"players":{"1":{"name":"me"}},"kills":[{"tick":4200,"roundNumber":1,"killerSteamId":"2","victimSteamId":"1"}],"rounds":[{"number":1,"freezeTimeEndTick":1000,"endTick":6760,"teamAEquipmentValue":1,"teamAEconomyType":"{{{buy}}}","teamBEconomyType":"{{{buy}}}"},{"number":2,"freezeTimeEndTick":{{{From}}},"endTick":{{{End}}},"teamAEquipmentValue":2,"teamAEconomyType":"{{{buy}}}","teamBEconomyType":"{{{buy}}}"}]}""")!;
        foreach (string buy in new[] { "full", "semi" })
        {
            DemoRound d = DemoRound.Select(Data(End + 430, buy), "1", 60, 10, 3); Assert.Equal((2, 32), (d.Round, End + 430 - (d.StartTick + 73 * 64))); Assert.Equal(new[] { From - 192 }, d.ViewTicks); // the playback begins before the round now, so CS2 is told again whom to show
        }
        DemoRound early = DemoRound.Select(Data(End + 128, "full"), "1", 60, 10, 3); Assert.Contains("Measuring starts 1.5 s before the freeze time ends, because the demo is over soon after", string.Join("\n", early.Describe(60)));
        foreach (int last in new[] { 0, End + 6400 }) { DemoRound same = DemoRound.Select(Data(last, "full"), "1", 60, 10, 3); Assert.Equal((2, From + 15 * 64 - 640), (same.Round, same.StartTick)); Assert.Empty(same.ViewTicks); Assert.Contains("Measuring starts 15 s after the freeze time", string.Join("\n", same.Describe(60))); } // as in older tests
    }

    [Fact]
    public void The_own_settings_become_console_commands()
    {
        const string User = "\"config\"\n{\n\t\"convars\"\n\t{\n\t\t\"cl_crosshairsize$0\"\t\t\"1.5\"\n\t\t\"cl_crosshairdot$0\"\t\t\"true\"\n\t\t\"viewmodel_fov$0\"\t\t\"68\"\r\n\t\t\"cl_hud_telemetry_ping_show$0\"\t\t\"2\"\n\t\t\"sensitivity$0\"\t\t\"0.9\"\n\t\t\"cl_radial_radio_tab_0_text_1$0\"\t\t\"#x\"\n\t\t\"cl_crosshair_t$0\"\t\t\"1; quit\"\n\t}\n}\n", Machine = "\"convars\" {\n\"hud_scaling$1\" \"0.95\"\n\"volume$1\" \"0.2\"\n\"snd_menumusic_volume$1\" \"0\"\n\"viewmodel_fov\" \"60\"\n}";
        List<string> own = GameSettings.Commands(new[] { User, Machine }); Assert.Equal(new[] { "cl_crosshairdot true", "cl_crosshairsize 1.5", "hud_scaling 0.95", "viewmodel_fov 60" }, own); // nothing else, and no second command in a value
        string[] all = new VideoRequest { OwnSettings = own, ConfigFile = "autoexec.cfg", Commands = "cl_drawhud 0", OnlyKillFeed = true }.Console().Split('\n'); int At(string line) => Array.IndexOf(all, line);
        Assert.True(At("viewmodel_fov 60") < At("exec autoexec") && At("exec autoexec") < At("volume 1") && At("volume 1") < At("cl_drawhud 0") && At("cl_draw_only_deathnotices 1") > 0 && At("spec_show_xray 0") > 0); Assert.Equal("fps_max -1", new VideoRequest().Console()); Assert.True(At("exec autoexec") < At("fps_max -1") && At("fps_max -1") < At("cl_drawhud 0"));
        const string Video = "\"video.cfg\"\n{\n\t\"setting.fullscreen\"\t\t\"1\"\n\t\"setting.defaultres\"\t\t\"1280\"\n\t\"setting.defaultresheight\"\t\t\"960\"\n\t\"setting.msaa_samples\"\t\t\"8\"\n}";
        Assert.Equal(Video.Replace("\"1\"", "\"0\"").Replace("1280", "1920").Replace("960", "1080"), GameSettings.ForWindow(Video, 1920, 1080));
    }

    [Fact]
    public void The_video_is_an_mp4_unless_the_user_chose_something_else()
    {
        static Json.Map Of(string text) => VideoRequest.FileSettingsOf((Json.Map)Json.Parse(text)!); static string Kind(Json.Map m) => $"{m.Text("videoContainer")} {m.Text("videoCodec")} {m.Text("audioCodec")} {m.Number("constantRateFactor")}";
        Assert.Equal("mp4 libx264 aac 23", Kind(VideoRequest.FileSettingsOf(null))); Assert.Equal("mp4 libx264 aac 18", Kind(Of("""{"video":{"ffmpegSettings":{"constantRateFactor":18,"videoContainer":"avi"}}}""")));
        Assert.Equal("avi utvideo libmp3lame 23", Kind(Of("""{"video":{"ffmpegSettings":{"videoCodec":"utvideo","videoContainer":"avi"}}}"""))); /* does not fit into an MP4 */ Assert.Equal("mkv h264_nvenc libmp3lame 23", Kind(Of("""{"video":{"ffmpegSettings":{"videoCodec":"h264_nvenc","videoContainer":"mkv"}}}"""))); Assert.Equal(9, VideoRequest.FileSettingsOf(null).Keys.Count); // CS Demo Manager takes all of them or none
        Assert.Equal("mp4", ((Json.Map)Json.Parse(new VideoRequest { FileSettings = VideoRequest.FileSettingsOf(null) }.ToConfig("x"))!).Child("ffmpegSettings")!.Text("videoContainer"));
    }

    [Fact]
    public void The_space_for_a_video_is_known()
    {
        var r = new VideoRequest { Parts = new[] { (0, 64 * 45) }, Width = 1920, Height = 1080, Fps = 60 }; Assert.InRange(r.RawBytes(64), 16.8e9, 16.9e9); Assert.InRange(r.VideoBytes(64), 1e8, 2.5e8);
        Assert.Equal(("HLAE", "CS"), (Sys(r), Sys(r with { Recorder = VideoRecorder.Game }))); static string? Sys(VideoRequest r) => ((Json.Map)Json.Parse(r.ToConfig("x"))!).Text("recordingSystem");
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
        EngineRequest r = EngineRequest.Parse(new EngineRequest { Test = TestKind.Demo, DemoChoice = new DemoChoice { Part = DemoPart.FullBuy, Round = 7, Player = "76561190000000001", Why = "a \"reason\"", Decided = true } }.ToText());
        Assert.Equal((DemoPart.FullBuy, 7, "76561190000000001", "a \"reason\"", true), (r.DemoChoice.Part, r.DemoChoice.Round, r.DemoChoice.Player, r.DemoChoice.Why, r.DemoChoice.Decided)); Assert.False(new DemoChoice().Decided); Assert.Equal(DemoPart.Utility, new BenchOptions().DemoChoice.Part);
    }
}
