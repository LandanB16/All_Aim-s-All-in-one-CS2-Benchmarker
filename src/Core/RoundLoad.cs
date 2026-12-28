using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>Why a round is played while the rounds of a demo are measured.</summary>
public enum RoundRole
{
    /// <summary>Until the PC is warm. It never counts.</summary>
    WarmUp,
    /// <summary>The same round again and again. It shows how much the PC itself has changed.</summary>
    Reference,
    First, Repeat
}

/// <summary>One second of a round in one playback. The first one, 0, begins when the players can move.</summary>
/// <param name="CpuMs">The usual CPU time of a frame: the average without the slowest 1 of 50, so that a single stutter does not count.</param>
/// <param name="WorstMs">99 of 100 frames took less CPU time than this.</param>
/// <param name="GpuBound">The part of the second, 0 to 1, in which the graphics card was the limit.</param>
public sealed record RoundSecond(int Second, int Frames, double CpuMs, double WorstMs, double GpuMs, double GpuBound);

/// <summary>One playback of a round.</summary>
/// <param name="Order">The how many-th playback it was, from 1 on.</param>
/// <param name="At">Seconds on the clock of the PC in the middle of it.</param>
public sealed record RoundPass(int Round, int Order, RoundRole Role, double At, IReadOnlyList<RoundSecond> Seconds)
{
    /// <summary>CS2 was started so many times. The PC can only be followed from one playback to the next while it stays open.</summary>
    public int Session { get; init; } = 1;
}

/// <summary>When CS2 played a part of a demo: a tick, and what the millisecond counter of the PC was then. The recorder writes its frames on the same counter.</summary>
public readonly record struct PartClock(double FromTick, double From, double ToTick, double To);

/// <summary>Puts the frames of a recording to the seconds of a round.</summary>
public static class RoundLoad
{
    /// <summary>So long after a jump nothing counts. Particles and animations start over then, and the jump itself makes slow frames.</summary>
    public const double RunIn = 3;
    /// <summary>The graphics card worked for so much of the time of a frame, so the CPU did not decide how long the frame took.</summary>
    const double GpuLimit = 0.9;
    const double Stutters = 0.02; const int FewestFrames = 10;

    /// <summary>Only whole seconds count. Without a second that is whole, the recording does not belong to this part, and that is an error.</summary>
    /// <param name="begins">The tick at which the players can move.</param>
    public static List<RoundSecond> Seconds(Frame[] all, PartClock part, double begins, double rate)
    {
        double played = (part.To - part.From) / 1000, planned = (part.ToTick - part.FromTick) / rate;
        if (planned <= 0 || Math.Abs(played - planned) > 0.5) throw new InvalidDataException($"CS2 played this part in {Numbers.Show(played, "0.0")} s instead of {Numbers.Show(planned, "0.0")} s");
        double zero = part.From + (begins - part.FromTick) / rate * 1000, low = Math.Max(part.From + 1000 * RunIn, zero); // the time at which the players can move
        Frame[] frames = FrameLog.Window(all, low, part.To); if (frames.Length > 0 && frames.All(f => double.IsNaN(f.CpuBusy))) throw new InvalidDataException("The recording has no CPU times");
        var seconds = new List<RoundSecond>();
        foreach (IGrouping<int, Frame> g in frames.Where(f => f.CpuBusy > 0).GroupBy(f => (int)Math.Floor((f.Time - zero) / 1000)).OrderBy(g => g.Key))
        {
            if (zero + 1000 * g.Key < low - 0.5 || zero + 1000 * (g.Key + 1) > part.To + 0.5) continue; // only a piece of this second was played
            double[] cpu = g.Select(f => f.CpuBusy).OrderBy(v => v).ToArray(); if (cpu.Length < FewestFrames) continue; // CS2 did not draw, for example because it was minimized
            int kept = cpu.Length - (int)Math.Ceiling(cpu.Length * Stutters); double time = g.Sum(f => f.FrameTime), gpu = g.Where(f => f.GpuBusy >= GpuLimit * f.FrameTime).Sum(f => f.FrameTime);
            seconds.Add(new RoundSecond(g.Key, cpu.Length, cpu.Take(kept).Average(), cpu[Math.Min(cpu.Length - 1, (int)Math.Ceiling(cpu.Length * 0.99) - 1)], g.Where(f => !double.IsNaN(f.GpuBusy)).Select(f => f.GpuBusy).DefaultIfEmpty(0).Average(), time > 0 ? gpu / time : 0));
        }
        if (seconds.Count == 0) throw new InvalidDataException("No frames were recorded in this part"); return seconds;
    }
}
