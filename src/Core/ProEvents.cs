using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public sealed record ProTeam(long Id, string Name, string Short, IReadOnlyList<string> Players);

/// <summary>A match between two teams. One that is not decided yet can have a team missing.</summary>
public sealed record ProMatch
{
    public long Id { get; init; }
    public string Stage { get; init; } = "";
    /// <summary>In UTC. Null when it is not known yet.</summary>
    public DateTime? Begin { get; init; }
    public string Status { get; init; } = "";
    public int BestOf { get; init; }
    public ProTeam? A { get; init; }
    public ProTeam? B { get; init; }
    /// <summary>Won maps. In a match with one map it can be the rounds.</summary>
    public int ScoreA { get; init; }
    public int ScoreB { get; init; }
    public long Winner { get; init; }
    public bool Forfeit { get; init; }

    public bool Finished => Status == "finished";
    public bool Running => Status == "running";
    public bool Off => Status is "canceled" or "postponed";
    /// <summary>It was played, so there can be a demo of it.</summary>
    public bool Played => Finished && !Forfeit && A != null && B != null;
    public string Name => $"{A?.Name ?? "To be decided"} vs {B?.Name ?? "to be decided"}";
    public string Score => Finished || Running ? $"{ScoreA} : {ScoreB}" : "";
}

/// <summary>What a team did at an event.</summary>
public sealed record ProTeamRecord(ProTeam Team, int Won, int Lost, int MapsWon, int MapsLost);

public enum ProTime { Now, Upcoming, Over }

/// <summary>An event with all its stages.</summary>
public sealed record ProEvent
{
    public long Id { get; init; }
    public string Name { get; init; } = "";
    public DateTime? Begin { get; init; }
    public DateTime? End { get; init; }
    public string Country { get; init; } = "";
    public string Prize { get; init; } = "";
    /// <summary>At least one stage is played on site.</summary>
    public bool Lan { get; init; }
    public IReadOnlyList<ProTeam> Teams { get; init; } = Array.Empty<ProTeam>();

    /// <summary>An event is also running on the days between two of its stages.</summary>
    public ProTime When(DateTime now) => Begin == null || Begin > now ? ProTime.Upcoming : End != null && End < now ? ProTime.Over : ProTime.Now;

    /// <summary>Whether it is the Major itself, and not a qualifier for one.</summary>
    public bool IsMajor => Lan && Regex.IsMatch(Name, @"\bMajor\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(Name, @"qualifier|\bRMR\b|road to|\bMRQ\b", RegexOptions.IgnoreCase);

    static readonly Regex Purse = new(@"^\s*([\d,. ]+?)\s*(United States Dollars?|US Dollars?|Euros?)?\s*$", RegexOptions.IgnoreCase);

    /// <summary>One event for each series. Its stages come one by one from the source.</summary>
    public static List<ProEvent> From(Json.List stages) => stages.Maps.Where(t => t.Child("serie") != null).GroupBy(t => (long)(t.Number("serie_id") ?? t.Child("serie")!.Number("id") ?? 0)).Where(g => g.Key != 0).Select(g =>
    {
        Json.Map serie = g.First().Child("serie")!; string league = g.First().Child("league")?.Text("name") ?? "", title = serie.Text("full_name") is { Length: > 0 } full ? full : serie.Text("name") ?? "";
        List<DateTime> begins = g.Select(t => Time(t, "begin_at")).Append(Time(serie, "begin_at")).OfType<DateTime>().ToList(), ends = g.Select(t => Time(t, "end_at")).Append(Time(serie, "end_at")).OfType<DateTime>().ToList();
        var teams = new Dictionary<long, ProTeam>();
        foreach (Json.Map t in g)
        {
            foreach (Json.Map team in t.Items("teams").Maps) if (Team(team, null) is ProTeam p && !teams.ContainsKey(p.Id)) teams[p.Id] = p;
            foreach (Json.Map roster in t.Items("expected_roster").Maps) if (Team(roster.Child("team"), roster.Items("players")) is ProTeam p && (p.Players.Count > 0 || !teams.ContainsKey(p.Id))) teams[p.Id] = p;
        }
        return new ProEvent
        {
            Id = g.Key, Name = title.StartsWith(league, StringComparison.OrdinalIgnoreCase) ? title : $"{league} {title}".Trim(), Begin = begins.Count > 0 ? begins.Min() : null, End = ends.Count > 0 ? ends.Max() : null,
            Country = CountryName(g.Select(t => t.Text("country")).FirstOrDefault(c => c is { Length: > 0 }) ?? ""), Prize = Money(g.Select(t => t.Text("prizepool")).FirstOrDefault(p => p is { Length: > 0 }) ?? ""),
            Lan = g.Any(t => t.Text("type") is "offline" or "online/offline"), Teams = teams.Values.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList()
        };
    }).ToList();

    public static List<ProMatch> Matches(Json.List all) => all.Maps.Select(m =>
    {
        List<ProTeam?> teams = m.Items("opponents").Maps.Select(o => Team(o.Child("opponent"), null)).ToList(); ProTeam? a = teams.ElementAtOrDefault(0), b = teams.ElementAtOrDefault(1);
        int Score(ProTeam? of) => of == null ? 0 : (int)(m.Items("results").Maps.FirstOrDefault(r => r.Number("team_id") == of.Id)?.Number("score") ?? 0);
        return new ProMatch
        {
            Id = (long)(m.Number("id") ?? 0), Stage = m.Child("tournament")?.Text("name") ?? "", Begin = Time(m, "begin_at") ?? Time(m, "scheduled_at"), Status = m.Text("status") ?? "", BestOf = (int)(m.Number("number_of_games") ?? 0),
            A = a, B = b, ScoreA = Score(a), ScoreB = Score(b), Winner = (long)(m.Number("winner_id") ?? 0), Forfeit = m.Flag("forfeit") == true
        };
    }).ToList();

    /// <summary>The teams of an event, the most successful first. Matches that were never played count, because the event counts them too.</summary>
    public List<ProTeamRecord> Records(IReadOnlyCollection<ProMatch> matches)
    {
        var teams = Teams.ToDictionary(t => t.Id); foreach (ProTeam t in matches.SelectMany(m => new[] { m.A, m.B }).OfType<ProTeam>()) if (!teams.ContainsKey(t.Id)) teams[t.Id] = t;
        return teams.Values.Select(t =>
        {
            ProMatch[] own = matches.Where(m => m.Finished && m.Winner != 0 && (m.A?.Id == t.Id || m.B?.Id == t.Id)).ToArray(), maps = own.Where(m => m.BestOf > 1).ToArray(); // the score of a single map can be its rounds
            int Maps(bool mine) => maps.Sum(m => (m.A?.Id == t.Id) == mine ? m.ScoreA : m.ScoreB) + own.Count(m => m.BestOf <= 1 && (m.Winner == t.Id) == mine);
            return new ProTeamRecord(t, own.Count(m => m.Winner == t.Id), own.Count(m => m.Winner != t.Id), Maps(true), Maps(false));
        }).OrderByDescending(r => r.Won).ThenBy(r => r.Lost).ThenByDescending(r => r.MapsWon - r.MapsLost).ThenBy(r => r.Team.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static ProTeam? Team(Json.Map? m, Json.List? players) => m?.Number("id") is double id ? new ProTeam((long)id, m.Text("name") ?? "", m.Text("acronym") ?? "", players?.Maps.Select(p => p.Text("name") ?? "").Where(n => n.Length > 0).ToList() ?? new List<string>()) : null;

    static DateTime? Time(Json.Map m, string key) => DateTimeOffset.TryParse(m.Text(key), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset t) ? t.UtcDateTime : null;

    static string CountryName(string code) { if (code.Length == 0) return ""; try { return new RegionInfo(code).EnglishName; } catch (ArgumentException) { return code; } }

    /// <summary>Such as "$1,250,000" for "1250000 United States Dollar".</summary>
    public static string Money(string text)
    {
        Match m = Purse.Match(text); if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(",", "").Replace(" ", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double sum)) return text;
        string amount = Numbers.Show(sum, "#,0"); return m.Groups[2].Value.StartsWith("Euro", StringComparison.OrdinalIgnoreCase) ? $"\u20AC{amount}" : m.Groups[2].Length > 0 ? $"${amount}" : amount;
    }
}

/// <summary>The Majors of CS2. The last one that has begun is where the list of demos starts.</summary>
public sealed record ProMajor(string Name, DateTime Begin)
{
    /// <summary>Those that have been announced (https://en.wikipedia.org/wiki/Counter-Strike_Major_Championships). A later one is found by its name.</summary>
    static readonly ProMajor[] Known =
    {
        new("IEM Cologne Major 2026", Day(2026, 6, 2)), new("PGL Major Singapore 2026", Day(2026, 11, 24)), new("FiReSPORTS Major Buenos Aires 2027", Day(2027, 5, 31)), new("Perfect World Major Shanghai 2027", Day(2027, 11, 22))
    };
    static DateTime Day(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    public static ProMajor Last(DateTime now, IEnumerable<ProEvent>? events = null)
    {
        ProMajor known = Known.Where(m => m.Begin <= now).OrderBy(m => m.Begin).LastOrDefault() ?? Known[0]; ProEvent? later = events?.Where(e => e.IsMajor && e.Begin <= now && e.Begin > known.Begin.AddDays(60)).OrderBy(e => e.Begin).LastOrDefault(); // two Majors are half a year apart
        return later == null ? known : new ProMajor(later.Name, later.Begin!.Value.Date);
    }
}

/// <summary>How the files of a pro demo are named, and how a downloaded file is recognized.</summary>
public static class ProFiles
{
    /// <summary>Small plain letters and digits with a line between the words, as in the addresses of web pages.</summary>
    public static string Plain(string name)
    {
        var b = new StringBuilder();
        foreach (char c in name.Normalize(NormalizationForm.FormD)) if (c < 128 && char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c)); else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && b.Length > 0 && b[b.Length - 1] != '-') b.Append('-');
        return b.ToString().Trim('-');
    }

    /// <summary>The name without what one source writes and another does not, such as "Team Vitality" and "Vitality".</summary>
    static string Core(string team) { string all = Plain(team), core = Regex.Replace(all, "^team-|-(esports?|gaming|team|clan)$", ""); return core.Length > 0 ? core : all; }

    static bool Has(string plain, string part) => part.Length > 0 && $"-{plain}-".Contains($"-{part}-");

    /// <summary>All demos of a match begin with it. The date comes first, because two teams can meet more than once.</summary>
    public static string Prefix(ProMatch m) => $"{(m.Begin ?? default).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-{Core(m.A?.Name ?? "")}-vs-{Core(m.B?.Name ?? "")}-";

    public static bool Belongs(string file, ProMatch m) => m.A != null && m.B != null && file.StartsWith(Prefix(m), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the name of a downloaded file has both teams in it.</summary>
    public static bool Fits(string file, ProMatch m)
    {
        string name = Plain(file); bool Named(ProTeam? t) => t != null && (Has(name, Core(t.Name)) || Has(name, Plain(t.Short))); return Named(m.A) && Named(m.B);
    }

    /// <summary>Such as "2026-12-13-furia-vs-natus-vincere-m1-dust2.dem". CS2 only plays a demo with a plain name.</summary>
    public static string Name(string demo, ProMatch? m)
    {
        string own = Plain(Regex.Replace(demo, @"\.dem$", "", RegexOptions.IgnoreCase)); if (own.Length == 0) own = "demo"; if (own.Length > 100) own = own.Substring(own.Length - 100).Trim('-'); if (m?.A == null || m.B == null || Belongs(own + "-", m)) return own + ".dem";
        Match map = Regex.Match(own, @"(?:^|-)((?:m|map-?)\d+(?:-.*)?)$"); return $"{Prefix(m)}{(map.Success ? map.Groups[1].Value : own)}.dem"; // the number of the map and its name come after the teams
    }

    /// <summary>Whether a file is a demo of the match that has this page on HLTV or FACEIT. Null when it is no page of a match.</summary>
    public static Func<string, bool>? OfPage(string address)
    {
        if (Regex.Match(address, "/room/(1-[0-9a-f-]{36})", RegexOptions.IgnoreCase) is { Success: true } room) return new FaceitMatch { Id = room.Groups[1].Value }.Fits;
        if (Regex.Match(address, @"/matches/\d+/([a-z0-9-]+?-vs-[a-z0-9]+)", RegexOptions.IgnoreCase) is { Success: true } teams) return file => file.IndexOf(teams.Groups[1].Value, StringComparison.OrdinalIgnoreCase) >= 0; return null;
    }

    /// <summary>
    /// Some downloads have "(Unverified)" in their name, and it became a part of the names here. Who adds it is not known. It goes when a source has confirmed the match, and only then.
    /// </summary>
    static readonly Regex Mark = new(@"(?<![A-Za-z0-9])[\(\[]?unverified[\)\]]?(?![A-Za-z0-9])", RegexOptions.IgnoreCase);
    public static bool HasMark(string name) => Mark.IsMatch(name);
    /// <summary>The name of a file without this word.</summary>
    public static string WithoutMark(string file)
    {
        if (!HasMark(file)) return file; string end = Regex.Match(file, @"\.dem$", RegexOptions.IgnoreCase).Value, name = Mark.Replace(file.Substring(0, file.Length - end.Length), "\0");
        name = Regex.Replace(name, @"([\s_-]*)(?:\0[\s_-]*)+", m => m.Index == 0 || m.Index + m.Length == name.Length ? "" : m.Groups[1].Value.Length > 0 ? m.Groups[1].Value.Substring(0, 1) : ""); return (name.Length > 0 ? name : "demo") + end;
    }

    /// <summary>Searches the web for the page of the match on HLTV, where a person can download the demo.</summary>
    public static string SearchPage(ProMatch m, string at) => "https://duckduckgo.com/?q=" + Uri.EscapeDataString($"site:hltv.org/matches {m.A?.Name} vs {m.B?.Name} {at}");
}

/// <summary>What a player did in a demo.</summary>
public sealed record ProPlayer(string Id, string Name, int Rounds, int Kills, int Deaths)
{
    public double Ratio => (double)Kills / Math.Max(1, Deaths);
    public double PerRound => Rounds > 0 ? (double)Kills / Rounds : 0;
    /// <summary>In how many of 100 rounds the player lived to the end.</summary>
    public double Survived => Rounds > 0 ? 100.0 * Math.Max(0, Rounds - Deaths) / Rounds : 0;

    /// <summary>The players of a demo, those with the most kills first.</summary>
    public static List<ProPlayer> Of(DemoMatch match) => match.Players.Where(p => match.Plays(p.Key)).Select(p => new ProPlayer(p.Key, p.Value.Length > 0 ? p.Value : p.Key, match.Rounds.Count(r => r.Has(p.Key)), match.Rounds.Sum(r => r.Kills.Count(k => k.Killer == p.Key)), match.Rounds.Count(r => r.Deaths.ContainsKey(p.Key))))
        .OrderByDescending(p => p.Kills).ThenBy(p => p.Deaths).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
}
