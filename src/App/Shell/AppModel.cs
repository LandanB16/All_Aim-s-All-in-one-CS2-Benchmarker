using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Shell;

static class Errors
{
    /// <summary>
    /// Whether this is what a file can cause: it is gone, open somewhere else or damaged. Such an error is shown and the rest goes on. Every other one is a
    /// mistake in this program and must not be hidden.
    /// </summary>
    public static bool OfFile(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or FormatException;
}

/// <summary>What all pages share: where the results are, the settings, the results, and the recordings that were already read.</summary>
sealed class AppModel
{
    const int KeptRuns = 10; // about 7 MB each
    readonly Dictionary<TestKind, CsvTable> tables = new(); readonly Dictionary<TestKind, List<RunSet>> sets = new();
    readonly List<(string Key, Task<RunData> Data)> kept = new();

    public string Root { get; }
    /// <summary>The folder of the app, where the results are at first.</summary>
    public string Home { get => home ?? Root; init => home = value; }
    readonly string? home;
    public AppSettings Settings { get; }
    /// <summary>There are new results.</summary>
    public event Action? ResultsChanged;
    /// <summary>Something the user should know. It goes into the log, and other pages show it at their bottom.</summary>
    public event Action<string>? Said;
    /// <summary>Another page wants to show these runs in the graphs.</summary>
    public event Action<TestKind, IReadOnlyList<SavedRun>>? GraphsWanted;

    /// <summary>The demos on this PC.</summary>
    public DemoLibrary Demos { get; }
    public Leetify Leetify { get; }
    /// <summary>The events and results of professional matches.</summary>
    public PandaScore PandaScore { get; }
    public Faceit Faceit { get; }
    /// <summary>Where the pages are that are shown, and where their cookies go.</summary>
    public Installation At { get; }
    /// <summary>The demos of them on this PC.</summary>
    public ProDemos ProDemos { get; }
    /// <summary>Another page wants to test or record this round of a demo.</summary>
    public event Action<string, int, bool>? DemoWanted;
    /// <summary>What is known about each of them, and who confirmed it as a real match.</summary>
    public ProRecords ProRecords { get; }
    /// <summary>Asks about them by itself.</summary>
    public ProChecks Checks { get; }
    /// <summary>A demo has another name now: its old path and its new one. The settings already have the new one.</summary>
    public event Action<string, string>? DemoMoved;

    /// <summary>CS2 plays a demo for a video, so no test can start.</summary>
    public bool Recording { get => recording; set { if (recording == value) return; recording = value; QuietChanged?.Invoke(); } }
    bool recording; int quiet;

    /// <summary>Nothing may work in the background, because CS2 is measured or recorded, or will be in a moment.</summary>
    public bool IsQuiet => recording || quiet > 0;
    public event Action? QuietChanged;
    /// <summary>
    /// Stops all work in the background until this is given back. Everything that starts CS2 takes it before it looks at its demo, and waits for <see cref="ProChecks.Done"/>:
    /// after that no demo gets another name.
    /// </summary>
    public IDisposable Quiet() { quiet++; QuietChanged?.Invoke(); return new QuietTime(this); }
    sealed class QuietTime : IDisposable { AppModel? of; public QuietTime(AppModel of) => this.of = of; public void Dispose() { if (of is not AppModel m) return; of = null; m.quiet--; m.QuietChanged?.Invoke(); } }

    public AppModel(string root, DemoLibrary? demos = null, Leetify? leetify = null, PandaScore? pandaScore = null, Faceit? faceit = null)
    {
        Demos = demos ?? new DemoLibrary(root); Leetify = leetify ?? new Leetify(); PandaScore = pandaScore ?? new PandaScore(); Faceit = faceit ?? new Faceit(); At = Installation.For(root); ProDemos = new ProDemos(root); ProRecords = new ProRecords(root, Demos, ProDemos, PandaScore, Faceit);
        Root = root; Settings = AppSettings.Load(root, out string? problem); FirstProblem = problem;
        foreach (TestKind test in new[] { TestKind.Dust2, TestKind.Demo }) Load(test); if (ProRecords.Follow(Settings.Testing.File) is string now) Settings.DemoMoved(Settings.Testing.File, now); // the app ended between the new name and the settings
        Checks = new ProChecks(this);
        TestKind newest = Newest?.Test == nameof(TestKind.Demo) ? TestKind.Demo : TestKind.Dust2, other = newest == TestKind.Demo ? TestKind.Dust2 : TestKind.Demo; PairTest = sets[newest].Count < 2 && sets[other].Count >= 2 ? other : newest; // the one with something to compare
    }

    /// <summary>What went wrong before anybody could listen.</summary>
    public string? FirstProblem { get; private set; }

    public void SayFirst(string problem) => FirstProblem = FirstProblem == null ? problem : problem + "\n" + FirstProblem;

    /// <summary>The app starts again with what is in the files now. From here on nothing of this window is saved over it.</summary>
    public event Action? RestartWanted;
    public void Restart() { leaving = true; RestartWanted?.Invoke(); }
    bool leaving;

    public CsvTable Table(TestKind test) => tables[test];
    public IReadOnlyList<RunSet> Sets(TestKind test) => sets[test];
    public NewestScore? Newest => ResultFile.Newest(tables.Select(t => new KeyValuePair<string, CsvTable>(t.Key.ToString(), t.Value)));
    public void Say(string text) => Said?.Invoke(text);
    /// <summary>Another page wants the user to start a test.</summary>
    public event Action? TestWanted;
    public void GoToTest() => TestWanted?.Invoke();
    /// <summary>Two tests are to be measured again, one after the other, because the first answer was not certain.</summary>
    public event Action<TestKind, string, string>? TurnsWanted;
    /// <summary>A test that has no sensor run is to get one.</summary>
    public event Action<TestKind, string>? SensorsWanted;
    public void AddSensors(TestKind test, string label) => SensorsWanted?.Invoke(test, label);
    /// <summary>These two are to be seen on Compare.</summary>
    public event Action? CompareWanted;
    public void ShowPair(TestKind test, string before, string after) { UsePair(test, before, after); CompareWanted?.Invoke(); }
    public void MeasureInTurns(TestKind test, string before, string after) => TurnsWanted?.Invoke(test, before, after);

    /// <summary>The file of a demo that is named in the results, or null when it is not on this PC any more.</summary>
    public string? FileOfDemo(string name)
    {
        if (name.Length == 0) return null; bool Is(string file) => Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase) && File.Exists(file);
        if (new[] { Demo, Settings.Testing.File }.FirstOrDefault(f => f.Length > 0 && Is(f)) is string known) return known; try { return Demos.Files().Select(f => f.FullName).FirstOrDefault(Is); } catch (Exception e) when (Errors.OfFile(e)) { return null; }
    }

    public const int SetColors = 6;
    static List<string> Palette => Enumerable.Range(1, SetColors).Select(i => Look.ToHex(Look.Color($"Set{i}"))).ToList();

    /// <summary>
    /// The color of a set. It keeps the color it got first, on every page and whatever else is shown. A new one gets the color that the fewest other sets of its
    /// test have.
    /// </summary>
    public Color ColorOf(TestKind test, string label)
    {
        string key = AppSettings.ColorKey(test, label); if (Settings.Colors.TryGetValue(key, out string? known)) return Look.FromHex(known);
        // the oldest set comes first, so what everything is compared with has the first color
        foreach (string l in Enumerable.Reverse(sets[test]).Select(s => s.Label).Append(label))
        {
            string k = AppSettings.ColorKey(test, l); if (Settings.Colors.ContainsKey(k)) continue;
            List<string> used = sets[test].Select(s => Settings.Colors.TryGetValue(AppSettings.ColorKey(test, s.Label), out string? c) ? c : "").ToList();
            Settings.Colors[k] = Palette.OrderBy(p => used.Count(u => u.Equals(p, StringComparison.OrdinalIgnoreCase))).First();
        }
        SaveSettings(); return Look.FromHex(Settings.Colors[key]);
    }

    /// <summary>Takes a round of a demo to the Test page, or to the Record page.</summary>
    public void UseDemo(string file, int round, bool forVideo)
    {
        if (Recording) { Say("A video is being recorded on the Demos page. Wait until it is done"); return; }
        DemoWanted?.Invoke(file, round, forVideo);
    }

    public void ShowInGraphs(TestKind test, IEnumerable<SavedRun> runs) => GraphsWanted?.Invoke(test, runs.ToList());

    /// <summary>One damaged file must not keep the rest of the window from working.</summary>
    void Load(TestKind test)
    {
        try { tables[test] = CsvTable.ReadIfThere(BenchPlan.ResultsFile(Root, test)); }
        catch (Exception e) when (Errors.OfFile(e))
        {
            tables[test] = new CsvTable(); string problem = $"Could not load the results of {test}: {e.Message}";
            if (Said == null) FirstProblem = FirstProblem == null ? problem : FirstProblem + "\n" + problem; else Say(problem);
        }
        NameDemos(tables[test]); sets[test] = RunCatalog.From(tables[test], Root, test);
    }

    /// <summary>
    /// Results keep the name that a demo had then. In the window it has the name of today, so that its results are found and the same demo does not look like another one in a
    /// comparison. The file of the results is not changed: only the engine writes it, and it reads it again before.
    /// </summary>
    bool NameDemos(CsvTable table)
    {
        bool any = false; foreach (var demo in table.Rows.Where(r => r["Demo"].Length > 0).GroupBy(r => r["Demo"], StringComparer.OrdinalIgnoreCase).ToList()) if (ProRecords.NameNow(demo.Key) is string now) { any = true; foreach (CsvTable.Row r in demo) r["Demo"] = now; } return any;
    }

    // ---------- the open demo ----------

    /// <summary>The demo that is open in the app. The Benchmark page and the Demos page both use it, so it is opened only once. Each page keeps its own round.</summary>
    public string Demo { get; private set; } = "";
    public event Action? DemoOpened;
    public void OpenDemo(string file) { if (Demo.Equals(file, StringComparison.OrdinalIgnoreCase)) return; Demo = file; DemoOpened?.Invoke(); }

    /// <summary>A demo has another name now. The settings, the results and all pages follow.</summary>
    internal void DemoIsNow(string from, string to)
    {
        if (Demo.Equals(from, StringComparison.OrdinalIgnoreCase)) Demo = to; if (Settings.DemoMoved(from, to)) SaveSettings(); bool results = false; foreach (CsvTable t in tables.Values) results |= NameDemos(t); DemoMoved?.Invoke(from, to); if (results) ResultsChanged?.Invoke();
    }

    public void Reload() { foreach (TestKind test in tables.Keys.ToList()) Load(test); ResultsChanged?.Invoke(); PairChanged?.Invoke(); }

    public bool SaveSettings()
    {
        if (leaving) return true;
        try { if (Settings.Save(Root)) return true; Say("This was not saved, because your settings could not be read when the app started. Start it again"); }
        catch (Exception e) when (Errors.OfFile(e)) { Say($"Your settings could not be saved: {e.Message}"); }
        return false;
    }

    /// <summary>
    /// Our own demo player and latency monitor are on from the first start: they need no other program and measure better. It only happens once, so what the user turns off stays off.
    /// Whoever has results already is told, because the old ones cannot be compared with the new ones.
    /// </summary>
    public void OfferOwnTools()
    {
        Installation at = Installation.For(Root); if (Settings.OwnToolsOffered || !File.Exists(at.OwnDemo) || !File.Exists(at.OwnLatency)) return; OwnTools before = Settings.Tools; Settings.Tools = before with { Demos = true, Latency = true }; Settings.OwnToolsOffered = true; SaveSettings();
        if (before != Settings.Tools && sets.Values.Any(s => s.Count > 0)) SayFirst("The app now uses its own demo player and latency monitor. Do not compare their results with older ones from CS Demo Manager and LatencyMon. Settings, Tools turns them off again.");
    }

    /// <summary>Another program measures from now on. Pages that name it have to say so.</summary>
    public event Action? ToolsChanged;
    public event Action? ProChanged;
    public void UsePro(ProChoice pro) { Settings.Pro = pro; SaveSettings(); ProChanged?.Invoke(); }
    public void Use(OwnTools tools) { Settings.Tools = tools; SaveSettings(); ToolsChanged?.Invoke(); }

    // ---------- the two tests that are compared ----------

    readonly Dictionary<TestKind, (string Before, string After, string Newest)> pairs = new();
    /// <summary>Compare and Graphs are about the same two tests. Dust2 and a demo are never compared with each other, so each has its own pair.</summary>
    public event Action? PairChanged;
    /// <summary>Which of the two kinds is looked at now.</summary>
    public TestKind PairTest { get; private set; }

    /// <summary>
    /// Everything of a test that has something to compare, newest first. A sensor run alone has no row in the results, only a folder, and its name there has no spaces.
    /// </summary>
    public IReadOnlyList<string> Comparable(TestKind test)
    {
        List<string> names = sets[test].Select(s => s.Label).ToList(); const string Prefix = "dust2_"; if (!Directory.Exists(Root)) return names;
        try
        {
            var known = new HashSet<string>(names.Select(BenchPlan.SafeLabel), StringComparer.OrdinalIgnoreCase);
            names.AddRange(Directory.GetDirectories(Root).Where(d => Path.GetFileName(d).StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == (test == TestKind.Dust2) && (File.Exists(Path.Combine(d, "hwinfo-summary.csv")) || File.Exists(Path.Combine(d, "hwinfo.csv")) || Directory.EnumerateFiles(d, "*latencymon-report.txt").Any()))
                .OrderByDescending(Directory.GetLastWriteTimeUtc).Select(d => test == TestKind.Dust2 ? Path.GetFileName(d).Substring(Prefix.Length) : Path.GetFileName(d)).Where(n => !known.Contains(n)));
        }
        catch (Exception e) when (Errors.OfFile(e)) { Say($"The folders with the tests could not be read: {e.Message}"); }
        return names;
    }

    /// <summary>What the user chose, as long as it is there and nothing newer was measured. Else the newest test with its own baseline. Null when there is nothing.</summary>
    public (string Before, string After)? PairOf(TestKind test)
    {
        IReadOnlyList<string> names = Comparable(test); if (names.Count == 0) return null;
        if (pairs.TryGetValue(test, out var p) && p.Newest == names[0] && names.Contains(p.Before) && names.Contains(p.After)) return (p.Before, p.After);
        return Comparison.DefaultPair(names);
    }
    public (string Before, string After)? Pair => PairOf(PairTest);

    public void UsePair(TestKind test, string? before = null, string? after = null)
    {
        PairTest = test; IReadOnlyList<string> names = Comparable(test);
        if (names.Count > 0 && (before ?? PairOf(test)?.Before) is string a && (after ?? PairOf(test)?.After) is string b) pairs[test] = (a, b, names[0]);
        PairChanged?.Invoke();
    }

    /// <summary>The set with this name. A name that comes from a folder has no spaces.</summary>
    public RunSet? SetOf(TestKind test, string? label) => label == null ? null : sets[test].FirstOrDefault(s => s.Label == label) ?? sets[test].FirstOrDefault(s => BenchPlan.SafeLabel(s.Label) == label);

    // ---------- recordings ----------

    /// <summary>Reads a recording beside the window. The last ones are kept.</summary>
    public Task<RunData> Data(SavedRun run)
    {
        int i = kept.FindIndex(k => k.Key == run.Key && !k.Data.IsFaulted);
        (string, Task<RunData> Data) entry = i >= 0 ? kept[i] : (run.Key, Task.Run(() => RunData.Load(run)));
        if (i >= 0) kept.RemoveAt(i);
        kept.Add(entry); while (kept.Count > KeptRuns) kept.RemoveAt(0);
        return entry.Data;
    }

    /// <summary>Lets go of all recordings, so a test has the memory.</summary>
    public void Forget() { kept.Clear(); Forgotten?.Invoke(); }
    public event Action? Forgotten;
}
