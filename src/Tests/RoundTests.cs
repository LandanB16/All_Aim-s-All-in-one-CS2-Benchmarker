using System.Globalization;
using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>The rounds of made-up matches whose true load is known. See <see cref="MadeUpMatch"/> and <see cref="MadeUpPc"/>.</summary>
public sealed class RoundTests
{
    static double[] Places(IReadOnlyList<double> values) { var place = new double[values.Count]; int n = 0; foreach (int i in Enumerable.Range(0, values.Count).OrderBy(i => values[i])) place[i] = n++; return place; }
    /// <summary>1 when both have the same order, 0 when they have nothing in common.</summary>
    static double Alike(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        double[] x = Places(a), y = Places(b); double mx = x.Average(), my = y.Average(); return x.Zip(y, (p, q) => (p - mx) * (q - my)).Sum() / Math.Sqrt(x.Sum(p => (p - mx) * (p - mx)) * y.Sum(q => (q - my) * (q - my)));
    }
    static double[] Heavy(MadeUpMatch m, IReadOnlyList<RoundPass> passes) { var all = RoundRanker.Rank(passes, m.Rounds.Count).ToDictionary(r => r.Round); return m.Rounds.Select(r => all[r].HeavyMs).ToArray(); }

    // ---------- the whole method ----------

    /// <summary>The numbers of the plan. Twelve matches of 22 rounds, each measured on two days, on a PC that gets 3 % slower while it warms up, changes its clock by 1 % and has another program in the way once in 45 s.</summary>
    [Fact]
    public void The_ranking_repeats_itself_and_finds_the_true_order()
    {
        var again = new List<double>(); var right = new List<double>(); int inside = 0, all = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            var m = new MadeUpMatch(seed); double[] truth = m.Rounds.Select(r => m.True(r)).ToArray(); List<RoundPass> one = new MadeUpPc(1000 + seed).Measure(m), two = new MadeUpPc(2000 + seed) { Day = 1.02 }.Measure(m);
            IReadOnlyList<RankedRound> a = RoundRanker.Rank(one, 22), b = RoundRanker.Rank(two, 22); double[] first = Heavy(m, one), second = Heavy(m, two); again.Add(Alike(first, second)); right.Add(Alike(first, truth));
            Assert.True(a.Take(5).Select(r => r.Round).Intersect(b.Take(5).Select(r => r.Round)).Count() >= 4, $"The heaviest five of match {seed} are {string.Join(" ", a.Take(5).Select(r => r.Round))} and {string.Join(" ", b.Take(5).Select(r => r.Round))}");
            Assert.True(b.First(r => r.Round == a[0].Round).Rank == 1 || a.First(r => r.Round == b[0].Round).Rank == 1, $"The heaviest round of match {seed} is {a[0].Round} and then {b[0].Round}");
            int heaviest = Array.IndexOf(truth, truth.Max()) + 1; Assert.Equal(1, a.First(r => r.Round == heaviest).Rank); double slower = first.Average() / truth.Average(); all += 22; inside += a.Count(r => Math.Abs(r.HeavyMs / slower - truth[r.Round - 1]) <= r.ErrorMs);
            Assert.All(a.Take(5), r => Assert.True(r.Passes >= RoundSchedule.Playbacks)); Assert.InRange(one.Count, 37, 58);
        }
        Assert.True(again.Average() >= 0.95, $"It repeats itself by {again.Average():0.000}, at worst {again.Min():0.000}"); Assert.True(right.Average() >= 0.95, $"It is like the true load by {right.Average():0.000}, at worst {right.Min():0.000}");
        Assert.True(again.Min() >= 0.9 && right.Min() >= 0.92, $"At worst {again.Min():0.000} and {right.Min():0.000}"); Assert.True(inside >= 0.9 * all, $"{inside} of {all} true values are within the error");
    }

    /// <summary>Without the drift, a PC that gets much slower would put the rounds that ran late first.</summary>
    [Theory]
    [InlineData(0.10, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.03, 0.015)]
    public void A_PC_that_gets_warmer_changes_nothing(double warming, double clock)
    {
        for (int seed = 20; seed < 23; seed++)
        {
            var m = new MadeUpMatch(seed); List<RoundPass> passes = new MadeUpPc(seed) { Warming = warming, Clock = clock, Noise = 0 }.Measure(m); double alike = Alike(Heavy(m, passes), m.Rounds.Select(r => m.True(r)).ToArray()); Assert.True(alike >= 0.95, $"{alike:0.000} with seed {seed}");
        }
    }

    /// <summary>The method of the design, before it was improved: only the five heaviest are played again. It stays here to show why every doubtful round is, too.</summary>
    [Fact]
    public void Only_repeating_the_five_heaviest_would_not_be_enough()
    {
        var again = new List<double>(); for (int seed = 0; seed < 6; seed++) { var m = new MadeUpMatch(seed); again.Add(Alike(Heavy(m, new MadeUpPc(1000 + seed).Measure(m, 25)), Heavy(m, new MadeUpPc(2000 + seed).Measure(m, 25)))); } // each round once
        Assert.True(again.Average() < 0.9, $"{again.Average():0.000}");
    }

    // ---------- single dangers ----------

    [Theory]
    [InlineData(4, 0.6)]
    [InlineData(8, 1.0)]
    [InlineData(2, 5.0)]
    public void Another_program_in_one_playback_does_not_move_a_round_by_more_than_its_error(int seconds, double ms)
    {
        var m = new MadeUpMatch(3); List<RoundPass> clean = new MadeUpPc(7) { Noise = 0 }.Measure(m); IReadOnlyList<RankedRound> usual = RoundRanker.Rank(clean, 22);
        foreach (RoundPass hit in clean.Where(p => p.Role is RoundRole.First or RoundRole.Repeat).Where((_, i) => i % 3 == 0))
        {
            RankedRound before = usual.First(r => r.Round == hit.Round); int from = before.HeavyFrom + 1; List<RoundPass> dirty = clean.Select(p => p == hit ? p with { Seconds = p.Seconds.Select(s => s.Second >= from && s.Second < from + seconds ? s with { CpuMs = s.CpuMs + ms } : s).ToList() } : p).ToList();
            RankedRound after = RoundRanker.Rank(dirty, 22).First(r => r.Round == hit.Round); if (after.Passes == 1 && seconds > 5) { Assert.True(after.HeavyMs > before.HeavyMs); continue; } // one playback alone cannot tell this from a long fight, so the measurement plays such a round again when it is among the heaviest
            Assert.True(Math.Abs(after.HeavyMs - before.HeavyMs) <= after.ErrorMs || after.Passes == 1 && after.Doubtful /* and so it is played again */, $"Round {hit.Round}, played {after.Passes} times: {before.HeavyMs:0.000} and then {after.HeavyMs:0.000} +- {after.ErrorMs:0.000}");
        }
    }

    /// <summary>The disturbed playback puts an easy round to the front. It is played again, and then it is where it belongs.</summary>
    [Fact]
    public void A_round_that_only_looks_heavy_is_played_again()
    {
        var m = new MadeUpMatch(4); int easy = m.Rounds.OrderBy(r => m.True(r)).ElementAt(5), at = -1; var pc = new MadeUpPc(8) { Noise = 0 }; int order = pc.Measure(m).First(p => p.Round == easy).Order; pc = new MadeUpPc(8) { Noise = 0, Disturb = n => n == order ? (12, 9, 2.5) : null }; List<RoundPass> passes = pc.Measure(m);
        IReadOnlyList<RankedRound> once = RoundRanker.Rank(passes.Where(p => p.Role != RoundRole.Repeat).ToList(), 22); Assert.Equal(easy, once[0].Round); at = RoundRanker.Rank(passes, 22).Select(r => r.Round).ToList().IndexOf(easy); Assert.InRange(at, 11, 21);
    }

    static RoundPass Pass(int order, int round, RoundRole role, double at, params double[] ms) => new(round, order, role, at, ms.Select((v, i) => new RoundSecond(i, 400, v, v * 1.4, 1, 0)).ToList());
    static double[] Flat(int seconds, double ms) => Enumerable.Repeat(ms, seconds).ToArray();

    [Fact]
    public void A_long_round_does_not_win_by_its_length_and_ten_seconds_decide()
    {
        double[] peak = Flat(40, 2); for (int s = 20; s < 30; s++) peak[s] = 3; double[] sharp = Flat(40, 2); sharp[7] = 8;
        IReadOnlyList<RankedRound> r = RoundRanker.Rank(new[] { Pass(1, 1, RoundRole.First, 0, Flat(110, 2.5)), Pass(2, 2, RoundRole.First, 0, Flat(35, 2.5)), Pass(3, 3, RoundRole.First, 0, peak), Pass(4, 4, RoundRole.First, 0, sharp), Pass(5, 5, RoundRole.First, 0, 2.8, 2.8, 2.8) }, 5);
        Assert.Equal((3, 1, 3.0, 20), (r[0].Round, r[0].Rank, Math.Round(r[0].HeavyMs, 6), r[0].HeavyFrom)); Assert.Equal(r.First(x => x.Round == 1).HeavyMs, r.First(x => x.Round == 2).HeavyMs, 9); Assert.Equal(r.First(x => x.Round == 1).Rank, r.First(x => x.Round == 2).Rank);
        Assert.Equal(2.6, r.First(x => x.Round == 4).HeavyMs, 6); Assert.True(r.First(x => x.Round == 4).Doubtful); Assert.False(r[0].Doubtful); Assert.Equal((2.8, 0), (Math.Round(r.First(x => x.Round == 5).HeavyMs, 6), r.First(x => x.Round == 5).HeavyFrom)); // a round of three seconds is all there is
        Assert.Equal((2.0, 2.8), (r[0].UsualMs, Math.Round(r.First(x => x.Round == 2).WorstMs / 1.25, 6)));
    }

    [Fact]
    public void A_round_that_the_graphics_card_held_back_has_no_rank_and_says_why()
    {
        var m = new MadeUpMatch(5); int bright = m.Rounds.OrderByDescending(r => m.True(r)).First(); for (int s = 10; s < 25; s++) m.Gpu[bright - 1][s] = 6; List<RoundPass> passes = new MadeUpPc(9) { Noise = 0 }.Measure(m); IReadOnlyList<RankedRound> all = RoundRanker.Rank(passes, 22);
        RankedRound r = all[21]; Assert.Equal((bright, null, "The graphics card was the limit, so the CPU time says little"), (r.Round, r.Rank, r.NoRank)); Assert.InRange(r.Seconds.First(s => s.Second == 15).GpuBound, 0.95, 1); Assert.All(all.Take(21), o => Assert.NotNull(o.Rank)); Assert.Equal(1, passes.Count(p => p.Round == bright && p.Role is RoundRole.First or RoundRole.Repeat && p.Round == bright)); // it is not worth another playback
    }

    [Fact]
    public void Rounds_within_the_error_share_a_rank()
    {
        IReadOnlyList<RankedRound> r = RoundRanker.Rank(new[] { Pass(1, 1, RoundRole.First, 0, Flat(20, 3)), Pass(2, 2, RoundRole.First, 0, Flat(20, 2.95)), Pass(3, 3, RoundRole.First, 0, Flat(20, 2.88)), Pass(4, 4, RoundRole.First, 0, Flat(20, 2.7)) }, 4);
        Assert.Equal(new int?[] { 1, 1, 1, 4 }, r.Select(x => x.Rank)); double error = r[0].ErrorMs; Assert.Equal(0.09, error, 6); // one playback, and nothing is known about this PC yet
        r = RoundRanker.Rank(Enumerable.Range(0, 5).SelectMany(n => new[] { Pass(2 * n + 1, 1, RoundRole.Repeat, 0, Flat(20, 3)), Pass(2 * n + 2, 2, RoundRole.Repeat, 0, Flat(20, 2.95)) }).ToList(), 2); Assert.Equal(new int?[] { 1, 2 }, r.Select(x => x.Rank)); Assert.True(r[0].ErrorMs < error / 3); // five times the same is a steady PC
    }

    [Fact]
    public void The_reference_takes_the_drift_out_and_a_new_start_of_CS2_has_its_own()
    {
        RoundPass Slow(int order, int round, RoundRole role, double at, double by, int session = 1) => Pass(order, round, role, at, Flat(20, (round == 1 ? 2 : 3) * by)) with { Session = session };
        RoundPass[] all = { Slow(1, 1, RoundRole.WarmUp, 0, 5), Slow(2, 1, RoundRole.Reference, 100, 1), Slow(3, 2, RoundRole.First, 150, 1.05), Slow(4, 1, RoundRole.Reference, 200, 1.1), Slow(5, 1, RoundRole.WarmUp, 10, 7, 2), Slow(6, 1, RoundRole.Reference, 50, 1.2, 2), Slow(7, 2, RoundRole.Repeat, 90, 1.2, 2) };
        IReadOnlyList<RankedRound> r = RoundRanker.Rank(all, 2); Assert.Equal((3.3, 2.2), (Math.Round(r[0].HeavyMs, 6), Math.Round(r[1].HeavyMs, 6))); Assert.Equal((2, 3), (r[0].Passes, r[1].Passes)); // as on the average of what this PC was
    }

    [Fact]
    public void A_stop_keeps_what_is_finished_and_the_next_measurement_goes_on()
    {
        var m = new MadeUpMatch(6); var pc = new MadeUpPc(10); List<RoundPass> some = pc.Measure(m, 9); IReadOnlyList<RankedRound> r = RoundRanker.Rank(some, 22); int there = r.Count(x => x.Rank != null); Assert.Equal(8, there); Assert.Equal(14, r.Count(x => x.NoRank == "Not measured yet" && x.Rank == null && x.Passes == 0));
        List<RoundPass> all = new MadeUpPc(11) { Day = 1.03 }.Measure(m, earlier: some); Assert.Equal(new[] { RoundRole.WarmUp, RoundRole.Reference }, all.Where(p => p.Session == 2).Take(2).Select(p => p.Role)); Assert.Equal(all.Count(p => p.Role == RoundRole.First), all.Where(p => p.Role == RoundRole.First).Select(p => p.Round).Distinct().Count());
        Assert.All(RoundRanker.Rank(all, 22), x => Assert.NotNull(x.Rank)); Assert.True(Alike(Heavy(m, all), m.Rounds.Select(x => m.True(x)).ToArray()) >= 0.95); Assert.Null(RoundSchedule.Next(m.Rounds, all[0].Round, all, 2));
        foreach (int stop in new[] { 0, 1, 2 }) Assert.Equal(stop == 2 ? 1 : 0, RoundRanker.Rank(all.Take(stop).ToList(), 22).Count(x => x.Rank != null)); // also after the warm-up only
    }

    [Fact]
    public void The_same_playbacks_give_the_same_ranking()
    {
        var m = new MadeUpMatch(7); List<RoundPass> passes = new MadeUpPc(12).Measure(m); static string Show(IReadOnlyList<RankedRound> r) => string.Join("\n", r.Select(x => FormattableString.Invariant($"{x.Round} {x.Rank} {x.HeavyMs:R} {x.HeavyFrom} {x.WorstMs:R} {x.UsualMs:R} {x.ErrorMs:R} {x.Passes}")));
        string once = Show(RoundRanker.Rank(passes, 22)); Assert.Equal(once, Show(RoundRanker.Rank(passes, 22))); Assert.Equal(once, Show(RoundRanker.Rank(passes.AsEnumerable().Reverse().ToList(), 22)));
    }

    // ---------- the order ----------

    [Fact]
    public void The_order_costs_few_jumps_back_and_is_fair()
    {
        Assert.Equal(new[] { 1, 3, 5, 7, 2, 4, 6 }, RoundSchedule.First(7)); Assert.Equal(new[] { 2, 4, 9, 9, 4, 2 }, RoundSchedule.Repeats(new[] { 9, 2, 4 }.Select((n, i) => new RankedRound { Round = n, Rank = i + 1, HeavyMs = 5 - i }).Append(new RankedRound { Round = 5 }).ToList()));
        Assert.Equal(3, RoundSchedule.Reference(new Dictionary<int, double> { [1] = 20, [2] = 90, [3] = 45, [4] = 60 })); Assert.Equal(2, RoundSchedule.Reference(new Dictionary<int, double> { [1] = 20, [2] = 35 }));
        var m = new MadeUpMatch(8); List<RoundPass> all = new MadeUpPc(13) { Noise = 0 }.Measure(m); Assert.Equal((RoundRole.WarmUp, RoundRole.Reference, RoundRole.Reference), (all[0].Role, all[1].Role, all[^1].Role)); int first = all.FindIndex(p => p.Role == RoundRole.First), end = all.FindLastIndex(p => p.Role == RoundRole.First);
        Assert.Single(all.GetRange(first, end - first), p => p.Role == RoundRole.Reference); Assert.Equal(RoundRole.Reference, all[end + 1].Role); Assert.InRange(RoundSchedule.Left(m.Rounds.ToDictionary(r => r, r => (double)m.Load[r - 1].Length), Array.Empty<RoundPass>()).Passes, all.Count - 4, all.Count + 1);
        Assert.Equal(3, RoundSchedule.Left(m.Rounds.ToDictionary(r => r, r => 60.0), all).Passes); // only the frame around nothing
    }

    // ---------- frames to seconds ----------

    static Frame F(double at, double time, double cpu, double gpu = 1, string chain = "a") => new() { Time = at, FrameTime = time, CpuBusy = cpu, GpuBusy = gpu, Chain = chain, Mode = "Flip" };

    [Fact]
    public void Frames_belong_to_the_seconds_of_the_round_and_the_first_three_after_a_jump_never_count()
    {
        // the part begins 3 s before tick 1000, which is at 13,000 ms, and ends 4.5 s after it
        var part = new PartClock(1000 - 192, 10000, 1000 + 288, 17500); List<Frame> all = Enumerable.Range(0, 4000).Select(i => F(9000 + 2.5 * i, 2.5, i % 50 == 0 ? 30 : (9000 + 2.5 * i - 13000) / 1000 < 0 ? 99 : 1 + Math.Floor((9000 + 2.5 * i - 13000) / 1000))).ToList(); all.AddRange(Enumerable.Range(0, 50).Select(i => F(14000 + i, 1, 77, 1, "another window")));
        List<RoundSecond> s = RoundLoad.Seconds(all.ToArray(), part, 1000, 64); Assert.Equal(new[] { 0, 1, 2, 3 }, s.Select(x => x.Second)); /* the last half second is not whole */ Assert.Equal(new[] { 1.0, 2, 3, 4 }, s.Select(x => x.CpuMs)); Assert.All(s, x => Assert.Equal((400, 30, 1, 0), (x.Frames, x.WorstMs, x.GpuMs, x.GpuBound))); // the 8 stutters do not count for the usual frame
        // a jump into the middle of the round: three seconds are missing
        Assert.Equal(new[] { 3 }, RoundLoad.Seconds(all.ToArray(), new PartClock(1000, 13000, 1000 + 288, 17500), 1000, 64).Select(x => x.Second));
    }

    [Fact]
    public void A_playback_that_cannot_be_right_is_refused()
    {
        Frame[] all = Enumerable.Range(0, 4000).Select(i => F(10000 + 2.5 * i, 2.5, 2)).ToArray(); string Why(Frame[] f, PartClock p) => Assert.Throws<InvalidDataException>(() => RoundLoad.Seconds(f, p, 192, 64)).Message;
        Assert.Equal("CS2 played this part in 9.0 s instead of 7.5 s", Why(all, new PartClock(0, 10000, 480, 19000))); Assert.Equal("No frames were recorded in this part", Why(all, new PartClock(0, 90000, 480, 97500))); Assert.Equal("The recording has no CPU times", Why(all.Select(f => f with { CpuBusy = double.NaN }).ToArray(), new PartClock(0, 10000, 480, 17500)));
        Assert.Equal(1, RoundLoad.Seconds(all.Select(f => f with { GpuBusy = 2.4 }).ToArray(), new PartClock(0, 10000, 480, 17500), 192, 64)[0].GpuBound, 6);
    }

    // ---------- what is kept ----------

    const string Video = "\"video.cfg\"\n{\n\t\"setting.videocfg_shadow_quality\"\t\t\"2\"\n\t\"setting.mat_vsync\"\t\t\"1\"\n\t\"setting.msaa_samples\"\t\t\"8\"\n}\n";
    static RoundRecipe Recipe(string demo, string player = "7", string video = Video, string game = "1.42", string driver = "600") => RoundRecipe.For(demo, player, "me", video, game, driver);

    [Fact]
    public void A_ranking_is_found_again_when_the_demo_was_moved_and_renamed()
    {
        using var tmp = new TempFolder(); byte[] demo = new byte[300000]; new Random(1).NextBytes(demo); string file = tmp["a.dem"]; File.WriteAllBytes(file, demo); var m = new MadeUpMatch(9, 8); List<RoundPass> passes = new MadeUpPc(14).Measure(m); int reference = passes[0].Round; string root = tmp["results"];
        Assert.Null(RoundRanking.Load(root, file)); Assert.Null(RoundRanking.Load(root, tmp["gone.dem"])); new RoundRanking(Recipe(file), "2026-12-28T10:00:00", true, m.Rounds, reference, passes).Save(root);
        Directory.CreateDirectory(tmp["elsewhere"]); File.Move(file, tmp["elsewhere/b.dem"]); file = tmp["elsewhere/b.dem"]; File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 1)); RoundRanking r = RoundRanking.Load(root, file)!; Assert.True(r.Finished); Assert.Null(r.Old(Recipe(file))); Assert.Equal(8, r.Rounds.Count); Assert.Equal(passes.Count, r.Passes.Count);
        IReadOnlyList<RankedRound> before = RoundRanker.Rank(passes, 8); Assert.Equal(before.Select(x => (x.Round, x.Rank, x.HeavyFrom, x.Passes)), r.Rounds.Select(x => (x.Round, x.Rank, x.HeavyFrom, x.Passes))); Assert.All(before.Zip(r.Rounds, (a, b) => a.HeavyMs - b.HeavyMs), d => Assert.InRange(d, -0.0001, 0.0001)); Assert.Single(Directory.GetFiles(Path.Combine(root, "rounds")));
        demo[150000] ^= 1; File.WriteAllBytes(file, demo); Assert.Null(RoundRanking.Load(root, file)); // another demo of the same size
    }

    [Fact]
    public void What_has_changed_since_the_measurement_is_named()
    {
        using var tmp = new TempFolder(); string file = tmp.Write("a.dem", "x"); RoundRecipe then = Recipe(file); Assert.Null(then.Changed(Recipe(file))); Assert.Null(then.Changed(Recipe(file, video: Video.Replace("\"8\"", "\"4\"").Replace("mat_vsync\"\t\t\"1", "mat_vsync\"\t\t\"0")))); // these are the same in every measurement
        Assert.Equal("Changed since: CS2 (1.42, now 1.43), the graphics driver (600, now 601), shadow quality (2, now 0)", then.Changed(Recipe(file, video: Video.Replace("\"2\"", "\"0\""), game: "1.43", driver: "601"))); Assert.Null(then.Changed(Recipe(file, game: "", driver: "")));
        Assert.Equal("It was measured from the view of another player", then.Changed(Recipe(file, player: "8"))); Assert.Equal("It belongs to another demo", then.Changed(Recipe(tmp.Write("b.dem", "y")))); Assert.Equal((1280, 720, "0", "2"), (then.Width, then.Height, then.Settings["V-Sync"], then.Settings["shadow quality"]));
    }

    [Fact]
    public void A_stopped_measurement_never_takes_the_place_of_a_finished_one()
    {
        using var tmp = new TempFolder(); string file = tmp.Write("a.dem", "x"), root = tmp["results"]; var m = new MadeUpMatch(9, 8); List<RoundPass> all = new MadeUpPc(14).Measure(m), some = all.Take(5).ToList(); int reference = all[0].Round;
        RoundRanking Make(string player, string date, bool finished, List<RoundPass> p) => new(Recipe(file, player), date, finished, m.Rounds, reference, p); Make("7", "2026-12-28T10:00:00", false, some).Save(root); RoundRanking r = RoundRanking.Load(root, file, "7")!; Assert.Equal((false, "4 of 8 rounds were measured, all of them only once"), (r.Finished, r.Progress)); Assert.Equal(5, RoundRanking.Unfinished(root, file, "7")!.Passes.Count);
        Make("7", "2026-12-28T11:00:00", true, all).Save(root); Assert.Null(RoundRanking.Unfinished(root, file, "7")); Make("8", "2026-12-28T12:00:00", true, all).Save(root); Make("7", "2026-12-28T13:00:00", false, some).Save(root);
        r = RoundRanking.Load(root, file, "7")!; Assert.Equal((true, "", "2026-12-28T11:00:00"), (r.Finished, r.Progress, r.Measured)); Assert.NotNull(RoundRanking.Unfinished(root, file, "7")); Assert.NotNull(RoundRanking.Load(root, file, "8")); Assert.Null(RoundRanking.Load(root, file, "9"));
        string kept = Directory.GetFiles(Path.Combine(root, "rounds")).Single(); File.WriteAllText(kept, File.ReadAllText(kept).Substring(0, 500)); Assert.Null(RoundRanking.Load(root, file)); Make("7", "2026-12-28T14:00:00", true, all).Save(root); Assert.NotNull(RoundRanking.Load(root, file)); // a damaged file is measured again
    }

    // ---------- the settings, the forecast, the page and the test ----------

    [Fact]
    public void The_copy_of_the_settings_makes_CS2_wait_for_nothing()
    {
        string now = GameSettings.ForRounds(Video); foreach (string line in new[] { "mat_vsync\"\t\t\"0", "r_low_latency\"\t\t\"0", "msaa_samples\"\t\t\"0", "videocfg_ao_detail\"\t\t\"0", "defaultres\"\t\t\"1280", "defaultresheight\"\t\t\"720", "videocfg_shadow_quality\"\t\t\"2" }) Assert.Single(System.Text.RegularExpressions.Regex.Matches(now, System.Text.RegularExpressions.Regex.Escape($"\"setting.{line}\"")));
        Assert.EndsWith("}\n", now); Assert.Equal(now, GameSettings.ForRounds(now)); Assert.Equal(now.Count(c => c == '{'), now.Count(c => c == '}')); foreach (string kept in new[] { "shadow", "particle", "texture_detail" }) Assert.Equal(Video.Contains(kept), now.Contains(kept)); // what also costs the CPU is not touched
        Assert.Contains("\"setting.mat_vsync\"\t\t\"0\"\n", GameSettings.ForRounds("\"setting.defaultres\" \"1920\"\n"));
    }

    static MatchRound R(int number, int length, params Effect[] effects) => new() { Number = number, From = 64000 * number, To = 64000 * number + 64 * length, EconomyT = "full", EconomyCt = "semi", BuyT = 20000, BuyCt = 9000, Effects = effects.Select(e => e with { From = 64000 * number + 64 * e.From, To = 64000 * number + 64 * e.To }).ToList() };
    static DemoMatch M(params MatchRound[] rounds) => new() { Map = "de_test", Rounds = rounds, Players = Enumerable.Range(1, 10).ToDictionary(n => $"{n}", n => $"Player {n}") };
    static Effect E(Grenade kind, double from, double to) => new(kind, from, to);

    [Fact]
    public void The_forecast_knows_smokes_fires_shots_and_players()
    {
        MatchRound quiet = R(1, 60), smokes = R(2, 60, E(Grenade.Smoke, 20, 42), E(Grenade.Smoke, 21, 43)), shots = R(3, 60) with { Shots = Enumerable.Range(0, 60).Select(s => s is >= 30 and < 40 ? 25 : 0).ToList() }, empty = quiet with { Number = 4, Deaths = Enumerable.Range(2, 9).ToDictionary(n => $"{n}", _ => quiet.From + 1) };
        IReadOnlyList<ForecastRound> f = RoundForecast.Of(M(quiet, smokes, shots, empty), ""); Assert.Equal(new int?[] { 3, 2, 1, 4 }, f.Select(r => r.Rank)); Assert.Equal((21, 30), (f[1].HeavyFrom, f[2].HeavyFrom)); Assert.Equal(60, f[0].Seconds.Count); Assert.Equal(3 + 2, f[1].Load, 6);
        f = RoundForecast.Of(M(smokes with { Deaths = new Dictionary<string, double> { ["5"] = smokes.From + 64 * 10 } }, shots with { Present = new[] { "1" } }), "5"); Assert.Equal(new int?[] { 1, null }, f.Select(r => r.Rank)); Assert.Equal(3, f[0].Load, 6); // the smokes come after the death
    }

    static RoundRanking Ranked(DemoMatch m, string player, bool finished, params (int Round, int Seconds, int From)[] rounds) => new(new RoundRecipe { Key = "k", Player = player, Game = "1.42" }, "2026-12-28T10:00:00", finished, m.Rounds.Select(r => r.Number).ToList(), rounds[0].Round, rounds.SelectMany((r, i) => Enumerable.Range(0, 3).Select(n =>
        Pass(3 * i + n + 1, r.Round, RoundRole.Repeat, 0, Enumerable.Range(0, r.Seconds).Select(s => 2 + 0.1 * (rounds.Length - i) + (s >= r.From && s < r.From + 10 ? 1 : 0)).ToArray()))).ToList());

    [Fact]
    public void A_test_takes_the_heaviest_measured_round_and_the_minute_around_its_heaviest_seconds()
    {
        DemoMatch m = M(R(1, 100, E(Grenade.Smoke, 10, 32), E(Grenade.Fire, 12, 19)), R(2, 100), R(3, 40)); RoundRanking ranking = Ranked(m, "5", true, (2, 100, 50), (1, 100, 70), (3, 40, 3)); DemoRound Pick(int round, RoundRanking? r, string player = "5") => DemoRound.SelectUtility(m, player, false, round, 60, 10, 3, r);
        Assert.Equal(1, Pick(0, null).Round); DemoRound d = Pick(0, ranking); Assert.Equal((2, 25.0, 0.0, "5"), (d.Round, d.Into, d.Over, d.Player)); /* 25 to 85 s, and 50 to 60 is in the middle */ Assert.Equal("Round 2 is number 1 of 3 measured rounds: 3.30 ms of CPU time for a frame in its heaviest 10 s, which begin 50 s into it", d.DescribeLoad(64)); Assert.StartsWith("Measured 3 times, exact to about 0.0", d.DescribeBuys());
        Assert.Equal((1, 37.0), (Pick(1, ranking).Round, Pick(1, ranking).Into)); // the round is over after 100 s, so not later than this
        Assert.Equal((3, 0.0, 20.0), (Pick(3, ranking).Round, Pick(3, ranking).Into, Pick(3, ranking).Over)); Assert.Equal((1, null), (Pick(0, ranking, "6").Round, Pick(0, ranking, "6").Ranked)); // the view of somebody else is another measurement
        Assert.Equal(2, DemoRound.SelectUtility(m, "", false, 0, 60, 10, 3, Ranked(m, "", true, (2, 100, 50))).Round); Assert.Null(DemoRound.SelectUtility(m, "", false, 3, 60, 10, 3, Ranked(m, "", true, (2, 100, 50))).Ranked);
    }

    [Fact]
    public void A_page_gets_the_rounds_with_how_they_are_known()
    {
        DemoMatch m = M(R(1, 100, E(Grenade.Smoke, 72, 90), E(Grenade.Fire, 73, 80)) with { Shots = Enumerable.Repeat(2, 100).ToList(), Deaths = new Dictionary<string, double> { ["5"] = 64000 + 64 * 90 } }, R(2, 100), R(3, 40) with { Present = new[] { "1" } }); RoundList l = RoundList.Of(m, "5", null); Assert.Equal((RoundBasis.Predicted, 1, "predicted", 1.0, 90.0), (l.Basis, l.Rounds[0].Round, l.Rounds[0].Value, l.Rounds[0].Share, l.Rounds[0].DiesAt)); Assert.EndsWith("Predicted, not measured.", l.Rounds[0].Why);
        Assert.Equal((3, null, "-", "The player is not in this round."), (l.Rounds[2].Round, l.Rounds[2].Rank, l.Rounds[2].Value, l.Rounds[2].Why)); RoundRanking ranking = Ranked(m, "5", true, (2, 100, 50), (1, 100, 70)); l = RoundList.Of(m, "5", ranking, ranking.Recipe); Assert.Equal((RoundBasis.Measured, "Measured on 28 December 2026."), (l.Basis, l.Headline));
        RoundFacts r = l.Of(1)!; Assert.Equal((2, "3.10 ms", 100, 70, 3), (r.Rank, r.Value, r.Seconds.Count, r.HeavyFrom, r.Passes)); Assert.Equal(0.2, r.Share, 6); Assert.Equal("Up to 1 smoke and 1 fire at once, 20 shots and 10 living players in the 10 s from 1:10 on.", r.Why); Assert.Equal((1, 0, 1), (r.Smokes[72], r.Smokes[91], r.Fires[79])); Assert.Equal("No smokes or fires, 10 living players in the 10 s from 0:50 on.", l.Of(2)!.Why);
        l = RoundList.Of(m, "5", ranking, ranking.Recipe with { Game = "1.43" }); Assert.Equal((RoundBasis.Old, "Measured on 28 December 2026. Changed since: CS2 (1.42, now 1.43)."), (l.Basis, l.Headline)); l = RoundList.Of(m, "5", Ranked(m, "5", false, (2, 100, 50)), null); Assert.Equal((RoundBasis.Unfinished, "Stopped on 28 December 2026: 1 of 3 rounds were measured."), (l.Basis, l.Headline)); Assert.Equal("Not measured yet.", l.Of(1)!.Why);
    }

    [Fact]
    public void Shots_are_counted_from_both_programs()
    {
        static DemoMatch From(string round, string shots) => DemoMatch.From((Json.Map)Json.Parse($$$"""{"tickrate":64,"players":{"1":{"name":"me"}},"rounds":[{"number":1,"freezeTimeEndTick":640,"endTick":800{{{round}}}}],"shots":[{{{shots}}}]}""")!);
        Assert.Equal(new[] { 2, 0, 1 }, From("", """{"roundNumber":1,"tick":641},{"roundNumber":1,"tick":700},{"roundNumber":1,"tick":790},{"roundNumber":1,"tick":600}""").Rounds[0].Shots); DemoMatch own = From(",\"shotsPerSecond\":[4,0,3]", "{\"roundNumber\":1,\"playerSteamId\":\"1\"}"); Assert.Equal(new[] { 4, 0, 3 }, own.Rounds[0].Shots); Assert.Equal(new[] { 4, 0, 3 }, DemoMatch.FromJson((Json.Map)Json.Parse(own.ToJson().ToText())!).Rounds[0].Shots); Assert.Empty(From("", "{\"roundNumber\":1,\"playerSteamId\":\"1\"}").Rounds[0].Shots);
    }

    [Fact]
    public void The_plan_of_a_ranking_is_run_like_a_test()
    {
        using var tmp = new TempFolder(); string demo = tmp.Write("a.dem", "x"); DemoMatch m = M(Enumerable.Range(1, 22).Select(n => R(n, 75)).ToArray()); BenchOptions o = new() { Demo = true, DemoFile = demo, Label = "x", DemoChoice = new DemoChoice { Player = "5", Decided = true, AsRanked = false }, Tools = new OwnTools { Frames = true } }; PlanStep s = BenchPlan.MakeRanking(o, tmp.Path, m);
        Assert.Equal((TestKind.Demo, true, 36), (s.Test, s.Request.Ranking, s.Units)); Assert.InRange(s.Seconds / 60, 45, 55); Assert.Equal(s.Request, EngineRequest.Parse(s.Request.ToText())); Assert.Equal(Path.Combine(tmp.Path, "rounds"), s.Request.Folder); Assert.Contains("Choose another", BenchPlan.NameProblem("Rounds", true)!); Assert.Null(BenchPlan.NameProblem("rounds", false));
        EngineRequest old = EngineRequest.Parse(System.Text.RegularExpressions.Regex.Replace(s.Request.ToText(), "\"(DemoAsRanked|Ranking)\":\\s*(true|false)", "\"x\":true")); Assert.Equal((false, true), (old.Ranking, old.DemoChoice.AsRanked)); // a request from before
    }
}
