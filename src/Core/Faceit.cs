using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>A player in the ranking of a region on FACEIT.</summary>
public sealed record FaceitPlayer(string Id, string Name, string Region, int Place, string Country, int Elo, int Level)
{
    public static List<FaceitPlayer> Ranking(Json.Map answer, string region) => answer.Items("items").Maps.Where(p => p.Id("player_id").Length > 0).Select(p => new FaceitPlayer(p.Id("player_id"), p.Text("nickname") ?? "", region, (int)(p.Number("position") ?? 0), (p.Text("country") ?? "").ToUpperInvariant(), (int)(p.Number("faceit_elo") ?? 0), (int)(p.Number("game_skill_level") ?? 0))).OrderBy(p => p.Place).ToList();

    /// <summary>The regions of the game. FACEIT can add one at any time, so an unknown one shows its short name.</summary>
    public static string RegionName(string region) => region.ToUpperInvariant() switch { "EU" => "Europe", "NA" => "North America", "US" => "United States", "SA" => "South America", "SEA" => "Southeast Asia", "OCE" => "Oceania", "AS" or "ASIA" => "Asia", "AF" or "AFR" => "Africa", "ME" => "Middle East", "KR" => "South Korea", "CN" => "China", var other => other };
}

/// <summary>A finished match on FACEIT.</summary>
public sealed record FaceitMatch
{
    public string Id { get; init; } = "";
    /// <summary>The page of the match, where a person can download the demo. Empty when the address is not one of FACEIT.</summary>
    public string Page { get; init; } = "";
    /// <summary>In UTC.</summary>
    public DateTime Finished { get; init; }
    public string Map { get; init; } = "";
    public bool HasDemo { get; init; }

    /// <summary>The numbers of the finished matches of a player, the newest first.</summary>
    public static List<string> FinishedIds(Json.Map history) => history.Items("items").Maps.Where(m => (m.Text("status") ?? "finished").Equals("finished", StringComparison.OrdinalIgnoreCase) && m.Id("match_id").Length > 0).OrderByDescending(m => m.Number("finished_at") ?? 0).Select(m => m.Id("match_id")).ToList();

    public static FaceitMatch From(Json.Map m)
    {
        string page = (m.Text("faceit_url") ?? "").Replace("{lang}", "en"); double at = m.Number("finished_at") ?? 0; if (at > 1e11) at /= 1000; // some answers count in milliseconds
        return new FaceitMatch
        {
            Id = m.Id("match_id"), Page = Uri.TryCreate(page, UriKind.Absolute, out Uri? u) && u.Scheme == "https" && (u.Host == "faceit.com" || u.Host.EndsWith(".faceit.com", StringComparison.Ordinal)) ? u.AbsoluteUri : "",
            Finished = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(at), Map = m.Child("voting")?.Child("map")?.Items("pick").Texts.FirstOrDefault() ?? "", HasDemo = m.Items("demo_url").Texts.Any(d => d.Length > 0)
        };
    }

    /// <summary>The number of a match in the name of a downloaded file or in the address of its page. Empty when there is none.</summary>
    public static string IdIn(string text) => Regex.Match(text, "(?<![0-9a-f])1-[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase).Value.ToLowerInvariant();

    /// <summary>The match with its players, its maps and their rounds, to compare a demo with it.</summary>
    public static SourceMatch Source(Json.Map m)
    {
        FaceitMatch basics = From(m); Json.Map teams = m.Child("teams") ?? new Json.Map(); Json.Map? a = teams.Child("faction1"), b = teams.Child("faction2"), score = m.Child("results")?.Child("score"); int Won(Json.Map? of, string team) => (int)(of?.Number(team) ?? 0);
        List<string> picks = m.Child("voting")?.Child("map")?.Items("pick").Texts.ToList() ?? new(); List<(int A, int B)> rounds = m.Items("detailed_results").Maps.Select(r => r.Child("factions")).Where(f => f != null).Select(f => ((int)(f!.Child("faction1")?.Number("score") ?? 0), (int)(f.Child("faction2")?.Number("score") ?? 0))).ToList();
        return new SourceMatch
        {
            Id = basics.Id, Page = basics.Page, Exact = true, TeamA = a?.Text("name") ?? "", TeamB = b?.Text("name") ?? "", ScoreA = Won(score, "faction1"), ScoreB = Won(score, "faction2"), BestOf = (int)(m.Number("best_of") ?? 1), Begin = basics.Finished.Year > 2000 ? basics.Finished : null,
            State = (m.Text("status") ?? "").ToUpperInvariant() switch { "FINISHED" => SourceState.Finished, "CANCELLED" or "CANCELED" or "ABORTED" => SourceState.Canceled, "ONGOING" or "STARTED" or "READY" or "MANUAL_RESULT" => SourceState.Running, _ => SourceState.Planned },
            Players = new[] { a, b }.Where(t => t != null).SelectMany(t => t!.Items("roster").Maps).Select(p => p.Id("game_player_id")).Where(id => id.Length > 0).Distinct().ToList(),
            Maps = Enumerable.Range(0, rounds.Count > 0 ? rounds.Count : picks.Count).Select(i => new SourceMap(picks.ElementAtOrDefault(i) ?? "", rounds.ElementAtOrDefault(i).A, rounds.ElementAtOrDefault(i).B)).ToList()
        };
    }

    /// <summary>FACEIT puts the number of the match into the name of the demo.</summary>
    public bool Fits(string file) => Regex.Match(Id, "[0-9a-f]{8}-[0-9a-f-]{27}", RegexOptions.IgnoreCase) is { Success: true } number && file.IndexOf(number.Value, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>Such as "2026-12-27-faceit-donk666-mirage.dem".</summary>
    public string FileName(string player)
    {
        string name = ProFiles.Plain(player), map = ProFiles.Plain(Regex.Replace(Map, "^[a-z]+_", "")); if (name.Length == 0) name = "player"; return $"{Finished.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-faceit-{name}{(map.Length > 0 ? $"-{map}" : "")}.dem";
    }
}
