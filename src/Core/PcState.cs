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
    readonly List<KeyValuePair<string, string>> values = new();
    public IReadOnlyList<KeyValuePair<string, string>> Values => values;

    public void Add(string name, string? value) { if (!string.IsNullOrWhiteSpace(value) && values.All(v => v.Key != name)) values.Add(new(name, value!.Trim())); }

    public void Save(string folder)
    {
        var map = new Json.Map(); foreach (var v in values) map[v.Key] = v.Value;
        string file = Path.Combine(folder, FileName), fresh = file + ".new"; File.WriteAllText(fresh, map.ToText()); ResultFile.Replace(fresh, file);
    }

    /// <summary>What was saved with a set, or null when there is nothing that can be used. Older sets have none.</summary>
    public static PcState? Read(string folder)
    {
        string file = Path.Combine(folder, FileName); if (!File.Exists(file)) return null;
        try
        {
            if (Json.Parse(File.ReadAllText(file)) is not Json.Map map) return null;
            var state = new PcState(); foreach (string key in map.Keys) state.Add(key, map.Text(key)); return state;
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { return null; } // the numbers can be compared without it
    }

    // ---------- comparing ----------

    /// <summary>Said when a set is from before these settings were saved, because then nothing can be said about them. Null when both have them.</summary>
    public static string? Missing(string before, PcState? then, string after, PcState? now)
    {
        List<string> without = new[] { (before, then), (after, now) }.Where(s => s.Item2 == null).Select(s => s.Item1).ToList();
        return without.Count == 0 ? null : $"The settings of Windows and CS2 were not saved with {string.Join(" and ", without)}, so a change there would not be shown.";
    }

    /// <summary>What is different, such as "power plan (Balanced, then High performance)". Only what is known of both sets counts.</summary>
    public static List<string> Changes(PcState? before, PcState? after)
    {
        if (before == null || after == null) return new();
        Dictionary<string, string> then = after.values.ToDictionary(v => v.Key, v => v.Value);
        return before.values.Where(v => then.TryGetValue(v.Key, out string? now) && !string.Equals(now, v.Value, StringComparison.OrdinalIgnoreCase)).Select(v => $"{v.Key} ({v.Value}, then {then[v.Key]})").ToList();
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
