using System;
using System.Diagnostics;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Watches CS2 during one run. It asks Windows only about the one window it already knows, because looking through all programs again and
/// again would take time away from the game.
/// </summary>
sealed class GameWatch : IDisposable
{
    readonly Process game; readonly Timing times; IntPtr window;
    Stopwatch? behind, frozen, looked; bool steamAsked;

    /// <summary>How often CS2 had to be brought to the front.</summary>
    public int Tries { get; private set; }

    GameWatch(Process game, Timing times) { this.game = game; this.times = times; }

    /// <summary>CS2, or null when it does not run yet.</summary>
    public static GameWatch? Find(Timing times) => Programs.Find("cs2") is Process p ? new GameWatch(p, times) : null;

    public bool HasEnded => game.HasExited;
    public bool InFront => WindowTools.ForegroundProcess() == game.Id;

    /// <summary>The window of the game, or zero when it has none.</summary>
    public IntPtr Window
    {
        get
        {
            if (window == IntPtr.Zero || !Native.IsWindow(window)) window = game.HasExited ? IntPtr.Zero : WindowTools.MainWindow(game.Id);
            return window;
        }
    }

    /// <summary>
    /// Brings the game to the front if another window is there. CS2 sometimes starts behind other windows, and then it only runs at a few FPS. It
    /// first gets some seconds to come forward by itself, because pulling at it while it sets up its window can freeze it.
    /// </summary>
    public void Show()
    {
        if (InFront) { behind = null; return; }
        if (Window == IntPtr.Zero) return;
        behind ??= Stopwatch.StartNew();
        if (behind.Elapsed.TotalSeconds < times.ShowGame) return;
        behind.Restart(); Tries++;
        WindowTools.BringToFront(Window);
    }

    /// <summary>Ends a run in which CS2 has frozen. Loading can block it for a few seconds, so it gets some time.</summary>
    public void CheckAlive()
    {
        if (looked?.Elapsed.TotalSeconds < 2) return;
        looked = Stopwatch.StartNew();
        if (Window == IntPtr.Zero || WindowTools.Responds(Window)) { frozen = null; return; }
        frozen ??= Stopwatch.StartNew();
        if (frozen.Elapsed.TotalSeconds >= times.Frozen) throw new SpoiledRunException($"CS2 did not respond for {Numbers.Write(times.Frozen)} seconds");
    }

    /// <summary>
    /// Closes the windows of Steam once CS2 runs. Steam itself stays, because CS2 needs it, and so does its helper program: when that is ended,
    /// Steam starts it again every few seconds, which cost FPS in all of 3 test runs.
    /// </summary>
    public void CloseSteamWindows()
    {
        if (steamAsked || Window == IntPtr.Zero) return;
        steamAsked = true;
        foreach (Process helper in Process.GetProcessesByName("steamwebhelper")) using (helper) WindowTools.AskToClose(helper.Id);
    }

    public void Dispose() => game.Dispose();
}
