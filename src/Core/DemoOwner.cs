using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>Who most likely owns a demo, and how that is known.</summary>
public sealed record DemoOwner(string Player, string Why)
{
    public static readonly DemoOwner Nobody = new("", "");
    public bool IsKnown => Player.Length > 0;
    const int FewestDemos = 3;

    /// <summary>Who only watched the match is in the list of its players too, but has no view in it.</summary>
    /// <param name="accounts">The Steam accounts that were used on this PC. The one that is signed in, or was signed in last, comes first.</param>
    /// <param name="library">All demos that were read so far.</param>
    public static DemoOwner Find(DemoMatch match, IReadOnlyList<string> accounts, IReadOnlyCollection<DemoMatch> library)
    {
        for (int i = 0; i < accounts.Count; i++) if (match.Plays(accounts[i])) return new DemoOwner(accounts[i], i == 0 ? "last Steam login on this PC" : "another Steam login on this PC");
        if (match.Recorder.Length > 0)
        {
            string[] same = match.Players.Where(p => p.Value == match.Recorder && match.Plays(p.Key)).Select(p => p.Key).ToArray(); // names are not unique
            if (same.Length == 1) return new DemoOwner(same[0], "you recorded this demo");
        }
        if (library.Count >= FewestDemos)
        {
            // friends are often in the same matches, so only a player who is alone at the top counts
            var often = match.Players.Keys.Where(match.Plays).Select(id => (Id: id, Times: library.Count(d => d.Players.ContainsKey(id)))).OrderByDescending(p => p.Times).Take(2).ToArray();
            if (often.Length > 0 && often[0].Times >= Math.Max(FewestDemos, library.Count - 1) && (often.Length == 1 || often[1].Times < often[0].Times)) return new DemoOwner(often[0].Id, $"in {often[0].Times} of your {library.Count} demos");
        }
        return Nobody;
    }
}

public enum DemoPart
{
    /// <summary>The heaviest round, measured or predicted, or the one that was chosen.</summary>
    Utility,
    /// <summary>A long round in which both sides could buy everything, if possible one that the own player lives through. The tests did this before.</summary>
    FullBuy
}

/// <summary>Which part of a demo is measured, and through whose eyes.</summary>
public sealed record DemoChoice
{
    public DemoPart Part { get; init; }
    /// <summary>A round, or 0 for the best one.</summary>
    public int Round { get; init; }
    /// <summary>The tick at which the playback begins, or 0 when the test finds it. A round that is measured later would move the part, and then before and after could not be compared.</summary>
    public int Start { get; init; }
    /// <summary>The Steam ID of the player, or nothing for the owner of the demo.</summary>
    public string Player { get; init; } = "";
    /// <summary>How it is known that this player is the user. Empty when it is somebody else.</summary>
    public string Why { get; init; } = "";
    /// <summary>The window has read the demo and shows the user this player and this round. So the test takes just these and does not look for the owner again.</summary>
    public bool Decided { get; init; }
    /// <summary>A round that was measured is tested with the settings and the size of that measurement. Off takes those of a normal demo test. Without a measurement it changes nothing.</summary>
    public bool AsRanked { get; init; } = true;
}
