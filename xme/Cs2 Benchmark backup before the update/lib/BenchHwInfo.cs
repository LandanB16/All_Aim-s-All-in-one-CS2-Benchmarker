using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// A sensor log written by HWiNFO64. Values[column][row], missing values are NaN, Yes/No is 100/0.
public sealed class HwLog
{
    public string[] Names, Devices;
    public DateTime[] Times;
    public double[][] Values;

    static readonly Encoding Ansi = Encoding.GetEncoding(1252);
    static readonly string[] Formats = { "d.M.yyyy H:m:s.fff", "d.M.yyyy H:m:s" };

    static List<string> Split(string line)
    {
        var cells = new List<string>(); var cell = new StringBuilder(); bool quoted = false;
        foreach (char c in line)
        {
            if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }
        if (cell.Length > 0) cells.Add(cell.ToString()); // HWiNFO ends each line with a comma
        return cells;
    }
    static bool Time(string line, out DateTime time)
    {
        time = DateTime.MinValue;
        int a = line.IndexOf(','), b = a < 0 ? -1 : line.IndexOf(',', a + 1);
        return b > 0 && DateTime.TryParseExact(line.Substring(0, a) + " " + line.Substring(a + 1, b - a - 1), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }
    static double Number(string s)
    {
        double v;
        if (s == "Yes") return 100;
        if (s == "No") return 0;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
    }

    public static HwLog Read(string path)
    {
        var times = new List<DateTime>(); var rows = new List<List<string>>(); List<string> names = null, devices = null;
        foreach (string line in File.ReadLines(path, Ansi))
        {
            DateTime t;
            if (Time(line, out t)) { times.Add(t); rows.Add(Split(line)); }
            else if (names == null && line.StartsWith("Date,Time,")) names = Split(line);
            else if (line.StartsWith(",,")) devices = Split(line); // last line: the device of each column
        }
        if (names == null) throw new InvalidDataException("This is not a HWiNFO64 log: " + path);
        int n = names.Count - 2;
        var log = new HwLog { Names = new string[n], Devices = new string[n], Times = times.ToArray(), Values = new double[n][] };
        for (int i = 0; i < n; i++)
        {
            log.Names[i] = names[i + 2];
            log.Devices[i] = devices != null && devices.Count == names.Count ? devices[i + 2] : "";
            log.Values[i] = new double[rows.Count];
            for (int r = 0; r < rows.Count; r++) log.Values[i][r] = i + 2 < rows[r].Count ? Number(rows[r][i + 2]) : double.NaN;
        }
        return log;
    }

    /// Copies only the lines between two times, in HWiNFO's own format. Returns how many there are.
    public static int Cut(string source, string target, DateTime from, DateTime to)
    {
        int n = 0;
        using (var w = new StreamWriter(target, false, Ansi))
            foreach (string line in File.ReadLines(source, Ansi))
            {
                DateTime t;
                if (!Time(line, out t)) w.WriteLine(line);
                else if (t >= from && t <= to) { w.WriteLine(line); n++; }
            }
        return n;
    }

    /// Lowest, average and highest value of a column, and how many values it has.
    public double[] Stats(int column)
    {
        double min = double.MaxValue, max = double.MinValue, sum = 0; int n = 0;
        foreach (double v in Values[column]) if (!double.IsNaN(v)) { n++; sum += v; if (v < min) min = v; if (v > max) max = v; }
        return n == 0 ? new[] { double.NaN, double.NaN, double.NaN, 0 } : new[] { min, sum / n, max, n };
    }

    /// Typical time between two lines in milliseconds.
    public double Interval()
    {
        if (Times.Length < 2) return double.NaN;
        var d = new double[Times.Length - 1];
        for (int i = 0; i < d.Length; i++) d[i] = (Times[i + 1] - Times[i]).TotalMilliseconds;
        Array.Sort(d);
        return d[d.Length / 2];
    }
}

/// Finds and presses HWiNFO64's buttons by their number, so the program's language does not matter.
public static class HwWindow
{
    delegate bool Callback(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendTextTimeout(IntPtr h, uint m, IntPtr w, string l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    const uint WM_SETTEXT = 0x0C, WM_CLOSE = 0x10, BM_CLICK = 0xF5, SMTO_ABORTIFHUNG = 2; const int SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7, SW_RESTORE = 9;

    static IntPtr Child(IntPtr window, string cls, int id)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(window, (h, l) =>
        {
            var s = new StringBuilder(100);
            if (GetDlgCtrlID(h) != id) return true;
            GetClassName(h, s, 100);
            if (s.ToString() != cls) return true;
            found = h; return false;
        }, IntPtr.Zero);
        return found;
    }
    /// The visible window of a program that contains this control, or zero.
    public static IntPtr With(uint pid, string cls, int id)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h) || Child(h, cls, id) == IntPtr.Zero) return true;
            found = h; return false;
        }, IntPtr.Zero);
        return found;
    }
    public static void Press(IntPtr window, int id)
    {
        var b = Child(window, "Button", id);
        if (b == IntPtr.Zero || !PostMessage(b, BM_CLICK, IntPtr.Zero, IntPtr.Zero)) throw new InvalidOperationException("Button " + id + " was not found");
    }
    public static void Fill(IntPtr window, int id, string text)
    {
        IntPtr result;
        if (SendTextTimeout(Child(window, "Edit", id), WM_SETTEXT, IntPtr.Zero, text, SMTO_ABORTIFHUNG, 5000, out result) == IntPtr.Zero) throw new TimeoutException("The window does not respond");
    }
    public static void Minimize(IntPtr window) { ShowWindowAsync(window, SW_SHOWMINNOACTIVE); }
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    /// Shows a minimized window again. A window the user opened meanwhile, or one of another program, is left alone.
    public static void Restore(IntPtr window, uint pid, bool maximized)
    {
        uint p; GetWindowThreadProcessId(window, out p);
        if (p == pid && IsIconic(window)) ShowWindowAsync(window, maximized ? SW_RESTORE : SW_SHOWNOACTIVATE); // only SW_RESTORE remembers "maximized"
    }
    public static void Close(IntPtr window) { PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
}
