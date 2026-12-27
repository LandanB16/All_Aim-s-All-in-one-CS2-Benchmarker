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

    public static List<CoreSpeed> From(HwLog log)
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

        var result = new List<CoreSpeed>();
        foreach (var pair in parts.OrderBy(p => int.Parse(Regex.Replace(p.Key, @"\D", ""), Numbers.Invariant)).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            var complete = pair.Value.Threads.Values.Where(t => t.Effective >= 0 && t.Awake >= 0).OrderByDescending(t => log.Stats(t.Awake).Average).ToList();
            if (pair.Value.Clock < 0 || complete.Count == 0) continue;
            (int effective, int awake) = complete[0];
            double[] c = log.Values[pair.Value.Clock], e = log.Values[effective], w = log.Values[awake];
            var all = new List<double>();
            // Moments in which the core slept nearly all the time say little about its speed.
            for (int i = 0; i < c.Length; i++) if (c[i] > 0 && w[i] >= 20 && !double.IsNaN(e[i])) all.Add(100 * e[i] / (c[i] * w[i] / 100));
            if (all.Count < 10) continue;
            all.Sort();
            result.Add(new CoreSpeed(pair.Key, all[all.Count / 2], log.Stats(pair.Value.Clock).Average, log.Stats(effective).Average, log.Stats(awake).Average));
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
