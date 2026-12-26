using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// One presented frame. Times are in milliseconds. Missing values are NaN.
public struct BenchFrame
{
    public double Time, FrameTime, CpuBusy, GpuBusy, Latency;
    public string Chain, Mode;
}

/// Reads PresentMon CSV files.
public static class BenchFrames
{
    static double Num(string[] cells, int i)
    {
        double v;
        return i >= 0 && double.TryParse(cells[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
    }

    /// timeColumn is the column that places the frame in time: CPUStartQPCTimeInMs or TimeInMs.
    public static BenchFrame[] Read(string path, string timeColumn)
    {
        var frames = new List<BenchFrame>();
        using (var reader = new StreamReader(path))
        {
            string header = reader.ReadLine();
            if (header == null) throw new InvalidDataException("The recording is empty: " + path);
            var names = header.Split(',');
            Func<string, bool, int> col = (name, required) =>
            {
                int i = Array.IndexOf(names, name);
                if (i < 0 && required) throw new InvalidDataException("Column " + name + " is missing in " + path);
                return i;
            };
            int time = col(timeColumn, true), ft = col("MsBetweenPresents", true), chain = col("SwapChainAddress", true), mode = col("PresentMode", true);
            int cpu = col("MsCPUBusy", false), gpu = col("MsGPUBusy", false), lat = col("MsPCLatency", false);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var c = line.Split(',');
                if (c.Length < names.Length) continue; // last line can be cut off when recording stops
                var f = new BenchFrame { Time = Num(c, time), FrameTime = Num(c, ft), CpuBusy = Num(c, cpu), GpuBusy = Num(c, gpu), Latency = Num(c, lat), Chain = c[chain], Mode = c[mode] };
                if (!double.IsNaN(f.Time) && !double.IsNaN(f.FrameTime)) frames.Add(f);
            }
        }
        return frames.ToArray();
    }

    /// Frames of the busiest swap chain between two times, in order.
    public static BenchFrame[] Window(BenchFrame[] frames, double from, double to)
    {
        var count = new Dictionary<string, int>();
        foreach (var f in frames)
            if (f.Time >= from && f.Time <= to) { int n; count.TryGetValue(f.Chain, out n); count[f.Chain] = n + 1; }
        string main = null;
        foreach (var kv in count) if (main == null || kv.Value > count[main]) main = kv.Key;
        return Array.FindAll(frames, f => f.Chain == main && f.Time >= from && f.Time <= to);
    }
}

/// Window helpers: which program has focus, and controlling LatencyMon, which has no command line.
public static class BenchWindow
{
    delegate bool Callback(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendTextTimeout(IntPtr h, uint m, IntPtr w, StringBuilder l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    const uint WM_GETTEXT = 0x0D, WM_GETTEXTLENGTH = 0x0E, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, TB_BUTTONCOUNT = 0x418, SMTO_ABORTIFHUNG = 2, WaitMs = 5000;

    // A program that hangs must not hang the benchmark too, so every message has a time limit.
    static IntPtr Send(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        IntPtr result;
        if (SendTimeout(h, m, w, l, SMTO_ABORTIFHUNG, WaitMs, out result) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
        return result;
    }

    public static uint ForegroundProcess() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; }
    /// Windows only lets the program that got the last input change the front window, so this taps the Alt key first.
    public static bool BringToFront(IntPtr h)
    {
        const byte VK_MENU = 0x12; const uint KEYEVENTF_KEYUP = 2; const int SW_RESTORE = 9;
        if (h == IntPtr.Zero) return false;
        if (IsIconic(h)) ShowWindowAsync(h, SW_RESTORE);
        keybd_event(VK_MENU, 0, 0, UIntPtr.Zero);
        SetForegroundWindow(h);
        keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        return GetForegroundWindow() == h;
    }
    static string ClassOf(IntPtr h) { var s = new StringBuilder(100); GetClassName(h, s, 100); return s.ToString(); }
    public static IntPtr[] Children(IntPtr parent, string cls)
    {
        var found = new List<IntPtr>();
        EnumChildWindows(parent, (h, l) => { if (ClassOf(h) == cls) found.Add(h); return true; }, IntPtr.Zero);
        return found.ToArray();
    }
    public static IntPtr TopLevel(uint pid, string cls)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && ClassOf(h) == cls) found = h; return true; }, IntPtr.Zero);
        return found;
    }
    /// Asks a program to close, also when its windows are hidden. Returns how many windows were asked. Helper windows, such
    /// as those behind an icon beside the clock, have no title or an owner. Closing one would only break the program.
    public static int AskToClose(int pid)
    {
        const uint WM_CLOSE = 0x10, GW_OWNER = 4; int asked = 0;
        EnumWindows((h, l) =>
        {
            uint p; GetWindowThreadProcessId(h, out p); if (p != pid || GetWindow(h, GW_OWNER) != IntPtr.Zero || GetWindowTextLength(h) == 0) return true;
            string c = ClassOf(h); if (c.StartsWith(".NET-BroadcastEventWindow") || c.StartsWith("GDI+") || c == "IME" || c == "MSCTFIME UI") return true;
            if (PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)) asked++;
            return true;
        }, IntPtr.Zero);
        return asked;
    }
    /// Whether something of the program can be seen, for example the question whether to save.
    public static bool ShowsWindow(int pid)
    {
        bool found = false;
        EnumWindows((h, l) => { uint p; Rect r; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r) && r.Right > r.Left && r.Bottom > r.Top) found = true; return true; }, IntPtr.Zero);
        return found;
    }
    public static int ToolbarButtons(IntPtr h) { return (int)Send(h, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero); }
    public static string Text(IntPtr h)
    {
        int n = (int)Send(h, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        var s = new StringBuilder(n + 1);
        IntPtr copied;
        if (SendTextTimeout(h, WM_GETTEXT, (IntPtr)(n + 1), s, SMTO_ABORTIFHUNG, WaitMs, out copied) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
        return s.ToString();
    }
    public static void Click(IntPtr h, int x, int y)
    {
        IntPtr at = (IntPtr)((y << 16) | x);
        PostMessage(h, WM_MOUSEMOVE, IntPtr.Zero, at); PostMessage(h, WM_LBUTTONDOWN, (IntPtr)1, at); PostMessage(h, WM_LBUTTONUP, IntPtr.Zero, at);
    }
    public static void SavePicture(IntPtr h, string file)
    {
        Rect r;
        if (!GetWindowRect(h, out r)) throw new InvalidOperationException("The window is gone");
        using (var b = new Bitmap(r.Right - r.Left, r.Bottom - r.Top))
        {
            bool ok;
            using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
            if (!ok) throw new InvalidOperationException("The window could not be pictured");
            b.Save(file);
        }
    }
}
