using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Cs2Benchmark.StandIns;

/// <summary>CS2: a window that writes the lines of a run into its console log.</summary>
sealed class Game : Form
{
    readonly Timer clock = new() { Interval = 50 }; readonly DateTime began = DateTime.Now; readonly bool dust2; readonly double quitAfter; readonly string log = Path.Combine(Program.Home, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\console.log");
    int step;

    public Game(string[] args)
    {
        dust2 = args.Length > 0 && args[0] == "dust2"; quitAfter = dust2 ? 60 : double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
        Text = "Counter-Strike 2"; Size = new Size(640, 400); StartPosition = FormStartPosition.CenterScreen; BackColor = Color.DarkOliveGreen;
        if (dust2) File.WriteAllText(log, ""); // CS2 begins its log again in every run
        using (var self = System.Diagnostics.Process.GetCurrentProcess()) File.WriteAllText(Path.Combine(Program.Home, "priority.txt"), self.PriorityClass.ToString());
        string start = Path.Combine(Path.GetDirectoryName(log), @"cfg\cs2bench_start.cfg"); if (dust2 && File.Exists(start)) File.WriteAllText(Path.Combine(Program.Home, "start-commands.txt"), File.ReadAllText(start));
        clock.Tick += delegate { Tick((DateTime.Now - began).TotalSeconds); }; clock.Start();
        Shown += delegate { Activate(); };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (dust2) File.WriteAllText(Path.Combine(Program.Home, @"userdata\1\730\local\cfg\cs2_machine_convars.vcfg"), "\"fps_max\" \"-1\""); // CS2 saves it when it closes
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
