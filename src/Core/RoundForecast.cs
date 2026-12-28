using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What is predicted for a round. The load has no unit and says nothing about milliseconds.</summary>
public sealed record ForecastRound
{
    public int Round { get; init; }
    /// <summary>1 is predicted to be the heaviest. Null when the player is not in the round.</summary>
    public int? Rank { get; init; }
    /// <summary>The average of the ten heaviest seconds in a row that the player sees, as in the measurement.</summary>
    public double Load { get; init; }
    public int HeavyFrom { get; init; }
    public IReadOnlyList<double> Seconds { get; init; } = Array.Empty<double>();
}

/// <summary>
/// An order of the rounds before anything was measured, from what is in the demo: smokes, fires, shots and living players. The weights are guesses. A measurement always takes
/// its place.
/// </summary>
public static class RoundForecast
{
    const double Shot = 0.1, Player = 0.3;

    /// <summary>In the order of the demo.</summary>
    /// <param name="player">Nothing counts after the death of this player, because then somebody else is shown. Without one, the whole round counts.</param>
    public static IReadOnlyList<ForecastRound> Of(DemoMatch match, string player)
    {
        if (!match.Plays(player)) player = "";
        List<ForecastRound> all = match.Rounds.Select(r =>
        {
            if (player.Length > 0 && !r.Has(player)) return new ForecastRound { Round = r.Number }; double[] load = Seconds(match, r);
            int seen = Math.Min(load.Length, player.Length > 0 && r.Deaths.TryGetValue(player, out double died) ? Math.Max(1, (int)Math.Ceiling((died - r.From) / match.TickRate)) : int.MaxValue), long1 = Math.Min(seen, RoundRanker.HeavySeconds);
            (double sum, int from) = Enumerable.Range(0, seen - long1 + 1).Select(i => (load.Skip(i).Take(long1).Sum(), i)).OrderByDescending(w => w.Item1).ThenBy(w => w.i).First(); // a player who dies early sees less than ten seconds, and the rest counts as nothing
            return new ForecastRound { Round = r.Number, Load = sum / RoundRanker.HeavySeconds, HeavyFrom = from, Seconds = load, Rank = 0 };
        }).ToList();
        int place = 0; foreach (int i in Enumerable.Range(0, all.Count).Where(i => all[i].Rank != null).OrderByDescending(i => all[i].Load).ToList()) all[i] = all[i] with { Rank = ++place };
        return all;
    }

    static double[] Seconds(DemoMatch match, MatchRound r)
    {
        int most = match.Players.Keys.Count(r.Has); double[] load = new double[Length(r, match.TickRate)];
        for (int s = 0; s < load.Length; s++)
        {
            double from = r.From + s * match.TickRate, to = from + match.TickRate;
            load[s] = r.Effects.Sum(e => UtilityScore.Weight(e.Kind) * Math.Max(0, Math.Min(e.To, to) - Math.Max(e.From, from))) / match.TickRate + Shot * (s < r.Shots.Count ? r.Shots[s] : 0) + Player * (most - r.Deaths.Values.Count(d => d < from));
        }
        return load;
    }

    internal static int Length(MatchRound r, double rate) => Math.Max(1, (int)Math.Ceiling((r.To - r.From) / rate));

    /// <summary>How many of a kind can be seen in each second.</summary>
    public static IReadOnlyList<int> Count(MatchRound r, Grenade kind, double rate) => Enumerable.Range(0, Length(r, rate)).Select(s => r.Effects.Count(e => e.Kind == kind && e.From < r.From + (s + 1) * rate && e.To > r.From + s * rate)).ToList();
}
