using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>When a demo counts as a real match, and what is said when it does not. All answers of the sources are made up, except for the names.</summary>
public sealed class MatchTests
{
    static readonly DateTime Day = new(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);
    static DemoFacts Demo(string a = "FURIA", string b = "Natus Vincere", int scoreA = 13, int scoreB = 9, string file = "2026-12-13-furia-vs-natus-vincere-m1-mirage-unverified.dem", DateTime? when = null, PlayedFrom from = PlayedFrom.Name) => new() { TeamA = a, TeamB = b, ScoreA = scoreA, ScoreB = scoreB, Map = "de_mirage", File = file, When = when ?? Day.Date, From = from };
    static SourceMatch Real(string a = "FURIA", string b = "Natus Vincere", int scoreA = 2, int scoreB = 1, double days = 0, SourceState state = SourceState.Finished, int bestOf = 3) => new() { Id = $"{days}", TeamA = a, TeamB = b, ScoreA = scoreA, ScoreB = scoreB, Begin = Day.AddDays(days), State = state, BestOf = bestOf };
    static Judgement Judge(DemoFacts demo, params SourceMatch[] found) => ProMatchCheck.Judge(demo, found, "PandaScore");
    static string Refused(DemoFacts demo, params SourceMatch[] found) { Judgement j = Judge(demo, found); Assert.Equal(MatchState.NotConfirmed, j.State); Assert.Null(j.Match); Assert.EndsWith(".", j.Reason); return j.Reason; }
    static void Confirmed(DemoFacts demo, params SourceMatch[] found) { Judgement j = Judge(demo, found); Assert.True(j.State == MatchState.Confirmed, j.Reason); Assert.NotNull(j.Match); }

    [Theory]
    [InlineData("FURIA", "Furia", true)] [InlineData("Team Vitality", "Vitality", true)] [InlineData("NAVI", "Natus Vincere", true)] [InlineData("NaVi", "Natus Vincere", true)] [InlineData("G2 Esports", "G2", true)] [InlineData("FaZe Clan", "FaZe", true)] [InlineData("Virtus.pro", "Virtus Pro", true)] [InlineData("The MongolZ", "MongolZ", true)] [InlineData("paiN Gaming", "PAIN", true)] [InlineData("Gr\u00FCn", "Grun", true)]
    [InlineData("NAVI Junior", "Natus Vincere Junior", true)] [InlineData("mousesports", "MOUZ", true)] [InlineData("\u4E2D\u56FD", "\u4E2D\u56FD", true)] [InlineData("Ninjas in Pyjamas", "NIP", true)] [InlineData("9z Team", "9z", true)]
    [InlineData("NAVI Junior", "Natus Vincere", false)] [InlineData("MOUZ NXT", "MOUZ", false)] [InlineData("Spirit Academy", "Team Spirit", false)] [InlineData("Imperial fe", "Imperial", false)] [InlineData("NAVI Javelins", "NAVI", false)] [InlineData("Furiano", "FURIA", false)] [InlineData("", "", false)] [InlineData("\u4E2D", "\u56FD", false)] [InlineData("Team Liquid", "Team Falcons", false)] [InlineData("Team", "Gaming", false)] [InlineData("ex-NAVI", "NAVI", false)]
    public void A_team_is_known_by_its_whole_name(string a, string b, bool same) { Assert.Equal(same, ProMatchCheck.SameTeam(a, b)); Assert.Equal(same, ProMatchCheck.SameTeam(b, a)); }

    [Fact]
    public void One_finished_match_of_the_same_teams_at_that_time_confirms_a_demo()
    {
        Judgement j = Judge(Demo(a: "NAVI", b: "Furia"), Real(), Real(b: "Team Vitality")); Assert.Equal(MatchState.Confirmed, j.State); Assert.Equal("0", j.Match!.Id); Assert.StartsWith("PandaScore has this match on 13 Dec 2026: FURIA vs Natus Vincere, 2 : 1.", j.Reason); Assert.Contains("does not list the maps", j.Reason);
        Confirmed(Demo(), Real(days: 0.9)); Confirmed(Demo(), Real(days: -0.9)); // the day in a name can be that of another time zone
        Assert.Contains("PandaScore has no match of FURIA and Natus Vincere around 13 Dec 2026", Refused(Demo(), Real(days: 5), Real(b: "Team Vitality"))); Refused(Demo());
    }

    [Fact]
    public void A_match_that_was_not_played_confirms_nothing()
    {
        Assert.Contains("forfeit", Refused(Demo(), Real() with { Forfeit = true })); Assert.Contains("forfeit", Refused(Demo(), Real(state: SourceState.Canceled) with { Forfeit = true })); Assert.Contains("canceled", Refused(Demo(), Real(state: SourceState.Canceled))); Assert.Contains("postponed", Refused(Demo(), Real(state: SourceState.Postponed)));
        Assert.Contains("still running", Refused(Demo(), Real(state: SourceState.Running))); Assert.Contains("not begun", Refused(Demo(), Real(state: SourceState.Planned))); Confirmed(Demo(), Real(state: SourceState.Canceled) with { Id = "old" }, Real(days: 0.2)); // it was played a few hours later
    }

    [Fact]
    public void Two_matches_that_fit_confirm_nothing()
    {
        string why = Refused(Demo(), Real(), Real(days: 0.5)); Assert.Contains("has 2 matches of FURIA and Natus Vincere", why); Confirmed(Demo(), Real(), Real(scoreA: 0, scoreB: 2, days: 0.5)); // in the second one FURIA won no map, but it won this one
    }

    [Fact]
    public void The_map_has_to_be_possible_in_the_score_of_the_match()
    {
        Assert.Contains("won this map, but no map in the 0 : 2", Refused(Demo(), Real(scoreA: 0, scoreB: 2))); Confirmed(Demo(scoreA: 9, scoreB: 13), Real(scoreA: 0, scoreB: 2)); Assert.Contains("map 3, but only 2 maps were played", Refused(Demo(file: "furia-vs-natus-vincere-m3-mirage.dem"), Real(scoreA: 2, scoreB: 0))); Confirmed(Demo(file: "furia-vs-natus-vincere-m3-mirage.dem"), Real());
        Confirmed(Demo(scoreA: 16, scoreB: 14), Real()); Confirmed(Demo(scoreA: 22, scoreB: 19), Real()); // overtime
        // the score of a single map can be its rounds, or 1 : 0
        Confirmed(Demo(), Real(scoreA: 13, scoreB: 9, bestOf: 1)); Confirmed(Demo(), Real(scoreA: 1, scoreB: 0, bestOf: 1)); Assert.Contains("13 : 9 in the demo and 13 : 7", Refused(Demo(), Real(scoreA: 13, scoreB: 7, bestOf: 1))); Assert.Contains("no map", Refused(Demo(), Real(scoreA: 0, scoreB: 1, bestOf: 1)));
        Assert.Equal((true, true, true, false, false, false), (DemoFacts.IsWhole(13, 11), DemoFacts.IsWhole(16, 12), DemoFacts.IsWhole(3 + 16, 17), DemoFacts.IsWhole(13, 12), DemoFacts.IsWhole(8, 3), DemoFacts.IsWhole(16, 11)));
    }

    /// <summary>The server was restarted, so the rounds of a map are in two demos. Each has only its own ones.</summary>
    [Fact]
    public void A_part_of_a_map_is_only_compared_as_far_as_it_goes()
    {
        DemoFacts part = Demo(scoreA: 2, scoreB: 5, file: "2026-12-13-furia-vs-natus-vincere-m1-mirage-p2.dem"); Assert.Equal((1, 2, false), (part.MapNumber, part.Part, part.Whole)); Assert.Contains("only a part of the map", Judge(part, Real(scoreA: 2, scoreB: 0)).Reason); Confirmed(part, Real(scoreA: 2, scoreB: 0)); Assert.False(Demo(file: "a-vs-b-m1-nuke-p1.dem").Whole);
        Refused(part, Real(scoreA: 13, scoreB: 4, bestOf: 1)); Confirmed(part, Real(scoreA: 13, scoreB: 9, bestOf: 1)); Assert.Equal("FURIA vs Natus Vincere, Mirage, 2:5, part 2", part.Title);
    }

    [Fact]
    public void A_fake_says_which_teams_are_in_it()
    {
        DemoFacts fake = Demo(a: "Mix A", b: "Mix B"); string why = Refused(fake, Real()); Assert.Equal("The name of the file says furia vs natus vincere, but in the demo are Mix A and Mix B.", why); Assert.Equal(why, ProMatchCheck.WrongName(fake));
        Assert.Equal("The demo does not say which teams played. Anybody can give a file the name of a match.", Refused(Demo(a: "", b: ""), Real())); Assert.Contains("MOUZ NXT is another team than MOUZ", Refused(Demo(a: "MOUZ", file: "x.dem"), Real(a: "MOUZ NXT")));
    }

    [Theory]
    [InlineData("2026-12-13-furia-vs-natus-vincere-m1-dust2.dem", true)] [InlineData("natus-vincere-vs-furia-bo3.dem", true)] [InlineData("PGL-Major-Singapore-2026-furia-vs-navi-unverified.dem", true)] [InlineData("fur-vs-nv-m2.dem", true)] [InlineData("furia-vs-navi-red-bull-cup-m2.dem", true)] [InlineData("final.dem", true)] [InlineData("2026-12-13-faceit-donk666-mirage.dem", true)]
    [InlineData("furia-vs-natus-vincere-junior-m1.dem", false)] [InlineData("furia-academy-vs-navi.dem", false)] [InlineData("vitality-vs-navi.dem", false)] [InlineData("furia-vs-mouz.dem", false)]
    public void The_name_of_the_file_can_only_speak_against_a_demo(string file, bool fits) => Assert.Equal(fits, ProMatchCheck.WrongName(Demo(file: file)) == null);

    /// <summary>The date of a file says when it was copied, which can be long after the match.</summary>
    [Fact]
    public void A_file_with_another_date_is_found_when_the_teams_met_only_once()
    {
        DemoFacts late = Demo(when: Day.AddDays(40), from: PlayedFrom.File); Refused(late, Real()); DemoFacts any = late with { When = null, From = PlayedFrom.Nothing }; Judgement j = Judge(any, Real()); Assert.Equal(MatchState.Confirmed, j.State); Assert.Contains("the only one of these two teams", j.Reason);
        string two = Refused(any, Real(), Real(days: -100)); Assert.Contains("Without the day it is not clear which one this is", two); Assert.Contains("2026-12-13", two); Assert.Contains("only the date of the file", Judge(late with { When = Day.AddHours(5) }, Real()).Reason); Confirmed(late with { When = Day.AddDays(2) }, Real());
    }

    [Fact]
    public void The_chosen_match_and_the_name_say_when_it_was()
    {
        DemoMatch m = new() { TeamA = "FURIA", TeamB = "Natus Vincere", ScoreA = 13, ScoreB = 9, Map = "de_mirage", Players = new Dictionary<string, string> { ["1"] = "a" } }; DateTime file = Day.AddDays(20);
        DemoFacts Of(string name, DateTime? begin) => DemoFacts.Of(m, name, begin, file); Assert.Equal((Day, PlayedFrom.Match), (Of("x.dem", Day).When, Of("x.dem", Day).From)); Assert.Equal((Day.Date, PlayedFrom.Name), (Of("2026-12-13-a.dem", null).When, Of("2026-12-13-a.dem", null).From)); Assert.Equal((file, PlayedFrom.File), (Of("a.dem", null).When, Of("a.dem", null).From)); Assert.Equal(PlayedFrom.File, Of("2026-99-13-a.dem", null).From);
        Assert.Equal("FURIA vs Natus Vincere, Mirage, 13:9", Of("whatever-unverified.dem", null).Title);
    }

    [Fact]
    public void Older_and_nameless_demos_are_told_apart()
    {
        Json.Map data = (Json.Map)Json.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "own-demo.json")))!; DemoMatch m = DemoMatch.From(data); Assert.Equal(("FURIA", "Natus Vincere", 1, 1, true), (m.TeamA, m.TeamB, m.ScoreA, m.ScoreB, m.TeamsKnown)); DemoMatch again = DemoMatch.FromJson((Json.Map)Json.Parse(m.ToJson().ToText())!); Assert.Equal((m.TeamA, m.TeamB, m.ScoreA, m.ScoreB, true), (again.TeamA, again.TeamB, again.ScoreA, again.ScoreB, again.TeamsKnown));
        Json.Map old = m.ToJson(); foreach (string k in new[] { "TeamA", "TeamB", "ScoreA", "ScoreB" }) old.Remove(k); Assert.False(DemoMatch.FromJson(old).TeamsKnown); // it was read by an earlier version, so it is read once more
        data["teamA"] = new Json.Map { ["name"] = "Team A", ["score"] = 1 }; data["teamB"] = new Json.Map { ["name"] = "Team B", ["score"] = 1 }; m = DemoMatch.From(data); Assert.Equal(("", "", true), (m.TeamA, m.TeamB, m.TeamsKnown)); data.Remove("teamA"); data.Remove("teamB"); Assert.True(DemoMatch.From(data).TeamsKnown);
    }

    [Fact]
    public void A_demo_that_was_not_confirmed_is_asked_about_after_1_6_and_24_hours() => Assert.Equal(new[] { 1.0, 6, 24, 24 }, new[] { 1, 2, 3, 40 }.Select(n => (ProMatchCheck.NextTime(n, Day) - Day).TotalHours));

    [Theory]
    [InlineData("furia-vs-natus-vincere-unverified.dem", "furia-vs-natus-vincere.dem")] [InlineData("furia-vs-navi-unverified-m1-dust2.dem", "furia-vs-navi-m1-dust2.dem")] [InlineData("unverified-furia-vs-navi.dem", "furia-vs-navi.dem")] [InlineData("FURIA vs Natus Vincere (Unverified).dem", "FURIA vs Natus Vincere.dem")] [InlineData("a_vs_b_UNVERIFIED_m2.dem", "a_vs_b_m2.dem")] [InlineData("a-unverified-2.dem", "a-2.dem")]
    [InlineData("a-vs-b.dem", "a-vs-b.dem")] [InlineData("reunverified-vs-b.dem", "reunverified-vs-b.dem")] [InlineData("unverified.dem", "demo.dem")]
    public void A_confirmed_name_loses_only_that_word(string name, string without) { Assert.Equal(without, ProFiles.WithoutMark(name)); Assert.Equal(name != without, ProFiles.HasMark(name)); }

    [Fact]
    public void The_page_of_HLTV_counts_when_it_names_both_teams()
    {
        const string Site = "https://www.hltv.org", Page = Site + "/matches/2399991/furia-vs-natus-vincere-pgl-major-singapore-2026"; SourceMatch? Read(string address, string title) => HltvPage.Read(address, title, Site);
        SourceMatch m = Read(Page, "FURIA vs. Natus Vincere at PGL Major Singapore 2026 | HLTV.org")!; Assert.Equal(("FURIA", "Natus Vincere", true, false), (m.TeamA, m.TeamB, m.Exact, m.ScoreKnown)); Judgement j = ProMatchCheck.Judge(Demo(when: null, from: PlayedFrom.Nothing), new[] { m }, "HLTV"); Assert.Equal(MatchState.Confirmed, j.State); Assert.Contains("only the teams were compared", j.Reason);
        Assert.Contains("is about FURIA vs Natus Vincere", ProMatchCheck.Judge(Demo(a: "Mix A", b: "Mix B", file: "x.dem"), new[] { m }, "HLTV").Reason); Assert.NotNull(Read(Page, "FURIA vs. Natus Vincere at PGL Major Singapore 2026"));
        foreach ((string address, string title) in new[] { (Site + "/results", "FURIA vs. Natus Vincere at X"), ("https://evil.example/matches/1/furia-vs-natus-vincere-x", "FURIA vs. Natus Vincere at X"), (Page, "HLTV.org - The home of competitive Counter-Strike"), (Page, ""), (Page, "MOUZ vs. Natus Vincere at X"), ("http://www.hltv.org/matches/1/furia-vs-natus-vincere-x", "FURIA vs. Natus Vincere at X") }) Assert.Null(Read(address, title));
    }

    [Fact]
    public void A_match_of_FACEIT_is_compared_with_players_map_and_score()
    {
        const string Id = "1-0f0e0d0c-1111-2222-3333-444455556666"; string Players(int from) => string.Join(",", Enumerable.Range(from, 5).Select(i => $"{{\"game_player_id\":\"{i}\"}}")); string Answer(string status = "FINISHED") => $"{{\"match_id\":\"{Id}\",\"faceit_url\":\"https://www.faceit.com/{{lang}}/cs2/room/{Id}\",\"status\":\"{status}\",\"best_of\":1,\"finished_at\":1798200000,\"teams\":{{\"faction1\":{{\"name\":\"team_a\",\"roster\":[{Players(1)}]}},\"faction2\":{{\"name\":\"team_b\",\"roster\":[{Players(6)}]}}}},\"results\":{{\"winner\":\"faction2\",\"score\":{{\"faction1\":0,\"faction2\":1}}}},\"detailed_results\":[{{\"factions\":{{\"faction1\":{{\"score\":9}},\"faction2\":{{\"score\":13}}}}}}],\"voting\":{{\"map\":{{\"pick\":[\"de_mirage\"]}}}}}}";
        SourceMatch Read(string text) => FaceitMatch.Source((Json.Map)Json.Parse(text)!); DemoFacts demo = Demo(a: "team_b", b: "team_a", file: "2026-12-25-faceit-0f0e0d0c.dem") with { Players = Enumerable.Range(1, 10).Select(i => $"{i}").ToList() }; Judgement By(DemoFacts d, string? text = null) => ProMatchCheck.Judge(d, new[] { Read(text ?? Answer()) }, "FACEIT");
        SourceMatch m = Read(Answer()); Assert.Equal(("team_a", "team_b", 0, 1, true), (m.TeamA, m.TeamB, m.ScoreA, m.ScoreB, m.Exact)); Assert.Equal(new SourceMap("de_mirage", 9, 13), Assert.Single(m.Maps)); Assert.Equal($"https://www.faceit.com/en/cs2/room/{Id}", m.Page);
        Judgement j = By(demo); Assert.True(j.State == MatchState.Confirmed, j.Reason); Assert.Contains("players, the map and its score", j.Reason); Assert.Equal(MatchState.Confirmed, By(demo with { TeamA = "", TeamB = "" }).State); // the players say it too
        Assert.Contains("other players", By(demo with { Players = Enumerable.Range(50, 10).Select(i => $"{i}").ToList() }).Reason); Assert.Contains("Mirage is not one of its maps", By(demo, Answer().Replace("de_mirage", "de_nuke")).Reason); Assert.Contains("9 : 13 in the demo and 8 : 13", By(demo, Answer().Replace("\"score\":9", "\"score\":8")).Reason); Assert.Contains("still running", By(demo, Answer("ONGOING")).Reason); Assert.Contains("canceled", By(demo, Answer("CANCELLED")).Reason);
        Assert.Equal(Id, FaceitMatch.IdIn($"{Id}-1-1.dem.zst")); Assert.Equal(Id, FaceitMatch.IdIn($"https://www.faceit.com/en/cs2/room/{Id}/scoreboard")); Assert.Equal("", FaceitMatch.IdIn("2026-12-25-faceit-0f0e0d0c.dem"));
    }

    [Fact]
    public void A_record_comes_back_from_its_text()
    {
        var r = new ProRecord { File = "a.dem", Size = 5, Changed = 638_000_000_000_000_123, TeamA = "FURIA", TeamB = "MOUZ", Map = "de_nuke", ScoreA = 13, ScoreB = 2, State = MatchState.Confirmed, Source = "PandaScore", Reason = "x.", Page = "https://x", PageTitle = "t", Download = "a.rar", MatchId = 9, Begin = Day, Played = Day, PlayedFrom = PlayedFrom.Match, LastCheck = Day, NextCheck = null, Tries = 2, Needs = "FACEIT", FormerNames = new[] { "a-unverified.dem" } };
        ProRecord again = ProRecord.From((Json.Map)Json.Parse(r.ToMap().ToText())!); Assert.Equal(r with { FormerNames = again.FormerNames }, again); Assert.Equal(r.FormerNames, again.FormerNames); Assert.Equal("FURIA vs MOUZ, Nuke, 13:2", r.Title); Assert.Equal("", new ProRecord { File = "furia-vs-mouz.dem" }.Title); // a name of a file is never shown as a match
        Assert.Equal(MatchState.NotConfirmed, ProRecord.From(new Json.Map { ["File"] = "a.dem", ["State"] = "Checking" }).State); // the app was closed meanwhile
    }

    [Fact]
    public void An_hour_has_only_so_many_questions()
    {
        var h = new HourLimit(3); for (int i = 0; i < 3; i++) Assert.True(h.Take(Day.AddMinutes(i))); Assert.False(h.Take(Day.AddMinutes(59))); Assert.True(h.Take(Day.AddMinutes(60.5))); Assert.False(h.Take(Day.AddMinutes(60.6)));
    }

    [Fact]
    public void Settings_follow_a_demo_with_a_new_name()
    {
        var s = new AppSettings { Testing = new LastTest { File = @"C:\Demos\Pro\A-unverified.dem", Round = 3 }, Recording = new Json.Map { ["Demo"] = @"c:\demos\pro\a-unverified.dem", ["Fps"] = 60 } }; Assert.True(s.DemoMoved(@"C:\Demos\Pro\a-unverified.dem", @"C:\Demos\Pro\a.dem")); Assert.Equal((@"C:\Demos\Pro\a.dem", 3, @"C:\Demos\Pro\a.dem"), (s.Testing.File, s.Testing.Round, s.Recording.Text("Demo"))); Assert.False(s.DemoMoved(@"C:\x.dem", @"C:\y.dem"));
    }
}
