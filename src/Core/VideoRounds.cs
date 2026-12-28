using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>The rounds that a video is limited to, as the user writes them: "3, 7, 12-15". Nothing means all of them.</summary>
public static class VideoRounds
{
    const string Example = "Write the rounds like this: 3, 7, 12-15";

    /// <summary>The numbers, or null for all rounds. A round that is not in the demo is named, because it is most likely a slip.</summary>
    /// <param name="wrong">What is wrong with the text, or null. No round is chosen then.</param>
    public static IReadOnlyCollection<int>? Read(string text, IEnumerable<int> there, out string? wrong)
    {
        wrong = null; if (text.Trim().Length == 0) return null; var all = new SortedSet<int>(); var known = new HashSet<int>(there);
        foreach (string part in Regex.Split(text.Trim().TrimEnd(','), @"\s*,\s*|(?<=\d)\s+(?=\d)"))
        {
            Match m = Regex.Match(part, @"^([0-9]{1,3})(?:\s*-\s*([0-9]{1,3}))?\z"); if (!m.Success) { wrong = Example; return Array.Empty<int>(); }
            int from = int.Parse(m.Groups[1].Value), to = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : from; if (to < from) { wrong = Example; return Array.Empty<int>(); }
            foreach (int n in new[] { from, to }) if (!known.Contains(n)) { wrong = $"This demo has no round {n}"; return Array.Empty<int>(); }
            all.UnionWith(Enumerable.Range(from, to - from + 1));
        }
        return all;
    }
}
