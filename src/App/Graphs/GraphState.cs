using System;
using System.Collections.Generic;
using System.Windows.Media;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>A run that is shown, with its color.</summary>
sealed record ShownRun(RunData Data, Color Color)
{
    public string Name => Data.Run.Name;
}

/// <summary>A frame the user clicked on.</summary>
sealed record PickedFrame(ShownRun Run, int Index);

/// <summary>What the user wrote about a frame.</summary>
sealed record PinnedNote(ShownRun Run, int Index, string Text)
{
    public double Second => Run.Data.Seconds[Index];
}

/// <summary>How the lines of the time graphs are drawn.</summary>
sealed record LineStyle(double Width = GraphSetup.NormalLineWidth, double FpsSeconds = 1, bool Band = true);

/// <summary>What all graphs of the page share. A graph changes it here, and every other one follows.</summary>
sealed class GraphState
{
    public const double MinStutter = 0.1, MaxStutter = 1000, MinTarget = 1, MaxTarget = 10000;
    /// <summary>The shortest part that can be shown, in seconds. That is about twenty frames.</summary>
    public const double Shortest = 0.02;

    public IReadOnlyList<ShownRun> Runs { get; private set; } = Array.Empty<ShownRun>();
    /// <summary>The longest run in seconds.</summary>
    public double Length { get; private set; } = 1;
    /// <summary>The part of the runs that every time graph shows.</summary>
    public double From { get; private set; }
    public double To { get; private set; } = 1;
    /// <summary>The moment under the mouse.</summary>
    public double? Cursor { get; private set; }
    public PickedFrame? Picked { get; private set; }
    /// <summary>The limit that the user has set, or nothing.</summary>
    public double? ChosenStutterMs { get; private set; }
    double automatic = 5;
    /// <summary>A frame that takes longer than this is a stutter. Without a choice it is 5 ms, or more when all frames take that long: a slow PC does not stutter all the time.</summary>
    public double StutterMs => ChosenStutterMs ?? automatic;
    public double? FpsTarget { get; private set; }

    /// <summary>The part that the user has marked to be measured, or nothing.</summary>
    public (double From, double To)? Selection { get; private set; }
    /// <summary>The part that numbers are about: the measured one, or else what can be seen.</summary>
    public (double From, double To) Part => Selection ?? (From, To);
    public bool PartIsAll => Selection == null && ShowsAll;
    /// <summary>The run that stands out at the moment, because the mouse is on its name. The others are drawn pale.</summary>
    public RunData? Highlighted { get; private set; }
    public bool IsPale(ShownRun run) => Highlighted != null && run.Data != Highlighted;

    public event Action? RunsChanged, ViewChanged, CursorChanged, PickedChanged, LimitsChanged;
    /// <summary>The measured part is another one, or there is none any more.</summary>
    public event Action? SelectionChanged;
    /// <summary><see cref="Part"/> is another one.</summary>
    public event Action? PartChanged;
    public event Action? HighlightChanged;

    public LineStyle Style { get; private set; } = new();
    public event Action? StyleChanged;
    public void SetStyle(LineStyle style) { if (style == Style) return; Style = style; StyleChanged?.Invoke(); }

    /// <summary>The notes about frames of the runs that are shown.</summary>
    public IReadOnlyList<PinnedNote> Notes { get; private set; } = Array.Empty<PinnedNote>();
    public event Action? NotesChanged;
    /// <summary>The user wrote a note about a frame, changed it or, with an empty text, took it away. Whoever keeps the notes saves it and shows them again.</summary>
    public event Action<PickedFrame, string>? NoteWritten;
    public void ShowNotes(IReadOnlyList<PinnedNote> notes) { Notes = notes; NotesChanged?.Invoke(); }
    public string NoteOf(PickedFrame frame) { foreach (PinnedNote n in Notes) if (n.Run.Data == frame.Run.Data && n.Index == frame.Index) return n.Text; return ""; }
    public void WriteNote(PickedFrame frame, string text) => NoteWritten?.Invoke(frame, text);
    /// <summary>The user is finished with moving a limit, so it can be saved.</summary>
    public event Action? LimitsChosen;

    public void Show(IReadOnlyList<ShownRun> runs)
    {
        bool all = From <= 0 && To >= Length; Runs = runs; Length = 0.001; automatic = 5; foreach (ShownRun r in runs) if (r.Data.Count > 0) automatic = Math.Max(automatic, Math.Round(5 * r.Data.Median) / 2); // 2.5 times, in steps of half a millisecond
        foreach (ShownRun r in runs) Length = Math.Max(Length, r.Data.Length);
        if (all || From >= Length) { From = 0; To = Length; } else To = Math.Min(To, Length);
        if (Picked != null && !Contains(Picked.Run)) Pick(null);
        if (Selection is var (a, b)) Selection = a >= Length ? null : (a, Math.Min(b, Length));
        if (Highlighted != null) { bool there = false; foreach (ShownRun r in runs) there |= r.Data == Highlighted; if (!there) Highlighted = null; }
        RunsChanged?.Invoke();
    }

    bool Contains(ShownRun run) { foreach (ShownRun r in Runs) if (r.Data == run.Data) return true; return false; }

    public bool ShowsAll => From <= 0 && To >= Length;

    public void SetView(double from, double to)
    {
        double wide = Math.Min(Length, Math.Max(Shortest, to - from)), middle = (from + to) / 2;
        from = Math.Max(0, Math.Min(Length - wide, to - from < Shortest ? middle - wide / 2 : from));
        if (from == From && from + wide == To) return;
        From = from; To = from + wide; ViewChanged?.Invoke(); if (Selection == null) PartChanged?.Invoke();
    }

    /// <summary>Marks a part to be measured. Nothing, or a part without any length, takes the mark away.</summary>
    public void Select(double? from, double? to)
    {
        (double, double)? now = null;
        if (from is double a && to is double b) { double low = Math.Max(0, Math.Min(a, b)), high = Math.Min(Length, Math.Max(a, b)); if (high > low) now = (low, high); }
        if (now == Selection) return;
        Selection = now; SelectionChanged?.Invoke(); PartChanged?.Invoke();
    }

    /// <summary>Shows the measured part in every time graph.</summary>
    public void ShowSelection() { if (Selection is var (a, b)) SetView(a, b); }

    public void Highlight(RunData? run) { if (Highlighted == run) return; Highlighted = run; HighlightChanged?.Invoke(); }

    /// <summary>Shows everything again, in time and in height.</summary>
    public void ShowAll() { SetView(0, Length); WholeShown?.Invoke(); }
    public event Action? WholeShown;
    /// <summary>Zooms so that this moment stays where it is. A factor under 1 shows less time.</summary>
    public void Zoom(double around, double factor) => SetView(around - (around - From) * factor, around + (To - around) * factor);
    public void Move(double seconds) => MoveFrom(From, To, seconds);
    /// <summary>Moves a part that was shown before by some seconds, without going over the ends.</summary>
    public void MoveFrom(double from, double to, double seconds) { double by = Math.Max(-from, Math.Min(Length - to, seconds)); SetView(from + by, to + by); }

    public void Point(double? second) { if (Cursor == second) return; Cursor = second; CursorChanged?.Invoke(); }

    public void Pick(PickedFrame? frame)
    {
        if (Equals(Picked, frame)) return;
        Picked = frame; PickedChanged?.Invoke(); if (frame == null) Point(null);
    }

    /// <summary>Shows a frame up close, together with what happened around it.</summary>
    public void GoTo(PickedFrame frame)
    {
        double at = frame.Run.Data.Seconds[frame.Index], half = Math.Max(0.5, frame.Run.Data.FrameMs[frame.Index] / 1000 * 4);
        if (at < From || at > To || To - From > 6 * half) SetView(at - half, at + half);
        Pick(frame); Point(at); // so the values of every graph are those of this moment, and the keys go on from here
    }

    /// <summary>All stutters of all runs, one after another in time.</summary>
    public IReadOnlyList<PickedFrame> Stutters()
    {
        var all = new List<PickedFrame>(); foreach (ShownRun r in Runs) foreach (int i in r.Data.Stutters(StutterMs, int.MaxValue)) all.Add(new PickedFrame(r, i));
        all.Sort((a, b) => a.Run.Data.Seconds[a.Index].CompareTo(b.Run.Data.Seconds[b.Index])); return all;
    }

    /// <summary>Goes to the next stutter after the chosen frame, or to the one before it.</summary>
    public void NextStutter(int direction)
    {
        IReadOnlyList<PickedFrame> all = Stutters(); if (all.Count == 0) return;
        double at = Picked is PickedFrame p ? p.Run.Data.Seconds[p.Index] : direction > 0 ? -1 : double.MaxValue; int next = -1;
        if (direction > 0) { for (int i = 0; i < all.Count && next < 0; i++) if (all[i].Run.Data.Seconds[all[i].Index] > at) next = i; if (next < 0) next = 0; }
        else { for (int i = all.Count - 1; i >= 0 && next < 0; i--) if (all[i].Run.Data.Seconds[all[i].Index] < at) next = i; if (next < 0) next = all.Count - 1; }
        GoTo(all[next]);
    }

    /// <param name="stutterMs">Nothing for the automatic limit.</param>
    public void SetLimits(double? stutterMs, double? fpsTarget, bool chosen)
    {
        ChosenStutterMs = stutterMs is double s ? Math.Max(MinStutter, Math.Min(MaxStutter, s)) : null; FpsTarget = fpsTarget is double t ? Math.Max(MinTarget, Math.Min(MaxTarget, t)) : null; LimitsChanged?.Invoke();
        if (chosen) LimitsChosen?.Invoke();
    }
}
