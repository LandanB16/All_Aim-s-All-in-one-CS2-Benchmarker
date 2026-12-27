using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>The part of a demo that is worth measuring: a full-buy round, seen through the eyes of the player who runs the test.</summary>
public sealed record DemoRound
{
    const int Settle = 15; // seconds after the freeze time in which the teams only walk to their places

    public int Round { get; init; }
    public bool FullBuy { get; init; }
    /// <summary>All in seconds: how long the round is, how long the watched player lives, how much of the measured part is after the end, and when it begins.</summary>
    public double Live { get; init; }
    public double Alive { get; init; }
    public double Over { get; init; }
    public double Into { get; init; }
    public int StartTick { get; init; }
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    public bool Own { get; init; }

    /// <summary>
    /// Chooses the round, the tick at which the playback starts and the player to watch. The measured part begins in the middle of the round,
    /// or earlier if it would not fit otherwise. The view changes when the watched player dies, so a round in which the own player lives
    /// through the measured part comes first, then the longest one.
    /// </summary>
    public static DemoRound Select(Json.Map data, string steamId, int seconds, int warmUp, int tail)
    {
        double rate = data.Number("tickrate") is double r && r > 0 ? r : 64;
        Json.Map names = data.Child("players") ?? new Json.Map();
        bool own = steamId.Length > 0 && names.Has(steamId);
        List<Json.Map> rounds = data.Items("rounds").Maps.Where(x => x.Number("endTick") > x.Number("freezeTimeEndTick")).ToList();
        if (rounds.Count == 0) throw new InvalidDataException("The demo has no complete round");
        List<Json.Map> full = rounds.Where(x => x.Text("teamAEconomyType") == "full" && x.Text("teamBEconomyType") == "full").ToList();
        List<Json.Map> use = full.Count > 0 ? full : rounds.OrderByDescending(x => (x.Number("teamAEquipmentValue") ?? 0) + (x.Number("teamBEquipmentValue") ?? 0)).Take(1).ToList();
        List<Json.Map> kills = data.Items("kills").Maps.ToList();

        return use.Select(round =>
        {
            var died = new Dictionary<string, double>();
            foreach (Json.Map k in kills) if (k.Number("roundNumber") == round.Number("number") && k.Number("tick") is double tick) died[k.Id("victimSteamId")] = tick;
            double from = round.Number("freezeTimeEndTick")!.Value, end = round.Number("endTick")!.Value;
            double at = Math.Max(from + Settle * rate, Math.Min(from + (end - from) / 2, end - (seconds + tail) * rate)), to = Math.Min(end, at + seconds * rate);
            double Until(string id) => died.TryGetValue(id, out double t) ? t : end;
            string who = own ? steamId : names.Keys.OrderByDescending(Until).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault() ?? "";
            return new DemoRound
            {
                Round = (int)(round.Number("number") ?? 0), FullBuy = full.Count > 0, Live = Math.Round((end - from) / rate, 1),
                Alive = Math.Round(Math.Max(0, (Math.Min(Until(who), to) - at) / rate), 1), Over = Math.Round(Math.Max(0, at + (seconds + tail) * rate - end) / rate, 1),
                Into = Math.Round((at - from) / rate, 1), StartTick = (int)Math.Round(Math.Max(1, at - warmUp * rate)), Player = who, PlayerName = names.Child(who)?.Text("name") ?? "", Own = own
            };
        }).OrderByDescending(d => own ? d.Alive : 0).ThenByDescending(d => d.Live).First();
    }

    public IEnumerable<string> Describe(int seconds)
    {
        string N(double v) => v.ToString(CultureInfo.InvariantCulture);
        yield return $"Demo: round {Round}{(FullBuy ? ", both teams with a full buy" : ". No round has a full buy on both sides, so the one with the most equipment was taken")}. Measuring starts {N(Into)} s after the freeze time";
        if (Over > 0) yield return $"  The round is too short for the whole measured part. The last {N(Over)} s are after its end";
        if (Own) yield return $"  Seen from your own view ({PlayerName}){(Alive < seconds - Over ? $". You die {N(Alive)} s into the measured part, then CS2 shows another player" : "")}";
        else yield return $"  You did not play in this demo, so it is seen from the view of {PlayerName}";
    }
}
