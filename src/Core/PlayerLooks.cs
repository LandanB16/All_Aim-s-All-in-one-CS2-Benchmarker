using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>How the players of the last demos were set up for a video, so that it is there again when the same demo is chosen or read once more.</summary>
public sealed class PlayerLooks
{
    public const int Most = 20;
    readonly List<(string Demo, IReadOnlyList<PlayerLook> Players)> all = new(); // the newest is the last one

    int At(string demo) => all.FindIndex(d => d.Demo.Equals(demo, StringComparison.OrdinalIgnoreCase));

    /// <summary>The players of a demo with what was changed for them.</summary>
    public IReadOnlyList<PlayerLook> Of(string demo, IReadOnlyDictionary<string, string> players)
    {
        int at = At(demo); IReadOnlyList<PlayerLook> known = at < 0 ? Array.Empty<PlayerLook>() : all[at].Players;
        return players.Select(p => known.FirstOrDefault(k => k.SteamId == p.Key) is PlayerLook k ? k with { Original = p.Value } : new PlayerLook(p.Key, p.Value)).ToList();
    }

    /// <summary>Keeps what is changed. Returns whether that is something new.</summary>
    public bool Keep(string demo, IEnumerable<PlayerLook> players)
    {
        List<PlayerLook> changed = players.Where(p => p.Changed).ToList(); int at = At(demo); if (at < 0 ? changed.Count == 0 : all[at].Players.SequenceEqual(changed)) return false;
        if (at >= 0) all.RemoveAt(at); if (changed.Count > 0) all.Add((demo, changed)); if (all.Count > Most) all.RemoveAt(0); return true;
    }

    /// <summary>The file of a demo has another name now.</summary>
    public bool Moved(string from, string to) { int at = At(from); if (at < 0) return false; all[at] = (to, all[at].Players); return true; }

    public Json.List ToList() => new(all.Select(d => (object?)new Json.Map { ["Demo"] = d.Demo, ["Players"] = new Json.List(d.Players.Select(p => (object?)new Json.Map { ["Id"] = p.SteamId, ["Original"] = p.Original, ["Name"] = p.Name, ["Kills"] = p.Kills, ["Highlight"] = p.Highlight, ["Voice"] = p.Voice })) }));

    public static PlayerLooks From(Json.List saved)
    {
        var made = new PlayerLooks(); foreach (Json.Map d in saved.Maps) if (d.Text("Demo") is { Length: > 0 } demo)
            made.Keep(demo, d.Items("Players").Maps.Where(p => p.Id("Id").Length > 0).Select(p => new PlayerLook(p.Id("Id"), p.Text("Original") ?? "") { Name = p.Text("Name") ?? "", Kills = p.Flag("Kills") ?? true, Highlight = p.Flag("Highlight") ?? false, Voice = p.Flag("Voice") ?? true }));
        return made;
    }
}
