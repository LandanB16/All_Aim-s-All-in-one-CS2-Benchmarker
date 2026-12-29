using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

public enum MomentKind { Smoke, Fire, He, Flash, Kill, RoundStart, RoundEnd }

/// <summary>Something that happened in the measured part of a demo test, in seconds from its beginning. A kill and the ends of a round have no length.</summary>
public readonly record struct Moment(MomentKind Kind, double From, double To)
{
    public bool IsInstant => Kind is MomentKind.Kill or MomentKind.RoundStart or MomentKind.RoundEnd;
    public string Name => Kind switch { MomentKind.Smoke => "Smoke", MomentKind.Fire => "Fire", MomentKind.He => "HE grenade", MomentKind.Flash => "Flashbang", MomentKind.Kill => "Kill", MomentKind.RoundStart => "Players can move", _ => "Round is decided" };
}

/// <summary>
/// What a demo says about the seconds that a test measured: the grenades that could be seen, the kills and the ends of the round. With them a drop of the
/// FPS has a likely reason. The times come from the ticks of the demo and are right to about half a second, because CS2 does not say at which tick a frame was.
/// </summary>
public static class DemoMoments
{
    /// <param name="startTick">The tick at which the playback began, as it is saved with the run.</param>
    /// <param name="warmUp">The seconds that were played before the measuring began.</param>
    /// <param name="seconds">How long the measured part is.</param>
    public static List<Moment> Of(DemoMatch match, double startTick, double warmUp, double seconds)
    {
        double rate = match.TickRate > 0 ? match.TickRate : 64, first = startTick + warmUp * rate, last = first + seconds * rate; var all = new List<Moment>();
        double At(double tick) => (tick - first) / rate; bool Inside(double tick) => tick >= first && tick <= last;
        foreach (MatchRound round in match.Rounds)
        {
            foreach (Effect e in round.Effects)
            {
                MomentKind? kind = e.Kind switch { Grenade.Smoke => MomentKind.Smoke, Grenade.Fire => MomentKind.Fire, Grenade.He => MomentKind.He, Grenade.Flash => MomentKind.Flash, _ => null }; // a decoy is nothing to draw
                if (kind is MomentKind k && e.To >= first && e.From <= last) all.Add(new Moment(k, At(Math.Max(first, e.From)), At(Math.Min(last, e.To))));
            }
            foreach ((string _, double tick) in round.Kills) if (Inside(tick)) all.Add(new Moment(MomentKind.Kill, At(tick), At(tick)));
            if (Inside(round.From)) all.Add(new Moment(MomentKind.RoundStart, At(round.From), At(round.From)));
            if (Inside(round.To)) all.Add(new Moment(MomentKind.RoundEnd, At(round.To), At(round.To)));
        }
        return all.OrderBy(m => m.From).ThenBy(m => m.Kind).ToList();
    }

    /// <summary>The moments at a second, or within a reach of it for those that have no length.</summary>
    public static List<Moment> At(IEnumerable<Moment> all, double second, double reach) => all.Where(m => second >= m.From - (m.IsInstant ? reach : 0) && second <= m.To + (m.IsInstant ? reach : 0)).ToList();
}
