using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>
/// How the PC and CS2 were set up during a test. It is saved once for each set, so that a comparison can name what else was different. A value that could not be read is
/// left out, and then nothing is said about it.
/// </summary>
public sealed class PcState
{
    public const string FileName = "pc.json";
    /// <summary>Names of values. The driver and the version of CS2 are in the results of each run and not in the file, so they are only here when the state of now was asked for.</summary>
    public const string Windows = "Windows build", Driver = "graphics driver", Game = "CS2 version";
    /// <summary>Only there when a measured round was tested with the settings of that measurement.</summary>
    public const string DemoSettings = "demo settings";
    readonly List<KeyValuePair<string, string>> values = new();
    public IReadOnlyList<KeyValuePair<string, string>> Values => values;

    public void Add(string name, string? value) { if (!string.IsNullOrWhiteSpace(value) && values.All(v => v.Key != name)) values.Add(new(name, value!.Trim())); }

    public void Save(string folder) => Save(folder, FileName);

    void Save(string folder, string name)
    {
        var map = new Json.Map(); foreach (var v in values) map[v.Key] = v.Value;
        string file = Path.Combine(folder, name), fresh = file + ".new"; File.WriteAllText(fresh, map.ToText()); ResultFile.Replace(fresh, file);
    }

    /// <summary>What was saved with a set, or null when there is nothing that can be used. Older sets have none.</summary>
    public static PcState? Read(string folder) => Read(folder, FileName);

    static PcState? Read(string folder, string name)
    {
        string file = Path.Combine(folder, name); if (!File.Exists(file)) return null;
        try
        {
            if (Json.Parse(File.ReadAllText(file)) is not Json.Map map) return null;
            var state = new PcState(); foreach (string key in map.Keys) state.Add(key, map.Text(key)); return state;
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { return null; } // the numbers can be compared without it
    }

    // ---------- runs that were added later ----------

    /// <summary>The state from this run on.</summary>
    public sealed record Since(int From, PcState State);

    static string FileFrom(int run) => run <= 1 ? FileName : $"pc{run}.json";

    /// <summary>
    /// All states that were saved with a set. The first one has its usual name, and one that differs from the one before it is beside it with the number of its first run. With
    /// <paramref name="runs"/>, states in which no run was finished are left out.
    /// </summary>
    public static List<Since> ReadAll(string folder, IReadOnlyCollection<int>? runs = null)
    {
        if (!Directory.Exists(folder)) return new();
        List<Since> all = Files(folder).Select(f => (f.From, State: Read(folder, FileFrom(f.From)))).Where(s => s.State != null).Select(s => new Since(s.From, s.State!)).ToList();
        return runs == null ? all : all.Where((s, i) => runs.Any(r => (r >= s.From || s.From == 1) && (i + 1 == all.Count || r < all[i + 1].From))).ToList();
    }

    static List<(int From, string File)> Files(string folder) => Directory.GetFiles(folder, "pc*.json").Select(f => (Name: Regex.Match(Path.GetFileName(f), @"^pc(\d{0,6})\.json$", RegexOptions.IgnoreCase), File: f)).Where(f => f.Name.Success)
        .Select(f => (int.TryParse(f.Name.Groups[1].Value, out int run) ? run : 1, f.File)).OrderBy(f => f.Item1).ToList();

    /// <summary>Saves the state for runs that are added from number <paramref name="first"/> on. Returns what is different from the runs before, such as "power plan (Balanced, now High performance)", or null. The same state is not saved twice.</summary>
    /// <param name="runs">The numbers of the runs that are there already.</param>
    public static string? Keep(string folder, PcState now, int first, IReadOnlyCollection<int> runs)
    {
        List<Since> used = ReadAll(folder, runs); Since? last = used.LastOrDefault(); bool same = last != null && Changes(last.State, now).Count == 0;
        foreach ((int from, string file) in Files(folder)) if (used.All(s => s.From != from) && (from > 1 || runs.Count == 0)) File.Delete(file); // from a test that was stopped before its first run
        if (!same) now.Save(folder, FileFrom(runs.Count == 0 ? 1 : first));
        return same || last == null ? null : string.Join("; ", Changes(last.State, now, "now"));
    }

    /// <summary>A sentence about what changed on the PC between the runs of one set, or null.</summary>
    public static string? Within(string label, IReadOnlyList<Since> states)
    {
        var said = new List<string>();
        foreach (string key in states.SelectMany(s => s.State.values.Select(v => v.Key)).Distinct())
        {
            List<string> parts = new(); string? last = null;
            foreach (Since s in states) if (s.State.Of(key) is string value && !string.Equals(value, last, StringComparison.OrdinalIgnoreCase)) { parts.Add(last == null ? value : $"{value} from run {s.From} on"); last = value; }
            if (parts.Count > 1) said.Add($"{key} ({string.Join(", ", parts)})");
        }
        return said.Count == 0 ? null : $"The PC was not set up the same in all runs of {label}: {string.Join("; ", said)}.";
    }

    /// <summary>One value, or null when it is not known.</summary>
    public string? Of(string name) => values.Where(v => v.Key == name).Select(v => v.Value).FirstOrDefault();

    // ---------- comparing ----------

    /// <summary>The same for sets that were measured in several states. A set that had the old and the new one, as after runs in turns, has both named.</summary>
    public static List<string> Changes(IReadOnlyList<PcState> before, IReadOnlyList<PcState> after)
    {
        static List<string> All(IEnumerable<PcState> states, string key) => states.Select(s => s.Of(key)).Where(v => v != null).Select(v => v!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return before.SelectMany(s => s.values.Select(v => v.Key)).Distinct().Select(k => (Key: k, Then: All(before, k), Now: All(after, k))).Where(k => k.Now.Count > 0 && !new HashSet<string>(k.Then, StringComparer.OrdinalIgnoreCase).SetEquals(k.Now))
            .Select(k => $"{k.Key} ({string.Join(" and ", k.Then)}, then {string.Join(" and ", k.Now)})").ToList();
    }

    /// <summary>Said when a set is from before these settings were saved, because then nothing can be said about them. Null when both have them.</summary>
    public static string? Missing(string before, PcState? then, string after, PcState? now)
    {
        List<string> without = new[] { (before, then), (after, now) }.Where(s => s.Item2 == null).Select(s => s.Item1).ToList();
        return without.Count == 0 ? null : $"The settings of Windows and CS2 were not saved with {string.Join(" and ", without)}, so a change there would not be shown.";
    }

    /// <summary>What is different, such as "power plan (Balanced, then High performance)". Only what is known of both sets counts.</summary>
    public static List<string> Changes(PcState? before, PcState? after) => Changes(before, after, "then");

    static List<string> Changes(PcState? before, PcState? after, string word)
    {
        if (before == null || after == null) return new();
        Dictionary<string, string> then = after.values.ToDictionary(v => v.Key, v => v.Value);
        return before.values.Where(v => then.TryGetValue(v.Key, out string? now) && !string.Equals(now, v.Value, StringComparison.OrdinalIgnoreCase)).Select(v => $"{v.Key} ({v.Value}, {word} {then[v.Key]})").ToList();
    }

    // ---------- the settings of CS2 ----------

    static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["r_low_latency"] = "NVIDIA Reflex", ["mat_vsync"] = "V-Sync", ["msaa_samples"] = "MSAA", ["r_csgo_cmaa_enable"] = "CMAA", ["videocfg_shadow_quality"] = "shadow quality", ["videocfg_dynamic_shadows"] = "dynamic shadows",
        ["videocfg_texture_detail"] = "texture detail", ["r_texturefilteringquality"] = "texture filtering", ["shaderquality"] = "shader detail", ["videocfg_particle_detail"] = "particle detail", ["videocfg_ao_detail"] = "ambient occlusion",
        ["videocfg_hdr_detail"] = "HDR quality", ["videocfg_fsr_detail"] = "FSR", ["fullscreen"] = "fullscreen", ["refreshrate_numerator"] = "CS2 refresh rate"
    };
    /// <summary>These say nothing about the speed, or the results have them already. The resolution of a test is not the one that is saved here.</summary>
    static readonly HashSet<string> Left = new(StringComparer.OrdinalIgnoreCase) { "defaultres", "defaultresheight", "knowndevice", "refreshrate_denominator" };

    /// <summary>Adds all settings of cs2_video.txt. One without a name of its own is called as in the file.</summary>
    public void AddVideoSettings(string text)
    {
        foreach (Match m in Regex.Matches(text, "\"setting\\.([^\"]+)\"\\s+\"([^\"]*)\""))
            if (!Left.Contains(m.Groups[1].Value)) Add(Names.TryGetValue(m.Groups[1].Value, out string? name) ? name : $"CS2 setting {m.Groups[1].Value}", m.Groups[2].Value);
    }
}
