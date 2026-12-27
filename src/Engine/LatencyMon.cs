using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Controls LatencyMon. It has no command line, so its buttons are clicked.</summary>
sealed class LatencyMon : ILatencyMonitor
{
    readonly Process program; readonly IntPtr window, bar, tabs; readonly StopSignal stop;
    bool measuring;

    LatencyMon(Process program, IntPtr window, IntPtr bar, IntPtr tabs, StopSignal stop) { this.program = program; this.window = window; this.bar = bar; this.tabs = tabs; this.stop = stop; }

    public static LatencyMon Open(Installation at, StopSignal stop)
    {
        Process p = Process.Start(new ProcessStartInfo(at.LatencyMon) { UseShellExecute = false }) ?? throw new InvalidOperationException("LatencyMon could not be started");
        try
        {
            for (int i = 0; i < 15; i++)
            {
                stop.Wait(1000);
                IntPtr w = WindowTools.TopLevel(p.Id, "TMainForm");
                if (w == IntPtr.Zero) continue;
                IntPtr bar = IntPtr.Zero;
                try { bar = WindowTools.Children(w, "TToolBar").FirstOrDefault(b => WindowTools.ToolbarButtons(b) == 16); }
                catch (TimeoutException) { } // still loading and not answering yet, so it is tried again
                IntPtr tabs = WindowTools.Children(w, "TPageControl").FirstOrDefault();
                if (bar == IntPtr.Zero || tabs == IntPtr.Zero) continue;
                stop.Wait(2000); // let it finish loading before the first click
                return new LatencyMon(p, w, bar, tabs, stop);
            }
            throw new InvalidOperationException("The LatencyMon window looks different than expected");
        }
        catch { Programs.Kill(p); p.Dispose(); throw; }
    }

    public void Prepare() { } // it can be started again at any time

    public void StartMeasuring() { WindowTools.Click(bar, 20, 15); measuring = true; }

    public void StartOnce() { if (!measuring) StartMeasuring(); }

    public void StopMeasuring() { if (!measuring) return; WindowTools.Click(bar, 52, 15); measuring = false; }

    /// <summary>Saves a picture of every tab, and the text of the report.</summary>
    public void Save(string prefix)
    {
        foreach ((string name, int x) in new[] { ("1-main", 28), ("2-stats", 95), ("3-processes", 170), ("4-drivers", 245), ("5-cpus", 315) })
        {
            WindowTools.Click(tabs, x, 12); stop.Wait(700);
            WindowTools.SavePicture(window, $"{prefix}-{name}.png");
            if (name != "2-stats") continue;
            foreach (IntPtr memo in WindowTools.Children(window, "TMemo"))
            {
                string text = WindowTools.Text(memo);
                if (text.Length > 200) File.WriteAllText(ReportFile(prefix), text);
            }
        }
    }

    static string ReportFile(string prefix) => prefix + "-report.txt";

    /// <summary>LatencyMon and our own program write how long they measured into the report. One that is much shorter than planned, or has gaps, gets another name, so nothing compares it.</summary>
    public static bool CheckTime(string prefix, double seconds, Reporter report)
    {
        string file = ReportFile(prefix), text = File.Exists(file) ? File.ReadAllText(file) : ""; int measured = DpcReport.MeasuredSeconds(text);
        long dropped = DpcReport.Dropped(text); bool enough = measured >= 0.8 * seconds; if (enough && dropped == 0) return true;
        if (File.Exists(file)) { string aside = prefix + (enough ? "-report-incomplete.txt" : "-report-too-short.txt"); if (File.Exists(aside)) File.Delete(aside); File.Move(file, aside); }
        report.Problem(enough ? $"Windows dropped {dropped} events while {DpcReport.ProgramOf(text)} measured, so its results are too low and are not used." : $"{DpcReport.ProgramOf(text)} only measured {measured} of {Numbers.Write(seconds)} s, so its results are not used.");
        return false;
    }

    public void Close()
    {
        if (program.HasExited) return;
        WindowTools.Close(window);
        if (!program.WaitForExit(8000)) Programs.Kill(program);
    }

    public void Dispose() => program.Dispose();
}
