using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Measuring before and after a change, once or in turns. A PC drifts by some percent within a day, so both sides are measured right after each other. It is saved after each step,
/// because a change can need a restart of Windows. A step only counts when all of its runs are in the results, so a step that was stopped is the next one again, and what it had
/// finished is kept.
/// </summary>
public sealed record Turns
{
    public const int MostRounds = 5;

    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    /// <summary>How often each side is measured, and with how many runs each time.</summary>
    public int Rounds { get; init; } = 1;
    public int Runs { get; init; } = 3;
    /// <summary>How many steps are finished.</summary>
    public int Done { get; init; }
    public string Started { get; init; } = "";
    /// <summary>How many runs each set had before the first step, when two sets that exist get more runs. They do not count as done. 0 for new sets.</summary>
    public int HadBefore { get; init; }
    public int HadAfter { get; init; }
    /// <summary>Both sets existed before the first step.</summary>
    public bool Extends => HadBefore > 0;
    /// <summary>What is measured. All steps use the same, whatever is set up in the app meanwhile.</summary>
    public BenchOptions Options { get; init; } = new();

    public int Steps => 2 * Rounds;
    public bool Finished => Done >= Steps;
    public bool NextIsAfter => Done % 2 == 1;
    public string NextLabel => NextIsAfter ? After : Before;

    /// <summary>What the user has to do before the next step. Empty when all is done.</summary>
    public string Todo => Finished ? "" : Done == 0 ? Extends ? $"Set up your PC as it was for {Before}." : "Measure your PC as it is, without the change." : $"Now {(NextIsAfter ? "make" : "undo")} your change: {After}.";

    /// <summary>
    /// The next step for <see cref="BenchPlan"/>. The runs with the sensors and the drivers do not count, so each side has them once, in its last step. The set must be there from the
    /// second time on. In the first round it can be there, when the step was stopped before.
    /// </summary>
    public BenchOptions NextOptions => Counted(Done);

    BenchOptions Counted(int step) => StepOptions(step) with { Append = Extends || step >= 2, RunsInAll = (step % 2 == 1 ? HadAfter : HadBefore) + Runs * (step / 2 + 1) };

    /// <summary>
    /// Everything that is already wrong before the next step. For two sets that existed before, both are looked at now: it must not show only after the first step that the second one
    /// would measure something else.
    /// </summary>
    public List<string> Problems(string root)
    {
        if (Finished) return new();
        if (Extends)
            try { if (PairAnswer.WhyNotTheSame(ResultFile.ReadWhole(BenchPlan.ResultsFile(root, Options.Dust2 ? TestKind.Dust2 : TestKind.Demo)), Before, After) is string different) return new() { different }; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the engine names that
        IEnumerable<string> all = BenchPlan.Problems(NextOptions, root); if (Extends && Done + 1 < Steps) all = all.Concat(BenchPlan.Problems(Counted(Done + 1), root));
        return all.Distinct().ToList();
    }

    BenchOptions StepOptions(int step)
    {
        bool last = step >= Steps - 2;
        return Options with { Label = step % 2 == 1 ? After : Before, Runs = Runs, HwInfoOnly = false, HwInfoAtEnd = Options.HwInfoAtEnd && last, Details = Options.Details && last, Append = false, RunsInAll = 0 };
    }

    /// <summary>One step is finished. Use <see cref="Advanced"/> after a test, because that looks at what was really saved.</summary>
    public Turns Next() => Finished ? this : this with { Done = Done + 1 };

    /// <summary>
    /// The same with all steps that the results show as finished. When the app or the PC crashed after the last run of "before" and before that was saved here, the user has probably
    /// made the change already, and it would be measured as the baseline. A latency run that failed does not hold a step back, as in every other test.
    /// </summary>
    /// <param name="sensors">A sensor run that is missing is still made. Off when it was tried and did not work: it is not needed for the answer, and nobody should have to repeat a step for ever.</param>
    public Turns Advanced(string root, bool sensors = true)
    {
        Turns t = this; while (!t.Finished && BenchPlan.Make(t.NextOptions, root).All(s => !sensors && s.Request.HwInfoOnly) && (sensors || t == this)) t = t.Next(); // the steps after this one were not tried
        return t;
    }

    /// <summary>How long the steps take that are left, without the time for the change itself.</summary>
    public double SecondsLeft(string root) => Finished ? 0 : BenchPlan.Make(NextOptions, root).Sum(s => s.Seconds) + Enumerable.Range(Done + 1, Steps - Done - 1).Sum(i => BenchPlan.Make(StepOptions(i), root, true).Sum(s => s.Seconds));

    /// <summary>
    /// A sentence when the PC looks as it did on the other side, so somebody forgot to make or undo the change. Null when nothing speaks for that. Most changes cannot be seen here, so it
    /// is only known when both sides were measured before, and only for what differed then. A Windows that was updated between them is no sign of the change.
    /// </summary>
    /// <param name="today">How the PC is set up now.</param>
    public string? Doubt(string root, PcState today)
    {
        if (Done < 2 && !Extends || Finished) return null;
        TestKind test = Options.Dust2 ? TestKind.Dust2 : TestKind.Demo; PcState? right = PcState.Read(BenchPlan.Folder(root, test, NextLabel)), wrong = PcState.Read(BenchPlan.Folder(root, test, NextIsAfter ? Before : After)); if (right == null || wrong == null) return null;
        static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        List<string> tell = right.Values.Select(v => v.Key).Where(k => k != PcState.Windows && wrong.Of(k) != null && today.Of(k) != null && !Same(right.Of(k), wrong.Of(k))).ToList(); if (tell.Count == 0 || tell.Any(k => !Same(today.Of(k), wrong.Of(k)))) return null;
        return $"{(NextIsAfter ? "The change does not seem to be on" : "The change seems to be on still")}: {string.Join(", ", tell.Take(3).Select(k => $"{k} is {today.Of(k)}"))}, as in {(NextIsAfter ? Before : After)}.";
    }

    // ---------- beginning ----------

    /// <summary>The new test has the name that the user gave. Check that with <see cref="BenchPlan.Problems"/> first: a used one cannot begin, or the runs would be mixed with older ones. "before" gets a number when it is used.</summary>
    /// <param name="usedLabels">The names of all sets of the chosen tests.</param>
    public static Turns Begin(BenchOptions options, IEnumerable<string> usedLabels, int rounds) { List<string> used = usedLabels.ToList(); return Begin(options, l => used.Any(u => BenchPlan.SameFolder(u, l)), rounds); }

    /// <summary>The same with the names that are used in the results and as folders.</summary>
    public static Turns Begin(BenchOptions options, string root, int rounds) => Begin(options, l => BenchPlan.IsUsed(root, options, l), rounds);

    static Turns Begin(BenchOptions options, Func<string, bool> used, int rounds)
    {
        if (rounds is < 1 or > MostRounds) throw new ArgumentOutOfRangeException(nameof(rounds), $"Choose 1 to {MostRounds} rounds");
        if (used(options.Label)) throw new ArgumentException($"The name '{options.Label}' was already used. Choose another name", nameof(options));
        const string Word = " before"; string name = options.Label.Length > BenchPlan.LongestName - Word.Length ? options.Label.Substring(0, BenchPlan.LongestName - Word.Length) : options.Label;
        return new Turns { Before = BenchPlan.FreeName(name + Word, used), After = options.Label, Rounds = rounds, Runs = options.Runs, Started = Now, Options = options with { HwInfoOnly = false, Append = false, RunsInAll = 0 } };
    }

    /// <summary>
    /// Two sets that exist get more runs, alternating, because the answer about them is not certain. What the sets say about how they were measured counts more than what is chosen now: the
    /// resolution, and for a demo its player program. The demo, the round and the player come from <paramref name="options"/>, and <see cref="Problems"/> says when they are others.
    /// </summary>
    public static Turns Again(BenchOptions options, string root, TestKind test, string before, string after, int rounds = 2)
    {
        if (rounds is < 1 or > MostRounds) throw new ArgumentOutOfRangeException(nameof(rounds), $"Choose 1 to {MostRounds} rounds");
        if (BenchPlan.SameFolder(before, after)) throw new ArgumentException("Choose two different sets", nameof(after));
        List<CsvTable.Row> a = MoreRuns.Rows(root, test, before), b = MoreRuns.Rows(root, test, after); foreach ((string label, List<CsvTable.Row> rows) in new[] { (before, a), (after, b) }) if (rows.Count == 0) throw new ArgumentException($"There are no results named '{label}' for {test}");
        string Newest(string column) => a.Concat(b).Select(r => r[column]).LastOrDefault(v => v.Length > 0) ?? ""; BenchOptions o = options with { Dust2 = test == TestKind.Dust2, Demo = test == TestKind.Demo, Label = after, HwInfoOnly = false, Append = false, RunsInAll = 0 };
        if (test == TestKind.Dust2 && Newest("Resolution").Split('x') is { Length: 2 } size) o = o with { Width = size[0], Height = size[1] };
        if (test == TestKind.Demo) o = o with { Tools = o.Tools with { Demos = Newest(Comparison.Playback) == new OwnTools { Demos = true }.DemoPlayer }, OwnResolution = bool.TryParse(Newest("OwnResolution"), out bool own) ? own : o.OwnResolution };
        return new Turns { Before = a[0]["Label"], After = b[0]["Label"], Rounds = rounds, Runs = o.Runs, Started = Now, HadBefore = a.Count, HadAfter = b.Count, Options = o };
    }

    static string Now => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", Numbers.Invariant);

    // ---------- file ----------

    public Json.Map ToMap() => new() { [nameof(Before)] = Before, [nameof(After)] = After, [nameof(Rounds)] = Rounds, [nameof(Runs)] = Runs, [nameof(Done)] = Done, [nameof(Started)] = Started, [nameof(HadBefore)] = HadBefore, [nameof(HadAfter)] = HadAfter, [nameof(Options)] = Options.ToMap() };

    /// <summary>Null when something is missing or makes no sense. Then the user begins again, which is better than a guess about which side is next.</summary>
    public static Turns? From(Json.Map? m)
    {
        static int? Whole(double? n, int least, int most) => n is double v && v >= least && v <= most && v == Math.Floor(v) ? (int)v : null;
        if (m?.Child(nameof(Options)) is not Json.Map options || m.Text(nameof(Before)) is not { Length: > 0 } before || m.Text(nameof(After)) is not { Length: > 0 } after || BenchPlan.SameFolder(before, after)) return null;
        if (Whole(m.Number(nameof(Rounds)), 1, MostRounds) is not int rounds || Whole(m.Number(nameof(Runs)), 1, BenchPlan.MostRuns) is not int runs || Whole(m.Number(nameof(Done)), 0, 2 * rounds) is not int done) return null;
        if (Whole(m.Number(nameof(HadBefore)) ?? (m.Has(nameof(HadBefore)) ? null : 0), 0, 1000000) is not int hadBefore || Whole(m.Number(nameof(HadAfter)) ?? (m.Has(nameof(HadAfter)) ? null : 0), 0, 1000000) is not int hadAfter || hadBefore > 0 != hadAfter > 0) return null;
        return new Turns { Before = before, After = after, Rounds = rounds, Runs = runs, Done = done, HadBefore = hadBefore, HadAfter = hadAfter, Started = m.Text(nameof(Started)) ?? "", Options = BenchOptions.From(options) };
    }
}

/// <summary>How old a baseline is. A change that is compared with an old one can look better or worse although it does nothing.</summary>
public static class BaselineAge
{
    /// <summary>After this many hours the runs of a set are not from the same time any more. A rule of thumb: two sets of one PC with no known change between them were 6.3 % apart after half a day.</summary>
    public const double Fresh = 2;

    /// <param name="then">The state that was saved with the baseline, or null.</param>
    /// <param name="today">The state of now with the driver and the version of CS2 in it, or null when it was not read.</param>
    /// <returns>The age, such as "3 hours old", and why the answer is weaker, or null.</returns>
    public static (string Age, string? Weaker) Of(RunSet before, DateTime now, PcState? then, PcState? today)
    {
        var why = new List<string>(); string age;
        if (before.Runs.Select(r => ResultFile.DateOf(r.Row)).Where(d => d != null).DefaultIfEmpty(null).Max() is not DateTime date) { age = "of unknown age"; why.Add("Its age is not known."); }
        else if ((now - date).TotalMinutes < -5) { age = "from the future"; why.Add("Its date is after now, so its age is not known."); }
        else
        {
            double hours = Math.Max(0, (now - date).TotalHours); static string Many(double n, string what) => $"{Numbers.Show(Math.Floor(n), "0")} {what}{(Math.Floor(n) == 1 ? "" : "s")} old";
            age = hours * 60 < 1 ? "less than a minute old" : hours < 1 ? Many(hours * 60, "minute") : hours < 48 ? Many(hours, "hour") : Many(hours / 24, "day");
            if (hours > Fresh) why.Add($"{(date.Date != now.Date ? "It is from another day." : $"It is over {Numbers.Show(Fresh, "0")} hours old.")} A PC can change by itself in that time, so the answer is weaker.");
        }
        CsvTable.Row? newest = before.Runs.Select(r => r.Row).OrderBy(r => r["Date"], StringComparer.Ordinal).LastOrDefault();
        List<string> changed = new[] { (PcState.Windows, then?.Of(PcState.Windows)), (PcState.Driver, newest?["Driver"]), (PcState.Game, newest?["Game"]) }
            .Where(c => !string.IsNullOrEmpty(c.Item2) && today?.Of(c.Item1) is string here && !string.Equals(here, c.Item2, StringComparison.OrdinalIgnoreCase)).Select(c => $"{c.Item1} ({c.Item2}, now {today!.Of(c.Item1)})").ToList();
        if (changed.Count > 0) why.Add($"Since then this changed: {string.Join(", ", changed)}.{(why.Count == 0 ? " Unless that is your change, the answer is weaker." : "")}");
        return (age, why.Count == 0 ? null : string.Join(" ", why));
    }
}
