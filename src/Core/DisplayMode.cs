using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>How CS2 fills the screen. "Fullscreen" has the screen for itself, so nothing can lie above it.</summary>
public enum DisplayKind { Unknown, Windowed, Fullscreen, FullscreenWindowed }

/// <summary>What the video settings of CS2 say about its window.</summary>
/// <param name="Monitor">CS2 counts the monitors from 0, and the main one comes first.</param>
public sealed record GameDisplay(DisplayKind Kind, int? Width, int? Height, int Monitor)
{
    /// <summary>The monitor on which CS2 opens. One that was unplugged since then is the main one.</summary>
    public int MonitorOf(int count) => Monitor >= 0 && Monitor < count ? Monitor : 0;
}

/// <summary>
/// The display mode of CS2. There is no launch option for Fullscreen Windowed, and a resolution on the command line opens a plain window. The mode is only three
/// values in cs2_video.txt, beside the resolution. Known from the source code of CS Demo Manager and from what CS2 writes there; Valve documents neither.
/// </summary>
public static class DisplayMode
{
    static readonly (string Name, Func<int, int, int> Value)[] Wanted = { ("defaultres", (w, _) => w), ("defaultresheight", (_, h) => h), ("fullscreen", (_, _) => 0), ("coop_fullscreen", (_, _) => 1), ("nowindowborder", (_, _) => 1) };

    /// <summary>A setting with its value, but not in a comment. CS2 takes no notice of upper and lower case.</summary>
    static MatchCollection Find(string file, string name) => Regex.Matches(file, $"(?<!//[^\\r\\n]*)(\"setting\\.{name}\"\\s+)\"([^\"\\r\\n]*)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The same settings with Fullscreen Windowed in this size. A line that is missing is added, one that is there twice is made one, and everything else keeps its bytes.</summary>
    public static string FullscreenWindowed(string videoFile, int width, int height)
    {
        foreach ((string name, Func<int, int, int> value) in Wanted)
        {
            string number = Numbers.Write(value(width, height)); MatchCollection found = Find(videoFile, name); if (found.Count == 0) { videoFile = Add(videoFile, $"\"setting.{name}\"\t\t\"{number}\""); continue; }
            for (int i = found.Count - 1; i > 0; i--) videoFile = Without(videoFile, found[i]); // from the end, so that the places of the others stay
            Match first = found[0]; Group old = first.Groups[2]; videoFile = videoFile.Substring(0, old.Index) + number + videoFile.Substring(old.Index + old.Length);
        }
        return videoFile;
    }

    /// <summary>Takes out a setting, and its line when nothing else is in it.</summary>
    static string Without(string file, Match setting)
    {
        int from = setting.Index, to = setting.Index + setting.Length; while (from > 0 && file[from - 1] is ' ' or '\t') from--; while (to < file.Length && file[to] is ' ' or '\t') to++;
        bool alone = (from == 0 || file[from - 1] == '\n') && (to == file.Length || file[to] is '\r' or '\n'); if (!alone) (from, to) = (setting.Index, setting.Index + setting.Length); else { if (to < file.Length && file[to] == '\r') to++; if (to < file.Length && file[to] == '\n') to++; }
        return file.Remove(from, to - from);
    }

    /// <summary>Puts a line at the end of the block, or of the file when it has none.</summary>
    static string Add(string file, string setting)
    {
        string end = file.Contains("\r\n") ? "\r\n" : "\n"; int at = file.LastIndexOf('}'); if (at < 0) at = file.Length; else while (at > 0 && file[at - 1] is ' ' or '\t') at--;
        return file.Insert(at, (at == 0 || file[at - 1] == '\n' ? "" : end) + "\t" + setting + end);
    }

    public static GameDisplay Of(string videoFile)
    {
        int? Value(string name) => Find(videoFile, name) is { Count: > 0 } m && int.TryParse(m[0].Groups[2].Value, out int n) ? n : null; int? full = Value("fullscreen"), coop = Value("coop_fullscreen");
        return new(full == 1 ? DisplayKind.Fullscreen : coop == 1 ? DisplayKind.FullscreenWindowed : full == null && coop == null ? DisplayKind.Unknown : DisplayKind.Windowed, Value("defaultres"), Value("defaultresheight"), Value("monitor_index") ?? 0);
    }
}

/// <summary>A part of the desktop, in real pixels.</summary>
public readonly record struct ScreenArea(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(ScreenArea other) => Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
}

/// <summary>A monitor: all of it, and what the taskbar leaves free.</summary>
public sealed record ScreenInfo(ScreenArea Whole, ScreenArea Work);

/// <summary>What can be seen of the window of CS2 from outside.</summary>
/// <param name="Framed">Whether it has a title bar.</param>
/// <param name="InFront">Null while Windows changes from one program to another and none is in front.</param>
/// <param name="AboveOverlay">Whether it lies over the overlay.</param>
public sealed record GameView(ScreenArea Bounds, ScreenArea Monitor, bool Framed, bool Minimized, bool? InFront, bool AboveOverlay = false)
{
    /// <summary>A maximized window is as large as its monitor too, but it has a title bar.</summary>
    public bool CoversMonitor => !Minimized && !Framed && Bounds.Contains(Monitor);
}

/// <summary>Decides from one look at the window of CS2 after the other where the overlay is, whether it is shown, and what it says.</summary>
public sealed class OverlayGuide
{
    /// <summary>So many looks in a row CS2 may be smaller than its monitor before something is said. It can still be opening, or changing its mode.</summary>
    public const int Patience = 8;
    GameView? before; int small;

    public bool Shown { get; private set; }
    /// <summary>Whether the overlay has to be put above CS2 again.</summary>
    public bool Raise { get; private set; }
    public (int X, int Y) At { get; private set; }
    /// <summary>What the user can do so that the overlay is visible, or nothing.</summary>
    public string Note { get; private set; } = "";

    /// <param name="game">Null when CS2 has no window.</param>
    /// <param name="ours">Whether the overlay or the window beside the game is in front.</param>
    /// <param name="saved">The mode that CS2 has saved last, because Fullscreen looks the same from outside.</param>
    public void Look(GameView? game, bool ours, (int Width, int Height) overlay, DisplayKind saved = DisplayKind.Unknown)
    {
        bool shown = Shown; Shown = game is { Minimized: false } && (ours || (game.InFront ?? Shown)); if (game is { Minimized: false }) At = Place(game, overlay);
        Raise = Shown && (!shown || game!.AboveOverlay || before is not GameView b || (b.Bounds, b.Monitor, b.Framed, b.InFront) != (game.Bounds, game.Monitor, game.Framed, game.InFront)); before = game;
        if (game is { Minimized: false }) small = game.CoversMonitor ? 0 : small + 1; const string Choose = "Choose Fullscreen Windowed in its video settings.";
        Note = small >= Patience ? $"CS2 does not fill the screen. {Choose}" : saved == DisplayKind.Fullscreen ? $"CS2 is in Fullscreen, which can hide the overlay. {Choose}" : "";
    }

    /// <summary>At the left edge, below the radar and above the health.</summary>
    static (int, int) Place(GameView game, (int Width, int Height) overlay)
    {
        ScreenArea b = game.Bounds, m = game.Monitor; int left = Math.Max(b.Left, m.Left), top = Math.Max(b.Top, m.Top), right = Math.Min(b.Right, m.Right), bottom = Math.Min(b.Bottom, m.Bottom);
        return (left + (right - left) / 80, Math.Max(top, Math.Min(top + (bottom - top) * 45 / 100, bottom - overlay.Height)));
    }
}
