using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>How hard a round is for the PC: the most grenades at once, compared with the other rounds, and the buys of both sides.</summary>
public sealed record UtilityScore
{
    /// <summary>What CS2 has to draw for each grenade, compared with a smoke. This is an estimate: smokes and fire cover much of the screen for long, a flash is over at once.</summary>
    public static double Weight(Grenade kind) => kind switch { Grenade.Smoke => 1, Grenade.Fire => 1, Grenade.He => 0.5, Grenade.Flash => 0.3, _ => 0.1 };
    const double PeakShare = 0.75;

    public MatchRound Round { get; init; } = new();
    /// <summary>The sum of the weights at the hardest moment while the player lives, and the tick at which it begins.</summary>
    public double Peak { get; init; }
    public double PeakTick { get; init; }
    /// <summary>What can be seen at this moment.</summary>
    public IReadOnlyDictionary<Grenade, int> AtOnce { get; init; } = new Dictionary<Grenade, int>();
    /// <summary>The peak compared with the middle one of all other rounds. Null when there is nothing to compare it with.</summary>
    public double? TimesNormal { get; init; }
    /// <summary>0 to 100.</summary>
    public int Score { get; init; }
    /// <summary>The tick at which the view of the player ends: the player dies, or the round is over.</summary>
    public double ViewEnds { get; init; }
    /// <summary>The tick at which the player dies. The kill that ends a round has the same tick as its end, and some die even later. Without a death, it never comes.</summary>
    public double Dies { get; init; } = double.PositiveInfinity;
    public bool Survives => Plays && double.IsInfinity(Dies);
    /// <summary>Whether the player is in this round. Without that, there is nothing to see and no score.</summary>
    public bool Plays { get; init; } = true;
    public double PeakSeconds(double rate) => (PeakTick - Round.From) / rate;

    /// <summary>All rounds in their order. Without a player, nobody's death matters. It is the same for somebody who is in no round at all.</summary>
    public static List<UtilityScore> Rate(DemoMatch match, string player)
    {
        if (!match.Plays(player)) player = "";
        double mostT = match.Rounds.Max(r => r.BuyT), mostCt = match.Rounds.Max(r => r.BuyCt);
        List<UtilityScore> all = match.Rounds.Select(r =>
        {
            if (player.Length > 0 && !r.Has(player)) return new UtilityScore { Round = r, PeakTick = r.From, ViewEnds = r.From, Plays = false };
            double dies = r.Deaths.TryGetValue(player, out double died) ? died : double.PositiveInfinity, ends = Math.Min(r.To, dies); (double peak, double tick) = Hardest(r, ends);
            return new UtilityScore { Round = r, Peak = peak, PeakTick = tick, ViewEnds = ends, Dies = dies, AtOnce = r.Effects.Where(e => peak > 0 && e.From <= tick && e.To > tick).GroupBy(e => e.Kind).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()) };
        }).ToList();
        double most = all.Max(s => s.Peak);
        double Share(double value, double best) => best > 0 ? value / best : 0;
        return all.Select(s =>
        {
            if (!s.Plays) return s;
            double[] others = all.Where(o => o != s && o.Plays).Select(o => o.Peak).OrderBy(v => v).ToArray(); double normal = others.Length == 0 ? 0 : (others[(others.Length - 1) / 2] + others[others.Length / 2]) / 2;
            double buys = (Share(s.Round.BuyT, mostT) + Share(s.Round.BuyCt, mostCt)) / 2;
            return s with { Score = (int)Math.Round(100 * (PeakShare * Share(s.Peak, most) + (1 - PeakShare) * buys)), TimesNormal = normal > 0 ? s.Peak / normal : null };
        }).ToList();
    }

    /// <summary>The load only grows when a grenade starts, so only these moments can be the highest. Of two equal ones, the longer one counts.</summary>
    static (double Peak, double Tick) Hardest(MatchRound r, double ends)
    {
        (double Peak, double Tick, double Length) best = (0, r.From, 0);
        foreach (double t in r.Effects.Select(e => Math.Max(e.From, r.From)).Where(t => t < ends).Distinct())
        {
            List<Effect> now = r.Effects.Where(e => e.From <= t && e.To > t).ToList(); if (now.Count == 0) continue;
            double load = now.Sum(e => Weight(e.Kind)), length = Math.Min(ends, now.Min(e => e.To)) - t;
            if (load > best.Peak + 1e-9 || load > best.Peak - 1e-9 && length > best.Length) best = (load, t, length);
        }
        return (best.Peak, best.Tick);
    }

    /// <summary>The load of all ticks between two moments together.</summary>
    static double Sum(MatchRound r, double from, double to) => r.Effects.Sum(e => Weight(e.Kind) * Math.Max(0, Math.Min(e.To, to) - Math.Max(e.From, from)));

    /// <summary>
    /// Where the measured part should begin, as a tick. It holds the hardest moment, with a few seconds before it, and as much load as possible that the player sees.
    /// It only reaches beyond the end of the round when the round is too short, or the hardest moment is so late.
    /// </summary>
    public double Window(double rate, int seconds, int tail)
    {
        const double Before = 5; double last = Math.Max(Round.From, Math.Max(Round.To - (seconds + tail) * rate, Peak > 0 ? PeakTick - (seconds - Before) * rate : 0)), at = Round.From, most = -1;
        for (double t = Round.From; ; t = Math.Min(t + rate, last))
        {
            bool holds = Peak <= 0 || (PeakTick - t >= Before * rate || t == Round.From) && PeakTick <= t + (seconds - Before) * rate; double load = Sum(Round, t, Math.Min(t + seconds * rate, ViewEnds));
            if ((holds || most < 0) && load > most + 1e-6) { at = t; most = holds ? load : -1; }
            if (t >= last) break;
        }
        return at;
    }

    /// <summary>
    /// For the automatic choice: the score, up to a fifth less when the player does not see the whole measured part. After a death CS2 shows somebody else, and after
    /// the round not much happens. When the player sees less than half of the part, it costs much more.
    /// </summary>
    double Worth(double rate, int seconds, int tail)
    {
        double at = Window(rate, seconds, tail), end = at + seconds * rate, seen = Math.Max(0, Math.Min(ViewEnds, end) - at) / (seconds * rate);
        return Score * (0.8 + 0.2 * seen - Math.Max(0, 0.5 - seen));
    }

    public static UtilityScore Best(IEnumerable<UtilityScore> rounds, double rate, int seconds, int tail) => rounds.OrderByDescending(s => s.Plays).ThenByDescending(s => s.Worth(rate, seconds, tail)).ThenByDescending(s => s.Peak).ThenBy(s => s.Round.Number).First();

    /// <summary>Why the best round is not the one with the highest score, such as "Round 8 has a higher score, but you die 22 s into it". Empty when it is.</summary>
    /// <param name="name">The player, or nothing for the user.</param>
    public static string WhyNotHighest(IEnumerable<UtilityScore> all, UtilityScore best, double rate, string name)
    {
        UtilityScore? top = all.Where(s => s.Plays && s.Score > best.Score).OrderByDescending(s => s.Score).ThenBy(s => s.Round.Number).FirstOrDefault(); if (top == null) return "";
        return $"Round {top.Round.Number} has a higher score, but {(top.Dies <= top.Round.To ? $"{(name.Length > 0 ? $"{name} dies" : "you die")} {Numbers.Show((top.Dies - top.Round.From) / rate, "0")} s into it" : $"it is over after {Numbers.Show((top.Round.To - top.Round.From) / rate, "0")} s")}";
    }

    /// <summary>Such as "5 smokes, 3 fires and 1 HE".</summary>
    public string Grenades()
    {
        static string Name(Grenade kind, int n) => $"{n} {(kind, n) switch { (Grenade.Smoke, 1) => "smoke", (Grenade.Smoke, _) => "smokes", (Grenade.Fire, 1) => "fire", (Grenade.Fire, _) => "fires", (Grenade.He, _) => "HE", (Grenade.Flash, 1) => "flash", (Grenade.Flash, _) => "flashes", (_, 1) => "decoy", _ => "decoys" }}";
        string[] parts = AtOnce.Select(p => Name(p.Key, p.Value)).ToArray();
        return parts.Length switch { 0 => "no grenades", 1 => parts[0], _ => string.Join(", ", parts.Take(parts.Length - 1)) + " and " + parts[^1] };
    }

    public static string Economy(string name) => name switch { "full" => "full buy", "semi" => "half buy", "force-buy" => "force buy", "eco" => "eco", "pistol" => "pistol round", _ => name };
}
