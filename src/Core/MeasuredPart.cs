using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Which part of a recording counts. A recording also has the loading time and the end of the game in it.
/// Times are the milliseconds of the recording.
/// </summary>
public sealed record MeasuredPart(double From, double To, bool Certain)
{
    public const int DemoTailSeconds = 3;
    public const double Dust2Seconds = 110, Dust2SkipSeconds = 0.5;

    // ---------- while a test runs ----------

    /// <summary>The longest frame just before the moment the start was seen in the log, which is read with a small delay.</summary>
    public static Frame StartFrame(Frame[] all, double seenAt)
    {
        Frame[] near = FrameLog.Window(all, seenAt - 700, seenAt + 100);
        if (near.Length == 0) throw new InvalidDataException("No frames were recorded at the start of the flight");
        Frame longest = near[0];
        foreach (Frame f in near) if (f.FrameTime > longest.FrameTime) longest = f;
        return longest;
    }

    public static MeasuredPart AfterStartFrame(Frame start, double seconds = Dust2Seconds)
    {
        double from = start.Time + 1000 * Dust2SkipSeconds;
        return new MeasuredPart(from, from + 1000 * seconds, true);
    }

    /// <summary>A demo ends on a fixed tick, so counting back from the last frame always gives the same part of it.</summary>
    public static MeasuredPart FromEnd(Frame[] all, double seconds, double tailSeconds)
    {
        Frame[] game = FrameLog.Window(all, double.MinValue, double.MaxValue);
        if (game.Length == 0) throw new InvalidDataException("No frames were recorded");
        double end = game[game.Length - 1].Time - 1000 * tailSeconds, begin = end - 1000 * seconds;
        if (game[0].Time > begin) throw new InvalidDataException($"The recording is shorter than {Numbers.Write(seconds)} s plus {Numbers.Write(tailSeconds)} s");
        return new MeasuredPart(begin, end, true);
    }

    public Frame[] Cut(Frame[] all) => FrameLog.Window(all, From, To);

    /// <summary>Stops with an error when the recording does not cover the whole measured part.</summary>
    public static void CheckCoverage(Frame[] frames, double seconds)
    {
        double covered = frames.Length > 0 ? (frames[frames.Length - 1].Time - frames[0].Time) / 1000 : 0;
        if (covered < seconds - 0.5) throw new InvalidDataException($"Only {Numbers.Write(Math.Round(covered, 1))} of {Numbers.Write(seconds)} s were recorded");
    }

    // ---------- finding it again later ----------

    static string FileFor(string recording) => Path.Combine(Path.GetDirectoryName(recording) ?? "", Path.GetFileNameWithoutExtension(recording) + "-part.json");

    public void Save(string recording)
    {
        string file = FileFor(recording), fresh = file + ".new";
        File.WriteAllText(fresh, new Json.Map { ["From"] = From, ["To"] = To }.ToText());
        ResultFile.Replace(fresh, file);
    }

    /// <summary>The part that was saved with the run, or null when there is none that can be used.</summary>
    static MeasuredPart? Saved(string recording)
    {
        string file = FileFor(recording); if (!File.Exists(file)) return null;
        try { return Json.Parse(File.ReadAllText(file)) is Json.Map m && m.Number("From") is double from && m.Number("To") is double to && to > from ? new MeasuredPart(from, to, true) : null; }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { return null; } // the part is searched for instead, as for older runs
    }

    /// <summary>
    /// The measured part of a saved run. New runs saved it, and it is used when it fits to the results. For older ones it is found again from what the results say about the run:
    /// the part that has exactly as many frames and the same longest frame is the right one. Without a match the best guess is not certain.
    /// </summary>
    public static MeasuredPart Find(string recording, Frame[] all, bool dust2, IReadOnlyDictionary<string, string> row)
    {
        if (all.Length == 0) throw new InvalidDataException("No frames were recorded");
        if (Saved(recording) is MeasuredPart saved)
        {
            Frame[] frames = saved.Cut(all);
            if (frames.Length > 0 && (Value(row, "Frames") == null || Matches(frames, row))) return saved;
        }
        return dust2 ? FindDust2(all, row) : FindDemo(all, row);
    }

    static double? Value(IReadOnlyDictionary<string, string> row, string column) => row.TryGetValue(column, out string? text) ? Numbers.Read(text) : null;

    static bool Matches(Frame[] part, IReadOnlyDictionary<string, string> row) =>
        part.Length > 0 && Value(row, "Frames") is double count && (int)count == part.Length
        && (Value(row, "LongestMs") is not double longest || Math.Round(part.Max(f => f.FrameTime), 2) == longest);

    static MeasuredPart FindDust2(Frame[] all, IReadOnlyDictionary<string, string> row)
    {
        double? start = Value(row, "StartFrameMs");
        if (start is double wanted)
            foreach (Frame f in all)
                if (Math.Round(f.FrameTime, 2) == wanted)
                {
                    MeasuredPart part = AfterStartFrame(f);
                    if (Matches(part.Cut(all), row)) return part;
                }

        // The flight is the last long part of the recording, so the longest frame that leaves room for it is the best guess.
        double last = all[all.Length - 1].Time, need = 1000 * (Dust2Seconds + Dust2SkipSeconds);
        Frame[] early = Array.FindAll(all, f => f.Time <= last - need && f.Time >= last - need - 30000);
        if (early.Length == 0) return new MeasuredPart(all[0].Time, last, false);
        Frame longest = early[0];
        foreach (Frame f in early) if (f.FrameTime > longest.FrameTime) longest = f;
        return AfterStartFrame(longest) with { Certain = false };
    }

    static MeasuredPart FindDemo(Frame[] all, IReadOnlyDictionary<string, string> row)
    {
        double seconds = Value(row, "Seconds") ?? 60;
        try
        {
            MeasuredPart part = FromEnd(all, seconds, DemoTailSeconds);
            return part with { Certain = Matches(part.Cut(all), row) };
        }
        catch (InvalidDataException) { return new MeasuredPart(all[0].Time, all[all.Length - 1].Time, false); } // too short: all of it is shown, marked as not certain
    }
}
