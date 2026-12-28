using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Cs2Benchmark.StandIns;

/// <summary>
/// CS2: a window that writes the lines of a run into its console log. When a demo is watched, it opens as its video settings say, in the folder that it is given, and
/// answers on its remote console.
/// </summary>
sealed class Game : Form
{
    readonly Timer clock = new() { Interval = 50 }; readonly DateTime began = DateTime.Now; readonly bool dust2; readonly double quitAfter; readonly string log = Path.Combine(Program.Home, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\console.log");
    int step;

    public Game(string[] args)
    {
        dust2 = args.Length > 0 && args[0] == "dust2"; bool watched = args.Length > 0 && args[0].StartsWith("-"); quitAfter = dust2 ? 60 : watched ? 600 : double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
        Text = "Counter-Strike 2"; Size = new Size(640, 400); StartPosition = FormStartPosition.CenterScreen; BackColor = Color.DarkOliveGreen;
        if (watched) { Open(args); Listen(int.Parse(Program.Value(args, "-vconport"))); }
        if (dust2) File.WriteAllText(log, ""); // CS2 begins its log again in every run
        using (var self = System.Diagnostics.Process.GetCurrentProcess()) File.WriteAllText(Path.Combine(Program.Home, "priority.txt"), self.PriorityClass.ToString());
        string start = Path.Combine(Path.GetDirectoryName(log), @"cfg\cs2bench_start.cfg"); if (dust2 && File.Exists(start)) File.WriteAllText(Path.Combine(Program.Home, "start-commands.txt"), File.ReadAllText(start));
        clock.Tick += delegate { Tick((DateTime.Now - began).TotalSeconds); }; clock.Start();
        Shown += delegate { Activate(); };
    }

    // ---------- watching ----------

    static string Settings => Path.Combine(Environment.GetEnvironmentVariable("USRLOCALCSGO") ?? "", "cfg");

    /// <summary>
    /// The mode is in the settings, and a word about it on the command line gives a plain window. In Fullscreen nothing gets above it. What came out of it is in "display.txt".
    /// </summary>
    void Open(string[] args)
    {
        string text = File.ReadAllText(Path.Combine(Settings, "cs2_video.txt")); int Value(string name) => Regex.Match(text, $"\"setting\\.{name}\"\\s+\"(-?\\d+)\"") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
        bool told = args.Any(a => a is "-windowed" or "-sw" or "-noborder" or "-width" or "-w" or "-height" or "-h") || Program.Behaves("small window"), full = !told && Value("fullscreen") == 1, windowed = told || !full && (Value("coop_fullscreen") != 1 || Value("nowindowborder") != 1);
        Screen[] screens = Screen.AllScreens.OrderByDescending(x => x.Primary).ToArray(); Rectangle on = screens[Value("monitor_index") is var i && i >= 0 && i < screens.Length ? i : 0].Bounds; StartPosition = FormStartPosition.Manual; TopMost = full;
        if (windowed) { ClientSize = new Size(Math.Max(320, Value("defaultres") / 2), Math.Max(200, Value("defaultresheight") / 2)); Location = new Point(on.Left + 40, on.Top + 40); } else { FormBorderStyle = FormBorderStyle.None; Bounds = on; }
        Shown += delegate { File.WriteAllText(Path.Combine(Program.Home, "display.txt"), $"{(full ? "Fullscreen" : windowed ? "Windowed" : "Fullscreen Windowed")} {Value("defaultres")}x{Value("defaultresheight")} {string.Join(" ", args.Where(a => a.StartsWith("-")))}"); };
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { e.Cancel = Program.Behaves("stays open"); base.OnFormClosing(e); }

    /// <summary>The remote console of CS2: a head of 12 bytes, and what it prints comes after 28 more.</summary>
    void Listen(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port); listener.Start();
        new Thread(() =>
        {
            using TcpClient c = listener.AcceptTcpClient(); using NetworkStream s = c.GetStream(); byte[] Head(string name, int length) { var h = new byte[12]; Encoding.ASCII.GetBytes(name, 0, 4, h, 0); h[5] = 0xD4; h[8] = (byte)(length >> 8); h[9] = (byte)length; return h; }
            void Print(string line) { byte[] text = Encoding.ASCII.GetBytes(line + "\n\0"), all = Head("PRNT", 40 + text.Length).Concat(new byte[28]).Concat(text).ToArray(); s.Write(all, 0, all.Length); }
            byte[]? Read(int count) { var b = new byte[count]; for (int got = 0, n; got < count; got += n) if ((n = s.Read(b, got, count - got)) == 0) return null; return b; }
            Print("ChangeGameUIState: CSGO_GAME_UI_STATE_INVALID -> CSGO_GAME_UI_STATE_MAINMENU");
            try
            {
                while (Read(12) is byte[] h && Read((h[8] << 8) + h[9] - 12) is byte[] body)
                {
                    string command = Encoding.ASCII.GetString(body).TrimEnd('\0'); File.AppendAllText(Path.Combine(Program.Home, "console.txt"), command + "\n");
                    if (Regex.Match(command, @"^(?:playdemo .* start|demo_gototick)[= ](\d+)") is { Success: true } m) Print($"Demo Skipping finished at tick {int.Parse(m.Groups[1].Value) - (command[0] == 'p' ? 100 : 0)}"); else if (command == "quit") BeginInvoke(new Action(Close));
                }
            }
            catch (IOException) { } // nobody listens any more
        }) { IsBackground = true }.Start();
    }

    /// <summary>CS2 saves its settings where it was told, and in its own folder of Steam nothing.</summary>
    static void Save() { foreach (string f in Directory.GetFiles(Settings)) if (Path.GetFileName(f) != "cs2_video.txt") File.WriteAllText(f, "saved by CS2"); else File.AppendAllText(f, "// saved by CS2\n"); }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (dust2) File.WriteAllText(Path.Combine(Program.Home, @"userdata\1\730\local\cfg\cs2_machine_convars.vcfg"), "\"fps_max\" \"-1\""); // CS2 saves it when it closes
        if (Settings.Length > 3) Save();
        base.OnFormClosed(e);
    }

    void Say(string line) => File.AppendAllText(log, $"12/25 07:34:20 {line}\r\n");
    double Part => Program.Behaves("short") ? 1.2 : 3.6; // how long the flight lasts

    void Tick(double seconds)
    {
        if (seconds >= quitAfter)
        {
            string cloud = Path.Combine(Program.Home, @"userdata\1\730\remote"); if (Program.Behaves("changes own")) foreach (string f in Directory.GetFiles(cloud)) File.WriteAllText(f, "volume 1"); // it saves them when it closes
            Close(); return;
        }
        string hide = Path.Combine(Program.Home, "hide.txt"); if (File.Exists(hide)) { File.Delete(hide); WindowState = FormWindowState.Minimized; return; }
        if (!dust2) { if (seconds > 4.2 && WindowState != FormWindowState.Minimized && (Program.Once("hides in a demo") || Program.Behaves("hides in the second demo") && File.ReadAllLines(Path.Combine(Program.Home, "watched.txt")).Length == 2 && Program.Once("hides in the second demo"))) WindowState = FormWindowState.Minimized; return; }
        switch (step)
        {
            case 0 when seconds > 0.3: Say("fps_max = " + (Program.Behaves("other limit") ? "0" : "-1")); Say($"[RenderPipelineCsgo] RT {(Program.Behaves("wrong size") ? "1920x1080" : "1280x720")} RGBA8888  : 1 Bytes"); Say("DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing"); step++; break;
            case 1 when seconds > 0.8: Say("[VProf] VProfLite started."); step++; break;
            case 2 when seconds > 1.5:
                File.WriteAllText(Path.Combine(Program.Home, "flight.txt"), Program.Counter.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                Say("DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing"); step++;
                if (Program.Behaves("changes video")) File.AppendAllText(Path.Combine(Program.Home, @"userdata\1\730\local\cfg\cs2_video.txt"), "changed");
                if (Program.Behaves("crash")) Environment.Exit(1);
                break;
            case 3 when seconds > 1.9: if (Program.Once("pause menu")) Say("ChangeGameUIState: CSGO_GAME_UI_STATE_INGAME -> CSGO_GAME_UI_STATE_PAUSEMENU"); step++; break;
            case 4 when seconds > 1.5 + Part && !Program.Behaves("never ends"):
                Say("[VProf]          FrameTotal   1.09   2.95   109244   1.09   2.95     3.38   4.34      119   3.38   4.34"); Say("[VProf] VProfLite stopped."); step++; break;
        }
    }
}
