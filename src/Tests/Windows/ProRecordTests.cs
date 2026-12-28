using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Confirming the demos on this PC, with stand-ins for the services and for the program that reads demos. Nothing here uses the internet.</summary>
[Collection("Windows")]
public sealed class ProRecordTests : IDisposable
{
    readonly StandIns pc; readonly PretendPandaScore server = new(); readonly PandaScore panda; readonly Faceit faceit; readonly DemoLibrary library; readonly ProDemos demos; readonly OwnTools tools = new() { Demos = true }; readonly DateTime day = new(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc); static readonly ProKeys Keys = new("good", "good");
    ProRecords records; readonly List<(string From, string To)> renamed = new();

    public ProRecordTests()
    {
        pc = new(web: "https://www.hltv.org"); Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Directory.CreateDirectory(pc.At.ProDemos); panda = new(server.Address); faceit = new(server.Address); library = new(pc.At); demos = new(pc.At); records = New();
        server.Answers["/csgo/matches/past?range[scheduled_at]=2026-12-1"] = Matches(ProTests.Match(9, ProTests.Furia, ProTests.Navi, "2026-12-13T09:00:00Z", "finished", 2, 1, 1), ProTests.Match(8, ProTests.Navi, ProTests.Vitality, "2026-12-12T09:00:00Z", "finished", 0, 2, 2));
    }
    ProRecords New() { var r = new ProRecords(pc.At, library, demos, panda, faceit); r.Renamed += (from, to) => renamed.Add((from, to)); return r; }
    public void Dispose() { panda.Dispose(); faceit.Dispose(); server.Dispose(); pc.Dispose(); }

    static string Matches(params string[] all) => $"[{string.Join(",", all)}]";

    /// <summary>A demo, and what the stand-in finds in it.</summary>
    internal static string Demo(string folder, string name, string a, string b, int scoreA = 13, int scoreB = 9, DateTime? written = null, string text = "demo")
    {
        string file = Path.Combine(folder, name); File.WriteAllText(file, text); if (written is DateTime t) File.SetLastWriteTimeUtc(file, t);
        File.WriteAllText(Path.ChangeExtension(file, ".json"), $"{{\"game\":\"CS2\",\"mapName\":\"de_mirage\",\"tickrate\":64,\"tickCount\":0,\"type\":\"GOTV\",\"clientName\":\"\",\"teamA\":{{\"name\":\"{a}\",\"score\":{scoreA}}},\"teamB\":{{\"name\":\"{b}\",\"score\":{scoreB}}},\"players\":{{{string.Join(",", Enumerable.Range(1, 10).Select(i => $"\"{i}\":{{\"name\":\"p{i}\",\"userId\":{i}}}"))}}},\"rounds\":[{{\"number\":3,\"freezeTimeEndTick\":30000,\"endTick\":36400,\"teamASide\":2,\"teamAEconomyType\":\"full\",\"teamBEconomyType\":\"full\"}}],\"kills\":null,\"shots\":null}}"); return file;
    }
    string Demo(string name, string a = "FURIA", string b = "NAVI", int scoreA = 13, int scoreB = 9, DateTime? written = null, string text = "demo") => Demo(pc.At.ProDemos, name, a, b, scoreA, scoreB, written ?? DateTime.UtcNow, text);
    Task Check(ProKeys? keys = null, bool all = true, string? only = null) => records.CheckAll(keys ?? Keys, tools, all, CancellationToken.None, only);
    ProRecord Of(string name) => records.Of(new FileInfo(Path.Combine(pc.At.ProDemos, name)));

    /// <summary>This is how the demos of the older versions look: nothing is known about them but their name.</summary>
    [Fact]
    public async Task An_old_unverified_demo_corrects_itself()
    {
        const string Old = "2026-12-13-furia-vs-natus-vincere-m1-mirage-unverified.dem", New = "2026-12-13-furia-vs-natus-vincere-m1-mirage-2.dem"; string file = Demo(Old, text: "the demo"); string other = Path.Combine(pc.At.ProDemos, "2026-12-13-furia-vs-natus-vincere-m1-mirage.dem"); File.WriteAllText(other, "another one"); library.Read(file, tools, CancellationToken.None); ProRecord before = Of(Old); Assert.Equal((MatchState.NotConfirmed, "", "It was not checked yet."), (before.State, before.Title, before.Reason));
        await Check(only: file); ProRecord r = Of(New); Assert.True(r.State == MatchState.Confirmed, Of(Old).Reason); Assert.Equal(("PandaScore", "FURIA vs NAVI, Mirage, 13:9", day, (DateTime?)null), (r.Source, r.Title, r.Played, r.NextCheck)); Assert.StartsWith("PandaScore has this match on 13 Dec 2026", r.Reason);
        Assert.False(File.Exists(file)); Assert.Equal("the demo", File.ReadAllText(Path.Combine(pc.At.ProDemos, New))); Assert.Equal("another one", File.ReadAllText(other)); Assert.Equal((file, Path.Combine(pc.At.ProDemos, New)), Assert.Single(renamed)); Assert.NotNull(library.Known(Path.Combine(pc.At.ProDemos, New))); // it is not read again
        Assert.Equal(Path.Combine(pc.At.ProDemos, New), records.Follow(file)); Assert.Equal(Path.Combine(pc.At.ProDemos, New), records.Follow(Old)); Assert.Null(records.Follow(@"C:\elsewhere\" + Old)); foreach (string odd in new[] { "", "a|b?.dem", @"C:\", "x" }) Assert.Null(records.Follow(odd)); Assert.Equal(New, records.NameNow(Old)); Assert.Null(records.NameNow(New)); records = this.New(); Assert.Equal(MatchState.Confirmed, Of(New).State); int asked = server.Asked.Count; await Check(only: Path.Combine(pc.At.ProDemos, New)); Assert.Equal(asked, server.Asked.Count);
        // the same download again is the demo that is there, and no second one
        string again = pc.Folder.Write(@"downloads\furia.dem", "the demo"); Assert.Equal(Path.Combine(pc.At.ProDemos, New), Assert.Single(demos.ImportAs(again, _ => Old, CancellationToken.None)));
    }

    [Fact]
    public async Task Without_a_key_nobody_is_asked_and_the_reason_says_what_is_missing()
    {
        string file = Demo("2026-12-13-furia-vs-navi-unverified.dem"); Demo("2026-12-13-faceit-0f0e0d0c.dem", "team_a", "team_b"); await Check(ProKeys.None); Assert.Empty(server.Asked); ProRecord r = Of("2026-12-13-furia-vs-navi-unverified.dem"); Assert.Equal((MatchState.NotConfirmed, "PandaScore", (DateTime?)null, "FURIA vs NAVI, Mirage, 13:9"), (r.State, r.Needs, r.NextCheck, r.Title)); Assert.Contains("press Key at the top", r.Reason); Assert.Contains("Choose FACEIT at the top", Of("2026-12-13-faceit-0f0e0d0c.dem").Reason); Assert.Null(records.Next);
        await Check(new ProKeys("", "", true)); Assert.Contains("turned off in the settings", Of("2026-12-13-furia-vs-navi-unverified.dem").Reason); Assert.Empty(server.Asked); Assert.True(File.Exists(file)); await Check(); Assert.Equal(MatchState.Confirmed, Of("2026-12-13-furia-vs-navi.dem").State); // a new key
    }

    [Fact]
    public async Task A_fake_with_the_name_of_a_real_match_stays_not_confirmed()
    {
        Demo("2026-12-13-furia-vs-natus-vincere-unverified.dem", "Mix A", "Mix B"); Demo("final-unverified.dem", "", ""); await Check(); Assert.Empty(server.Asked); Assert.Empty(renamed); Assert.Contains("but in the demo are Mix A and Mix B", Of("2026-12-13-furia-vs-natus-vincere-unverified.dem").Reason); Assert.Contains("does not say which teams", Of("final-unverified.dem").Reason);
        Demo("2026-12-13-final-unverified.dem", "FURIA", "MOUZ"); await Check(); ProRecord r = Of("2026-12-13-final-unverified.dem"); Assert.Equal(MatchState.NotConfirmed, r.State); Assert.StartsWith("PandaScore has no match of FURIA and MOUZ", r.Reason); Assert.InRange((r.NextCheck!.Value - r.LastCheck!.Value).TotalHours, 0.99, 1.01);
    }

    [Fact]
    public async Task Without_the_internet_it_is_tried_again_later()
    {
        using var nobody = new PandaScore("http://127.0.0.1:9"); records = new ProRecords(pc.At, library, demos, nobody, faceit); Demo("2026-12-13-furia-vs-navi-unverified.dem"); await Check(); ProRecord r = Of("2026-12-13-furia-vs-navi-unverified.dem"); Assert.StartsWith("PandaScore cannot be reached", r.Reason); Assert.Equal(1, r.Tries); Assert.NotNull(records.Next);
        await Check(all: false); Assert.Equal(r.LastCheck, Of(r.File).LastCheck); await Check(); Assert.Equal((1, r.NextCheck), (Of(r.File).Tries, Of(r.File).NextCheck)); // not due yet, and asking in between moves nothing
        records = New(); await Check(new ProKeys("busy", "")); Assert.Contains("too often", Of(r.File).Reason); int asked = server.Asked.Count; Demo("2026-12-14-furia-vs-navi-2.dem"); await Check(new ProKeys("busy", "")); Assert.Equal(asked + 1, server.Asked.Count); // one refusal is enough for a round
    }

    [Fact]
    public async Task An_open_demo_is_renamed_later()
    {
        string file = Demo("2026-12-13-furia-vs-navi-unverified.dem"); library.Read(file, tools, CancellationToken.None); using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) { await Check(); Assert.Equal(MatchState.Confirmed, Of("2026-12-13-furia-vs-navi-unverified.dem").State); Assert.Empty(renamed); Assert.InRange(records.Next!.Value, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(6)); }
        await Check(all: false); Assert.Single(renamed); Assert.Equal(MatchState.Confirmed, Of("2026-12-13-furia-vs-navi.dem").State); Assert.Null(records.Next);
    }

    /// <summary>A demo that was copied today can be of any day. It counts when the two teams have met only once.</summary>
    [Fact]
    public async Task The_date_of_a_file_does_not_have_to_be_right()
    {
        server.Answers["/csgo/teams?search[name]=furia"] = $"[{ProTests.Furia}]"; string one = ProTests.Match(9, ProTests.Furia, ProTests.Navi, "2026-12-13T09:00:00Z", "finished", 2, 1, 1), other = ProTests.Match(4, ProTests.Furia, ProTests.Navi, "2026-03-13T09:00:00Z", "finished", 2, 0, 1); server.Answers["filter[opponent_id]=1&"] = Matches(one, other);
        string file = Demo("furia-vs-navi-unverified.dem", written: new DateTime(2027, 5, 1)); await Check(); Assert.Contains("has 2 matches", Of("furia-vs-navi-unverified.dem").Reason); server.Answers["filter[opponent_id]=1&"] = Matches(one); panda.Forget(); await Check(); ProRecord r = Of("furia-vs-navi.dem"); Assert.Equal(MatchState.Confirmed, r.State); Assert.Contains("only one of these two teams", r.Reason); Assert.Equal(day, r.Played);
        server.Answers.Remove("/csgo/teams?search[name]=furia"); Demo("a.dem", "FURIA", "Nobody", written: new DateTime(2027, 5, 1)); panda.Forget(); await Check(); Assert.Contains("knows neither FURIA nor Nobody", Of("a.dem").Reason);
    }

    [Fact]
    public async Task The_match_that_was_chosen_in_the_app_is_the_one()
    {
        string file = Demo("x-unverified.dem", scoreA: 4, scoreB: 6, written: new DateTime(2027, 5, 1)); records.Came(new[] { file }, new ProOrigin { Download = "x.rar", Match = new ProMatch { Id = 9, Begin = day } }); await Check(all: false); ProRecord r = Of("x.dem"); Assert.Equal((MatchState.Confirmed, PlayedFrom.Match), (r.State, r.PlayedFrom)); Assert.Contains("only a part of the map", r.Reason);
    }

    [Fact]
    public async Task FACEIT_is_asked_with_the_number_of_the_match()
    {
        const string Id = "1-0f0e0d0c-1111-2222-3333-444455556666"; string Team(string name, int from) => $"{{\"name\":\"{name}\",\"roster\":[{string.Join(",", Enumerable.Range(from, 5).Select(i => $"{{\"game_player_id\":\"{i}\"}}"))}]}}";
        server.Answers["/data/v4/matches/" + Id] = $"{{\"match_id\":\"{Id}\",\"faceit_url\":\"https://www.faceit.com/{{lang}}/cs2/room/{Id}\",\"status\":\"FINISHED\",\"finished_at\":1798200000,\"teams\":{{\"faction1\":{Team("team_a", 1)},\"faction2\":{Team("team_b", 6)}}},\"results\":{{\"score\":{{\"faction1\":1,\"faction2\":0}}}},\"detailed_results\":[{{\"factions\":{{\"faction1\":{{\"score\":13}},\"faction2\":{{\"score\":9}}}}}}],\"voting\":{{\"map\":{{\"pick\":[\"de_mirage\"]}}}}}}";
        string file = Demo("2026-12-25-faceit-0f0e0d0c.dem", "team_a", "team_b"); await Check(); Assert.Contains("number of its match is not in its name", Of("2026-12-25-faceit-0f0e0d0c.dem").Reason); Assert.Empty(server.Asked); records.Came(new[] { file }, new ProOrigin { Download = Id + "-1-1.dem.zst" });
        await Check(all: false); ProRecord r = Of("2026-12-25-faceit-0f0e0d0c.dem"); Assert.True(r.State == MatchState.Confirmed, r.Reason); Assert.Equal(("FACEIT", $"https://www.faceit.com/en/cs2/room/{Id}"), (r.Source, r.Page)); Assert.Contains(Id, Assert.Single(server.Asked));
    }

    [Fact]
    public async Task The_page_of_HLTV_confirms_without_a_key()
    {
        const string Page = "https://www.hltv.org/matches/2399991/furia-vs-natus-vincere-pgl-major-singapore-2026", Title = "FURIA vs. Natus Vincere at PGL Major Singapore 2026 | HLTV.org"; string good = Demo("furia-vs-natus-vincere-unverified.dem"), fake = Demo("other.dem", "Mix A", "Mix B"), unseen = Demo("unseen.dem");
        records.Came(new[] { good, fake }, new ProOrigin { Page = Page, PageTitle = Title }); records.Came(new[] { unseen }, new ProOrigin { Page = Page }); await Check(ProKeys.None); Assert.Empty(server.Asked); ProRecord r = Of("furia-vs-natus-vincere.dem"); Assert.Equal((MatchState.Confirmed, "HLTV", Page), (r.State, r.Source, r.Page)); Assert.Contains("only the teams were compared", r.Reason);
        Assert.Contains("The page of HLTV is about FURIA vs Natus Vincere here, but in the demo are Mix A and Mix B", Of("other.dem").Reason); Assert.Equal(MatchState.NotConfirmed, Of("unseen.dem").State); // its page was opened in another browser, so the app did not see it
    }

    [Fact]
    public async Task Nothing_is_checked_beside_a_test()
    {
        Demo("2026-12-13-furia-vs-navi-unverified.dem"); using var done = new ManualResetEvent(false); using var there = new ManualResetEvent(false); var test = new Thread(() => { using TestMark? m = TestMark.Take(1); there.Set(); done.WaitOne(); }); test.Start(); there.WaitOne();
        try { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Check()); } finally { done.Set(); test.Join(); } Assert.Empty(server.Asked); Assert.Equal(MatchState.NotConfirmed, Of("2026-12-13-furia-vs-navi-unverified.dem").State); using var stop = new CancellationTokenSource(); stop.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => records.CheckAll(Keys, tools, true, stop.Token)); await Check(); Assert.Single(renamed);
    }

    [Fact]
    public async Task A_demo_keeps_its_record_when_the_user_gives_it_another_name_and_a_new_file_gets_a_new_one()
    {
        string file = Demo("2026-12-13-furia-vs-mouz.dem"); await Check(); Assert.Contains("says furia vs mouz", Of("2026-12-13-furia-vs-mouz.dem").Reason); string right = Path.Combine(pc.At.ProDemos, "2026-12-13-furia-vs-navi.dem"); File.Move(file, right); File.Copy(Path.ChangeExtension(file, ".json"), Path.ChangeExtension(right, ".json")); await Check(all: false); Assert.Equal(MatchState.Confirmed, Of("2026-12-13-furia-vs-navi.dem").State); Assert.Equal(right, records.Follow(file));
        Demo("2026-12-13-furia-vs-navi.dem", "Mix A", "Mix B", text: "something else"); Assert.Equal(MatchState.NotConfirmed, Of("2026-12-13-furia-vs-navi.dem").State); await Check(all: false); Assert.Contains("Mix A and Mix B", Of("2026-12-13-furia-vs-navi.dem").Reason);
    }
}
