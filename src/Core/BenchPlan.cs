using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public enum TestKind { Dust2, Demo }

/// <summary>What the user chose on the Test page. The resolution is text, because it is checked together with everything else.</summary>
public sealed record BenchOptions
{
    public bool Dust2 { get; init; }
    public bool Demo { get; init; }
    public bool HwInfoOnly { get; init; }
    public bool HwInfoAtEnd { get; init; }
    /// <summary>One more run after the scored ones, with LatencyMon or our own program for that.</summary>
    public bool Details { get; init; }
    /// <summary>How many of them.</summary>
    public int LatencyRuns { get; init; } = 1;
    public OwnTools Tools { get; init; } = new();
    /// <summary>Windows uses its plan "High performance" during the tests, and that of the user again afterwards.</summary>
    public bool HighPower { get; init; }
    public bool OwnResolution { get; init; }
    /// <summary>One more run of Dust2 before the scored ones, so that the first one does not begin with a colder PC than the others.</summary>
    public bool WarmUp { get; init; }
    public string Label { get; init; } = "";
    public int Runs { get; init; } = 3;
    public string Width { get; init; } = "";
    public string Height { get; init; } = "";
    public string DemoFile { get; init; } = "";
    public DemoChoice DemoChoice { get; init; } = new();
    /// <summary>What the file of the demo was called before. A pro match that is confirmed gets another name, and its earlier runs still have the old one. Several are parted by a sign that no file name can have: |</summary>
    public string FormerNames { get; init; } = "";
    /// <summary>The runs are added to the set with this name. Without it a used name is a problem.</summary>
    public bool Append { get; init; }
    /// <summary>How many runs the set has in the end, or 0 for just <see cref="Runs"/> of them. What is there already is not measured again, so a test that was interrupted goes on where it was.</summary>
    public int RunsInAll { get; init; }

    public bool Includes(TestKind test) => test == TestKind.Dust2 ? Dust2 : Demo;

    public Json.Map ToMap() => new()
    {
        [nameof(Dust2)] = Dust2, [nameof(Demo)] = Demo, [nameof(HwInfoOnly)] = HwInfoOnly, [nameof(HwInfoAtEnd)] = HwInfoAtEnd, [nameof(Details)] = Details, [nameof(LatencyRuns)] = LatencyRuns, [nameof(Tools)] = Tools.ToMap(), [nameof(HighPower)] = HighPower, [nameof(OwnResolution)] = OwnResolution, [nameof(WarmUp)] = WarmUp,
        [nameof(Label)] = Label, [nameof(Runs)] = Runs, [nameof(Width)] = Width, [nameof(Height)] = Height, [nameof(DemoFile)] = DemoFile, [nameof(Append)] = Append, [nameof(RunsInAll)] = RunsInAll,
        [nameof(FormerNames)] = FormerNames, [nameof(DemoChoice)] = new Json.Map { ["Part"] = DemoChoice.Part.ToString(), ["Round"] = DemoChoice.Round, ["Start"] = DemoChoice.Start, ["Player"] = DemoChoice.Player, ["Why"] = DemoChoice.Why, ["Decided"] = DemoChoice.Decided, ["AsRanked"] = DemoChoice.AsRanked }
    };

    /// <summary>What is missing gets its normal value. <see cref="BenchPlan.Problems"/> names what does not make sense then.</summary>
    public static BenchOptions From(Json.Map m)
    {
        bool Flag(string key) => m.Flag(key) ?? false; Json.Map d = m.Child(nameof(DemoChoice)) ?? new();
        return new()
        {
            Dust2 = Flag(nameof(Dust2)), Demo = Flag(nameof(Demo)), HwInfoOnly = Flag(nameof(HwInfoOnly)), HwInfoAtEnd = Flag(nameof(HwInfoAtEnd)), Details = Flag(nameof(Details)), LatencyRuns = BenchPlan.LatencyRuns(m.Number(nameof(LatencyRuns))), Tools = OwnTools.From(m.Child(nameof(Tools))), HighPower = Flag(nameof(HighPower)), OwnResolution = Flag(nameof(OwnResolution)), WarmUp = Flag(nameof(WarmUp)),
            Label = m.Text(nameof(Label)) ?? "", Runs = (int)(m.Number(nameof(Runs)) ?? 3), Width = m.Text(nameof(Width)) ?? "", Height = m.Text(nameof(Height)) ?? "", DemoFile = m.Text(nameof(DemoFile)) ?? "", Append = Flag(nameof(Append)), RunsInAll = (int)(m.Number(nameof(RunsInAll)) ?? 0),
            FormerNames = m.Text(nameof(FormerNames)) ?? "", DemoChoice = new DemoChoice { Part = Enum.TryParse(d.Text("Part"), out DemoPart part) && Enum.IsDefined(typeof(DemoPart), part) ? part : default, Round = (int)(d.Number("Round") ?? 0), Start = (int)(d.Number("Start") ?? 0), Player = d.Text("Player") ?? "", Why = d.Text("Why") ?? "", Decided = d.Flag("Decided") ?? false, AsRanked = d.Flag("AsRanked") ?? true }
        };
    }
}

/// <summary>One test for the engine, which reads it from a file. Without scored runs it is a single run in which the sensors are logged, by HWiNFO64 or our own program.</summary>
public sealed record EngineRequest
{
    public string Root { get; init; } = "";
    public TestKind Test { get; init; }
    public string Label { get; init; } = "";
    public int Runs { get; init; } = 3;
    public bool HwInfoOnly { get; init; }
    public bool Details { get; init; }
    public int LatencyRuns { get; init; } = 1;
    public OwnTools Tools { get; init; } = new();
    public bool HighPower { get; init; }
    public bool WarmUp { get; init; }
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;
    public string DemoFile { get; init; } = "";
    public bool OwnResolution { get; init; }
    public DemoChoice DemoChoice { get; init; } = new();
    /// <summary>What the file of the demo was called before. A pro match that is confirmed gets another name, and its earlier runs still have the old one. Several are parted by a sign that no file name can have: |</summary>
    public string FormerNames { get; init; } = "";
    /// <summary>The set exists already. The new runs are numbered after its last one.</summary>
    public bool Append { get; init; }
    /// <summary>No test: the rounds of the demo are measured, to find the heaviest ones. What is chosen for a test does not matter then.</summary>
    public bool Ranking { get; init; }

    public string Folder => Ranking ? Path.Combine(Root, RoundRanking.FolderName) : BenchPlan.Folder(Root, Test, Label);
    public string Results => BenchPlan.ResultsFile(Root, Test);

    public string ToText() => new Json.Map
    {
        [nameof(Root)] = Root, [nameof(Test)] = Test.ToString(), [nameof(Label)] = Label, [nameof(Runs)] = Runs, [nameof(HwInfoOnly)] = HwInfoOnly, [nameof(Details)] = Details, [nameof(LatencyRuns)] = LatencyRuns, [nameof(Tools)] = Tools.ToMap(), [nameof(HighPower)] = HighPower, [nameof(WarmUp)] = WarmUp,
        [nameof(Width)] = Width, [nameof(Height)] = Height, [nameof(DemoFile)] = DemoFile, [nameof(OwnResolution)] = OwnResolution, [nameof(Append)] = Append,
        [nameof(FormerNames)] = FormerNames, ["DemoPart"] = DemoChoice.Part.ToString(), ["DemoRound"] = DemoChoice.Round, ["DemoStart"] = DemoChoice.Start, ["DemoPlayer"] = DemoChoice.Player, ["DemoWhy"] = DemoChoice.Why, ["DemoDecided"] = DemoChoice.Decided, ["DemoAsRanked"] = DemoChoice.AsRanked, [nameof(Ranking)] = Ranking
    }.ToText();

    public static EngineRequest Parse(string text)
    {
        Json.Map m = Json.Parse(text) as Json.Map ?? throw new FormatException("This is not a request for a test");
        string Text(string key) => m.Text(key) ?? throw new FormatException($"The request has no {key}");
        int Number(string key) => (int)(m.Number(key) ?? throw new FormatException($"The request has no {key}"));
        bool Flag(string key) => m.Flag(key) ?? throw new FormatException($"The request has no {key}");
        if (!Enum.TryParse(Text(nameof(Test)), out TestKind test) || !Enum.IsDefined(typeof(TestKind), test)) throw new FormatException("The request has an unknown test");
        if (!Enum.TryParse(Text("DemoPart"), out DemoPart part) || !Enum.IsDefined(typeof(DemoPart), part)) throw new FormatException("The request has an unknown part of a demo");
        if (Number(nameof(Runs)) is < 1 or > BenchPlan.MostRuns) throw new FormatException($"The request must have 1 to {BenchPlan.MostRuns} runs");
        return new EngineRequest
        {
            Root = Text(nameof(Root)), Test = test, Label = Text(nameof(Label)), Runs = Number(nameof(Runs)), HwInfoOnly = Flag(nameof(HwInfoOnly)),
            Details = Flag(nameof(Details)), LatencyRuns = BenchPlan.LatencyRuns(m.Number(nameof(LatencyRuns))), Tools = OwnTools.From(m.Child(nameof(Tools))), HighPower = m.Flag(nameof(HighPower)) ?? false, WarmUp = m.Flag(nameof(WarmUp)) ?? false, Width = Number(nameof(Width)), Height = Number(nameof(Height)), DemoFile = Text(nameof(DemoFile)), OwnResolution = Flag(nameof(OwnResolution)), Append = m.Flag(nameof(Append)) ?? false,
            FormerNames = m.Text(nameof(FormerNames)) ?? "", DemoChoice = new DemoChoice { Part = part, Round = Number("DemoRound"), Start = (int)(m.Number("DemoStart") ?? 0), Player = Text("DemoPlayer"), Why = Text("DemoWhy"), Decided = Flag("DemoDecided"), AsRanked = m.Flag("DemoAsRanked") ?? true }, Ranking = m.Flag(nameof(Ranking)) ?? false
        };
    }
}

/// <summary>One step of a plan. A unit is one start of the game.</summary>
public sealed record PlanStep(string Title, EngineRequest Request, int Units, double Seconds)
{
    public TestKind Test => Request.Test;
    public bool HwInfo => Request.HwInfoOnly;
}

/// <summary>Decides which tests are run, and in which order. The sensor run always comes after every scored run.</summary>
public static class BenchPlan
{
    /// <summary>How long one start of the game with its test takes. Only used for the progress and the estimate.</summary>
    static double UnitSeconds(TestKind test) => test == TestKind.Dust2 ? 165 : 110;

    public const int MostRuns = 10, MostLatencyRuns = 3, LongestName = 60;
    /// <summary>Settings and requests from before there was a choice have one.</summary>
    public static int LatencyRuns(double? saved) => saved is >= 1 and <= MostLatencyRuns ? (int)saved.Value : 1;
    /// <summary>What the files of a latency run begin with. The first one keeps the name that older results have.</summary>
    public static string LatencyRunName(int run, string first) => run == 1 ? first : $"extra{run}";
    static readonly TestKind[] Tests = { TestKind.Dust2, TestKind.Demo };

    public static string SafeLabel(string label) => Regex.Replace(label, @"[^\w\-]", "_");
    public static string Folder(string root, TestKind test, string label) => Path.Combine(root, (test == TestKind.Dust2 ? "dust2_" : "") + SafeLabel(label));
    public static string ResultsFile(string root, TestKind test) => Path.Combine(root, test == TestKind.Dust2 ? "dust2_results.csv" : "results.csv");

    public static List<PlanStep> Make(BenchOptions o, string root) => Make(o, root, o.RunsInAll > 0);

    /// <param name="onlyMissing">The runs with the sensors and the drivers are left out when the set has them.</param>
    internal static List<PlanStep> Make(BenchOptions o, string root, bool onlyMissing)
    {
        var steps = new List<PlanStep>();
        foreach (bool hwinfo in new[] { false, true })
        {
            if (hwinfo ? !(o.HwInfoOnly || o.HwInfoAtEnd) : o.HwInfoOnly) continue;
            foreach (TestKind test in Tests.Where(o.Includes))
            {
                (int runs, bool more) = hwinfo ? (o.Runs, false) : Missing(o, root, test); if (runs < 1 || hwinfo && onlyMissing && HasSensors(root, test, o.Label)) continue; // an interrupted test has them already
                bool details = o.Details && !hwinfo && !(onlyMissing && HasLatency(root, test, o.Label));
                bool warm = o.WarmUp && test == TestKind.Dust2 && !hwinfo; int units = hwinfo ? 1 : runs + (details ? o.LatencyRuns : 0) + (warm ? 1 : 0);
                int.TryParse(o.Width, out int width); int.TryParse(o.Height, out int height);
                var request = new EngineRequest
                {
                    Root = root, Test = test, Label = o.Label, Runs = runs, Append = more, HwInfoOnly = hwinfo, Details = details, LatencyRuns = o.LatencyRuns, Tools = o.Tools, HighPower = o.HighPower, WarmUp = warm,
                    Width = width, Height = height, DemoFile = o.DemoFile, OwnResolution = o.OwnResolution, DemoChoice = o.DemoChoice, FormerNames = o.FormerNames
                };
                steps.Add(new PlanStep($"{test}, {(hwinfo ? $"{o.Tools.SensorProgram} run (not scored)" : "scored runs")}", request, units, units * UnitSeconds(test)));
            }
        }
        return steps;
    }

    /// <summary>How many runs are still to be made, and whether the set is there already. The set of a run that was stopped can be a folder without results.</summary>
    static (int Runs, bool More) Missing(BenchOptions o, string root, TestKind test)
    {
        if (o.RunsInAll < 1) return (o.Runs, o.Append);
        int there = 0; try { there = MoreRuns.Rows(root, test, o.Label).Count; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // open in another program. The engine does not start then
        return (Math.Min(MostRuns, o.RunsInAll - there), o.Append || there > 0 || Directory.Exists(Folder(root, test, o.Label)));
    }

    static bool HasSensors(string root, TestKind test, string label) => File.Exists(Path.Combine(Folder(root, test, label), "hwinfo.csv"));
    static bool HasLatency(string root, TestKind test, string label) => Folder(root, test, label) is string folder && Directory.Exists(folder) && Directory.GetFiles(folder, "*latencymon-report.txt").Length > 0;

    /// <summary>What a test would have in its results, as far as it is known before the engine reads the demo.</summary>
    internal static IEnumerable<KeyValuePair<string, string>> Known(EngineRequest r)
    {
        if (r.Test == TestKind.Dust2) { yield return new("Resolution", $"{r.Width}x{r.Height}"); yield break; }
        yield return new("Demo", Path.GetFileName(r.DemoFile)); yield return new(Comparison.Playback, r.Tools.DemoPlayer);
        if (r.DemoChoice is { Part: DemoPart.Utility, Round: > 0 }) { yield return new("Round", Numbers.Write(r.DemoChoice.Round)); if (r.DemoChoice.Start > 0) yield return new("StartTick", Numbers.Write(r.DemoChoice.Start)); }
    }

    /// <summary>Why the runs of this request cannot be added to its set, or null.</summary>
    public static string? AppendProblem(EngineRequest r) => MoreRuns.Problem(r.Root, r.Test, r.Label, Known(r), r.FormerNames.Split('|'));

    static IEnumerable<string> AppendProblems(BenchOptions o, string root)
    {
        foreach (PlanStep s in Make(o, root).Where(s => s.Request.Append))
        {
            string? problem = null; bool gone = false;
            try { gone = o.Append && MoreRuns.Rows(root, s.Test, o.Label).Count == 0; problem = AppendProblem(s.Request); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; } // the engine names that
            if (problem != null) yield return problem; else if (gone) yield return $"There are no results named '{o.Label}' for {s.Test} that runs could be added to";
        }
        foreach (TestKind test in Tests.Where(t => o.Includes(t) && o.HwInfoAtEnd && o.RunsInAll < 1 && HasSensors(root, t, o.Label))) yield return $"'{o.Label}' already has a sensor run for {test}. Turn that off";
    }

    /// <summary>
    /// Measures the rounds of the demo once, so that every test after it can take the heaviest one. It goes on with a measurement that was stopped. It is run like a test: with progress, stopped by
    /// any input, and with everything put back. The results are read with <see cref="RoundRanking.Load"/>.
    /// </summary>
    /// <param name="o">The demo, the player and the tools count. Our own player of demos is always used.</param>
    public static PlanStep MakeRanking(BenchOptions o, string root, DemoMatch match)
    {
        string player = match.Plays(o.DemoChoice.Player) ? o.DemoChoice.Player : ""; (int passes, double minutes) = RoundSchedule.Left(RoundSchedule.Lengths(match, player), RoundRanking.Unfinished(root, o.DemoFile, player)?.Passes ?? Array.Empty<RoundPass>());
        return new PlanStep("Rounds of the demo", new EngineRequest { Root = root, Test = TestKind.Demo, Label = RoundRanking.FolderName, Runs = 1, Ranking = true, DemoFile = o.DemoFile, DemoChoice = o.DemoChoice, Tools = o.Tools, HighPower = o.HighPower }, passes, 60 * minutes);
    }

    /// <summary>Everything that is already wrong before the first test starts.</summary>
    public static List<string> Problems(BenchOptions o, string root)
    {
        var problems = new List<string>();
        if (!o.Dust2 && !o.Demo) problems.Add("Choose Dust2, the demo or both");
        if (NameProblem(o.Label, o.Demo) is string name) problems.Add(name);
        else if (o.Runs is < 1 or > MostRuns) problems.Add($"Choose 1 to {MostRuns} scored runs");
        else
            foreach (TestKind test in Tests.Where(o.Includes))
            {
                if (!o.HwInfoOnly && (o.Append || Missing(o, root, test).More)) continue; // see below
                string folder = Folder(root, test, o.Label);
                if (o.HwInfoOnly ? File.Exists(Path.Combine(folder, "hwinfo.csv")) : IsUsed(root, test, o.Label))
                    problems.Add($"The name '{o.Label}' was already used for {test}. Choose another name");
            }
        if (o.Dust2 && !(InRange(o.Width, 640, 7680) && InRange(o.Height, 480, 4320))) problems.Add("The resolution needs two numbers, for example 1280 and 720 (at least 640 and 480)");
        if (o.Demo && !File.Exists(o.DemoFile)) problems.Add("The demo file was not found");
        if (problems.Count == 0 && !o.HwInfoOnly && (o.Append || o.RunsInAll > 0)) problems.AddRange(AppendProblems(o, root));
        return problems;
    }

    /// <summary>Whether two names make the same folder, such as "a b" and "a_b".</summary>
    internal static bool SameFolder(string a, string b) => string.Equals(SafeLabel(a), SafeLabel(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a new set cannot have this name, because of its folder or its results.</summary>
    public static bool IsUsed(string root, TestKind test, string label) => Directory.Exists(Folder(root, test, label)) || File.Exists(Folder(root, test, label)) || IsInResults(root, test, label);

    internal static bool IsUsed(string root, BenchOptions o, string label) => Tests.Any(t => o.Includes(t) && IsUsed(root, t, label));

    /// <summary>This name, or the same with a number when one of the chosen tests has it already.</summary>
    public static string FreeName(string name, BenchOptions o, string root) => FreeName(name, l => IsUsed(root, o, l));

    internal static string FreeName(string name, Func<string, bool> used)
    {
        string free = name; for (int i = 2; used(free); i++) { string end = $" {i}"; free = name.Substring(0, Math.Min(name.Length, LongestName - end.Length)) + end; }
        return free;
    }

    /// <summary>
    /// Whether the results already have this name, also when its folder was deleted. Two names that make the same folder, such as "a b" and "a_b",
    /// count as the same.
    /// </summary>
    static bool IsInResults(string root, TestKind test, string label)
    {
        try { return CsvTable.ReadIfThere(ResultsFile(root, test)).Rows.Any(r => SameFolder(r["Label"], label)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } // open in another program, which is a problem of its own that the engine names
    }

    /// <summary>What is wrong with a name, or null.</summary>
    public static string? NameProblem(string label, bool demo) => !Regex.IsMatch(label, @"^\w[\w\- ]{0,59}\z") ? "The name must start with a letter or number and may only have letters, numbers, spaces, - and _"
        : demo && label.StartsWith("dust2_", StringComparison.OrdinalIgnoreCase) ? "The name of a demo test must not start with dust2_, because the Dust2 results use that" : demo && label.Equals(RoundRanking.FolderName, StringComparison.OrdinalIgnoreCase) ? "This name is used for the measured rounds of your demos. Choose another one" : null;

    static bool InRange(string text, int low, int high) => Regex.IsMatch(text, @"^[0-9]{3,4}\z") && int.Parse(text, Numbers.Invariant) is int n && n >= low && n <= high;
}
