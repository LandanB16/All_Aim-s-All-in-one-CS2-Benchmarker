using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>
/// How much of its reported clock a core really reached. A stretched core reports its full clock but does less work. The effective clock
/// alone cannot show that, because it also falls while a core sleeps. So it is compared with the clock times the share of time the core
/// was awake (C0). 100 % means that the core did everything its clock promises.
/// </summary>
public sealed record CoreSpeed(string Core, double Percent, double Clock, double Effective, double Awake)
{
    static readonly Regex Column = new(@"^((?:[PE]-core|Core) \d+)( T\d+)? (Clock|Effective Clock|C0 Residency)\b(?!s)", RegexOptions.CultureInvariant);

    sealed class Parts { public int Clock = -1; public readonly Dictionary<string, (int Effective, int Awake)> Threads = new(); }

    /// <summary>A core with the columns of its clock and of its busiest thread.</summary>
    static IEnumerable<(string Core, int Clock, int Effective, int Awake)> Cores(HwLog log)
    {
        var parts = new Dictionary<string, Parts>();
        for (int i = 0; i < log.Names.Length; i++)
        {
            Match m = Column.Match(log.Names[i]);
            if (!m.Success) continue;
            string core = m.Groups[1].Value, thread = m.Groups[2].Value;
            if (!parts.TryGetValue(core, out Parts? p)) parts[core] = p = new Parts();
            if (m.Groups[3].Value == "Clock") { if (p.Clock < 0) p.Clock = i; continue; }
            (int Effective, int Awake) t = p.Threads.TryGetValue(thread, out var known) ? known : (-1, -1);
            p.Threads[thread] = m.Groups[3].Value == "Effective Clock" ? (i, t.Awake) : (t.Effective, i);
        }

        foreach (var pair in parts.OrderBy(p => int.Parse(Regex.Replace(p.Key, @"\D", ""), Numbers.Invariant)).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            var complete = pair.Value.Threads.Values.Where(t => t.Effective >= 0 && t.Awake >= 0).OrderByDescending(t => log.Stats(t.Awake).Average).ToList();
            if (pair.Value.Clock < 0 || complete.Count == 0) continue;
            yield return (pair.Key, pair.Value.Clock, complete[0].Effective, complete[0].Awake);
        }
    }

    /// <summary>The share of its clock that a core reached, for each line of the log. Moments in which it slept nearly all the time say little about its speed, so they are NaN.</summary>
    static double[] Reached(HwLog log, int clock, int effective, int awake)
    {
        double[] c = log.Values[clock], e = log.Values[effective], w = log.Values[awake], all = new double[c.Length];
        for (int i = 0; i < c.Length; i++) all[i] = c[i] > 0 && w[i] >= 20 ? 100 * e[i] / (c[i] * w[i] / 100) : double.NaN;
        return all;
    }

    static List<double> Known(IEnumerable<double> all) { List<double> known = all.Where(v => !double.IsNaN(v)).ToList(); known.Sort(); return known; }

    public static List<CoreSpeed> From(HwLog log)
    {
        var result = new List<CoreSpeed>();
        foreach ((string core, int clock, int effective, int awake) in Cores(log))
        {
            List<double> all = Known(Reached(log, clock, effective, awake)); if (all.Count < 10) continue;
            result.Add(new CoreSpeed(core, all[all.Count / 2], log.Stats(clock).Average, log.Stats(effective).Average, log.Stats(awake).Average));
        }
        return result;
    }

    /// <summary>The course of one core. The programs read clock and time awake one after the other, so a single line can be far off. Each value is therefore the middle one of five lines.</summary>
    public sealed record Course(string Core, string Device, double[] Percent) { public string Name => $"{Core}, clock really reached"; }

    public static List<Course> Courses(HwLog log)
    {
        var result = new List<Course>();
        foreach ((string core, int clock, int effective, int awake) in Cores(log))
        {
            double[] all = Reached(log, clock, effective, awake), smooth = new double[all.Length]; if (Known(all).Count < 10) continue;
            for (int i = 0; i < all.Length; i++) { List<double> near = Known(all.Skip(Math.Max(0, i - 2)).Take(Math.Min(i, 2) + 3)); smooth[i] = double.IsNaN(all[i]) || near.Count == 0 ? double.NaN : near[near.Count / 2]; }
            result.Add(new Course(core, log.Devices[clock], smooth));
        }
        return result;
    }

    /// <param name="judged">Whether better and worse mean something. They do not when two different programs made the logs.</param>
    public static List<ComparedValue> Compare(IReadOnlyList<CoreSpeed> before, IReadOnlyList<CoreSpeed> after, bool judged = true)
    {
        var b = after.ToDictionary(c => c.Core); List<CoreSpeed> both = before.Where(c => b.ContainsKey(c.Core)).ToList();
        var result = new List<ComparedValue>();
        foreach (CoreSpeed a in both)
        {
            double d = b[a.Core].Percent - a.Percent;
            result.Add(new ComparedValue($"{a.Core}, clock really reached", "%", a.Percent, b[a.Core].Percent, !judged ? "" : Math.Abs(d) < 2 ? "Same" : d > 0 ? "Better" : "Worse"));
        }
        foreach (CoreSpeed a in both)
        {
            CoreSpeed o = b[a.Core];
            result.Add(new ComparedValue($"{a.Core}, reported clock", "MHz", a.Clock, o.Clock, main: false));
            result.Add(new ComparedValue($"{a.Core}, effective clock", "MHz", a.Effective, o.Effective, main: false));
            result.Add(new ComparedValue($"{a.Core}, time awake (C0)", "%", a.Awake, o.Awake, main: false));
        }
        return result;
    }
}
