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

    public bool Includes(TestKind test) => test == TestKind.Dust2 ? Dust2 : Demo;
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
    /// <summary>No test: the rounds of the demo are measured, to find the heaviest ones. What is chosen for a test does not matter then.</summary>
    public bool Ranking { get; init; }

    public string Folder => Ranking ? Path.Combine(Root, RoundRanking.FolderName) : BenchPlan.Folder(Root, Test, Label);
    public string Results => BenchPlan.ResultsFile(Root, Test);

    public string ToText() => new Json.Map
    {
        [nameof(Root)] = Root, [nameof(Test)] = Test.ToString(), [nameof(Label)] = Label, [nameof(Runs)] = Runs, [nameof(HwInfoOnly)] = HwInfoOnly, [nameof(Details)] = Details, [nameof(LatencyRuns)] = LatencyRuns, [nameof(Tools)] = Tools.ToMap(), [nameof(HighPower)] = HighPower, [nameof(WarmUp)] = WarmUp,
        [nameof(Width)] = Width, [nameof(Height)] = Height, [nameof(DemoFile)] = DemoFile, [nameof(OwnResolution)] = OwnResolution,
        ["DemoPart"] = DemoChoice.Part.ToString(), ["DemoRound"] = DemoChoice.Round, ["DemoPlayer"] = DemoChoice.Player, ["DemoWhy"] = DemoChoice.Why, ["DemoDecided"] = DemoChoice.Decided, ["DemoAsRanked"] = DemoChoice.AsRanked, [nameof(Ranking)] = Ranking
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
            Details = Flag(nameof(Details)), LatencyRuns = BenchPlan.LatencyRuns(m.Number(nameof(LatencyRuns))), Tools = OwnTools.From(m.Child(nameof(Tools))), HighPower = m.Flag(nameof(HighPower)) ?? false, WarmUp = m.Flag(nameof(WarmUp)) ?? false, Width = Number(nameof(Width)), Height = Number(nameof(Height)), DemoFile = Text(nameof(DemoFile)), OwnResolution = Flag(nameof(OwnResolution)),
            DemoChoice = new DemoChoice { Part = part, Round = Number("DemoRound"), Player = Text("DemoPlayer"), Why = Text("DemoWhy"), Decided = Flag("DemoDecided"), AsRanked = m.Flag("DemoAsRanked") ?? true }, Ranking = m.Flag(nameof(Ranking)) ?? false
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

    public const int MostRuns = 10, MostLatencyRuns = 3;
    /// <summary>Settings and requests from before there was a choice have one.</summary>
    public static int LatencyRuns(double? saved) => saved is >= 1 and <= MostLatencyRuns ? (int)saved.Value : 1;
    /// <summary>What the files of a latency run begin with. The first one keeps the name that older results have.</summary>
    public static string LatencyRunName(int run, string first) => run == 1 ? first : $"extra{run}";
    static readonly TestKind[] Tests = { TestKind.Dust2, TestKind.Demo };

    public static string SafeLabel(string label) => Regex.Replace(label, @"[^\w\-]", "_");
    public static string Folder(string root, TestKind test, string label) => Path.Combine(root, (test == TestKind.Dust2 ? "dust2_" : "") + SafeLabel(label));
    public static string ResultsFile(string root, TestKind test) => Path.Combine(root, test == TestKind.Dust2 ? "dust2_results.csv" : "results.csv");

    public static List<PlanStep> Make(BenchOptions o, string root)
    {
        var steps = new List<PlanStep>();
        foreach (bool hwinfo in new[] { false, true })
        {
            if (hwinfo ? !(o.HwInfoOnly || o.HwInfoAtEnd) : o.HwInfoOnly) continue;
            foreach (TestKind test in Tests.Where(o.Includes))
            {
                bool warm = o.WarmUp && test == TestKind.Dust2 && !hwinfo; int units = hwinfo ? 1 : o.Runs + (o.Details ? o.LatencyRuns : 0) + (warm ? 1 : 0);
                int.TryParse(o.Width, out int width); int.TryParse(o.Height, out int height);
                var request = new EngineRequest
                {
                    Root = root, Test = test, Label = o.Label, Runs = o.Runs, HwInfoOnly = hwinfo, Details = o.Details && !hwinfo, LatencyRuns = o.LatencyRuns, Tools = o.Tools, HighPower = o.HighPower, WarmUp = warm,
                    Width = width, Height = height, DemoFile = o.DemoFile, OwnResolution = o.OwnResolution, DemoChoice = o.DemoChoice
                };
                steps.Add(new PlanStep($"{test}, {(hwinfo ? $"{o.Tools.SensorProgram} run (not scored)" : "scored runs")}", request, units, units * UnitSeconds(test)));
            }
        }
        return steps;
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
        else
            foreach (TestKind test in Tests.Where(o.Includes))
            {
                string folder = Folder(root, test, o.Label);
                if (o.Runs is < 1 or > MostRuns) { problems.Add($"Choose 1 to {MostRuns} scored runs"); break; }
                if (o.HwInfoOnly ? File.Exists(Path.Combine(folder, "hwinfo.csv")) : Directory.Exists(folder) || File.Exists(folder) || IsInResults(root, test, o.Label))
                    problems.Add($"The name '{o.Label}' was already used for {test}. Choose another name");
            }
        if (o.Dust2 && !(InRange(o.Width, 640, 7680) && InRange(o.Height, 480, 4320))) problems.Add("The resolution needs two numbers, for example 1280 and 720 (at least 640 and 480)");
        if (o.Demo && !File.Exists(o.DemoFile)) problems.Add("The demo file was not found");
        return problems;
    }

    /// <summary>
    /// Whether the results already have this name, also when its folder was deleted. Two names that make the same folder, such as "a b" and "a_b",
    /// count as the same.
    /// </summary>
    static bool IsInResults(string root, TestKind test, string label)
    {
        try { return CsvTable.ReadIfThere(ResultsFile(root, test)).Rows.Any(r => string.Equals(SafeLabel(r["Label"]), SafeLabel(label), StringComparison.OrdinalIgnoreCase)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } // open in another program, which is a problem of its own that the engine names
    }

    /// <summary>What is wrong with a name, or null.</summary>
    public static string? NameProblem(string label, bool demo) => !Regex.IsMatch(label, @"^\w[\w\- ]{0,59}\z") ? "The name must start with a letter or number and may only have letters, numbers, spaces, - and _"
        : demo && label.StartsWith("dust2_", StringComparison.OrdinalIgnoreCase) ? "The name of a demo test must not start with dust2_, because the Dust2 results use that" : demo && label.Equals(RoundRanking.FolderName, StringComparison.OrdinalIgnoreCase) ? "This name is used for the measured rounds of your demos. Choose another one" : null;

    static bool InRange(string text, int low, int high) => Regex.IsMatch(text, @"^[0-9]{3,4}\z") && int.Parse(text, Numbers.Invariant) is int n && n >= low && n <= high;
}
