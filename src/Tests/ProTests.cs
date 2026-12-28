using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>Professional matches: what PandaScore says about them, and which file belongs to which match. The answers here have the fields of its documentation, with made-up numbers.</summary>
public sealed class ProTests
{
    static string Team(int id, string name, string acronym = "") => $$"""{"id":{{id}},"name":"{{name}}","acronym":"{{acronym}}","slug":"x"}""";
    internal static readonly string Furia = Team(1, "FURIA", "FUR"), Navi = Team(2, "Natus Vincere", "NAVI"), Vitality = Team(3, "Team Vitality", "VIT");

    internal static string Stage(int id, int serie, string league, string full, string name, string begin, string end, string type = "offline") => $$"""
        {"id":{{id}},"name":"{{name}}","begin_at":"{{begin}}","end_at":{{(end.Length > 0 ? $"\"{end}\"" : "null")}},"type":"{{type}}","tier":"s","country":"SG","prizepool":"1250000 United States Dollar","league":{"name":"{{league}}"},"serie_id":{{serie}},
         "serie":{"id":{{serie}},"full_name":"{{full}}","begin_at":"{{begin}}","end_at":null},"teams":[{{Furia}},{{Navi}},{{Vitality}}],"expected_roster":[{"team":{{Furia}},"players":[{"name":"KSCERATO"},{"name":"yuurih"}]}]}
        """;

    internal static string Match(int id, string a, string b, string begin, string status, int scoreA, int scoreB, int winner, int of = 3, bool forfeit = false) => $$"""
        {"id":{{id}},"begin_at":"{{begin}}","status":"{{status}}","number_of_games":{{of}},"forfeit":{{(forfeit ? "true" : "false")}},"winner_id":{{(winner > 0 ? $"{winner}" : "null")}},"tournament":{"name":"Playoffs"},
         "opponents":[{{string.Join(",", new[] { a, b }.Where(t => t.Length > 0).Select(t => $$"""{"type":"Team","opponent":{{t}}}"""))}}],"results":[{"team_id":1,"score":{{scoreA}}},{"team_id":2,"score":{{scoreB}}}]}
        """;

    static Json.List List(params string[] items) => (Json.List)Json.Parse($"[{string.Join(",", items)}]")!;
    static DateTime Day(int month, int day) => new(2026, month, day, 12, 0, 0, DateTimeKind.Utc);
    static ProMatch Final => ProEvent.Matches(List(Match(9, Furia, Navi, "2026-12-13T09:00:00Z", "finished", 3, 1, 1, 5)))[0];

    [Fact]
    public void The_stages_of_an_event_are_one_event()
    {
        ProEvent e = Assert.Single(ProEvent.From(List(Stage(1, 7, "PGL", "Major Singapore 2026", "Stage 1", "2026-11-24T02:00:00Z", "2026-11-27T12:00:00Z"), Stage(2, 7, "PGL", "Major Singapore 2026", "Playoffs", "2026-12-10T02:00:00Z", "2026-12-13T14:00:00Z"))));
        Assert.Equal(("PGL Major Singapore 2026", "Singapore", "$1,250,000", true, true), (e.Name, e.Country, e.Prize, e.Lan, e.IsMajor)); Assert.Equal((ProTime.Upcoming, ProTime.Now, ProTime.Over), (e.When(Day(11, 1)), e.When(Day(12, 1)), e.When(Day(12, 20)))); // also on a day between two stages
        Assert.Equal(new[] { "FURIA", "Natus Vincere", "Team Vitality" }, e.Teams.Select(t => t.Name)); Assert.Equal(new[] { "KSCERATO", "yuurih" }, e.Teams[0].Players);
        Assert.False(ProEvent.From(List(Stage(1, 7, "PGL", "Major Singapore 2026: European qualifier", "x", "2026-11-24T02:00:00Z", "")))[0].IsMajor); Assert.False(ProEvent.From(List(Stage(1, 7, "ESL", "Major League", "x", "2026-11-24T02:00:00Z", "", "online")))[0].IsMajor); Assert.Empty(ProEvent.From(List("{\"id\":4}")));
    }

    [Theory]
    [InlineData("1250000 United States Dollar", "$1,250,000")] [InlineData("500000 Euro", "\u20AC500,000")] [InlineData("a car", "a car")] [InlineData("", "")]
    public void Prize_money_is_easy_to_read(string text, string shown) => Assert.Equal(shown, ProEvent.Money(text));

    [Fact]
    public void Matches_and_what_the_teams_did()
    {
        List<ProMatch> all = ProEvent.Matches(List(Match(1, Furia, Navi, "2026-12-13T09:00:00Z", "finished", 3, 1, 1, 5), Match(2, Navi, Furia, "2026-12-01T09:00:00Z", "finished", 9, 13, 2, 1), Match(3, Furia, "", "2026-12-28T09:00:00Z", "not_started", 0, 0, 0), Match(4, Furia, Navi, "2026-12-02T09:00:00Z", "finished", 1, 0, 1, 3, true), Match(5, Furia, Navi, "2026-12-27T09:00:00Z", "running", 1, 0, 0)));
        Assert.Equal(("FURIA vs Natus Vincere", "3 : 1", "Playoffs", 5, true), (all[0].Name, all[0].Score, all[0].Stage, all[0].BestOf, all[0].Played)); Assert.Equal((9, 13), (all[1].ScoreB, all[1].ScoreA)); // by the number of the team, not by the place
        Assert.Equal(("FURIA vs to be decided", "", false), (all[2].Name, all[2].Score, all[2].Played)); Assert.False(all[3].Played); Assert.True(all[4].Running);
        List<ProTeamRecord> r = new ProEvent { Teams = new[] { new ProTeam(3, "Team Vitality", "VIT", Array.Empty<string>()) } }.Records(all); Assert.Equal(new[] { ("FURIA", 2, 1, 4, 2), ("Natus Vincere", 1, 2, 2, 4), ("Team Vitality", 0, 0, 0, 0) }, r.Select(t => (t.Team.Name, t.Won, t.Lost, t.MapsWon, t.MapsLost))); // the 13 rounds of a single map are one map
    }

    [Fact]
    public void The_last_Major_is_known()
    {
        Assert.Equal(("PGL Major Singapore 2026", new DateTime(2026, 11, 24)), (ProMajor.Last(Day(12, 27)).Name, ProMajor.Last(Day(12, 27)).Begin)); Assert.Equal("IEM Cologne Major 2026", ProMajor.Last(Day(11, 1)).Name);
        ProEvent e = new() { Name = "Some Major 2028", Begin = new DateTime(2028, 5, 1, 0, 0, 0, DateTimeKind.Utc), Lan = true }; Assert.Equal("Some Major 2028", ProMajor.Last(new DateTime(2028, 6, 1), new[] { e }).Name); Assert.Equal("Perfect World Major Shanghai 2027", ProMajor.Last(new DateTime(2028, 4, 1), new[] { e }).Name);
    }

    [Fact]
    public void A_download_finds_its_match_and_gets_a_name_that_CS2_can_play()
    {
        ProMatch m = Final; Assert.True(ProFiles.Fits("PGL-Major-Singapore-2026-furia-vs-natus-vincere-bo5-AbC.rar", m)); Assert.True(ProFiles.Fits("navi-furia.zip", m)); Assert.False(ProFiles.Fits("furia-vs-vitality.rar", m)); Assert.False(ProFiles.Fits("furiano-natus-vincere.rar", m)); // a part of a word is another word
        Assert.Equal("2026-12-13-furia-vs-natus-vincere-m1-dust2.dem", ProFiles.Name("furia-vs-natus-vincere-m1-dust2.dem", m)); Assert.Equal("2026-12-13-furia-vs-natus-vincere-m3-ancient-p2.dem", ProFiles.Name("natus-vincere-vs-furia-m3-ancient-p2.dem", m)); Assert.Equal("2026-12-13-furia-vs-natus-vincere-final.dem", ProFiles.Name("final.dem", m));
        Assert.True(ProFiles.Belongs(ProFiles.Name("x-m1-nuke.dem", m), m)); Assert.False(ProFiles.Belongs("2026-12-12-furia-vs-natus-vincere-m1-nuke.dem", m)); Assert.Equal("grun-m1.dem", ProFiles.Name("Gr\u00FCn_M1.dem", null)); Assert.Equal("demo.dem", ProFiles.Name("\u4E2D.dem", null));
        ProMatch v = m with { A = new(3, "Team Vitality", "", Array.Empty<string>()), B = new(4, "G2 Esports", "G2", Array.Empty<string>()) }; Assert.True(ProFiles.Fits("vitality-vs-g2-bo3.rar", v)); Assert.Equal("2026-12-13-vitality-vs-g2-m1-nuke.dem", ProFiles.Name("vitality-vs-g2-m1-nuke.dem", v));
        string page = ProFiles.SearchPage(m, "PGL Major Singapore 2026"); Assert.StartsWith("https://duckduckgo.com/?q=site%3Ahltv.org%2Fmatches%20FURIA%20vs%20Natus%20Vincere", page); Assert.DoesNotContain("\"", ProFiles.SearchPage(m with { A = new(1, "a\"b & c", "", Array.Empty<string>()) }, ""));
    }

    [Fact]
    public void Kills_and_deaths_of_a_demo_are_counted()
    {
        DemoMatch m = DemoMatch.From((Json.Map)Json.Parse(File.ReadAllText(DemoTests.RealMatch))!); List<ProPlayer> all = ProPlayer.Of(m); Assert.Equal(10, all.Count); Assert.Equal(m.Rounds.Sum(r => r.Kills.Count), all.Sum(p => p.Kills)); Assert.Equal(m.Rounds.Sum(r => r.Deaths.Count), all.Sum(p => p.Deaths));
        Assert.Equal(all.Max(p => p.Kills), all[0].Kills); Assert.All(all, p => { Assert.InRange(p.Survived, 0, 100); Assert.True(p.Rounds <= m.Rounds.Count); }); Assert.Equal((2.0, 0.5, 75.0), (new ProPlayer("", "", 4, 2, 1).Ratio, new ProPlayer("", "", 4, 2, 1).PerRound, new ProPlayer("", "", 4, 2, 1).Survived)); Assert.Equal(3, new ProPlayer("", "", 4, 3, 0).Ratio);
    }

    [Fact]
    public void Answers_of_FACEIT_are_read()
    {
        Json.Map Read(string text) => (Json.Map)Json.Parse(text)!; const string Id = "1-0f0e0d0c-1111-2222-3333-444455556666"; string Page(string url) => FaceitMatch.From(Read($"{{\"match_id\":\"{Id}\",\"faceit_url\":\"{url}\"}}")).Page;
        FaceitPlayer p = Assert.Single(FaceitPlayer.Ranking(Read("{\"items\":[{\"player_id\":\"a\",\"nickname\":\"donk666\",\"position\":1,\"country\":\"ru\",\"faceit_elo\":4500,\"game_skill_level\":10}]}"), "EU")); Assert.Equal(new FaceitPlayer("a", "donk666", "EU", 1, "RU", 4500, 10), p); Assert.Equal(("Europe", "XY"), (FaceitPlayer.RegionName("EU"), FaceitPlayer.RegionName("xy")));
        Assert.Equal(new[] { "c", "a" }, FaceitMatch.FinishedIds(Read("{\"items\":[{\"match_id\":\"a\",\"status\":\"finished\",\"finished_at\":1},{\"match_id\":\"b\",\"status\":\"cancelled\",\"finished_at\":3},{\"match_id\":\"c\",\"status\":\"finished\",\"finished_at\":2}]}")));
        FaceitMatch m = FaceitMatch.From(Read($"{{\"match_id\":\"{Id}\",\"faceit_url\":\"https://www.faceit.com/{{lang}}/cs2/room/{Id}\",\"finished_at\":1798200000,\"demo_url\":[\"x\"],\"voting\":{{\"map\":{{\"pick\":[\"de_mirage\"]}}}}}}")); Assert.Equal(($"https://www.faceit.com/en/cs2/room/{Id}", true, "2026-12-25-faceit-donk666-mirage.dem"), (m.Page, m.HasDemo, m.FileName("donk666"))); Assert.Equal("2026-12-25-faceit-player-mirage.dem", m.FileName("\u4E2D"));
        Assert.True(m.Fits(Id + "-1-1.dem.zst")); Assert.False(m.Fits("other.dem.zst")); Assert.False(new FaceitMatch { Id = "" }.Fits("x.dem")); Assert.Equal(("", "", ""), (Page("https://evil.example/faceit.com"), Page("http://www.faceit.com/x"), Page("https://notfaceit.com/x"))); // only pages of FACEIT are opened
    }

    [Fact]
    public void Every_part_of_the_page_can_be_off()
    {
        var off = new ProChoice { Shown = false, Web = false, BlockAds = false, AnswerCookies = false, Tables = false }; Assert.Equal(off, AppSettings.Parse(new AppSettings { Pro = off }.ToText()).Pro); Assert.Equal(new ProChoice(), AppSettings.Parse("{}").Pro);
    }

    [Fact]
    public void The_demo_of_a_page_is_known_by_its_name()
    {
        Func<string, bool> hltv = ProFiles.OfPage("https://www.hltv.org/matches/2380000/furia-vs-natus-vincere-pgl-major-singapore-2026")!, faceit = ProFiles.OfPage("https://www.faceit.com/en/cs2/room/1-0f0e0d0c-1111-2222-3333-444455556666/scoreboard")!;
        Assert.True(hltv("PGL-Major-furia-vs-natus-vincere-bo5.rar")); Assert.False(hltv("furia-vs-vitality.rar")); Assert.True(faceit("1-0f0e0d0c-1111-2222-3333-444455556666-1-1.dem.zst")); Assert.False(faceit("other.dem.zst")); Assert.Null(ProFiles.OfPage("https://www.hltv.org/events"));
    }

    [Fact]
    public void The_key_is_kept_with_the_settings() => Assert.Equal("abcdef", AppSettings.Parse(new AppSettings { PandaScoreKey = "abc", FaceitKey = "def" }.ToText()) is var s ? s.PandaScoreKey + s.FaceitKey : "");
}
