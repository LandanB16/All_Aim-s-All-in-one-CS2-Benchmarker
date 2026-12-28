using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

public enum PanelKind { FrameTime, Fps, CpuGpu, Latency, Spread, Percentiles, Averages, Slowest }
public enum PanelHeight { Small, Medium, Large }

/// <summary>One graph on the Graphs page.</summary>
public sealed record PanelSetting(PanelKind Kind, bool Wide = true, PanelHeight Height = PanelHeight.Medium);

/// <summary>How the Graphs page is set up. A saved view is one of these with a name.</summary>
public sealed record GraphSetup
{
    public IReadOnlyList<PanelSetting> Panels { get; init; } = DefaultPanels;
    /// <summary>Columns of the results file that are shown above the graphs.</summary>
    public IReadOnlyList<string> Numbers { get; init; } = DefaultNumbers;
    public double? FpsTarget { get; init; }
    /// <summary>Null means that it follows the usual frame time of the runs that are shown.</summary>
    public double? StutterMs { get; init; }

    public static readonly IReadOnlyList<PanelSetting> DefaultPanels = new[]
    {
        new PanelSetting(PanelKind.FrameTime, true, PanelHeight.Large), new PanelSetting(PanelKind.Percentiles, false), new PanelSetting(PanelKind.Spread, false),
        new PanelSetting(PanelKind.CpuGpu, false), new PanelSetting(PanelKind.Slowest, false)
    };
    public static readonly IReadOnlyList<string> DefaultNumbers = new[] { "AvgFps", "Low1", "Low01", "LongestMs", "LatencyMs" };
    public const int MostNumbers = 6;
}

/// <summary>A saved view. The runs are kept as well, and those that still exist are shown again.</summary>
public sealed record SavedView(string Name, GraphSetup Setup, TestKind Test, IReadOnlyList<string> Runs);

/// <summary>
/// The tests that ran last, and what the last demo test measured. Two demo tests can only be compared when they play the same demo, round and player, also when the
/// PC was started again between them.
/// </summary>
public sealed record LastTest
{
    public bool Dust2 { get; init; } = true;
    public bool Demo { get; init; }
    /// <summary>The demo of the last demo test. Empty when there was none.</summary>
    public string File { get; init; } = "";
    public DemoPart Part { get; init; }
    /// <summary>The round that was measured, or 0 for the full buy.</summary>
    public int Round { get; init; }
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    public bool OwnResolution { get; init; } = true;
    /// <summary>It was played as when its rounds were measured.</summary>
    public bool AsRanked { get; init; }
    /// <summary>The user did not want that, although the rounds were measured.</summary>
    public bool RankedOff { get; init; }
    /// <summary>The tick at which its playback began, or 0.</summary>
    public int Start { get; init; }
    /// <summary>The resolution of the last Dust2 test, and how many runs were scored.</summary>
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;
    public int Runs { get; init; } = 3;
    public bool WarmUp { get; init; }

    public Json.Map ToMap() => new() { ["Dust2"] = Dust2, ["Demo"] = Demo, ["File"] = File, ["Part"] = Part.ToString(), ["Round"] = Round, ["Player"] = Player, ["PlayerName"] = PlayerName, ["OwnResolution"] = OwnResolution, ["AsRanked"] = AsRanked, ["RankedOff"] = RankedOff, ["Start"] = Start, ["Width"] = Width, ["Height"] = Height, ["Runs"] = Runs, ["WarmUp"] = WarmUp };

    static int Whole(double? n, int least, int most, int usual) => n is double v && v >= least && v <= most ? (int)v : usual;

    public static LastTest From(Json.Map? m) => m == null ? new() : new()
    {
        Width = Whole(m.Number("Width"), 1, 9999, 1280), Height = Whole(m.Number("Height"), 1, 9999, 720), Runs = Whole(m.Number("Runs"), 1, BenchPlan.MostRuns, 3),
        Dust2 = m.Flag("Dust2") ?? true, Demo = m.Flag("Demo") ?? false, File = m.Text("File") ?? "", Part = m.Text("Part") == nameof(DemoPart.FullBuy) ? DemoPart.FullBuy : DemoPart.Utility, Round = Whole(m.Number("Round"), 0, 999, 0),
        Player = m.Text("Player") ?? "", PlayerName = m.Text("PlayerName") ?? "", OwnResolution = m.Flag("OwnResolution") ?? true, AsRanked = m.Flag("AsRanked") ?? false, RankedOff = m.Flag("RankedOff") ?? false, Start = Whole(m.Number("Start"), 0, int.MaxValue, 0), WarmUp = m.Flag("WarmUp") ?? false
    };
}

/// <summary>What was chosen the last time apps were closed. Hiding is off at first, because it can end an app by force that has unsaved work.</summary>
public sealed record AppChoice
{
    public bool Hide { get; init; }
    /// <summary>Whether each app was ticked, by the name of its program.</summary>
    public IReadOnlyDictionary<string, bool> Apps { get; init; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

    public Json.Map ToMap() { var apps = new Json.Map(); foreach (var a in Apps) apps[a.Key] = a.Value; return new() { ["Hide"] = Hide, ["Apps"] = apps }; }

    public static AppChoice From(Json.Map? m)
    {
        var apps = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (m?.Child("Apps") is Json.Map saved) foreach (string name in saved.Keys) if (saved.Flag(name) is bool on) apps[name] = on;
        return new() { Hide = m?.Flag("Hide") ?? false, Apps = apps };
    }

    /// <summary>The same choice with these apps added. An app that does not run today keeps what was chosen for it.</summary>
    public AppChoice With(bool hide, IEnumerable<KeyValuePair<string, bool>> now)
    {
        var apps = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); foreach (var a in Apps.Concat(now)) apps[a.Key] = a.Value;
        return new() { Hide = hide, Apps = apps };
    }
}

/// <summary>Everything the user has set up. It is a file next to the results.</summary>
public sealed class AppSettings
{
    public const string FileName = "cs2-benchmark-settings.json";

    public bool AnimatedSky { get; set; } = true;
    public GraphSetup Graphs { get; set; } = new();
    public List<SavedView> Views { get; } = new();
    /// <summary>The color of each set, by its key.</summary>
    public Dictionary<string, string> Colors { get; } = new(StringComparer.OrdinalIgnoreCase);
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool Maximized { get; set; }
    /// <summary>The key for Leetify, encrypted by Windows. Empty means that Leetify is not used.</summary>
    public string LeetifyKey { get; set; } = "";
    /// <summary>Off keeps the key, but asks Leetify nothing.</summary>
    public bool UseLeetify { get; set; } = true;
    /// <summary>What was chosen on the Record page.</summary>
    public Json.Map? Recording { get; set; }
    /// <summary>Settings of a video that the user has saved under a name.</summary>
    public VideoPresets Presets { get; private set; } = new();
    /// <summary>How the players of the last demos are shown in a video.</summary>
    public PlayerLooks Looks { get; private set; } = new();
    /// <summary>What the last test was made with, so that the next one measures the same.</summary>
    public LastTest Testing { get; set; } = new();
    /// <summary>A change that is being measured before and after. Null when there is none, and to drop it: the runs that were made stay in the results. Save it after each step, because Windows can be started again between them.</summary>
    public Turns? Turns { get; set; }
    /// <summary>Our own programs that are used instead of the outside ones.</summary>
    public OwnTools Tools { get; set; } = new();
    /// <summary>Whether our own demo player and latency monitor were turned on once. After that only the user changes them.</summary>
    public bool OwnToolsOffered { get; set; }
    /// <summary>The power plan "High performance" is used during tests, and only then.</summary>
    public bool HighPower { get; set; }
    /// <summary>How fast videos were made on this PC, by <see cref="RecordingPace.KeyOf"/>.</summary>
    public Dictionary<string, double> Paces { get; } = new();
    /// <summary>How often the latency monitor measures after the scored runs.</summary>
    public int LatencyRuns { get; set; } = 1;
    /// <summary>How many mouse movements do not end a test, or <see cref="InputCounter.AnyMovement"/>.</summary>
    public int Forgiven { get; set; } = 1;
    /// <summary>A sound when all tests have ended.</summary>
    public bool EndSound { get; set; } = true;
    /// <summary>How a demo is watched in CS2.</summary>
    public WatchChoice Watching { get; set; } = new();
    /// <summary>What was marked in demos and is not a video yet.</summary>
    public MarkedParts Marked { get; private set; } = new();
    /// <summary>What was chosen the last time background apps were closed.</summary>
    public AppChoice Background { get; set; } = new();
    /// <summary>The file could not be opened. It is left alone then, because saving would replace good settings with the normal ones.</summary>
    public bool Untouchable { get; private set; }
    /// <summary>The key for PandaScore, encrypted by Windows. Empty means that it is not asked about professional matches.</summary>
    public string PandaScoreKey { get; set; } = "";
    /// <summary>The same for FACEIT.</summary>
    public string FaceitKey { get; set; } = "";
    /// <summary>The page of FACEIT that was looked at last, so that a ranking is there again the next time.</summary>
    public string FaceitPage { get; set; } = "";
    /// <summary>Which parts of the Pro events page are on.</summary>
    public ProChoice Pro { get; set; } = new();

    public static string ColorKey(TestKind test, string label) => $"{test}|{label}";

    /// <summary>A set has another name now. It keeps its color and its place in the saved views.</summary>
    public void Renamed(TestKind test, string old, string name)
    {
        string from = ColorKey(test, old), to = ColorKey(test, name); if (Colors.TryGetValue(from, out string? color)) { Colors.Remove(from); Colors[to] = color; }
        for (int i = 0; i < Views.Count; i++) Views[i] = Views[i] with { Runs = Views[i].Runs.Select(r => r.StartsWith(from + "|", StringComparison.OrdinalIgnoreCase) ? to + r.Substring(from.Length) : r).ToList() };
        if (Turns is Turns t && t.Options.Includes(test) && !(t.Options.Dust2 && t.Options.Demo)) Turns = t with { Before = ResultFile.SameLabel(t.Before, old) ? name : t.Before, After = ResultFile.SameLabel(t.After, old) ? name : t.After }; // with both tests the other set still has the old name
    }

    /// <summary>A demo has another name now. Everything here that names it follows. Returns whether there was anything.</summary>
    public bool DemoMoved(string from, string to)
    {
        bool Is(string? file) => string.Equals(file, from, StringComparison.OrdinalIgnoreCase); bool any = false; if (Is(Testing.File)) { Testing = Testing with { File = to }; any = true; } if (Turns is Turns t && Is(t.Options.DemoFile)) { Turns = t with { Options = t.Options with { DemoFile = to, FormerNames = string.Join("|", t.Options.FormerNames.Split('|').Append(from.Substring(from.LastIndexOfAny(new[] { '\\', '/' }) + 1)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)) } }; any = true; }
        void Look(Json.Map m) { foreach (string key in m.Keys.ToList()) if (Is(m.Text(key))) { m[key] = to; any = true; } else if (m.Child(key) is Json.Map below) Look(below); }
        if (Recording != null) Look(Recording); if (Marked.Of(from).Count > 0) { Marked.Moved(from, to); any = true; } any |= Looks.Moved(from, to); return any;
    }

    // ---------- file ----------

    /// <summary>
    /// Reads the settings. A damaged file is put aside and the app starts with the normal settings. <paramref name="problem"/> says so then.
    /// </summary>
    public static AppSettings Load(string root, out string? problem)
    {
        string file = Path.Combine(root, FileName); problem = null;
        if (!File.Exists(file)) return new AppSettings();
        try { return Parse(ReadShared(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = $"Your settings could not be opened, so changes to them are not saved this time: {e.Message}";
            return new AppSettings { Untouchable = true };
        }
        catch (FormatException e)
        {
            problem = $"Your settings could not be read, so the normal ones are used: {e.Message}";
            try { File.Copy(file, file + ".damaged", true); problem += $". The old file is kept as {FileName}.damaged"; }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { problem += $". It could not be copied, so it stays and changes are not saved this time: {copy.Message}"; return new AppSettings { Untouchable = true }; }
            return new AppSettings();
        }
    }

    static string ReadShared(string file)
    {
        for (int i = 1; ; i++)
            try { using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return r.ReadToEnd(); }
            catch (IOException) when (i < 5) { System.Threading.Thread.Sleep(50); } // a virus scanner or a backup looks at a file only for a moment
    }

    /// <summary>Returns false when the file must not be touched, because it could not be read at the start.</summary>
    public bool Save(string root)
    {
        if (Untouchable) return false;
        string file = Path.Combine(root, FileName), fresh = file + ".new";
        using (var s = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.Read)) using (var w = new StreamWriter(s)) { w.Write(ToText()); w.Flush(); s.Flush(true); } // on the drive, because a PC with a new overclock can crash in the next moment
        ResultFile.Replace(fresh, file); return true;
    }

    public string ToText()
    {
        var paces = new Json.Map(); foreach (var p in Paces) paces[p.Key] = p.Value;
        var colors = new Json.Map(); foreach (var c in Colors) colors[c.Key] = c.Value;
        var all = new Json.Map
        {
            ["AnimatedSky"] = AnimatedSky, ["WindowWidth"] = WindowWidth, ["WindowHeight"] = WindowHeight, ["Maximized"] = Maximized, ["LeetifyKey"] = LeetifyKey, ["UseLeetify"] = UseLeetify, ["Recording"] = Recording, ["Testing"] = Testing.ToMap(), ["Tools"] = Tools.ToMap(), ["OwnToolsOffered"] = OwnToolsOffered, ["HighPower"] = HighPower, ["Paces"] = paces, ["LatencyRuns"] = LatencyRuns, ["Forgiven"] = Forgiven, ["EndSound"] = EndSound, ["Watching"] = Watching.ToMap(), ["Background"] = Background.ToMap(), ["Graphs"] = Write(Graphs), ["Colors"] = colors,
            ["Views"] = new Json.List(Views.Select(v => (object?)new Json.Map { ["Name"] = v.Name, ["Test"] = v.Test.ToString(), ["Runs"] = new Json.List(v.Runs), ["Setup"] = Write(v.Setup) }))
        };
        all["Presets"] = Presets.ToList(); all["Looks"] = Looks.ToList();
        all["PandaScoreKey"] = PandaScoreKey; all["FaceitKey"] = FaceitKey; all["FaceitPage"] = FaceitPage; all["Pro"] = Pro.ToMap(); if (Turns != null) all["Turns"] = Turns.ToMap(); all["Marked"] = Marked.ToList(); return all.ToText();
    }

    static Json.Map Write(GraphSetup s) => new()
    {
        ["Panels"] = new Json.List(s.Panels.Select(p => (object?)new Json.Map { ["Kind"] = p.Kind.ToString(), ["Wide"] = p.Wide, ["Height"] = p.Height.ToString() })),
        ["Numbers"] = new Json.List(s.Numbers), ["FpsTarget"] = s.FpsTarget, ["StutterMs"] = s.StutterMs
    };

    /// <summary>Values that are missing or make no sense, for example from a newer version, are replaced by the normal ones.</summary>
    public static AppSettings Parse(string text)
    {
        Json.Map m = Json.Parse(text) as Json.Map ?? throw new FormatException("the file has no settings in it");
        var s = new AppSettings
        {
            AnimatedSky = m.Flag("AnimatedSky") ?? true, Maximized = m.Flag("Maximized") ?? false,
            WindowWidth = Between(m.Number("WindowWidth"), 200, 20000), WindowHeight = Between(m.Number("WindowHeight"), 200, 20000), Graphs = ReadSetup(m.Child("Graphs")),
            LeetifyKey = m.Text("LeetifyKey") ?? "", UseLeetify = m.Flag("UseLeetify") ?? true, Recording = m.Child("Recording"), Testing = LastTest.From(m.Child("Testing")), Tools = OwnTools.From(m.Child("Tools")), OwnToolsOffered = m.Flag("OwnToolsOffered") ?? false, HighPower = m.Flag("HighPower") ?? false, LatencyRuns = BenchPlan.LatencyRuns(m.Number("LatencyRuns")), Forgiven = m.Number("Forgiven") is double n && InputCounter.Choices.Any(c => c == n) ? (int)n : 1, EndSound = m.Flag("EndSound") ?? true, Watching = WatchChoice.From(m.Child("Watching")), Background = AppChoice.From(m.Child("Background"))
        };
        s.Presets = VideoPresets.From(m.Items("Presets")); s.Looks = PlayerLooks.From(m.Items("Looks"));
        if (m.Child("Paces") is Json.Map paces) foreach (string key in paces.Keys) if (paces.Number(key) is > 0 and double p) s.Paces[key] = p;
        if (m.Child("Colors") is Json.Map colors) foreach (string key in colors.Keys) if (colors.Text(key) is string c && IsColor(c)) s.Colors[key] = c;
        s.PandaScoreKey = m.Text("PandaScoreKey") ?? ""; s.FaceitKey = m.Text("FaceitKey") ?? ""; s.FaceitPage = m.Text("FaceitPage") ?? ""; s.Pro = ProChoice.From(m.Child("Pro")); s.Turns = Turns.From(m.Child("Turns")); s.Marked = MarkedParts.From(m.Items("Marked"));
        foreach (Json.Map v in m.Items("Views").Maps)
            if (v.Text("Name") is { Length: > 0 } name)
                s.Views.Add(new SavedView(name, ReadSetup(v.Child("Setup")), Read(v.Text("Test"), TestKind.Dust2), v.Items("Runs").Texts.ToList()));
        return s;
    }

    static GraphSetup ReadSetup(Json.Map? m)
    {
        if (m == null) return new GraphSetup();
        List<PanelSetting> panels = m.Items("Panels").Maps.Where(p => Enum.TryParse(p.Text("Kind"), out PanelKind k) && Enum.IsDefined(typeof(PanelKind), k))
            .Select(p => new PanelSetting(Read(p.Text("Kind"), PanelKind.FrameTime), p.Flag("Wide") ?? true, Read(p.Text("Height"), PanelHeight.Medium)))
            .GroupBy(p => p.Kind).Select(g => g.First()).ToList();
        List<string> numbers = m.Items("Numbers").Texts.Where(n => Comparison.Stats.Any(s => s.Column == n)).Distinct().Take(GraphSetup.MostNumbers).ToList();
        return new GraphSetup
        {
            Panels = m.Has("Panels") ? panels : GraphSetup.DefaultPanels, Numbers = m.Has("Numbers") ? numbers : GraphSetup.DefaultNumbers,
            FpsTarget = Between(m.Number("FpsTarget"), 1, 10000), StutterMs = Between(m.Number("StutterMs"), 0.1, 1000)
        };
    }

    static T Read<T>(string? text, T normal) where T : struct => Enum.TryParse(text, out T v) && Enum.IsDefined(typeof(T), v) ? v : normal;
    static double? Between(double? value, double low, double high) => value >= low && value <= high ? value : null;

    public static bool IsColor(string text) => text.Length == 7 && text[0] == '#' && text.Skip(1).All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
