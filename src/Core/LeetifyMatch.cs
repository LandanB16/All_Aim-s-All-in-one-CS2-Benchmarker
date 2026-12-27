using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// What Leetify tells about a match. It has the grenades of the whole match, but not when they were thrown, so it can only say which demos are worth reading
/// first. Leetify does not allow keeping its data, so this is never saved.
/// </summary>
public sealed record LeetifyMatch(string Id, DateTime Finished, string Map, int Rounds, int Players, int Smokes, int Fires, int He, int Flashes)
{
    public int Grenades => Smokes + Fires + He + Flashes;
    public double PerRound => Rounds > 0 ? (double)Grenades / Rounds : 0;
    public string Link => $"https://leetify.com/app/match-details/{Uri.EscapeDataString(Id)}";

    /// <summary>Reads the answer to /v3/profile/matches. Matches without the needed values are left out.</summary>
    public static List<LeetifyMatch> Read(string answer)
    {
        Json.List all = Json.Parse(answer) as Json.List ?? throw new FormatException("Leetify's answer has another form than expected");
        var result = new List<LeetifyMatch>();
        foreach (Json.Map m in all.Maps)
        {
            List<Json.Map> players = m.Items("stats").Maps.ToList(); int Sum(string key) => (int)players.Sum(p => p.Number(key) ?? 0);
            int rounds = (int)m.Items("team_scores").Maps.Sum(t => t.Number("score") ?? 0);
            if (m.Text("id") is not { Length: > 0 } id || players.Count == 0 || rounds <= 0 || !DateTime.TryParse(m.Text("finished_at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime finished)) continue;
            result.Add(new LeetifyMatch(id, finished, m.Text("map_name") ?? "", rounds, players.Count, Sum("smoke_thrown"), Sum("molotov_thrown"), Sum("he_thrown"), Sum("flashbang_thrown")));
        }
        return result;
    }

    /// <summary>
    /// The match that a demo most likely shows: the same map, and the last one that was finished before the file was written, at most two days earlier. A wrong
    /// guess only changes the order in which demos are read.
    /// </summary>
    public static LeetifyMatch? Of(IEnumerable<LeetifyMatch> matches, string map, DateTime written) =>
        matches.Where(m => m.Map == map && m.Finished <= written.AddMinutes(10) && m.Finished > written.AddDays(-2)).OrderByDescending(m => m.Finished).FirstOrDefault();
}
