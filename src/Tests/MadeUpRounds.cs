using System;
using System.Collections.Generic;
using System.Linq;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>
/// A made-up match whose true load is known for every second, and a made-up PC that plays it. It shows whether a method of ranking is steady and finds the true order, and
/// says nothing about what CS2 costs.
/// </summary>
sealed class MadeUpMatch
{
    public const double Rate = 64;
    /// <summary>The CPU time of a frame in each second, on a PC that is as cold as at the start.</summary>
    public List<double[]> Load { get; } = new();
    /// <summary>The same for the graphics card.</summary>
    public List<double[]> Gpu { get; } = new();
    public IReadOnlyList<int> Rounds => Enumerable.Range(1, Load.Count).ToList();

    public MadeUpMatch(int seed, int rounds = 22)
    {
        var r = new Random(seed); for (int i = 0; i < rounds; i++) { (double[] cpu, double[] gpu) = Round(r, r.Next(35, 115)); Load.Add(cpu); Gpu.Add(gpu); }
    }

    /// <summary>Smokes, fires, players in view, shots and the place on the map all cost something, and a round with little money has fewer of them.</summary>
    static (double[] Cpu, double[] Gpu) Round(Random r, int length)
    {
        double money = r.NextDouble() is var m && m < 0.2 ? 0.3 : m < 0.4 ? 0.6 : 1, waves = 3 + 6 * r.NextDouble(), at = 6 * r.NextDouble(), alive = 10; var cpu = new double[length]; var gpu = new double[length]; double view = 2;
        (double Cpu, double Gpu, int Seconds, double Usual)[] kinds = { (0.045, 0.12, 22, 7), (0.12, 0.10, 7, 3), (0.10, 0.05, 2, 4), (0.02, 0.02, 1, 5) }; var thrown = new double[2, length];
        foreach (var k in kinds) for (int n = 0; n < k.Usual * money * (0.6 + 0.8 * r.NextDouble()); n++) { int from = r.Next(5, Math.Max(6, length - 5)); for (int t = from; t < Math.Min(length, from + k.Seconds); t++) { thrown[0, t] += k.Cpu; thrown[1, t] += k.Gpu; } }
        for (int t = 0; t < length; t++)
        {
            if (r.NextDouble() < 7.0 / length) alive = Math.Max(2, alive - 1); view = Math.Max(0, Math.Min(5, view + 1.6 * (r.NextDouble() - 0.5))); double shots = r.NextDouble() < 0.25 ? r.Next(2, 14) : 0;
            cpu[t] = Math.Max(1.2, 2 + thrown[0, t] + 0.13 * view * alive / 10 + 0.012 * shots + 0.045 * alive + 0.17 * Math.Sin(at + waves * t / length)); gpu[t] = 1.1 + thrown[1, t];
        }
        return (cpu, gpu);
    }

    /// <summary>What the best possible measurement would say.</summary>
    public double True(int round, int seconds = RoundRanker.HeavySeconds) => Heaviest(Load[round - 1], seconds).Load;
    public static (double Load, int From) Heaviest(double[] load, int seconds = RoundRanker.HeavySeconds) => load.Length <= seconds ? (load.Average(), 0) : Enumerable.Range(0, load.Length - seconds + 1).Select(i => (load.Skip(i).Take(seconds).Average(), i)).OrderByDescending(w => w.Item1).First();
}

/// <summary>A PC on which other programs run, that gets warmer and changes its clock, and that is never twice the same.</summary>
sealed class MadeUpPc
{
    readonly Random random; readonly List<(double Until, double Factor)> clocks = new();
    /// <summary>How much slower it is when it is warm, and after how many minutes it has most of that.</summary>
    public double Warming { get; init; } = 0.03; public double WarmAfter { get; init; } = 15;
    /// <summary>How far the clock goes from its middle, and for how many minutes it stays there.</summary>
    public double Clock { get; init; } = 0.01; public double ClockStays { get; init; } = 6;
    /// <summary>Another program is in the way once in so many seconds. 0 is never.</summary>
    public double Noise { get; init; } = 45;
    /// <summary>This PC on this day, after this start of Windows.</summary>
    public double Day { get; init; } = 1;
    /// <summary>More of the same for one playback: the second it begins, how long, and how much in milliseconds.</summary>
    public Func<int, (int From, int Seconds, double Ms)?>? Disturb { get; init; }
    public double Now { get; private set; } = 5_000_000; double Begun { get; } = 5_000_000;

    public MadeUpPc(int seed) => random = new Random(seed);

    double Normal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    double Speed(double at)
    {
        while (clocks.Count == 0 || clocks[clocks.Count - 1].Until < at) clocks.Add(((clocks.Count == 0 ? Begun : clocks[clocks.Count - 1].Until) + 60000 * ClockStays * (0.5 + random.NextDouble()), 1 + Clock * (2 * random.NextDouble() - 1)));
        return Day * (1 + Warming * (1 - Math.Exp(-(at - Begun) / 60000 / WarmAfter))) * clocks.First(c => c.Until >= at).Factor;
    }

    /// <summary>Plays a round from three seconds before it and records its frames, as CS2 and the recorder do.</summary>
    public (Frame[] Frames, PartClock Part) Play(MadeUpMatch m, int round, int order, int? until = null)
    {
        double[] load = m.Load[round - 1], gpu = m.Gpu[round - 1], burst = new double[load.Length]; Now += 5000; double begin = Now, zero = begin + 3000, length = Math.Min(load.Length, until ?? load.Length), end = zero + 1000 * length, tick = begin; var frames = new List<Frame>(load.Length * 420);
        for (double at = 0; Noise > 0 && (at -= Noise * Math.Log(1 - random.NextDouble())) < load.Length;) { double more = 0.15 + 0.95 * random.NextDouble(); for (int s = (int)at, n = random.Next(1, 5); n > 0 && s < burst.Length; n--, s++) burst[s] += more; }
        if (Disturb?.Invoke(order) is (int from, int seconds, double ms)) for (int s = from; s < Math.Min(burst.Length, from + seconds); s++) burst[s] += ms;
        double[] own = load.Select(_ => 1 + 0.01 * Normal()).ToArray(); double speed = Speed(begin); // what the game makes up itself, such as falling bodies, is never quite the same
        for (double at = begin; at < end;)
        {
            int s = (int)Math.Floor((at - zero) / 1000); double usual = s < 0 ? load[0] * 1.4 : load[s] * own[s] + burst[s], cpu = usual * speed * Math.Exp(0.10 * Normal()); // after a jump everything is slow
            if (at >= tick) { tick += 1000 / Rate; cpu *= 1.35; } if (random.NextDouble() < 0.0001) cpu += 3 + 25 * random.NextDouble(); // a game tick, and a stutter
            double card = (s < 0 ? gpu[0] : gpu[s]) * (0.95 + 0.1 * random.NextDouble()), time = Math.Max(cpu * 1.03, card);
            frames.Add(new Frame { Time = at, FrameTime = time, CpuBusy = cpu, GpuBusy = card, Latency = time + 1, Chain = "0x1", Mode = "Flip" }); at += time;
        }
        Now = end; double before = 64 * 1000; return (frames.ToArray(), new PartClock(before - 3 * Rate, begin, before + length * Rate, end));
    }
    const double Rate = MadeUpMatch.Rate;

    /// <summary>The whole measurement as the app does it, or only its first playbacks.</summary>
    public List<RoundPass> Measure(MadeUpMatch m, int most = int.MaxValue, List<RoundPass>? earlier = null)
    {
        var passes = new List<RoundPass>(earlier ?? new()); int session = passes.Count == 0 ? 1 : passes.Max(p => p.Session) + 1, reference = RoundSchedule.Reference(m.Rounds.ToDictionary(r => r, r => (double)m.Load[r - 1].Length));
        for (int n = 0; n < most && RoundSchedule.Next(m.Rounds, reference, passes, session) is (int round, RoundRole role, var until); n++)
        {
            (Frame[] frames, PartClock part) = Play(m, round, passes.Count + 1, until); passes.Add(new RoundPass(round, passes.Count + 1, role, (part.From + part.To) / 2000, RoundLoad.Seconds(frames, part, 64 * 1000, Rate)) { Session = session });
        }
        return passes;
    }
}
