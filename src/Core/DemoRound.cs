using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>The part of a demo that is worth measuring: a full-buy round, seen through the eyes of the player who runs the test.</summary>
public sealed record DemoRound
{
    const int ViewLead = 3; // seconds before the players can move
    const int Settle = 15; // seconds after the freeze time in which the teams only walk to their places

    public int Round { get; init; }
    public bool FullBuy { get; init; }
    /// <summary>All in seconds: how long the round is, how long the watched player lives, how much of the measured part is after the end, and when it begins.</summary>
    public double Live { get; init; }
    public double Alive { get; init; }
    public double Over { get; init; }
    public double Into { get; init; }
    public int StartTick { get; init; }
    /// <summary>
    /// CS2 is told at the start whom to show. When the playback begins before the round, this player can still be dead from the one before, and CS2 shows somebody else.
    /// So at these ticks it has to be told again: when the measuring begins, and shortly before the players can move. Empty when it is not needed.
    /// </summary>
    public IReadOnlyList<int> ViewTicks { get; init; } = Array.Empty<int>();
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    public bool Own { get; init; }
    /// <summary>Somebody chose the watched player. Otherwise it is the one who lives longest.</summary>
    public bool Chosen { get; init; }
    /// <summary>The chosen player, when this player is not in the round.</summary>
    public string Missing { get; init; } = "";
    /// <summary>Whether the watched player dies in the measured part. Null when only the rounded times are known.</summary>
    public bool? Dies { get; init; }
    /// <summary>Why this round was chosen, when it was chosen for its grenades.</summary>
    public UtilityScore? Utility { get; init; }

    /// <summary>
    /// Chooses the round, the tick at which the playback starts and the player to watch. The measured part begins in the middle of the round,
    /// or earlier if it would not fit otherwise. The view changes when the watched player dies, so a round in which the own player lives
    /// through the measured part comes first, then the longest one. Rounds after the own player has left do not count.
    /// </summary>
    public static DemoRound Select(Json.Map data, string steamId, int seconds, int warmUp, int tail)
    {
        double rate = data.Number("tickrate") is double r && r > 0 ? r : 64;
        Json.Map names = data.Child("players") ?? new Json.Map();
        DemoMatch match = DemoMatch.From(data); Dictionary<int, MatchRound> known = match.Rounds.GroupBy(r => r.Number).ToDictionary(g => g.Key, g => g.First()); bool Has(Json.Map round, string id) => known[(int)(round.Number("number") ?? 0)].Has(id);
        bool own = steamId.Length > 0 && match.Plays(steamId);
        List<Json.Map> rounds = data.Items("rounds").Maps.Where(x => x.Number("endTick") > x.Number("freezeTimeEndTick") && (!own || Has(x, steamId))).ToList();
        List<Json.Map> full = rounds.Where(x => x.Text("teamAEconomyType") == "full" && x.Text("teamBEconomyType") == "full").ToList();
        List<Json.Map> use = full.Count > 0 ? full : rounds.OrderByDescending(x => (x.Number("teamAEquipmentValue") ?? 0) + (x.Number("teamBEquipmentValue") ?? 0)).Take(1).ToList();
        List<Json.Map> kills = data.Items("kills").Maps.ToList();

        return use.Select(round =>
        {
            var died = new Dictionary<string, double>();
            foreach (Json.Map k in kills) if (k.Number("roundNumber") == round.Number("number") && k.Number("tick") is double tick) died[k.Id("victimSteamId")] = tick;
            double from = round.Number("freezeTimeEndTick")!.Value, end = round.Number("endTick")!.Value;
            double at = Math.Max(from + Settle * rate, Math.Min(from + (end - from) / 2, end - (seconds + tail) * rate)); if (match.LastTick > 0) at = Math.Min(at, match.LastTick - (seconds + tail + 0.5) * rate); // as in SelectUtility: the command to quit has to come before the demo is over
            double to = Math.Min(end, at + seconds * rate), begin = Math.Max(1, at - warmUp * rate), again = from - ViewLead * rate;
            double Until(string id) => died.TryGetValue(id, out double t) ? t : end;
            string who = own ? steamId : names.Keys.Where(id => Has(round, id)).OrderByDescending(Until).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault() ?? "";
            return new DemoRound
            {
                Round = (int)(round.Number("number") ?? 0), FullBuy = full.Count > 0, Live = Math.Round((end - from) / rate, 1),
                Alive = Math.Round(Math.Max(0, (Math.Min(Until(who), to) - at) / rate), 1), Over = Math.Round(Math.Max(0, at + (seconds + tail) * rate - end) / rate, 1),
                ViewTicks = again > begin ? new[] { at, again }.Where(t => t <= again).Select(t => (int)Math.Round(t)).Distinct().ToArray() : Array.Empty<int>(),
                Into = Math.Round((at - from) / rate, 1), StartTick = (int)Math.Round(begin), Player = who, PlayerName = names.Child(who)?.Text("name") ?? "", Own = own, Chosen = own
            };
        }).OrderByDescending(d => own ? d.Alive : 0).ThenByDescending(d => d.Live).First();
    }

    /// <summary>
    /// Chooses the round with the most grenades at once that the player sees, or takes the one that the user chose. Without a player, it is seen
    /// through the eyes of the one who lives longest in it.
    /// </summary>
    public static DemoRound SelectUtility(DemoMatch match, string player, bool own, int round, int seconds, int warmUp, int tail)
    {
        double rate = match.TickRate; bool listed = match.Players.ContainsKey(player);
        List<UtilityScore> all = UtilityScore.Rate(match, player);
        UtilityScore best = round == 0 ? UtilityScore.Best(all, rate, seconds, tail) : all.FirstOrDefault(s => s.Round.Number == round) ?? throw new InvalidDataException($"The demo has no complete round {round}");
        bool known = listed && best.Round.Has(player); string missing = listed && !known ? match.NameOf(player) : "";
        double from = best.Round.From, end = best.Round.To; double Until(string id) => best.Round.Deaths.TryGetValue(id, out double t) ? t : double.PositiveInfinity; // who dies at the end of the round is shown until then
        string who = known ? player : match.Players.Keys.Where(best.Round.Has).OrderByDescending(Until).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault() ?? "";
        double at = Math.Max(best.Window(rate, seconds, tail), 1 + warmUp * rate); /* the playback cannot begin before the demo */ if (match.LastTick > 0) at = Math.Min(at, match.LastTick - (seconds + tail + 0.5) * rate); /* the command to quit has to come before the demo is over, and CS2 can jump over some ticks */ double begin = Math.Max(1, at - warmUp * rate), again = from - ViewLead * rate;
        return new DemoRound
        {
            ViewTicks = again > begin ? new[] { at, again }.Where(t => t <= again).Select(t => (int)Math.Round(t)).Distinct().ToArray() : Array.Empty<int>(), Round = best.Round.Number, FullBuy = best.Round.EconomyT == "full" && best.Round.EconomyCt == "full", Live = Math.Round((end - from) / rate, 1), Utility = best,
            Alive = Math.Round(Math.Max(0, (Math.Min(Until(who), at + seconds * rate) - at) / rate), 1), Over = Math.Round(Math.Max(0, at + seconds * rate - end) / rate, 1), Dies = Until(who) < at + seconds * rate,
            Into = Math.Round((at - from) / rate, 1), StartTick = (int)Math.Round(begin), Player = who, PlayerName = match.NameOf(who), Own = known && own, Chosen = known, Missing = missing
        };
    }

    /// <summary>Such as "5 smokes and 2 fires at once, 22 s into round 9. Score 95: 1.7 times a normal round of this match; T full buy $27,950, CT half buy $16,000".</summary>
    public string DescribeUtility(double rate) => Utility == null ? "" : $"{DescribePeak(rate)}. {DescribeScore()}";

    /// <summary>Such as "5 smokes and 2 fires at once, 21 s into round 9".</summary>
    public string DescribePeak(double rate) => Utility is not UtilityScore u ? "" : u.Peak > 0 ? $"{u.Grenades()} at once, {Numbers.Show(u.PeakSeconds(rate), "0")} s into round {Round}" : $"No grenades to be seen in round {Round}";

    /// <summary>The score, how it compares, and what both sides bought.</summary>
    public string DescribeScore() => Utility is not UtilityScore u ? "" :
        $"Score {u.Score}{(u.Peak > 0 && u.TimesNormal is double x ? $": {Numbers.Show(x, "0.0")} times a normal round of this match" : "")}; T {UtilityScore.Economy(u.Round.EconomyT)} ${Numbers.Show(u.Round.BuyT, "#,0")}, CT {UtilityScore.Economy(u.Round.EconomyCt)} ${Numbers.Show(u.Round.BuyCt, "#,0")}";

    bool DiesInPart(int seconds) => Dies ?? Alive < seconds - Over;

    /// <summary>Such as "You die 34 s into the test". Empty when the player lives through the measured part.</summary>
    public string DescribeDeath(int seconds) => DiesInPart(seconds) ? $"{(Own ? "You die" : $"{PlayerName} dies")} {Numbers.Show(Alive, "0")} s into the test" : "";

    /// <summary>Where the measured part is in its round.</summary>
    public string DescribeStart() => $"The test starts {(Math.Abs(Into) < 0.5 ? "when" : $"{Numbers.Show(Math.Abs(Into), "0")} s {(Into < 0 ? "before" : "after")}")} the players can move{(Over > 0 ? $". Its last {Numbers.Show(Over, "0")} s are after the end of the round" : "")}";

    public IEnumerable<string> Describe(int seconds, double rate = 64)
    {
        string N(double v) => v.ToString(CultureInfo.InvariantCulture);
        string start = $"Measuring starts {(Into < 0 ? $"{N(-Into)} s before the freeze time ends, because the demo is over soon after" : $"{N(Into)} s after the freeze time")}";
        if (Utility != null) yield return $"Demo: {DescribeUtility(rate)}. {start}";
        else yield return $"Demo: round {Round}{(FullBuy ? ", both teams with a full buy" : ". No round has a full buy on both sides, so the one with the most equipment was taken")}. {start}";
        if (Over > 0) yield return $"  The round is too short for the whole measured part. The last {N(Over)} s are after its end";
        string Death(string who) => DiesInPart(seconds) ? $". {who} {N(Alive)} s into the measured part, then CS2 shows another player" : "";
        if (Own) yield return $"  Seen from your own view ({PlayerName}){Death("You die")}";
        else if (Missing.Length > 0) yield return $"  {Missing} is not in this round, so it is seen from the view of {PlayerName}{Death($"{PlayerName} dies")}";
        else yield return Chosen ? $"  Seen from the view of {PlayerName}{Death($"{PlayerName} dies")}" : $"  You did not play in this demo, so it is seen from the view of {PlayerName}";
    }
}
