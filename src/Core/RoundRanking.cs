using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What was measured of a round. All times are the CPU time of a frame.</summary>
public sealed record RankedRound
{
    public int Round { get; init; }
    /// <summary>1 is the heaviest. Rounds that are closer than their errors share one. Null when there is none, and <see cref="NoRank"/> says why.</summary>
    public int? Rank { get; init; }
    /// <summary>The average of its heaviest seconds in a row. Only this decides the rank.</summary>
    public double HeavyMs { get; init; }
    /// <summary>The second in which they begin. 0 is when the players can move.</summary>
    public int HeavyFrom { get; init; }
    /// <summary>What 1 of 100 frames is slower than, in its five worst seconds.</summary>
    public double WorstMs { get; init; }
    /// <summary>The usual frame of the whole round.</summary>
    public double UsualMs { get; init; }
    /// <summary>The true value is most likely not further away than this.</summary>
    public double ErrorMs { get; init; }
    /// <summary>How often its heaviest seconds were played. With one playback nobody can tell whether another program was in the way.</summary>
    public int Passes { get; init; }
    public string NoRank { get; init; } = "";
    /// <summary>Some of its heaviest seconds stand out from the ones around them. That can be a fight or another program, and only another playback can tell.</summary>
    public bool Doubtful { get; init; }
    /// <summary>The average of all playbacks, without what another program did.</summary>
    public IReadOnlyList<RoundSecond> Seconds { get; init; } = Array.Empty<RoundSecond>();
}

/// <summary>Makes the ranking out of the playbacks. The same playbacks always give the same ranking.</summary>
public static class RoundRanker
{
    /// <summary>So many seconds in a row count. A fixed length keeps a long round from winning by being long.</summary>
    public const int HeavySeconds = 10;
    /// <summary>How much of ten seconds the graphics card may be the limit.</summary>
    const double GpuShare = 0.3;
    /// <summary>What two playbacks of a round differ by, before enough were measured to know it. It counts like two measured differences.</summary>
    const double UsualError = 0.01, UsualWeight = 2;
    /// <summary>With so few playbacks, three times the usual difference holds the true value in more than nine of ten rounds.</summary>
    const double Sure = 3;
    /// <summary>The least by which one playback has to be above the others before it is not believed, and by which the heaviest seconds have to stand out before the round is played again.</summary>
    const double LeastJump = 0.04, Doubt = 0.02;

    /// <param name="rounds">The rounds 1 to this number. Those without a playback are in the result too.</param>
    public static IReadOnlyList<RankedRound> Rank(IReadOnlyList<RoundPass> passes, int rounds) => Rank(passes, Enumerable.Range(1, rounds).ToList());

    /// <param name="rounds">The numbers of the rounds that can be ranked.</param>
    public static IReadOnlyList<RankedRound> Rank(IReadOnlyList<RoundPass> passes, IReadOnlyList<int> rounds)
    {
        List<RoundPass> good = passes.Where(p => p.Role != RoundRole.WarmUp && p.Seconds.Count > 0).OrderBy(p => p.Order).ToList(); Dictionary<RoundPass, double> speed = Drift(good);
        var steady = good.ToDictionary(p => p, p => p.Seconds.ToDictionary(s => s.Second, s => s with { CpuMs = s.CpuMs / speed[p], WorstMs = s.WorstMs / speed[p] }));
        double jump = Jump(good, steady); var found = new Dictionary<int, Round>();
        foreach (int number in rounds.Distinct()) { List<RoundPass> mine = good.Where(p => p.Round == number).ToList(); if (mine.Count > 0) found[number] = new Round(mine.Select(p => steady[p]).ToList(), jump); }
        // how far the playbacks of a round are from each other. The reference is not asked, because its playbacks were made equal
        var references = new HashSet<int>(good.Where(p => p.Role == RoundRole.Reference).Select(p => p.Round)); double sum = UsualWeight * UsualError * UsualError, count = UsualWeight;
        foreach (var r in found.Where(f => !references.Contains(f.Key) && f.Value.EachPass.Count > 1)) { double middle = r.Value.EachPass.Average(); sum += r.Value.EachPass.Sum(v => (v / middle - 1) * (v / middle - 1)); count += r.Value.EachPass.Count - 1; }
        double apart = Math.Sqrt(sum / count);

        List<RankedRound> all = rounds.Distinct().Select(number =>
        {
            if (!found.TryGetValue(number, out Round? r)) return new RankedRound { Round = number, NoRank = "Not measured yet" };
            bool single = r.Count == 1; double error = Sure * apart * r.Heavy / Math.Sqrt(r.Count) + (single ? r.Outstanding : 0);
            return new RankedRound
            {
                Round = number, HeavyMs = r.Heavy, HeavyFrom = r.HeavyFrom, WorstMs = r.Seconds.Select(s => s.WorstMs).OrderByDescending(v => v).Take(5).Average(), UsualMs = Middle(r.Seconds.Select(s => s.CpuMs)), ErrorMs = error, Passes = r.Count, Seconds = r.Seconds,
                Doubtful = single && r.Outstanding > Doubt * r.Heavy, NoRank = Windows(r.Seconds).Max(w => w.Average(s => s.GpuBound)) > GpuShare ? "The graphics card was the limit, so the CPU time says little" : ""
            };
        }).ToList();

        var ranks = new Dictionary<int, int>(); RankedRound? first = null; int place = 0, shared = 0;
        foreach (RankedRound r in all.Where(r => r.NoRank.Length == 0).OrderByDescending(r => r.HeavyMs).ThenBy(r => r.Round))
        {
            place++; if (first == null || first.HeavyMs - r.HeavyMs > Math.Sqrt(first.ErrorMs * first.ErrorMs + r.ErrorMs * r.ErrorMs)) { first = r; shared = place; } // each is only compared with the first one of its rank, or small steps would add up
            ranks[r.Round] = shared;
        }
        return all.Select(r => ranks.TryGetValue(r.Round, out int rank) ? r with { Rank = rank } : r).OrderBy(r => r.Rank ?? int.MaxValue).ThenByDescending(r => r.HeavyMs).ThenBy(r => r.Round).ToList();
    }

    /// <summary>
    /// How much slower than usual the PC was in each playback, such as 1.02. The reference round tells it, and between two of its playbacks the change is taken as even. Each
    /// playback is compared second by second, and the middle one of all these comparisons counts, so another program that was in the way for some seconds changes nothing.
    /// </summary>
    internal static Dictionary<RoundPass, double> Drift(IReadOnlyList<RoundPass> passes)
    {
        List<RoundPass> references = passes.Where(p => p.Role == RoundRole.Reference).ToList(); if (references.Count == 0) return passes.ToDictionary(p => p, _ => 1.0);
        Dictionary<int, double> usual = references.SelectMany(p => p.Seconds).GroupBy(s => s.Second).ToDictionary(g => g.Key, g => Middle(g.Select(s => s.CpuMs)));
        var known = references.ToDictionary(p => p, p => Middle(p.Seconds.Select(s => s.CpuMs / usual[s.Second]))); double all = known.Values.Average();
        return passes.ToDictionary(p => p, p =>
        {
            RoundPass? before = references.LastOrDefault(r => r.Session == p.Session && r.Order <= p.Order), after = references.FirstOrDefault(r => r.Session == p.Session && r.Order >= p.Order); if (before == null && after == null) return 1.0;
            double a = known[before ?? after!], b = known[after ?? before!], length = after == null || before == null ? 0 : after.At - before.At; return (length <= 0 ? a : a + (b - a) * Math.Max(0, Math.Min(1, (p.At - before!.At) / length))) / all;
        });
    }

    /// <summary>How far one playback has to be above the others, as a share, before another program is the reason. It depends on how steady this PC is.</summary>
    static double Jump(IEnumerable<RoundPass> passes, Dictionary<RoundPass, Dictionary<int, RoundSecond>> steady)
    {
        List<double> apart = passes.GroupBy(p => p.Round).Where(g => g.Count() > 1).SelectMany(g => g.SelectMany(p => steady[p].Values).GroupBy(s => s.Second).Where(s => s.Count() > 1).SelectMany(s => { double middle = Middle(s.Select(v => v.CpuMs)); return s.Select(v => Math.Abs(v.CpuMs / middle - 1)); })).ToList();
        return Math.Max(LeastJump, apart.Count == 0 ? 0 : 4 * 1.48 * Middle(apart));
    }

    static double Middle(IEnumerable<double> values) { double[] v = values.OrderBy(x => x).ToArray(); return v.Length == 0 ? 0 : (v[(v.Length - 1) / 2] + v[v.Length / 2]) / 2; }

    /// <summary>All stretches of ten seconds without a gap. A round that is shorter is one stretch.</summary>
    static IEnumerable<IReadOnlyList<RoundSecond>> Windows(IReadOnlyList<RoundSecond> seconds)
    {
        bool any = false;
        for (int i = 0; i + HeavySeconds <= seconds.Count; i++) if (seconds[i + HeavySeconds - 1].Second - seconds[i].Second == HeavySeconds - 1) { any = true; yield return new ArraySegment<RoundSecond>(seconds as RoundSecond[] ?? seconds.ToArray(), i, HeavySeconds); }
        if (!any) yield return seconds;
    }

    /// <summary>All playbacks of one round together.</summary>
    sealed class Round
    {
        public readonly RoundSecond[] Seconds; public readonly int Count, HeavyFrom; public readonly double Heavy;
        /// <summary>What each playback alone says about the heaviest seconds.</summary>
        public readonly List<double> EachPass = new();
        /// <summary>How much of the heaviest seconds is above what the seconds around them have, in milliseconds.</summary>
        public readonly double Outstanding;

        public Round(List<Dictionary<int, RoundSecond>> passes, double jump)
        {
            var trusted = new Dictionary<int, List<RoundSecond>>();
            foreach (int second in passes.SelectMany(p => p.Keys).Distinct())
            {
                List<RoundSecond> all = passes.Where(p => p.ContainsKey(second)).Select(p => p[second]).OrderBy(s => s.CpuMs).ToList(); double low = all.Count > 2 ? all[(all.Count - 1) / 2].CpuMs : all[0].CpuMs; // nothing makes a CPU faster than it is, so of two the lower one is right
                trusted[second] = all.Where(s => s.CpuMs <= low * (1 + jump)).ToList();
            }
            Seconds = trusted.OrderBy(t => t.Key).Select(t => new RoundSecond(t.Key, (int)Math.Round(t.Value.Average(s => s.Frames)), t.Value.Average(s => s.CpuMs), t.Value.Average(s => s.WorstMs), t.Value.Average(s => s.GpuMs), t.Value.Average(s => s.GpuBound))).ToArray();
            IReadOnlyList<RoundSecond> heavy = Windows(Seconds).OrderByDescending(w => w.Average(s => s.CpuMs)).First(); Heavy = heavy.Average(s => s.CpuMs); HeavyFrom = heavy[0].Second; Count = passes.Count(p => 2 * heavy.Count(s => p.ContainsKey(s.Second)) >= heavy.Count); // a repeat ends after the seconds it is for
            foreach (var p in passes)
            {
                double[] ratio = heavy.Where(s => p.TryGetValue(s.Second, out RoundSecond? mine) && trusted[s.Second].Contains(mine)).Select(s => p[s.Second].CpuMs / s.CpuMs).ToArray(); if (ratio.Length * 2 >= heavy.Count) EachPass.Add(Heavy * ratio.Average());
            }
            Outstanding = heavy.Average(s => { double around = Middle(Seconds.Where(o => Math.Abs(o.Second - s.Second) <= 5).Select(o => o.CpuMs)); return s.CpuMs > around * (1 + LeastJump / 2) ? s.CpuMs - around : 0; });
        }
    }
}

/// <summary>Decides what is played next. It only looks at what is there, so it goes on after a stop just as after a playback.</summary>
public static class RoundSchedule
{
    /// <summary>So many of the heaviest rounds are played three times.</summary>
    public const int Heaviest = 5; public const int Playbacks = 3;
    /// <summary>For jumping, the time before the players can move, and reading the recording.</summary>
    const double Between = 8, StartSeconds = 75, RepeatShare = 0.65; // a repeat ends after the heaviest seconds

    /// <summary>All rounds once: every other one through the demo, then those that were left out. A round late in the match is then not also one of a later, warmer PC. Only one jump goes back, and those are slow.</summary>
    public static IReadOnlyList<int> First(IReadOnlyList<int> rounds) => rounds.Where((_, i) => i % 2 == 0).Concat(rounds.Where((_, i) => i % 2 == 1)).ToList();
    public static IReadOnlyList<int> First(int rounds) => First(Enumerable.Range(1, rounds).ToList());

    /// <summary>The heaviest ones forwards and then backwards, so that a PC that changes evenly does the same to all of them.</summary>
    public static IReadOnlyList<int> Repeats(IReadOnlyList<RankedRound> ranked) { int[] five = Top(ranked).Select(r => r.Round).OrderBy(r => r).ToArray(); return five.Concat(five.Reverse()).ToList(); }
    static IEnumerable<RankedRound> Top(IReadOnlyList<RankedRound> ranked) => ranked.Where(r => r.Rank != null).OrderByDescending(r => r.HeavyMs).Take(Heaviest);

    /// <summary>The round that is played again and again: a short one, because it costs time each time, but long enough to be compared.</summary>
    /// <param name="lengths">The seconds of each round.</param>
    public static int Reference(IReadOnlyDictionary<int, double> lengths) => lengths.OrderBy(r => r.Value >= 40 ? 0 : 1).ThenBy(r => r.Value >= 40 ? r.Value : -r.Value).ThenBy(r => r.Key).First().Key;

    /// <summary>
    /// The round that is played next, why, and the second in which it can end, or null when the ranking is complete. A repeat is only for the heaviest seconds, so it ends after them. It always
    /// begins with the round, because a jump into the middle of smokes and fires may not show them as they were.
    /// </summary>
    /// <param name="rounds">The rounds that can be ranked, in the order of the demo.</param>
    /// <param name="passes">Everything that was measured, also before a stop.</param>
    /// <param name="session">The CS2 that is open now.</param>
    public static (int Round, RoundRole Role, int? Until)? Next(IReadOnlyList<int> rounds, int reference, IReadOnlyList<RoundPass> passes, int session)
    {
        List<RoundPass> now = passes.Where(p => p.Session == session).OrderBy(p => p.Order).ToList(); if (now.Count == 0) return (reference, RoundRole.WarmUp, null);
        int last = now.FindLastIndex(p => p.Role == RoundRole.Reference); if (last < 0) return (reference, RoundRole.Reference, null);
        var there = passes.Where(p => p.Role != RoundRole.WarmUp).ToLookup(p => p.Round); List<int> open = First(rounds.Where(r => r != reference).ToList()).Where(r => !there.Contains(r)).ToList();
        int since = now.Count - 1 - last, half = Half(rounds.Count); (int, RoundRole, int?) again = (reference, RoundRole.Reference, null); if (since >= half) return again;
        if (open.Count > 0) return (open[0], RoundRole.First, null);
        if (since > 0 && now[now.Count - 1].Role == RoundRole.First) return again; // before anything is repeated, it is known which rounds are worth it
        if (Repeat(rounds, passes) is RankedRound more) return (more.Round, RoundRole.Repeat, more.HeavyFrom + RoundRanker.HeavySeconds + 2);
        return since > 0 ? again : null;
    }

    /// <summary>After so many other rounds the reference is played again.</summary>
    static int Half(int rounds) => Math.Max(3, rounds / 2);

    static RankedRound? Repeat(IReadOnlyList<int> rounds, IReadOnlyList<RoundPass> passes)
    {
        if (passes.Count(p => p.Role == RoundRole.Repeat) >= MostRepeats(rounds.Count)) return null; IReadOnlyList<RankedRound> ranked = RoundRanker.Rank(passes, rounds);
        List<RankedRound> few = Top(ranked).Where(r => r.Passes < Playbacks).ToList(); int least = few.Count > 0 ? few.Min(r => r.Passes) : 0;
        RankedRound[] five = few.Where(r => r.Passes == least).OrderBy(r => r.Round).ToArray(); if (five.Length > 0) return least % 2 == 1 ? five[0] : five[five.Length - 1];
        return ranked.Where(r => r.Doubtful && r.NoRank.Length == 0).OrderByDescending(r => r.HeavyMs).FirstOrDefault();
    }

    /// <summary>A PC on which something always runs must not measure for hours.</summary>
    static int MostRepeats(int rounds) => Heaviest * (Playbacks - 1) + rounds;

    /// <summary>How many playbacks are most likely left, and how many minutes they take. A few more come when another program was in the way.</summary>
    /// <param name="passes">What was measured before a stop. Empty for a new measurement.</param>
    public static (int Passes, double Minutes) Left(IReadOnlyDictionary<int, double> lengths, IReadOnlyList<RoundPass> passes)
    {
        double reference = lengths[Reference(lengths)], usual = lengths.Values.Average(); var there = new HashSet<int>(passes.Where(p => p.Role != RoundRole.WarmUp).Select(p => p.Round)) { Reference(lengths) }; double[] first = lengths.Where(l => !there.Contains(l.Key)).Select(l => l.Value).ToArray();
        int repeats = Math.Max(0, Math.Min(lengths.Count, Heaviest) * (Playbacks - 1) - passes.Count(p => p.Role == RoundRole.Repeat)), fixed1 = 3 + (first.Length > 0 ? 1 : 0) + (first.Length > Half(lengths.Count) ? 1 : 0), all = fixed1 + first.Length + repeats;
        return (all, (StartSeconds + fixed1 * reference + first.Sum() + repeats * usual * RepeatShare + all * Between) / 60);
    }

    /// <summary>How long all of it takes.</summary>
    public static double Minutes(DemoMatch match) => Left(Lengths(match), Array.Empty<RoundPass>()).Minutes;

    /// <summary>The seconds of each round in which the player is, from when the players can move.</summary>
    public static Dictionary<int, double> Lengths(DemoMatch match, string player = "") => match.Rounds.Where(r => !match.Plays(player) || r.Has(player)).GroupBy(r => r.Number).ToDictionary(g => g.Key, g => (g.First().To - g.First().From) / match.TickRate);
}
