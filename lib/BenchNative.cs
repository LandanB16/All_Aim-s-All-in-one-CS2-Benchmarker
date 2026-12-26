using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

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

public struct ShownWindow { public int Pid; public IntPtr Handle; public string Class; }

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
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);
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
    /// Whether a window is a real one of an app. Helper windows, such as those behind an icon beside the clock, have no title
    /// or an owner. Closing one would only break the program.
    static bool IsAppWindow(IntPtr h)
    {
        const uint GW_OWNER = 4;
        if (GetWindow(h, GW_OWNER) != IntPtr.Zero || GetWindowTextLength(h) == 0) return false;
        string c = ClassOf(h);
        return !(c.StartsWith(".NET-BroadcastEventWindow") || c.StartsWith("GDI+") || c == "IME" || c == "MSCTFIME UI");
    }
    /// The app windows that can be seen now, without those of this program: not minimized, not empty, and not kept invisible
    /// by Windows, as it does with sleeping Store apps.
    public static ShownWindow[] VisibleWindows()
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, DWMWA_CLOAKED = 14; var found = new List<ShownWindow>(); uint own = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        EnumWindows((h, l) =>
        {
            uint p; Rect r; int cloaked; GetWindowThreadProcessId(h, out p);
            if (p == own || !IsWindowVisible(h) || IsIconic(h) || !IsAppWindow(h) || (GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
            if (!GetWindowRect(h, out r) || r.Right <= r.Left || r.Bottom <= r.Top) return true;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;
            found.Add(new ShownWindow { Pid = (int)p, Handle = h, Class = ClassOf(h) }); return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
    /// Asks a program to close, also when its windows are hidden. Returns how many windows were asked.
    public static int AskToClose(int pid)
    {
        const uint WM_CLOSE = 0x10; int asked = 0;
        EnumWindows((h, l) =>
        {
            uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsAppWindow(h)) return true;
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

/// Counts what the user does during a test. A movement is over when the mouse was still for a second, and fewer than 5
/// counts are only the sensor trembling. Nothing counts until the hands have left the mouse and keyboard for a second
/// after the start, because the click on Start itself must not end the test.
public sealed class InputCounter
{
    public const int StillMs = 1000, Tremble = 5, LongestWaitMs = 10000;
    readonly object gate = new object(); readonly long began; long last, lastMove = long.MinValue / 2; long sum; bool counted, armed; int moves, presses;
    public InputCounter(long now) { began = now; last = now; }
    public int Moves { get { lock (gate) return moves; } }
    public int Presses { get { lock (gate) return presses; } }
    /// One tolerated movement; the second one, or any key, click or turn of the wheel, ends the test.
    public bool Exceeded { get { lock (gate) return moves >= 2 || presses >= 1; } }
    bool Ready(long now)
    {
        if (!armed && (now - last >= StillMs || now - began >= LongestWaitMs)) armed = true;
        last = now; return armed;
    }
    public void Move(long now, int counts)
    {
        lock (gate)
        {
            if (!Ready(now)) return;
            if (now - lastMove >= StillMs) { sum = 0; counted = false; }
            lastMove = now; sum += counts;
            if (!counted && sum >= Tremble) { counted = true; moves++; }
        }
    }
    public void Press(long now) { lock (gate) if (Ready(now)) presses++; }
}

/// Listens to the real mouse and keyboard with Windows' Raw Input. Unlike a hook this only gets a copy, so it cannot delay
/// the mouse. Input made by programs has no device, and is left out: BringToFront taps the Alt key itself.
public static class BenchInput
{
    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(Device[] d, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint command, byte[] data, ref uint size, uint header);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    static Thread thread; static ApplicationContext loop; static volatile InputCounter counter; static Exception problem;
    static long Now { get { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency; } }
    public static InputCounter Counter { get { return counter; } }

    sealed class Listener : NativeWindow
    {
        readonly byte[] data = new byte[256]; int oldX = int.MinValue, oldY;
        public Listener() { CreateHandle(new CreateParams { Parent = (IntPtr)(-3) }); } // a window that only gets messages
        protected override void WndProc(ref Message m)
        {
            const int WM_INPUT = 0xFF;
            if (m.Msg == WM_INPUT) Read(m.LParam);
            base.WndProc(ref m);
        }
        void Read(IntPtr input)
        {
            uint size = (uint)data.Length; int head = 8 + 2 * IntPtr.Size;
            uint got = GetRawInputData(input, 0x10000003, data, ref size, (uint)head); if (got == uint.MaxValue || got < head) return;
            if ((IntPtr.Size == 8 ? BitConverter.ToInt64(data, 8) : BitConverter.ToInt32(data, 8)) == 0) return; // made by a program
            var c = counter; if (c == null) return;
            if (BitConverter.ToUInt32(data, 0) == 1) { if ((BitConverter.ToUInt16(data, head + 2) & 1) == 0 && BitConverter.ToUInt16(data, head + 6) != 255) c.Press(Now); return; } // key down
            const int Down = 0x01 | 0x04 | 0x10 | 0x40 | 0x100 | 0x400 | 0x800; // five buttons and both wheels
            if ((BitConverter.ToUInt16(data, head + 4) & Down) != 0) { c.Press(Now); return; }
            int x = BitConverter.ToInt32(data, head + 12), y = BitConverter.ToInt32(data, head + 16); long far;
            if ((BitConverter.ToUInt16(data, head) & 1) != 0) { far = oldX == int.MinValue ? 0 : Math.Abs((long)x - oldX) + Math.Abs((long)y - oldY); oldX = x; oldY = y; } // tablets and remote control send places
            else far = Math.Abs((long)x) + Math.Abs((long)y);
            if (far > 0) c.Move(Now, (int)Math.Min(far, 100000));
        }
    }
    static void Register(uint flags, IntPtr target)
    {
        var d = new[] { new Device { Page = 1, Usage = 2, Flags = flags, Target = target }, new Device { Page = 1, Usage = 6, Flags = flags, Target = target } };
        if (!RegisterRawInputDevices(d, 2, (uint)Marshal.SizeOf(typeof(Device)))) throw new System.ComponentModel.Win32Exception();
    }
    public static void Start()
    {
        Stop(); counter = new InputCounter(Now); problem = null; var ready = new ManualResetEvent(false);
        thread = new Thread(() =>
        {
            Listener w = null;
            try { w = new Listener(); Register(0x100, w.Handle); loop = new ApplicationContext(); } // 0x100: also while another program is in front
            catch (Exception e) { problem = e; }
            ready.Set(); if (problem != null) return;
            Application.Run(loop);
            try { Register(1, IntPtr.Zero); } catch { }
            w.DestroyHandle();
        });
        thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne();
        if (problem != null) { thread = null; throw new InvalidOperationException("The mouse and keyboard could not be watched: " + problem.Message); }
    }
    /// Stops listening. The counter keeps its numbers until the next start.
    public static void Stop() { if (thread == null) return; loop.ExitThread(); thread.Join(3000); thread = null; }
    public static int[] Cursor() { Spot p; GetCursorPos(out p); return new[] { p.X, p.Y }; }
    public static void MoveCursor(int x, int y) { SetCursorPos(x, y); }
}
