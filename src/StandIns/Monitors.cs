using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Cs2Benchmark.StandIns;

static class Controls
{
    public delegate IntPtr Procedure(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Class { public uint Style; public Procedure Procedure; public int A, B; public IntPtr Instance, Icon, Cursor, Back; public string? Menu; public string Name; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW")] static extern ushort RegisterClass(ref Class c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")] static extern IntPtr CreateWindowEx(uint extended, string name, string text, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr id, IntPtr instance, IntPtr p);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] public static extern IntPtr Default(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    static readonly List<Procedure> kept = new();

    public static void Register(string name, Procedure p) { kept.Add(p); var c = new Class { Procedure = p, Name = name, Back = (IntPtr)6 }; if (RegisterClass(ref c) == 0) throw new InvalidOperationException("class " + name); }
    /// <summary>A real control of Windows, with the class name and number the engine looks for.</summary>
    public static IntPtr Add(IntPtr parent, string name, string text, int id, int y) => CreateWindowEx(0, name, text, 0x50000000, 10, y, 380, 30, parent, (IntPtr)id, IntPtr.Zero, IntPtr.Zero);
    public static IntPtr Window(string name, string text) => CreateWindowEx(0, name, text, 0x10CF0000, 60, 60, 420, 300, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    public static string Text(IntPtr h) { var s = new StringBuilder(1000); GetWindowText(h, s, 1000); return s.ToString(); }
}

/// <summary>LatencyMon: a main form with a toolbar of 16 buttons, tabs, and a report that says how long it measured.</summary>
sealed class LatencyMonitor : ApplicationContext
{
    DateTime started; double seconds; readonly IntPtr memo;

    public LatencyMonitor()
    {
        Controls.Register("TMainForm", (h, m, w, l) => { if (m == 0x10) { ExitThread(); return IntPtr.Zero; } return Controls.Default(h, m, w, l); });
        Controls.Register("TToolBar", (h, m, w, l) =>
        {
            if (m == 0x418) return (IntPtr)16;
            if (m == 0x201) { int x = (int)l & 0xFFFF; if (x == 20) started = DateTime.Now; if (x == 52) seconds = (DateTime.Now - started).TotalSeconds; }
            return Controls.Default(h, m, w, l);
        });
        Controls.Register("TPageControl", Controls.Default);
        Controls.Register("TMemo", (h, m, w, l) =>
        {
            if (m == 0x0E) return (IntPtr)Report().Length;
            if (m == 0x0D) { string t = Report(); Marshal.Copy((t + "\0").ToCharArray(), 0, l, t.Length + 1); return (IntPtr)t.Length; }
            return Controls.Default(h, m, w, l);
        });
        IntPtr main = Controls.Window("TMainForm", "LatencyMon"); Controls.Add(main, "TToolBar", "", 1, 10); Controls.Add(main, "TPageControl", "", 2, 50); memo = Controls.Add(main, "TMemo", "", 3, 90);
    }

    string Report() => $"LatencyMon has been analyzing your system for  00:00:{(int)Math.Ceiling(seconds):00}  (hh:mm:ss) on all processors.\r\nHighest DPC routine execution time (us):              120.5\r\nDriver with highest DPC routine execution time:       nvlddmkm.sys - x\r\n" + string.Join("\r\n", Enumerable.Range(0, 8).Select(i => $"CPU {i} DPC total execution time (s):                   0.{i}"));
}

/// <summary>Our own cs2-latency: one answer for each command, and a report that says how long it measured. Like the real one it measures only once. It writes down what it was told.</summary>
static class CommandMonitor
{
    static System.Threading.Timer? end;

    public static int Run(string[] args)
    {
        if (args.Contains("--stop-session")) { Console.WriteLine("There was no session"); return 0; }
        string prefix = Program.Value(args, "--output"); DateTime? started = null; double? seconds = null; void Note(string what) => File.AppendAllText(Path.Combine(Program.Home, "monitor.txt"), what + "\r\n"); Note("open"); Console.WriteLine("ready");
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)); while (input.ReadLine() is string command)
        {
            Note(command);
            switch (command)
            {
                case "start" when started == null:
                    started = DateTime.Now; File.WriteAllText(Path.Combine(Program.Home, "measuring.txt"), ""); Console.WriteLine("started");
                    if (Program.Behaves("monitor dies")) end = new System.Threading.Timer(_ => { Console.Error.WriteLine("The trace could not be read completely"); Environment.Exit(1); }, null, 700, -1);
                    break;
                case "stop" when started is DateTime from && seconds == null: seconds = (DateTime.Now - from).TotalSeconds; Console.WriteLine("stopped"); break;
                case "save" when seconds is double s: File.WriteAllText(prefix + "-report.txt", $"CS2 Benchmark latency report\r\nCS2 Benchmark has been analyzing your system for  00:00:{(int)Math.Ceiling(s):00}  (hh:mm:ss) on all processors.\r\nHighest DPC routine execution time (us):              90.5\r\n", new UTF8Encoding(true)); Console.WriteLine("saved"); break;
                default: Console.WriteLine("error it cannot do that now"); break;
            }
        }
        Note("close"); return 0; // the end of the input
    }
}

/// <summary>The times of the lines of a sensor log, one every 40 ms. A busy PC wakes a program up too late. The real programs have 250 ms between two lines, so that is no hole in their log, but it would be one here: the late lines are written then too.</summary>
sealed class LogClock
{
    public const int Every = 40; DateTime next = DateTime.Now;

    public IEnumerable<DateTime> Due() { for (DateTime now = DateTime.Now; next <= now; next = next.AddMilliseconds(Every)) yield return next; }
}

/// <summary>Our own cs2-sensors: it says when its log runs, and ends after "stop" or at the end of its input. It writes down what it was told.</summary>
static class CommandSensors
{
    public static int Run(string[] args)
    {
        void Note(string what) => File.AppendAllText(Path.Combine(Program.Home, "sensors.txt"), what + "\r\n"); const string Head = "Date,Time,\"Core Clocks (avg) [MHz]\",\"GPU Core Load [%]\",\"CPU (Tctl/Tdie) [\u00B0C]\","; var random = new Random(1);
        if (Program.Behaves("no sensors at all")) { Console.Error.WriteLine("Access to the hardware was denied"); return 1; }
        Note("open"); if (Program.Behaves("sensors warn")) Console.Error.WriteLine("The driver PawnIO is not installed, so some values are missing."); System.Threading.Thread.Sleep(300); // it looks for the hardware
        using var log = new StreamWriter(Program.Value(args, "--output"), false, Encoding.GetEncoding(1252)) { AutoFlush = true }; log.WriteLine(Head);
        var times = new LogClock(); void Write() { lock (random) if (log.BaseStream != null) foreach (DateTime t in times.Due()) log.WriteLine(t.ToString("d.M.yyyy,H:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + $",{4000 + random.Next(900)},{random.Next(100)},,"); }
        using var clock = new System.Threading.Timer(_ => Write(), null, 0, LogClock.Every);
        using System.Threading.Timer? end = Program.Behaves("sensor log always dies") || Program.Once("sensor log dies") ? new System.Threading.Timer(_ => { Console.Error.WriteLine("The disk is full."); Environment.Exit(1); }, null, 1500, -1) : null;
        Console.WriteLine("logging"); File.WriteAllText(Path.Combine(Program.Home, "logging.txt"), ""); string? told; while ((told = Console.ReadLine()) != null && told != "stop") { } Note(told ?? "end of input"); Write();
        lock (random) { log.WriteLine(Head); log.WriteLine(",,CPU,GPU,CPU,"); log.Dispose(); } Console.WriteLine("stopped"); return 0;
    }
}

/// <summary>HWiNFO64: the start window, the sensor window with its log button, and the window that asks for the name of the log. It writes its settings when it ends.</summary>
sealed class SensorMonitor : ApplicationContext
{
    IntPtr first, sensors, save, name; StreamWriter? log; LogClock times = new(); readonly System.Windows.Forms.Timer clock = new() { Interval = LogClock.Every }; readonly Random random = new(1);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    static string Settings => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HWiNFO64.INI");

    public SensorMonitor()
    {
        if (!File.ReadAllText(Settings).Contains("SensorInterval=250")) throw new InvalidOperationException("HWiNFO64 was started without the settings for the log");
        Controls.Register("Sensors", (h, m, w, l) =>
        {
            if (m == 0x111 && h != IntPtr.Zero) Command(h, (int)w & 0xFFFF);
            if (m == 0x10) { log?.Dispose(); File.WriteAllText(Settings, "[Settings]\r\nWrittenAtTheEnd=1\r\n"); ExitThread(); return IntPtr.Zero; }
            return Controls.Default(h, m, w, l);
        });
        first = Controls.Window("Sensors", "HWiNFO64"); Controls.Add(first, "ComboBox", "", 2746, 10); Controls.Add(first, "Button", "Start", 1, 60);
        clock.Tick += delegate { Write(); }; clock.Start();
    }

    void Write() { if (log != null) foreach (DateTime t in times.Due()) log.WriteLine(t.ToString("d.M.yyyy,H:m:s.fff", System.Globalization.CultureInfo.InvariantCulture) + $",{4000 + random.Next(900)},{random.Next(100)},"); }

    void Command(IntPtr window, int id)
    {
        if (window == first && id == 1) { DestroyWindow(first); sensors = Controls.Window("Sensors", "Sensors"); Controls.Add(sensors, "Button", "Log", 1437, 10); }
        else if (window == sensors && id == 1437)
        {
            if (log != null) { Write(); log.WriteLine(",,CPU,GPU,"); log.Dispose(); log = null; }
            else { save = Controls.Window("Sensors", "Save"); name = Controls.Add(save, "Edit", "", 1001, 10); Controls.Add(save, "Button", "Save", 1, 60); }
        }
        else if (window == save && id == 1) { log = new StreamWriter(Controls.Text(name), false, Encoding.GetEncoding(1252)) { AutoFlush = true }; log.WriteLine("Date,Time,\"Core Clocks (avg) [MHz]\",\"GPU Core Load [%]\","); times = new(); DestroyWindow(save); if (Program.Once("sensors crash")) Environment.Exit(3); }
    }
}
