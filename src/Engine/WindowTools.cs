using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>A window of another program that can be seen.</summary>
public sealed record ShownWindow(int Process, IntPtr Handle, string Class);

/// <summary>Finds the windows of other programs and controls them. LatencyMon and HWiNFO64 have no command line, so their buttons are pressed.</summary>
public static class WindowTools
{
    const uint AbortIfHung = 2, WaitMs = 5000;
    const int ShowNoActivate = 4, ShowMinimizedNoActivate = 7, RestoreCommand = 9;

    // ---------- finding ----------

    public static IntPtr Foreground() => GetForegroundWindow();
    public static int ForegroundProcess() => ProcessOf(GetForegroundWindow());

    internal static int ProcessOf(IntPtr window) { GetWindowThreadProcessId(window, out uint p); return (int)p; }

    static string ClassOf(IntPtr window) { var s = new StringBuilder(256); GetClassName(window, s, s.Capacity); return s.ToString(); }

    /// <summary>Looks at every window until <paramref name="found"/> returns true.</summary>
    static IntPtr First(Func<IntPtr, bool> found)
    {
        IntPtr result = IntPtr.Zero;
        EnumWindows((h, _) => { if (!found(h)) return true; result = h; return false; }, IntPtr.Zero);
        return result;
    }

    static IntPtr Child(IntPtr window, string name, int id)
    {
        IntPtr result = IntPtr.Zero;
        EnumChildWindows(window, (h, _) => { if (GetDlgCtrlID(h) != id || ClassOf(h) != name) return true; result = h; return false; }, IntPtr.Zero);
        return result;
    }

    public static IntPtr[] Children(IntPtr parent, string name)
    {
        var found = new List<IntPtr>();
        EnumChildWindows(parent, (h, _) => { if (ClassOf(h) == name) found.Add(h); return true; }, IntPtr.Zero);
        return found.ToArray();
    }

    public static IntPtr TopLevel(int process, string name) => First(h => ProcessOf(h) == process && ClassOf(h) == name);

    /// <summary>The visible window of a program that contains this control, or zero.</summary>
    public static IntPtr With(int process, string name, int id) => First(h => ProcessOf(h) == process && IsWindowVisible(h) && Child(h, name, id) != IntPtr.Zero);

    /// <summary>The main window of a program: visible and without an owner. Zero when it has none yet.</summary>
    public static IntPtr MainWindow(int process) => First(h => ProcessOf(h) == process && IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero);

    /// <summary>
    /// Whether a window is a real one of an app. Helper windows, such as those behind an icon beside the clock, have no title or an owner.
    /// Closing one would only break the program.
    /// </summary>
    static bool IsAppWindow(IntPtr h)
    {
        const uint Owner = 4;
        if (GetWindow(h, Owner) != IntPtr.Zero || GetWindowTextLength(h) == 0) return false;
        string c = ClassOf(h);
        return !(c.StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal) || c.StartsWith("GDI+", StringComparison.Ordinal) || c is "IME" or "MSCTFIME UI");
    }

    /// <summary>
    /// The app windows that can be seen now, without those of this program: not minimized, not empty, and not kept invisible by Windows,
    /// as it does with sleeping Store apps.
    /// </summary>
    public static List<ShownWindow> Visible()
    {
        const int ExtendedStyle = -20, ToolWindow = 0x80, Cloaked = 14;
        var found = new List<ShownWindow>(); int own = Process.GetCurrentProcess().Id;
        EnumWindows((h, _) =>
        {
            int p = ProcessOf(h);
            if (p == own || !IsWindowVisible(h) || IsIconic(h) || !IsAppWindow(h) || (GetWindowLong(h, ExtendedStyle) & ToolWindow) != 0) return true;
            if (!GetWindowRect(h, out Rect r) || r.Empty) return true;
            if (DwmGetWindowAttribute(h, Cloaked, out int cloaked, 4) == 0 && cloaked != 0) return true;
            found.Add(new ShownWindow(p, h, ClassOf(h)));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Whether a program has an app window that can be seen or is minimized.</summary>
    public static bool HasAppWindow(int process) => First(h => ProcessOf(h) == process && IsWindowVisible(h) && IsAppWindow(h)) != IntPtr.Zero;

    /// <summary>Whether anything of a program can be seen, for example the question whether to save.</summary>
    public static bool ShowsAnything(int process) => First(h => ProcessOf(h) == process && IsWindowVisible(h) && GetWindowRect(h, out Rect r) && !r.Empty) != IntPtr.Zero;

    // ---------- controlling ----------

    /// <summary>Whether a window answers. A program that hangs does not.</summary>
    public static bool Responds(IntPtr window) => SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, AbortIfHung, WaitMs, out _) != IntPtr.Zero || !IsWindow(window);

    // A program that hangs must not hang the benchmark too, so every message has a time limit.
    static IntPtr Send(IntPtr window, uint message, IntPtr w)
    {
        if (SendMessageTimeout(window, message, w, IntPtr.Zero, AbortIfHung, WaitMs, out IntPtr result) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
        return result;
    }

    /// <summary>Windows only lets the program that got the last input change the front window, so this taps the Alt key first.</summary>
    public static void BringToFront(IntPtr window)
    {
        const byte Alt = 0x12; const uint Up = 2;
        if (IsIconic(window)) ShowWindowAsync(window, RestoreCommand);
        keybd_event(Alt, 0, 0, UIntPtr.Zero);
        SetForegroundWindow(window);
        keybd_event(Alt, 0, Up, UIntPtr.Zero);
    }

    /// <summary>Asks a program to close, also when its windows are hidden. Returns how many windows were asked.</summary>
    /// <param name="process"></param>
    /// <param name="onlyShown">Leaves out the hidden windows. For an app that is open on the screen, they are only helpers.</param>
    public static int AskToClose(int process, bool onlyShown = false)
    {
        int asked = 0;
        EnumWindows((h, _) => { if (ProcessOf(h) == process && (!onlyShown || IsWindowVisible(h)) && IsAppWindow(h) && PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero)) asked++; return true; }, IntPtr.Zero);
        return asked;
    }

    public static void Close(IntPtr window) => PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
    public static void Minimize(IntPtr window) => ShowWindowAsync(window, ShowMinimizedNoActivate);
    public static bool IsMaximized(IntPtr window) => IsZoomed(window);

    /// <summary>Shows a minimized window again. A window the user opened meanwhile, or one of another program, is left alone.</summary>
    public static void Restore(IntPtr window, int process, bool maximized)
    {
        if (ProcessOf(window) == process && IsIconic(window)) ShowWindowAsync(window, maximized ? RestoreCommand : ShowNoActivate); // only RestoreCommand remembers "maximized"
    }

    /// <summary>Presses a button by its number, so the language of the program does not matter.</summary>
    public static void Press(IntPtr window, int id)
    {
        IntPtr button = Child(window, "Button", id);
        if (button == IntPtr.Zero || !PostMessage(button, 0xF5, IntPtr.Zero, IntPtr.Zero)) throw new InvalidOperationException($"Button {id} was not found");
    }

    public static void Fill(IntPtr window, int id, string text)
    {
        if (SendMessageTimeout(Child(window, "Edit", id), 0x0C, IntPtr.Zero, text, AbortIfHung, WaitMs, out _) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
    }

    public static void Click(IntPtr window, int x, int y)
    {
        var at = (IntPtr)((y << 16) | x);
        PostMessage(window, 0x200, IntPtr.Zero, at); PostMessage(window, 0x201, (IntPtr)1, at); PostMessage(window, 0x202, IntPtr.Zero, at);
    }

    public static int ToolbarButtons(IntPtr toolbar) => (int)Send(toolbar, 0x418, IntPtr.Zero);

    public static string Text(IntPtr window)
    {
        var s = new StringBuilder((int)Send(window, 0x0E, IntPtr.Zero) + 1);
        if (SendMessageTimeout(window, 0x0D, (IntPtr)s.Capacity, s, AbortIfHung, WaitMs, out _) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
        return s.ToString();
    }

    public static void SavePicture(IntPtr window, string file)
    {
        if (!GetWindowRect(window, out Rect r) || r.Empty) throw new InvalidOperationException("The window is gone");
        using var picture = new Bitmap(r.Right - r.Left, r.Bottom - r.Top);
        bool drawn;
        using (Graphics g = Graphics.FromImage(picture)) { IntPtr dc = g.GetHdc(); try { drawn = PrintWindow(window, dc, 2); } finally { g.ReleaseHdc(dc); } }
        if (!drawn) throw new InvalidOperationException("The window could not be pictured");
        picture.Save(file);
    }

    public static (int X, int Y) CursorPosition() { GetCursorPos(out Native.Point p); return (p.X, p.Y); }
    public static void MoveCursor(int x, int y) => SetCursorPos(x, y);
}
