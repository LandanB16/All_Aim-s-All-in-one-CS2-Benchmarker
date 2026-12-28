using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What the user has chosen for watching a demo in CS2.</summary>
public sealed record WatchChoice
{
    /// <summary>Whether latency and load are shown above the game.</summary>
    public bool Overlay { get; init; } = true;
    /// <summary>Whether it is explained before CS2 opens.</summary>
    public bool Warn { get; init; } = true;

    /// <summary>Whether the Record page offers it at all.</summary>
    public bool Offered { get; init; } = true;
    /// <summary>The values that the overlay leaves out, by the names of <see cref="LiveReading.Lines"/>.</summary>
    public string Without { get; init; } = "";

    public bool Shows(string value) => !Without.Split(',').Contains(value);
    /// <summary>An overlay without a value would only be an empty box.</summary>
    public bool HasOverlay => Overlay && Values.Any(Shows);
    public static readonly string[] Values = new LiveReading(null, null, null, null).Lines().Select(v => v.Name).ToArray();

    public Json.Map ToMap() => new() { [nameof(Overlay)] = Overlay, [nameof(Warn)] = Warn, [nameof(Offered)] = Offered, [nameof(Without)] = Without };
    public static WatchChoice From(Json.Map? m) => m == null ? new() : new() { Overlay = m.Flag(nameof(Overlay)) ?? true, Warn = m.Flag(nameof(Warn)) ?? true, Offered = m.Flag(nameof(Offered)) ?? true, Without = m.Text(nameof(Without)) ?? "" };
}

/// <summary>
/// Knows where a demo is while CS2 plays it. CS2 only says it after a jump, so in between it is counted from the time, the speed and the pauses. All times are in seconds
/// of any clock.
/// </summary>
public sealed class DemoClock
{
    readonly double rate; readonly int last; double tick, since;
    public DemoClock(double rate, int last) { this.rate = rate; this.last = last; }

    public bool Paused { get; private set; } = true;
    public double Speed { get; private set; } = 1;
    /// <summary>Whether CS2 is on its way to another place.</summary>
    public bool Jumping { get; private set; }

    public int Tick(double now) => (int)Math.Max(1, Math.Min(last, Exact(now)));
    double Exact(double now) => Paused || Jumping ? tick : tick + Math.Max(0, now - since) * rate * Speed;
    void Settle(double now) { tick = Tick(now); since = now; }

    /// <summary>CS2 has arrived. The demo goes on from here, unless it is paused.</summary>
    public void Arrive(int at, double now) { tick = at; since = now; if (!Jumping && !Started) Paused = false; Started = true; Jumping = false; }
    public bool Started { get; private set; }
    public void Jump(int to) { tick = Math.Max(1, Math.Min(last, to)); Jumping = true; }
    public void Pause(bool on, double now) { Settle(now); Paused = on; }
    public void Run(double speed, double now) { Settle(now); Speed = speed; }
}

/// <summary>A part of a demo that the user wants to have in the video.</summary>
public sealed record DemoClip(int From, int To, string Name);

/// <summary>The parts that were marked while the demo was watched.</summary>
public sealed class DemoClips
{
    readonly List<DemoClip> all = new(); readonly DemoMatch match;
    /// <param name="earlier">What was marked in this demo the last time.</param>
    public DemoClips(DemoMatch match, IEnumerable<DemoClip>? earlier = null) { this.match = match; foreach (DemoClip c in earlier ?? Array.Empty<DemoClip>()) Add(c); }
    public IReadOnlyList<DemoClip> All => all;
    /// <summary>Where a part begins that has no end yet.</summary>
    public int? Open { get; private set; }

    public static MatchRound? RoundAt(DemoMatch match, int tick) => match.Rounds.OrderBy(r => r.From).LastOrDefault(r => tick >= r.From - 15 * match.TickRate) ?? match.Rounds.OrderBy(r => r.From).FirstOrDefault(); // the time to buy belongs to its round

    /// <summary>Where a tick is, such as "Round 5, 0:42". The time counts from when the players can move.</summary>
    public static string Place(DemoMatch match, int tick)
    {
        if (RoundAt(match, tick) is not MatchRound r) return ""; double seconds = Math.Max(0, (tick - r.From) / match.TickRate);
        return $"Round {r.Number}, {(int)seconds / 60}:{(int)seconds % 60:00}";
    }

    /// <summary>Begins a part, or ends the one that has begun. A part that is shorter than a second is none. Returns whether one is open now.</summary>
    public bool Mark(int tick)
    {
        if (Open is not int from) { Open = tick; return true; }
        Open = null; if (tick < from) (from, tick) = (tick, from); if (tick - from >= match.TickRate) Add(new(from, tick, Place(match, from))); return false;
    }

    /// <summary>CS2 is closed. A part that has no end yet ends here, so that it is not lost.</summary>
    public void End(int tick) { if (Open != null) Mark(tick); }

    /// <summary>A whole round, with some seconds before and after it. Nothing happens when it is there already.</summary>
    public void Add(MatchRound round, double lead, double? after = null)
    {
        double around = lead * match.TickRate; int from = (int)Math.Max(1, Math.Round(round.From - around)), to = (int)Math.Round(round.To + (after ?? lead) * match.TickRate); var clip = new DemoClip(from, to, $"Round {round.Number}, all of it");
        if (!all.Contains(clip)) Add(clip);
    }

    void Add(DemoClip clip) { all.Add(clip); all.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To)); }
    public void Remove(DemoClip clip) => all.Remove(clip);

    /// <summary>For the video: in order, and what overlaps is only there once. The end of the demo is left out, because CS2 has to hear its command to quit.</summary>
    public List<(int From, int To)> Parts()
    {
        var parts = new List<(int From, int To)>(); int last = match.LastTick > 0 ? match.LastTick - (int)(1.25 * match.TickRate) : int.MaxValue;
        foreach (DemoClip c in all)
        {
            int to = Math.Min(c.To, last); if (to <= c.From) continue;
            if (parts.Count > 0 && c.From <= parts[^1].To + match.TickRate) parts[^1] = (parts[^1].From, Math.Max(parts[^1].To, to)); else parts.Add((c.From, to));
        }
        return parts;
    }
}

/// <summary>
/// The parts that were marked in each demo and have no video yet. They are in the settings, so they are still there when CS2 or this app was closed or crashed, or when
/// a recording failed.
/// </summary>
public sealed class MarkedParts
{
    const int Most = 20; readonly List<(string Demo, IReadOnlyList<DemoClip> Clips)> all = new(); // the newest is the last one
    int Place(string demo) => all.FindIndex(a => a.Demo.Equals(demo, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<DemoClip> Of(string demo) => Place(demo) is >= 0 and int i ? all[i].Clips : Array.Empty<DemoClip>();
    /// <summary>Without any parts the demo is forgotten.</summary>
    public void Set(string demo, IEnumerable<DemoClip> clips) { if (Place(demo) is >= 0 and int i) all.RemoveAt(i); List<DemoClip> now = clips.ToList(); if (now.Count > 0) all.Add((demo, now)); if (all.Count > Most) all.RemoveAt(0); }
    /// <summary>The file of a demo has another name now.</summary>
    public void Moved(string from, string to) { if (Place(from) is >= 0 and int i) all[i] = (to, all[i].Clips); }

    public Json.List ToList() => new(all.Select(a => (object?)new Json.Map { ["File"] = a.Demo, ["Parts"] = new Json.List(a.Clips.Select(c => (object?)new Json.Map { ["From"] = c.From, ["To"] = c.To, ["Name"] = c.Name })) }));
    public static MarkedParts From(Json.List list)
    {
        var m = new MarkedParts(); foreach (Json.Map a in list.Maps) if (a.Text("File") is { Length: > 0 } file) m.Set(file, a.Items("Parts").Maps.Where(c => c.Number("From") is >= 1 && c.Number("To") > c.Number("From") && c.Number("To") <= int.MaxValue).Select(c => new DemoClip((int)c.Number("From")!, (int)c.Number("To")!, c.Text("Name") ?? "")));
        return m;
    }
}
