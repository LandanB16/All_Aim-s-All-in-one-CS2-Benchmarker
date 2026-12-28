using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Cs2Benchmark.Core;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The window of CS2, as everybody on the desktop can see it: where it is, whether it has a title bar, whether it is in front. Windows is asked, and not the game: the
/// process of CS2 is never opened, no memory of it is read and nothing is put into it, not even a hook for its events. VAC and other anti-cheats look for just that, so
/// the overlay stays a window of its own that only knows this much. That is also why somebody has to look again and again, instead of being told.
/// </summary>
public sealed class GameWindow
{
    readonly int process;
    GameWindow(int process, IntPtr handle) { this.process = process; Handle = handle; }
    public IntPtr Handle { get; }

    /// <summary>Null when CS2 is not open or has no window yet.</summary>
    public static GameWindow? Find()
    {
        GameWindow? found = null; // the number of a process is in the list of Windows, so nothing has to be opened for it
        foreach (Process p in Process.GetProcessesByName("cs2")) using (p) if (found == null && WindowTools.MainWindow(p.Id) is var h && h != IntPtr.Zero) found = new(p.Id, h);
        return found;
    }

    /// <summary>Windows gives the number of a closed window to another one later.</summary>
    public bool Exists => IsWindow(Handle) && IsWindowVisible(Handle) && WindowTools.ProcessOf(Handle) == process;
    static ScreenArea Area(Rect r) => new(r.Left, r.Top, r.Right, r.Bottom);
    public ScreenArea Bounds => GetWindowRect(Handle, out Rect r) ? Area(r) : default;
    /// <summary>The monitor that has the largest part of it, or the next one when it is outside of all.</summary>
    public ScreenArea Monitor => Screen.Whole;
    public ScreenInfo Screen => Info(MonitorFromWindow(Handle, 2)) ?? Monitors()[0];
    public bool Framed { get { const int Style = -16, Caption = 0xC00000; return (GetWindowLong(Handle, Style) & Caption) == Caption; } }
    public bool Minimized => IsIconic(Handle);
    public bool CoversMonitor => Look(IntPtr.Zero).CoversMonitor;
    /// <summary>Null while nothing is in front, for a moment between two programs.</summary>
    public bool? InFront => GetForegroundWindow() is var h && h == IntPtr.Zero ? null : WindowTools.ProcessOf(h) == process;

    /// <summary>Whether it lies over another window.</summary>
    public bool IsAbove(IntPtr other)
    {
        const uint Above = 3; int left = 1000; for (IntPtr h = GetWindow(other, Above); h != IntPtr.Zero && left-- > 0; h = GetWindow(h, Above)) if (h == Handle) return true; // the order can change meanwhile, so this has an end
        return false;
    }

    /// <summary>Everything at once.</summary>
    /// <param name="overlay">The window that should be above it, or zero.</param>
    public GameView Look(IntPtr overlay) => new(Bounds, Monitor, Framed, Minimized, InFront, overlay != IntPtr.Zero && IsAbove(overlay));

    public void BringToFront() => WindowTools.BringToFront(Handle);

    /// <summary>The monitors in the order in which CS2 counts them: the main one first, then as Windows lists them. There is always one.</summary>
    public static IReadOnlyList<ScreenInfo> Monitors()
    {
        var all = new List<(ScreenInfo Screen, bool Main)>(); MonitorCallback found = (m, _, _, _) => { if (Info(m, out bool main) is ScreenInfo s) all.Add((s, main)); return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, found, IntPtr.Zero); GC.KeepAlive(found); if (all.Count == 0) { var usual = new ScreenArea(0, 0, 1920, 1080); return new[] { new ScreenInfo(usual, usual) }; } // nobody is signed in on the screen
        return all.OrderByDescending(a => a.Main).Select(a => a.Screen).ToList();
    }

    static ScreenInfo? Info(IntPtr monitor) => Info(monitor, out _);
    static ScreenInfo? Info(IntPtr monitor, out bool main)
    {
        var a = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() }; bool known = GetMonitorInfo(monitor, ref a); main = (a.Flags & 1) != 0; return known ? new(Area(a.Whole), Area(a.Work)) : null;
    }
}
