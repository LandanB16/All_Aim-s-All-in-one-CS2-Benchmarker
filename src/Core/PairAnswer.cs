using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Did the change help, or is it chance? The answer about two sets in words, for Compare and for the end of a test. It is only called certain when the single runs do not overlap, both sets
/// have at least 3, the range of the real change leaves out zero, and nothing else is known that can be the reason, such as many hours between the sets.
/// </summary>
public sealed record PairAnswer
{
    /// <summary>A headline fits into two lines of the largest type then.</summary>
    public const int LongestHeadline = 46;
    const int Enough = 3;
    /// <summary>Turns with a longer break than this do not even out what a PC does by itself. A rule of thumb.</summary>
    const double LongestTurn = 6;

    public string Before { get; private init; } = "";
    public string After { get; private init; } = "";
    /// <summary>The answer, such as "Clearly 6.3% slower".</summary>
    public string Headline { get; private init; } = "";
    /// <summary>The numbers, the reasons for doubt, and what would settle it.</summary>
    public string Text { get; private init; } = "";
    /// <summary>The value that the headline speaks of. It is the average FPS, or the 1% low when only that one is clear.</summary>
    public string Value { get; private init; } = "Average FPS";
    /// <summary>False when the sets did not measure the same thing, or have no average FPS. Then there is only the text.</summary>
    public bool Comparable { get; private init; }
    public bool Certain { get; private init; }
    /// <summary>What the runs say, also when it is not certain. None when it is too close to call.</summary>
    public Tone Tone { get; private init; }
    public double Percent { get; private init; }
    /// <summary>Between which values the real change is, in percent. Null with one run only.</summary>
    public (double From, double To)? Range { get; private init; }
    /// <summary>How long after or before the other set the loneliest run was made. Null when a date is missing.</summary>
    public double? HoursApart { get; private init; }
    /// <summary>The runs that count. When sets have runs from different times, only those with a run of the other set close to them say what the change did. Use it for the values beside the answer.</summary>
    public CsvTable Judged { get; private init; } = new();
    /// <summary>How many runs do not count for that reason.</summary>
    public int LeftOut { get; private init; }
    /// <summary>Both sets were measured more than once, one after the other. A PC that changes by itself changes both then.</summary>
    public bool InTurns { get; private init; }
    /// <summary>What the times of the CPU and the graphics card say about the reason, or the sensor logs when they know one.</summary>
    public string? Explains { get; private init; }
    /// <summary>The reason that the sensor logs show, with what to do. It is also in <see cref="Advice"/>.</summary>
    public Suggestion? Cause { get; private init; }
    /// <summary>What else was different, such as "graphics driver (1, then 2)". Only what is known of both sets.</summary>
    public IReadOnlyList<string> Changed { get; private init; } = Array.Empty<string>();
    /// <summary>Which conditions were the same, and which nobody knows. Empty when there are none.</summary>
    public string Same { get; private init; } = "";
    public string NotRecorded { get; private init; } = "";
    /// <summary>What to do, for the values of the overview.</summary>
    public IReadOnlyList<Suggestion> Advice { get; private init; } = Array.Empty<Suggestion>();
    /// <summary>Small print: how many runs, a run that stands out and what it does to the answer, changes within a set.</summary>
    public IReadOnlyList<string> Notes { get; private init; } = Array.Empty<string>();

    /// <summary>The answer from the results file alone. Null when one of the sets has no runs, or both are the same.</summary>
    public static PairAnswer? Of(CsvTable table, string before, string after) => Of(table, before, after, null, null);

    /// <summary>The same with the state of the PC and the sensor logs that were saved with the sets. Reading them takes a moment, so do not call it on the thread of the window.</summary>
    public static PairAnswer? Of(CsvTable table, string before, string after, string root, TestKind test) => Of(table, before, after, BenchPlan.Folder(root, test, before), BenchPlan.Folder(root, test, after));

    static PairAnswer? Of(CsvTable table, string before, string after, string? folderA, string? folderB)
    {
        List<CsvTable.Row> a = ResultFile.Runs(table, before), b = ResultFile.Runs(table, after); if (a.Count == 0 || b.Count == 0 || ResultFile.SameLabel(before, after)) return null;
        (string? different, string? why) = NotTheSame(table, a, b) is (string h, string t) ? (h, t) : ((string?)null, (string?)null); int runsA = a.Count, runsB = b.Count; Dictionary<CsvTable.Row, int> number = new[] { a, b }.SelectMany(s => s.Zip(RunCatalog.NumbersOf(s), (row, n) => (row, n))).ToDictionary(r => r.row, r => r.n);
        (a, b) = Close(a, b); int left = runsA + runsB - a.Count - b.Count; if (left > 0) { var part = new CsvTable(); part.Columns.AddRange(table.Columns); part.Rows.AddRange(a.Concat(b)); table = part; }
        var pc = Pc.Read(before, a.Select(r => number[r]).ToList(), folderA, after, b.Select(r => number[r]).ToList(), folderB); (List<string> same, List<string> changed, List<string> unknown) = Conditions(table, a, b); (double? hours, bool turns) = Times(a, b);
        changed.AddRange(pc.Changes); if (pc.Same > 0) same.Add($"{pc.Same} {(pc.Same == 1 ? "setting" : "settings")} of the PC"); if (pc.Missing.Count > 0) unknown.Add($"the settings of Windows and CS2 in {Join(pc.Missing)}");
        PairAnswer answer = new()
        {
            Before = before, After = after, Judged = table, LeftOut = left, HoursApart = hours, InTurns = turns, Changed = changed, Same = same.Count == 0 ? "" : $"The same in both: {Join(same)}.", NotRecorded = unknown.Count == 0 ? "" : $"Not recorded, so a change there would not be shown: {Join(unknown)}."
        };
        List<string> small = new() { Comparison.Note(table, before, after) }; small.AddRange(new[] { a, b }.Select(RunCheck.Odd).Concat(new[] { Comparison.WithoutOdd(table, before, after), pc.WithinA, pc.WithinB }).Where(t => t != null).Select(t => t!));

        if (why != null) return answer with { Headline = different!, Text = why, Notes = small };
        if (Comparison.OfScore(table, before, after, "AvgFps") is not { Before: > 0 } fps)
        {
            List<string> without = new[] { (before, a), (after, b) }.Where(s => !(ResultFile.Average(s.Item2, "AvgFps") > 0)).Select(s => s.Item1).ToList(); if (without.Count == 0) without.Add(before);
            return answer with { Headline = "No average FPS to compare", Text = $"The results of {Join(without)} have no average FPS. Measure {(without.Count == 1 ? "it" : "them")} again.", Notes = small };
        }

        List<ComparedValue> rows = Comparison.OfScores(table, before, after); if (Comparison.AllTiny(rows) is string tiny) small.Insert(1, tiny);
        List<string> named = Comparison.OtherChanges(table, before, after); named.AddRange(pc.Changes); Suggestion? cause = Causes.Of(rows, pc.SensorsA, pc.SensorsB);
        answer = answer with { Comparable = true, Cause = cause, Explains = cause?.Problem ?? Frames(table, before, after, fps), Advice = Core.Advice.ForSets(rows, named, cause, Certainty.OfClose(table, before, after)) };
        answer = answer.Judge(table, a, b, fps, changed); string? other = Comparison.Exceptions(rows);
        if (other != null && fps.Tone != Tone.None && other.Count(c => c == ',') < 3) answer = answer with { Text = $"{answer.Text} {other}" }; else if (other != null) small.Add(other);
        if (left > 0) answer = answer with { Text = $"{answer.Text} Only runs that were made close to the other set count, so {Join(new[] { (before, runsA - a.Count), (after, runsB - b.Count) }.Where(s => s.Item2 > 0).Select(s => $"{s.Item2} of {s.Item1}").ToList())} {(left == 1 ? "is" : "are")} left out." };
        if (!answer.Certain) answer = answer with { Advice = answer.Advice.Select(s => s.Todo == Core.Advice.Keep ? s with { Todo = "Do not decide by this yet. It is not certain that your change did it." } : s).ToList() };
        return answer with { Notes = small };
    }

    // ---------- the answer ----------

    PairAnswer Judge(CsvTable table, List<CsvTable.Row> a, List<CsvTable.Row> b, ComparedValue fps, List<string> changed)
    {
        List<double> va = Comparison.Values(a, "AvgFps"), vb = Comparison.Values(b, "AvgFps"); int fewest = Math.Min(va.Count, vb.Count); var doubts = new List<string>(); string? again = null;
        if (HoursApart == null) { doubts.Add("It may be a long time between the tests, because when they were measured is not known."); again = "Measure both again right after each other."; }
        else if (HoursApart > BaselineAge.Fresh && !InTurns) { doubts.Add($"The tests are about {Long(HoursApart.Value)} apart, and a PC can change by itself in that time."); again = "Measure both again right after each other."; }
        // nobody updates CS2 or the map to make the PC faster, but a new driver can be just what is tested
        List<string> game = changed.Where(c => NotYours.Any(n => c.StartsWith(n + " (", StringComparison.Ordinal))).ToList(), own = changed.Where(c => c.StartsWith(PcState.Driver + " (", StringComparison.Ordinal) || c.StartsWith(PcState.Windows + " (", StringComparison.Ordinal)).ToList();
        if (game.Count > 0) { doubts.Add($"The {Join(game)} changed too, and that can be the reason."); again ??= "Measure both again under the same conditions."; }

        bool sure = doubts.Count == 0; ComparedValue show = fps; string headline; string? todo = null; bool certain = false; double p = fps.Percent ?? 0; string size = $"{Share(p)} {(p > 0 ? "faster" : "slower")}", extra = "";
        ComparedValue? low = Comparison.OfScore(table, Before, After, "Low1"); (double From, double To)? range = fps.Range; bool overZero = range is (double f, double t) && f <= 0 && t >= 0, few = range != null && fewest >= Enough;
        if (fps.Tone != Tone.None)
        {
            certain = fps.Certain && sure;
            headline = certain ? Math.Abs(p) < Certainty.Noticed ? $"{(Math.Abs(p) < 0.05 ? $"Under 0.1% {(p > 0 ? "faster" : "slower")}" : size)}, too little to notice" : $"Clearly {size}"
                : fewest < 2 ? $"{size}, but one run is not enough" : !sure ? $"{size}, but it may not be your change" : $"{size}, but not certain";
            if (certain && Math.Abs(p) < Certainty.Noticed) todo = $"The change is real, but under {Numbers.Show(Certainty.Noticed, "0")}%, which hardly anybody notices. Decide by something else.";
        }
        else if (sure && low is { Certain: true, Percent: double lost } && Math.Abs(lost) >= Certainty.Noticed && overZero)
        {
            show = low; certain = true; headline = $"1% low {Share(lost)} {(lost > 0 ? "higher" : "lower")}, average is unclear"; extra = "The average FPS is too close to call.";
        }
        else if (sure && few && !overZero && fps.Verdict == Comparison.TooClose && Math.Max(Math.Abs(range!.Value.From), Math.Abs(range.Value.To)) >= Certainty.Noticed) { headline = $"Probably {size}, but not certain"; extra = "The single runs overlap, but the averages do differ."; }
        else headline = "Too close to call";

        if (!certain) todo = fewest < 2 ? $"One run does not say how much runs differ. Use at least {Enough} runs of each." : again ?? (fewest < Enough ? $"Use at least {Enough} runs of each." : overZero ? Certainty.Settle(va, vb) : null);
        string numbers = $"{show.Name}: {Numbers.ShowValue(show.Before!.Value, show.Unit)} before and {Numbers.ShowValue(show.After!.Value, show.Unit)} after."; range = show.Range; bool none = range is (double from, double to) && from <= 0 && to >= 0;
        string between = range is (double x, double y) ? x == y ? "" : $"The real change is between {Numbers.ShowPercent(x)} and {Numbers.ShowPercent(y)}{(none ? ", so it can also be none" : "")}." : "";
        string turns = InTurns && HoursApart > BaselineAge.Fresh ? "Both were measured in turns, so the hours between them matter little." : "", driver = own.Count > 0 && show.Tone != Tone.None ? $"The {Join(own)} changed too. Unless that is your change, it can be the reason." : "";
        return this with { Headline = headline, Certain = certain, Tone = show.Tone, Value = show.Name, Percent = show.Percent ?? 0, Range = range, Text = string.Join(" ", new[] { numbers, between, extra, turns }.Concat(doubts).Concat(new[] { driver, todo ?? "" }).Where(s => s.Length > 0)) };
    }

    static readonly string[] NotYours = { Comparison.ConditionName("Game"), Comparison.ConditionName("Map"), Comparison.ConditionName(Comparison.Playback) };

    /// <summary>A size without its sign, because "slower" says it.</summary>
    static string Share(double percent) => $"{Numbers.Show(Math.Abs(percent), Math.Abs(percent) >= 1000 ? "#,0" : "0.0")}%";
    static string Long(double hours) => hours < 48 ? $"{Numbers.Show(hours, "0")} hours" : $"{Numbers.Show(hours / 24, "0")} days";
    static string Join(IReadOnlyList<string> items) => items.Count < 2 ? string.Concat(items) : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[items.Count - 1]}";

    // ---------- the reason ----------

    /// <summary>Which part needed longer or less time for a frame. Only clear differences count.</summary>
    static string? Frames(CsvTable table, string before, string after, ComparedValue fps)
    {
        if (Comparison.OfScore(table, before, after, "CpuBusyMs") is not { Percent: double cpu } c || Comparison.OfScore(table, before, after, "GpuBusyMs") is not { Percent: double gpu } g) return null;
        const string Cpu = "CPU", Card = "graphics card"; static string Time(Tone tone) => tone == Tone.Loss ? "longer" : "less time"; string x = Numbers.ShowPercent(cpu), y = Numbers.ShowPercent(gpu);
        if (c.Tone == Tone.None && g.Tone == Tone.None) return fps.Tone == Tone.None ? null : $"The times of the {Cpu} and the {Card} did not clearly change, so they do not show why.";
        if (c.Tone == g.Tone) return $"The {Cpu} and the {Card} both needed {Time(c.Tone)} for each frame ({x} and {y}).{(c.Tone == Tone.Loss ? " That looks like the whole PC, and not one part of it." : "")}";
        if (c.Tone != Tone.None && g.Tone != Tone.None) return $"The {Cpu} needed {Time(c.Tone)} for each frame ({x}), and the {Card} {Time(g.Tone)} ({y}).";
        bool first = c.Tone != Tone.None; string limit = ResultFile.Average(ResultFile.Runs(table, after), "GpuBoundPercent") is double bound ? $" The {Card} was the limit in {Numbers.Show(bound, "0")}% of the frames." : "";
        return $"The {(first ? Cpu : Card)} needed {Time(first ? c.Tone : g.Tone)} for each frame ({(first ? x : y)}), the time of the {(first ? Card : Cpu)} did not clearly change.{limit}";
    }

    // ---------- the conditions ----------

    static readonly (string Column, string Headline)[] MustBeEqual = { ("Resolution", "resolutions"), ("Demo", "demos"), ("Round", "demo rounds"), ("StartTick", "parts of the demo"), ("Player", "players"), ("Seconds", "lengths") };

    /// <summary>What the runs of a set say about a condition. Null when one of them does not say it.</summary>
    static SortedSet<string>? Known(List<CsvTable.Row> rows, string column)
    {
        var all = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string text in rows.Select(r => r[column].Length == 0 && column == Comparison.Playback ? OwnTools.CsDemoManager : r[column])) { if (text.Length == 0) return null; all.Add(column == "Seconds" && Numbers.Read(text) is double s ? Numbers.Write(Math.Round(s)) : text); }
        return all;
    }

    /// <summary>Why two sets cannot be compared at all, or null.</summary>
    internal static string? WhyNotTheSame(CsvTable table, string before, string after) => NotTheSame(table, ResultFile.Runs(table, before), ResultFile.Runs(table, after))?.Text;

    static (string Headline, string Text)? NotTheSame(CsvTable table, List<CsvTable.Row> a, List<CsvTable.Row> b)
    {
        foreach ((string column, string many) in MustBeEqual)
            if (table.HasColumn(column) && Known(a, column) is SortedSet<string> x && Known(b, column) is SortedSet<string> y && !x.SetEquals(y))
            {
                string name = Comparison.ConditionName(column); return ($"Different {many}, so no answer", $"{char.ToUpperInvariant(name[0])}{name.Substring(1)}: {string.Join(", ", x)} before and {string.Join(", ", y)} after. The sets did not measure the same, so measure one of them again like the other.");
            }
        return null;
    }

    static (List<string> Same, List<string> Changed, List<string> Unknown) Conditions(CsvTable table, List<CsvTable.Row> a, List<CsvTable.Row> b)
    {
        bool demo = table.HasColumn("Demo"); List<string> same = new(), changed = new(), unknown = new();
        foreach (string column in Comparison.ConditionColumns.Where(c => demo ? c != "Map" : c is "Resolution" or "Game" or "Driver" or "Map" or "SteamWindows" or "PresentMode" or Comparison.FpsMax))
        {
            string name = Comparison.ConditionName(column); SortedSet<string>? x = Known(a, column), y = Known(b, column);
            if (x == null || y == null) unknown.Add(name); else if (x.SetEquals(y)) same.Add(name); else changed.Add($"{name} ({string.Join(", ", x)}, then {string.Join(", ", y)})");
        }
        return (same, changed, unknown);
    }

    /// <summary>How far the runs of both sets are apart, and whether they took turns: before, after, before, after.</summary>
    static (double? Hours, bool Turns) Times(List<CsvTable.Row> a, List<CsvTable.Row> b)
    {
        List<DateTime?> x = a.Select(ResultFile.DateOf).ToList(), y = b.Select(ResultFile.DateOf).ToList(); if (x.Concat(y).Any(d => d == null)) return (null, false);
        static double Far(List<DateTime?> from, List<DateTime?> to) => from.Max(f => to.Min(t => Math.Abs((f!.Value - t!.Value).TotalHours)));
        List<bool> order = x.Select(d => (d, true)).Concat(y.Select(d => (d, false))).OrderBy(d => d.d).Select(d => d.Item2).ToList(); double hours = Math.Max(Far(x, y), Far(y, x));
        return (hours, hours <= LongestTurn && order.Zip(order.Skip(1), (l, r) => l != r).Count(changes => changes) >= 3);
    }

    /// <summary>
    /// The runs that say what the change did. Two old sets that were tested again in turns have old runs that are hours away from the other set, and those would bring the drift of the PC back
    /// into the answer. The choice only looks at the times and never at the FPS. All runs count when too few are close, and then the hours stay a reason for doubt.
    /// </summary>
    static (List<CsvTable.Row> A, List<CsvTable.Row> B) Close(List<CsvTable.Row> a, List<CsvTable.Row> b)
    {
        if (a.Concat(b).Any(r => ResultFile.DateOf(r) == null)) return (a, b);
        foreach (double most in new[] { BaselineAge.Fresh, LongestTurn })
        {
            List<CsvTable.Row> Near(List<CsvTable.Row> own, List<CsvTable.Row> other) => own.Where(r => other.Any(o => Math.Abs((ResultFile.DateOf(r)!.Value - ResultFile.DateOf(o)!.Value).TotalHours) <= most)).ToList();
            List<CsvTable.Row> x = Near(a, b), y = Near(b, a); if (x.Count >= Enough && y.Count >= Enough && (most == BaselineAge.Fresh || Times(x, y).Turns)) return (x, y);
        }
        return (a, b);
    }

    /// <summary>What is saved in the folders of the two sets. A file that cannot be opened now counts as not there, because the results are right without it.</summary>
    sealed record Pc(List<string> Changes, int Same, List<string> Missing, string? WithinA, string? WithinB, CsvTable SensorsA, CsvTable SensorsB)
    {
        public static Pc Read(string before, List<int> a, string? folderA, string after, List<int> b, string? folderB)
        {
            if (folderA == null || folderB == null) return new(new(), 0, new(), null, null, new(), new());
            static T Try<T>(Func<T> read, T none) { try { return read(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return none; } }
            static List<PcState.Since> States(string folder, List<int> runs) => Try(() => PcState.ReadAll(folder, runs), new());
            static PcState? First(List<PcState.Since> all, List<int> runs) => all.Count > 0 && (all[0].From <= 1 || all[0].From <= runs.Min()) ? all[0].State : null; // runs that were added to an old set know more than its first ones
            static CsvTable Sensors(string folder) => Try(() => CsvTable.ReadIfThere(Path.Combine(folder, "hwinfo-summary.csv")), new());
            List<PcState.Since> x = States(folderA, a), y = States(folderB, b); List<PcState> all = x.Select(s => s.State).ToList(), others = y.Select(s => s.State).ToList(); List<string> changes = PcState.Changes(all, others);
            int known = all.SelectMany(s => s.Values.Select(v => v.Key)).Distinct().Count(k => others.Any(s => s.Of(k) != null));
            return new(changes, known - changes.Count, new[] { (before, First(x, a)), (after, First(y, b)) }.Where(s => s.Item2 == null).Select(s => s.Item1).ToList(), PcState.Within(before, x), PcState.Within(after, y), Sensors(folderA), Sensors(folderB));
        }
    }
}
