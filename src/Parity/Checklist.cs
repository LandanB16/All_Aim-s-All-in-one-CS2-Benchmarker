using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Parity;

/// <summary>One line of the checklist in one run. A third value is an independent referee, such as a counter of Windows.</summary>
sealed record Check(string Id, string What, string Original, string Ours, string Allowed, bool Pass, string Referee = "", bool? RefereePass = null);

sealed class Checklist
{
    readonly List<(int Run, Check Check)> all = new(); public int Run = 1;

    public static string N(double? v, string format = "0.###") => v is double d && !double.IsNaN(d) ? d.ToString(format, Numbers.Invariant) : "none";

    /// <summary>Passes when the difference is within a share of the original or within an absolute amount, the larger of both.</summary>
    public void Number(string id, string what, double? original, double? ours, double share, double least, string unit, double? referee = null)
    {
        static bool Near(double? a, double? b, double share, double least) => a is double x && b is double y && Math.Abs(x - y) <= Math.Max(Math.Abs(x) * share, least);
        all.Add((Run, new(id, what, N(original), N(ours), $"{(share > 0 ? $"{N(100 * share)} %" : "")}{(share > 0 && least > 0 ? " or " : "")}{(least > 0 ? $"{N(least)} {unit}" : "")}".Trim(), Near(original, ours, share, least), referee == null ? "" : N(referee), referee == null ? null : Near(referee, ours, share, least))));
    }
    public void Text(string id, string what, string original, string ours, string allowed = "same") => all.Add((Run, new(id, what, original, ours, allowed, string.Equals(original, ours, StringComparison.OrdinalIgnoreCase))));
    public void Fact(string id, string what, string original, string ours, string allowed, bool pass) => all.Add((Run, new(id, what, original, ours, allowed, pass)));

    public string Markdown(string title, IEnumerable<string> notes)
    {
        var s = new StringBuilder($"# {title}\n\n"); foreach (string n in notes) s.Append($"- {n}\n"); s.Append("\n## Result per line\n\n| # | Item | Allowed | Against the original | Against the referee |\n|---|---|---|---|---|\n");
        string Count(IEnumerable<bool> passed) { List<bool> p = passed.ToList(); return p.Count == 0 ? "" : $"{(p.All(x => x) ? "pass" : "**fail**")} ({p.Count(x => x)} of {p.Count})"; }
        foreach (var g in all.GroupBy(a => (a.Check.Id, a.Check.What))) s.Append($"| {g.Key.Id} | {g.Key.What} | {g.First().Check.Allowed} | {Count(g.Select(x => x.Check.Pass))} | {Count(g.Where(x => x.Check.RefereePass != null).Select(x => x.Check.RefereePass!.Value))} |\n");
        foreach (var run in all.GroupBy(a => a.Run))
        {
            s.Append($"\n## Run {run.Key}\n\n| # | Item | Original | Ours | Referee | Result |\n|---|---|---|---|---|---|\n");
            foreach (Check c in run.Select(r => r.Check)) s.Append($"| {c.Id} | {c.What} | {c.Original} | {c.Ours} | {c.Referee} | {(c.Pass ? "pass" : "fail")} |\n");
        }
        return s.ToString();
    }

    public void Save(string file, string title, params string[] notes) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!); File.WriteAllText(file, Markdown(title, notes), new UTF8Encoding(false)); Console.WriteLine($"Written: {file}"); }
}
