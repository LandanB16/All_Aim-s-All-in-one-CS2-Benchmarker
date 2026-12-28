using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public enum MatchState { Checking, Confirmed, NotConfirmed }

/// <summary>How it is known when a demo was played, the surest last. A CS2 demo has no date inside.</summary>
public enum PlayedFrom { Nothing, File, Name, Match }

public enum SourceState { Planned, Running, Finished, Canceled, Postponed }

/// <summary>A map of a match with its rounds.</summary>
public sealed record SourceMap(string Map, int ScoreA, int ScoreB);

/// <summary>What a source says about a match.</summary>
public sealed record SourceMatch
{
    public string Id { get; init; } = "";
    public string TeamA { get; init; } = "";
    public string TeamB { get; init; } = "";
    /// <summary>Won maps. In a match with one map it can be the rounds.</summary>
    public int ScoreA { get; init; }
    public int ScoreB { get; init; }
    public int BestOf { get; init; }
    public bool ScoreKnown { get; init; } = true;
    /// <summary>In UTC.</summary>
    public DateTime? Begin { get; init; }
    public SourceState State { get; init; }
    public bool Forfeit { get; init; }
    /// <summary>It was found by its number or its page and not by its time, so the time says nothing more.</summary>
    public bool Exact { get; init; }
    /// <summary>The single maps, when the source has them.</summary>
    public IReadOnlyList<SourceMap> Maps { get; init; } = Array.Empty<SourceMap>();
    /// <summary>The Steam IDs of the players, when the source has them.</summary>
    public IReadOnlyCollection<string> Players { get; init; } = Array.Empty<string>();
    public string Page { get; init; } = "";

    public string Teams => $"{TeamA} vs {TeamB}";

    public static SourceMatch Of(ProMatch m) => new()
    {
        Id = m.Id.ToString(Numbers.Invariant), TeamA = m.A?.Name ?? "", TeamB = m.B?.Name ?? "", ScoreA = m.ScoreA, ScoreB = m.ScoreB, BestOf = m.BestOf, Begin = m.Begin, Forfeit = m.Forfeit,
        State = m.Finished ? SourceState.Finished : m.Running ? SourceState.Running : m.Status == "canceled" ? SourceState.Canceled : m.Status == "postponed" ? SourceState.Postponed : SourceState.Planned
    };
}

/// <summary>What is in a demo, and when it was played.</summary>
public sealed record DemoFacts
{
    /// <summary>The names that the server gave the teams. Empty when it gave none.</summary>
    public string TeamA { get; init; } = "";
    public string TeamB { get; init; } = "";
    public string Map { get; init; } = "";
    /// <summary>The rounds that are in this demo. When a map is in two demos, each has only its own ones.</summary>
    public int ScoreA { get; init; }
    public int ScoreB { get; init; }
    /// <summary>The Steam IDs of who played.</summary>
    public IReadOnlyCollection<string> Players { get; init; } = Array.Empty<string>();
    /// <summary>The name of the file. It can only speak against the demo, never for it.</summary>
    public string File { get; init; } = "";
    /// <summary>In UTC.</summary>
    public DateTime? When { get; init; }
    public PlayedFrom From { get; init; }

    public bool Named => TeamA.Length > 0 && TeamB.Length > 0;
    /// <summary>The number of the map in its match, or 0.</summary>
    public int MapNumber => Number(@"(?:^|-)(?:m|map-?)(\d)(?:-|$)");
    /// <summary>The server was started again during the map, so there is more than one demo of it. 0 when there is only one.</summary>
    public int Part => Number(@"-p(\d)(?:-|$)");
    int Number(string pattern) => Regex.Match(ProFiles.Plain(Regex.Replace(File, @"\.dem$", "", RegexOptions.IgnoreCase)), pattern) is { Success: true } m ? m.Groups[1].Value[0] - '0' : 0;
    /// <summary>The demo has the map to its end, so its winner is known.</summary>
    public bool Whole => Part == 0 && IsWhole(ScoreA, ScoreB);

    /// <summary>13 rounds win, with at most 11 for the others. After 12 : 12 there are 6 more rounds at a time, and 4 of them win.</summary>
    public static bool IsWhole(int a, int b)
    {
        int high = Math.Max(a, b), low = Math.Min(a, b); return high == 13 ? low <= 11 : high >= 16 && (high - 13) % 3 == 0 && low >= high - 4 && low <= high - 2;
    }

    public string Title => TitleOf(TeamA, TeamB, Map, ScoreA, ScoreB) + (Part > 0 && Map.Length > 0 ? $", part {Part}" : "");
    internal static string TitleOf(string a, string b, string map, int scoreA, int scoreB) => map.Length == 0 ? "" : $"{(a.Length > 0 && b.Length > 0 ? $"{a} vs {b}, " : "")}{DemoMatch.MapName(map)}, {scoreA}:{scoreB}";

    /// <param name="begin">When the match was that the user chose in the app.</param>
    /// <param name="written">The time of the file.</param>
    public static DemoFacts Of(DemoMatch m, string file, DateTime? begin, DateTime written)
    {
        DateTime? named = Regex.Match(file, @"^\d{4}-\d\d-\d\d(?=[^\d]|$)") is { Success: true } day && DateTime.TryParseExact(day.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime d) ? d : null;
        return new() { TeamA = m.TeamA, TeamB = m.TeamB, Map = m.Map, ScoreA = m.ScoreA, ScoreB = m.ScoreB, Players = m.Players.Keys.Where(m.Plays).ToList(), File = file, When = begin ?? named ?? written, From = begin != null ? PlayedFrom.Match : named != null ? PlayedFrom.Name : PlayedFrom.File };
    }
}

/// <summary>Whether a demo is a real match, and why.</summary>
/// <param name="Match">The match that confirms it, or null.</param>
public readonly record struct Judgement(MatchState State, string Reason, SourceMatch? Match = null);

/// <summary>
/// Decides whether a demo is a real match: a source has to have exactly one finished match of the two teams that are in the demo, at that time, in which the map and its
/// score are possible. The name of a file never confirms anything.
/// </summary>
public static class ProMatchCheck
{
    // ---------- the names of teams ----------

    /// <summary>Other teams of the same club. They are never the club itself.</summary>
    static readonly HashSet<string> Sides = new() { "academy", "junior", "juniors", "jr", "nxt", "next", "youth", "young", "prospects", "talent", "talents", "female", "fe", "women", "woman", "w", "ladies", "girls", "javelins", "valkyries", "red", "black", "blue", "white", "ares", "seed", "equipa", "u21", "u19", "ii", "2", "b" };
    /// <summary>Those of them that are not also a word in the name of an event, such as "Red".</summary>
    static readonly HashSet<string> ClearSides = new() { "academy", "junior", "juniors", "nxt", "youth", "prospects", "female", "fe", "women", "ladies", "javelins", "valkyries" };
    static readonly HashSet<string> Before = new() { "team", "the" }, After = new() { "team", "esports", "esport", "gaming", "clan" };
    /// <summary>Short names that a server or a source writes instead of the whole one.</summary>
    static readonly Dictionary<string, string> Short = new()
    {
        ["navi"] = "natus-vincere", ["na-vi"] = "natus-vincere", ["mousesports"] = "mouz", ["nip"] = "ninjas-in-pyjamas", ["vp"] = "virtus-pro", ["virtuspro"] = "virtus-pro", ["c9"] = "cloud9", ["cloud-9"] = "cloud9", ["eg"] = "evil-geniuses", ["col"] = "complexity", ["gl"] = "gamerlegion", ["gamer-legion"] = "gamerlegion", ["tl"] = "liquid", ["ef"] = "eternal-fire", ["bb"] = "betboom", ["made-in-brazil"] = "mibr", ["vit"] = "vitality", ["fur"] = "furia", ["lvg"] = "lynn-vision", ["ra"] = "rare-atom"
    };

    /// <summary>The words of a name without what one source writes and another does not.</summary>
    static List<string> Words(string team)
    {
        List<string> all = ProFiles.Plain(team).Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries).ToList(), w = all.ToList();
        while (w.Count > 1 && Before.Contains(w[0])) w.RemoveAt(0); while (w.Count > 1 && After.Contains(w[w.Count - 1])) w.RemoveAt(w.Count - 1); if (w.Count == 2 && w[0] == "e" && w[1] == "sports") return all;
        // a short name is only one when nothing but the name of a side comes after it
        for (int n = Math.Min(3, w.Count); n > 0; n--) if (Short.TryGetValue(string.Join("-", w.Take(n)), out string? whole) && w.Skip(n).All(Sides.Contains)) return whole.Split('-').Concat(w.Skip(n)).ToList();
        return w;
    }

    /// <summary>Whether two names mean the same team. It is never enough that one is a part of the other: "NAVI Junior" is not "Natus Vincere".</summary>
    public static bool SameTeam(string a, string b)
    {
        if (a.Trim().Length == 0 || b.Trim().Length == 0) return false; if (a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        string x = string.Concat(Words(a)), y = string.Concat(Words(b)); return x.Length > 0 && x == y;
    }

    /// <summary>A word to search a team with. Sources write the rest of a name in different ways, so the longest word is enough, and the answers are compared with the whole name.</summary>
    public static string SearchWord(string team) => Words(team).OrderByDescending(w => w.Length).FirstOrDefault() ?? "";

    /// <summary>One is another team of the club of the other one.</summary>
    static bool SameClub(string a, string b)
    {
        List<string> x = Words(a), y = Words(b); if (x.Count > y.Count) (x, y) = (y, x); return x.Count > 0 && y.Count > x.Count && x.SequenceEqual(y.Take(x.Count)) && y.Skip(x.Count).All(Sides.Contains);
    }

    /// <summary>What the name of the file says, when it names other teams than those in the demo. Null when it fits or names none.</summary>
    public static string? WrongName(DemoFacts d)
    {
        if (!d.Named) return null; string plain = Regex.Replace(ProFiles.Plain(ProFiles.WithoutMark(d.File)), "-dem$", ""); plain = Regex.Replace(plain, @"^\d{4}-\d\d-\d\d-", ""); int at = plain.IndexOf("-vs-", StringComparison.Ordinal); if (at <= 0) return null;
        string[] left = plain.Substring(0, at).Split('-'), right = Regex.Replace(plain.Substring(at + 4), @"-(?:m\d|map-?\d|bo\d|p\d)(?:-.*)?$", "").Split('-');
        bool Is(string[] words, int next, string[] side, string team)
        {
            if (next < side.Length && ClearSides.Contains(side[next])) return false; if (SameTeam(string.Join("-", words), team)) return true; if (words.Length != 1 || words[0].Length is < 2 or > 4) return false; // such as "vit" or "nv"
            List<string> of = Words(team); return string.Concat(of).StartsWith(words[0], StringComparison.Ordinal) || of.Count > 1 && string.Concat(of.Select(w => w[0])) == words[0];
        }
        // the name of an event can be before the first team and after the second one
        bool First(string team) => Enumerable.Range(0, left.Length).Any(i => Is(left.Skip(i).ToArray(), left.Length, Array.Empty<string>(), team)); bool Second(string team) => Enumerable.Range(1, right.Length).Any(n => Is(right.Take(n).ToArray(), n, right, team));
        if (First(d.TeamA) && Second(d.TeamB) || First(d.TeamB) && Second(d.TeamA)) return null; return $"The name of the file says {string.Join(" ", left)} vs {string.Join(" ", right)}, but in the demo are {d.TeamA} and {d.TeamB}.";
    }

    // ---------- the time ----------

    /// <summary>When a demo that is not confirmed is asked about again.</summary>
    /// <param name="tries">How often it was asked about, with this time.</param>
    public static DateTime NextTime(int tries, DateTime now) => now.AddHours(tries <= 1 ? 1 : tries == 2 ? 6 : 24);

    /// <summary>When the match can have begun, or null when it can be any time. A file is written during the match or later, and the day in a name can be that of another time zone.</summary>
    public static (DateTime From, DateTime To)? Window(DemoFacts d) => d.When is not DateTime t ? null : d.From switch { PlayedFrom.Match => (t.AddDays(-1), t.AddDays(1)), PlayedFrom.Name => (t.Date.AddDays(-1), t.Date.AddDays(2)), PlayedFrom.File => (t.AddDays(-3), t.AddDays(1)), _ => null };

    static string Day(DateTime? t) => t is DateTime d ? d.ToString("d MMM yyyy", Numbers.Invariant) : "an unknown day";

    // ---------- the decision ----------

    public static Judgement Judge(DemoFacts demo, IReadOnlyList<SourceMatch> found, string source)
    {
        static Judgement No(string why) => new(MatchState.NotConfirmed, why); bool byPlayers = found.Count > 0 && found.All(m => m.Exact && m.Players.Count > 0);
        if (!demo.Named && !byPlayers) return No("The demo does not say which teams played. Anybody can give a file the name of a match."); if (WrongName(demo) is string wrong) return No(wrong);
        var window = Window(demo); List<SourceMatch> near = found.Where(m => m.Exact || window is not var (from, to) || m.Begin is DateTime t && t >= from && t <= to).ToList();
        // players say more than the names of the teams, which are sometimes written in another way
        List<SourceMatch> same = near.Where(m => Same(m, demo) || m.Exact && (!demo.Named || m.Players.Count > 0)).ToList(); string time = window == null ? "" : $" around {Day(demo.When)}", teams = $"{demo.TeamA} and {demo.TeamB}";
        if (same.Count == 0)
        {
            if (near.FirstOrDefault(m => m.Exact) is SourceMatch other) return No($"{source} is about {other.Teams} here, but in the demo are {teams}.");
            string club = near.Select(m => Mixed(m, demo)).FirstOrDefault(t => t.Length > 0) ?? ""; return No($"{source} has no match of {teams}{time}.{(club.Length > 0 ? $" {club}" : "")}{(demo.From == PlayedFrom.File && window != null ? " That day is only the date of the file, which can be wrong." : "")}");
        }
        var checkedOnes = same.Select(m => (Match: m, Why: Against(demo, m))).ToList(); List<SourceMatch> fit = checkedOnes.Where(c => c.Why == null).Select(c => c.Match).ToList();
        if (fit.Count > 1) return No($"{source} has {fit.Count} matches of {teams}{time} that fit. {(window == null || demo.From == PlayedFrom.File ? $"Without the day it is not clear which one this is. Put it before the name of the file, such as {Day2(fit)}." : "It is not clear which one this is.")}");
        if (fit.Count == 0) return No($"{source} {checkedOnes.OrderBy(c => demo.When is DateTime t && c.Match.Begin is DateTime b ? Math.Abs((b - t).TotalHours) : 0).First().Why}");
        SourceMatch hit = fit[0]; string score = hit.ScoreKnown ? $", {hit.ScoreA} : {hit.ScoreB}" : "", why = hit.Begin == null ? $"{source} has this match: {hit.Teams}{score}." : $"{source} has this match on {Day(hit.Begin)}: {hit.Teams}{score}.";
        why += hit.Players.Count > 0 && demo.Whole && hit.Maps.Count > 0 ? " Its players, the map and its score are those in the demo." : hit.Maps.Count > 0 ? " The map is one of the match." : hit.ScoreKnown ? $" The teams are those in the demo, and the map is possible in this score. {source} does not list the maps themselves." : " It does not say more here, so only the teams were compared.";
        if (demo.Part > 0 || !demo.Whole) why += " The demo has only a part of the map."; if (!hit.Exact && window == null) why += " It is the only one of these two teams that fits, because the date of the file says nothing."; else if (!hit.Exact && demo.From == PlayedFrom.File) why += " The day comes from only the date of the file.";
        return new(MatchState.Confirmed, why, hit);
    }

    static string Day2(List<SourceMatch> fit) => (fit.OrderByDescending(m => m.Begin).First().Begin ?? DateTime.UtcNow).ToString("yyyy-MM-dd", Numbers.Invariant);

    static bool Same(SourceMatch m, DemoFacts d) => SameTeam(m.TeamA, d.TeamA) && SameTeam(m.TeamB, d.TeamB) || SameTeam(m.TeamA, d.TeamB) && SameTeam(m.TeamB, d.TeamA);

    /// <summary>Says which team only looks the same, such as "MOUZ NXT" and "MOUZ".</summary>
    static string Mixed(SourceMatch m, DemoFacts d)
    {
        foreach ((string a, string b) in new[] { (d.TeamA, d.TeamB), (d.TeamB, d.TeamA) })
        {
            bool sameA = SameTeam(m.TeamA, a), sameB = SameTeam(m.TeamB, b), clubA = SameClub(m.TeamA, a), clubB = SameClub(m.TeamB, b); if (!(sameA || clubA) || !(sameB || clubB)) continue;
            return clubA ? $"{m.Teams} is there, but {m.TeamA} is another team than {a}." : clubB ? $"{m.Teams} is there, but {m.TeamB} is another team than {b}." : "";
        }
        return "";
    }

    /// <summary>What speaks against this match of the same teams, as the end of a sentence that begins with the source. Null when it can be this one.</summary>
    static string? Against(DemoFacts d, SourceMatch m)
    {
        string on = m.Begin == null ? "" : $" on {Day(m.Begin)}"; if (m.Forfeit) return $"lists {m.Teams}{on} as a forfeit, so it was not played.";
        if (m.State != SourceState.Finished) return $"lists {m.Teams}{on} as {m.State switch { SourceState.Running => "still running", SourceState.Canceled => "canceled", SourceState.Postponed => "postponed", _ => "not begun" }}.";
        if (m.Players.Count > 0 && m.Players.Count(d.Players.Contains) < Math.Max(1, m.Players.Count * 4 / 5)) return $"has other players in {m.Teams}{on} than the demo."; // one or two can have been replaced
        // the first team of the source is not always the first one of the demo
        bool? turned = SameTeam(m.TeamA, d.TeamA) && SameTeam(m.TeamB, d.TeamB) ? false : SameTeam(m.TeamA, d.TeamB) && SameTeam(m.TeamB, d.TeamA) ? true : null; (int a, int b) = turned == true ? (d.ScoreB, d.ScoreA) : (d.ScoreA, d.ScoreB);
        bool Fits(int x, int y) => Score(x, y, a, b) || turned == null && Score(x, y, b, a); bool Score(int x, int y, int p, int q) => d.Whole ? (x, y) == (p, q) : p <= x && q <= y;
        if (m.Maps.Count > 0)
        {
            List<SourceMap> maps = m.Maps.Where(p => p.Map.Length == 0 || p.Map.Equals(d.Map, StringComparison.OrdinalIgnoreCase)).ToList(); if (maps.Count == 0) return $"has {m.Teams}{on}, but {DemoMatch.MapName(d.Map)} is not one of its maps.";
            return maps.Any(p => p.ScoreA + p.ScoreB == 0 || Fits(p.ScoreA, p.ScoreB)) ? null : $"has {m.Teams}{on}, but this map is {a} : {b} in the demo and {maps[0].ScoreA} : {maps[0].ScoreB} there.";
        }
        if (!m.ScoreKnown) return null;
        if (m.BestOf <= 1 && Math.Max(m.ScoreA, m.ScoreB) > 1) return Fits(m.ScoreA, m.ScoreB) ? null : $"has {m.Teams}{on}, but it is {a} : {b} in the demo and {m.ScoreA} : {m.ScoreB} there.";
        if (m.BestOf > 1 && d.MapNumber > m.ScoreA + m.ScoreB) return $"has {m.Teams}{on}. The file says that it is map {d.MapNumber}, but only {m.ScoreA + m.ScoreB} {(m.ScoreA + m.ScoreB == 1 ? "map was" : "maps were")} played.";
        if (d.Whole && turned != null && (a > b ? m.ScoreA : m.ScoreB) == 0) return $"has {m.Teams}{on}. In the demo {(a > b ? m.TeamA : m.TeamB)} won this map, but no map in the {m.ScoreA} : {m.ScoreB} of the match.";
        return null;
    }
}

/// <summary>The page of a match on HLTV that the user opened in the app, and from which a demo was downloaded. Only its address and its title are used. The app asks HLTV nothing.</summary>
public static class HltvPage
{
    /// <summary>What the page says, or null when it is no page of a match, or when its address and its title do not name the same two teams.</summary>
    /// <param name="site">The address of HLTV.</param>
    public static SourceMatch? Read(string address, string title, string site)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? u) || !Uri.TryCreate(site, UriKind.Absolute, out Uri? s) || u.Scheme != s.Scheme || u.Authority != s.Authority || Regex.Match(u.AbsolutePath, @"^/matches/(\d+)/([a-z0-9-]+)/?$", RegexOptions.IgnoreCase) is not { Success: true } page) return null;
        if (Regex.Match(title, @"^\s*(.+?) vs\.? (.+?) at .+$") is not { Success: true } t) return null; string a = t.Groups[1].Value.Trim(), b = t.Groups[2].Value.Trim(), plainA = ProFiles.Plain(a), plainB = ProFiles.Plain(b);
        if (plainA.Length == 0 || plainB.Length == 0 || !$"{page.Groups[2].Value.ToLowerInvariant()}-".StartsWith($"{plainA}-vs-{plainB}-", StringComparison.Ordinal)) return null;
        return new SourceMatch { Id = page.Groups[1].Value, TeamA = a, TeamB = b, ScoreKnown = false, State = SourceState.Finished, Exact = true, Page = address }; // there is a demo to download, so it was played
    }
}

/// <summary>Counts questions to a service, so that work in the background never uses up what it allows in an hour.</summary>
public sealed class HourLimit
{
    readonly int most; readonly Queue<DateTime> asked = new(); readonly object gate = new();
    public HourLimit(int most) => this.most = most;
    /// <summary>Whether one more question may be asked now. It counts then.</summary>
    public bool Take(DateTime now) { lock (gate) { while (asked.Count > 0 && now - asked.Peek() >= TimeSpan.FromHours(1)) asked.Dequeue(); if (asked.Count >= most) return false; asked.Enqueue(now); return true; } }
}
