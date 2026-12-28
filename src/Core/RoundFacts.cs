using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>How it is known which round is heavy.</summary>
public enum RoundBasis
{
    /// <summary>Guessed from the demo. Nothing was measured.</summary>
    Predicted,
    /// <summary>The measurement was stopped before its end.</summary>
    Unfinished,
    /// <summary>Measured with another CS2, driver or setting than now.</summary>
    Old,
    Measured
}

/// <summary>A round as a page shows it.</summary>
public sealed record RoundFacts
{
    public int Round { get; init; }
    public RoundBasis Basis { get; init; }
    /// <summary>1 is the heaviest, several can have the same. Null when it has none, and <see cref="Why"/> says why.</summary>
    public int? Rank { get; init; }
    /// <summary>The CPU time of a frame in its heaviest 10 seconds, how exact that is, the slow frames and the usual frame. Null when it was not measured.</summary>
    public double? HeavyMs { get; init; }
    public double? ErrorMs { get; init; }
    public double? WorstMs { get; init; }
    public double? UsualMs { get; init; }
    public int Passes { get; init; }
    /// <summary>For a bar, 0 to 1: the heaviest round is 1. With measured times the lightest one is 0.2, because all rounds are close to each other.</summary>
    public double Share { get; init; }
    /// <summary>For a small graph, one value for each second from when the players can move: milliseconds when it was measured, else the predicted load, which has no unit. A second that is missing is NaN.</summary>
    public IReadOnlyList<double> Seconds { get; init; } = Array.Empty<double>();
    /// <summary>The second in which the heaviest ones begin.</summary>
    public int HeavyFrom { get; init; }
    public IReadOnlyList<int> Smokes { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> Fires { get; init; } = Array.Empty<int>();
    /// <summary>Empty when it is not known.</summary>
    public IReadOnlyList<int> Shots { get; init; } = Array.Empty<int>();
    /// <summary>The second in which the watched player dies. Then CS2 shows somebody else.</summary>
    public double? DiesAt { get; init; }
    /// <summary>One sentence.</summary>
    public string Why { get; init; } = "";
    /// <summary>Such as "3.42 ms", "predicted" or "-".</summary>
    public string Value => HeavyMs is double ms ? $"{Numbers.Show(ms, "0.00")} ms" : Rank == null ? "-" : "predicted";
    public string RankText => Rank is int r ? $"{r}" : "-";
}

/// <summary>All rounds of a demo for a page: measured if there is a measurement, else predicted.</summary>
public sealed record RoundList
{
    public RoundBasis Basis { get; init; }
    /// <summary>One or two sentences: what this order is, and why it cannot be fully trusted.</summary>
    public string Headline { get; init; } = "";
    /// <summary>The heaviest first, those without a rank last.</summary>
    public IReadOnlyList<RoundFacts> Rounds { get; init; } = Array.Empty<RoundFacts>();
    public RoundFacts? Of(int round) => Rounds.FirstOrDefault(r => r.Round == round);

    /// <param name="ranking">What was measured with this player, or null.</param>
    /// <param name="now">What a measurement would use now. Null while it is not known, and then nothing is called old.</param>
    public static RoundList Of(DemoMatch match, string player, RoundRanking? ranking, RoundRecipe? now = null)
    {
        if (ranking != null && ranking.Heaviest == null) ranking = null; string? old = now == null ? null : ranking?.Old(now); double rate = match.TickRate; bool plays = match.Plays(player);
        RoundBasis basis = ranking == null ? RoundBasis.Predicted : old != null ? RoundBasis.Old : ranking.Finished ? RoundBasis.Measured : RoundBasis.Unfinished; IReadOnlyList<ForecastRound> forecast = RoundForecast.Of(match, player);
        double most = ranking != null ? ranking.Rounds.Where(r => r.Rank != null).Max(r => r.HeavyMs) : forecast.Max(f => f.Load), least = ranking?.Rounds.Where(r => r.Rank != null).Min(r => r.HeavyMs) ?? 0;
        List<RoundFacts> all = match.Rounds.Select((r, i) =>
        {
            string who = plays ? player : DemoRound.Eyes(match, r, ""); RankedRound? m = ranking?.Of(r.Number); ForecastRound f = forecast[i]; int from = m?.HeavyFrom ?? f.HeavyFrom;
            var facts = new RoundFacts { Round = r.Number, Basis = basis, HeavyFrom = from, Smokes = RoundForecast.Count(r, Grenade.Smoke, rate), Fires = RoundForecast.Count(r, Grenade.Fire, rate), Shots = r.Shots, DiesAt = r.Deaths.TryGetValue(who, out double died) && died <= r.To ? Math.Round((died - r.From) / rate, 1) : null };
            if (plays && !r.Has(player)) return facts with { Why = "The player is not in this round." };
            if (ranking == null) return facts with { Rank = f.Rank, Seconds = f.Seconds, Share = most > 0 ? f.Load / most : 0, Why = $"{Seen(match, r, from)} Predicted, not measured." };
            if (m == null) return facts with { Why = ranking.Numbers.Contains(r.Number) ? "Not measured yet." : "This round is too short to be measured." };
            return facts with
            {
                Rank = m.Rank, HeavyMs = m.HeavyMs, ErrorMs = m.ErrorMs, WorstMs = m.WorstMs, UsualMs = m.UsualMs, Passes = m.Passes, Share = m.Rank == null ? 0 : most > least ? 0.2 + 0.8 * (m.HeavyMs - least) / (most - least) : 1,
                Seconds = Enumerable.Range(0, m.Seconds[m.Seconds.Count - 1].Second + 1).GroupJoin(m.Seconds, s => s, s => s.Second, (_, found) => found.Select(s => s.CpuMs).DefaultIfEmpty(double.NaN).First()).ToList(), Why = m.NoRank.Length > 0 ? $"{m.NoRank}." : $"{Seen(match, r, from)}{(m.Passes == 1 ? " Measured only once." : "")}"
            };
        }).OrderBy(r => r.Rank ?? int.MaxValue).ThenByDescending(r => r.HeavyMs ?? 0).ThenBy(r => r.Round).ToList();
        string date = DateTime.TryParse(ranking?.Measured, Numbers.Invariant, DateTimeStyles.None, out DateTime day) ? $" on {day.ToString("d MMMM yyyy", Numbers.Invariant)}" : "";
        return new RoundList
        {
            Basis = basis, Rounds = all, Headline = basis switch
            {
                RoundBasis.Predicted => "Predicted from smokes, fires, shots and living players. Not measured yet.", RoundBasis.Measured => $"Measured{date}.", RoundBasis.Old => $"Measured{date}. {old}.{(ranking!.Finished ? "" : $" It was stopped: {ranking.Progress}.")}", _ => $"Stopped{date}: {ranking!.Progress}."
            }
        };
    }

    /// <summary>What happens in the heaviest seconds, such as "Up to 5 smokes and 2 fires at once, 34 shots and 8 living players in the 10 s from 0:42 on."</summary>
    static string Seen(DemoMatch match, MatchRound r, int from)
    {
        double rate = match.TickRate, begin = r.From + from * rate, end = Math.Min(r.To, begin + RoundRanker.HeavySeconds * rate); int Most(Grenade kind) => RoundForecast.Count(r, kind, rate).Skip(from).Take(RoundRanker.HeavySeconds).DefaultIfEmpty(0).Max(); string Many(int n, string one) => $"{n} {one}{(n == 1 ? "" : "s")}";
        int smokes = Most(Grenade.Smoke), fires = Most(Grenade.Fire), alive = match.Players.Keys.Count(r.Has) - r.Deaths.Values.Count(d => d < begin); string thrown = string.Join(" and ", new[] { (smokes, "smoke"), (fires, "fire") }.Where(g => g.Item1 > 0).Select(g => Many(g.Item1, g.Item2)));
        string shots = r.Shots.Count > 0 ? $"{Many(r.Shots.Skip(from).Take(RoundRanker.HeavySeconds).Sum(), "shot")} and " : "";
        return $"{(thrown.Length > 0 ? $"Up to {thrown} at once" : "No smokes or fires")}, {shots}{Many(Math.Max(0, alive), "living player")} in the {Numbers.Show(Math.Max(1, (end - begin) / rate), "0")} s from {from / 60}:{from % 60:00} on.";
    }
}
