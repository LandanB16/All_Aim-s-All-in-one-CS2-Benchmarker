using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>All settings of a video under a name, such as "Discord". The folder is not one of them, because it belongs to this PC, and neither are the players, because they belong to a demo.
/// It holds every value and not only the changed ones, so it makes the same video when CS Demo Manager is set up in another way, and on another PC.</summary>
/// <param name="Setup">As <see cref="AppSettings.Recording"/>, but with <see cref="VideoOptions.Values"/>.</param>
public sealed record VideoPreset(string Name, Json.Map Setup)
{
    const string Folder = "Folder";
    internal static Json.Map Copy(Json.Map of) => (Json.Map)Json.Parse(of.ToText())!;
    /// <summary>Where a tool is on this PC. That is no part of a preset either.</summary>
    static readonly string[] Places = { VideoOptions.HlaeFile, VideoOptions.HlaeFolder, VideoOptions.FfmpegFile };
    internal static Json.Map Without(Json.Map of) { Json.Map all = Copy(of); all.Remove(Folder); if (all.Child("Options") is Json.Map options) foreach (string place in Places) options.Remove(place); return all; }

    /// <summary>These settings instead of the ones of now. What is not in the preset stays, such as the folder.</summary>
    public Json.Map Over(Json.Map now)
    {
        static void Put(Json.Map from, Json.Map to) { foreach (string key in from.Keys) if (from[key] is Json.Map deeper && to[key] is Json.Map there) Put(deeper, there); else to[key] = from[key]; }
        Json.Map all = Copy(now); Put(Copy(Setup), all); return all;
    }

    /// <summary>Whether everything is set as in this preset. A setting that a newer version has added is not in it, and does not count.</summary>
    /// <param name="now">With <see cref="VideoOptions.Values"/>.</param>
    public bool Is(Json.Map now) => Over(now).ToText() == now.ToText();
}

/// <summary>The presets of the user, in the order of their names.</summary>
public sealed class VideoPresets
{
    public const int LongestName = 40;
    readonly List<VideoPreset> all = new();
    public IReadOnlyList<VideoPreset> All => all;

    int At(string name) => all.FindIndex(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    public bool Has(string name) => At(name) >= 0;
    static string? Wrong(string name) => name.Trim().Length == 0 ? "Enter a name" : name.Trim().Length > LongestName ? $"Use at most {LongestName} signs" : null;
    void Sort() => all.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

    /// <summary>Saves the settings of now under a name, instead of what was under it before. Returns what is wrong with the name, or null.</summary>
    public string? Save(string name, Json.Map now)
    {
        if (Wrong(name) is string wrong) return wrong; var p = new VideoPreset(name.Trim(), VideoPreset.Without(now)); int at = At(name); if (at >= 0) all[at] = p; else all.Add(p); Sort(); return null;
    }

    public string? Rename(string old, string name)
    {
        if (Wrong(name) is string wrong) return wrong; int at = At(old), other = At(name); if (at < 0) return "This preset is not there any more"; if (other >= 0 && other != at) return "There is already a preset with this name";
        all[at] = all[at] with { Name = name.Trim() }; Sort(); return null;
    }

    public void Delete(string name) { int at = At(name); if (at >= 0) all.RemoveAt(at); }

    public Json.List ToList() => new(all.Select(p => (object?)new Json.Map { ["Name"] = p.Name, ["Setup"] = p.Setup }));

    /// <summary>What makes no sense, for example because somebody has edited the file, is left out.</summary>
    public static VideoPresets From(Json.List saved)
    {
        var made = new VideoPresets(); foreach (Json.Map m in saved.Maps) if (m.Text("Name") is string name && m.Child("Setup") is Json.Map setup && !made.Has(name)) made.Save(name, setup);
        return made;
    }
}
