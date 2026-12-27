using System;
using System.Diagnostics;
using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Records every frame of CS2 with PresentMon.</summary>
sealed class Recorder : IDisposable
{
    readonly Installation at; readonly Process program;

    Recorder(Installation at, Process program) { this.at = at; this.program = program; }

    public static Recorder Start(Installation at, string csv)
    {
        Process p = Programs.StartHidden(at.PresentMon, $"--process_name cs2.exe --output_file \"{csv}\" --session_name {at.Session} --stop_existing_session --terminate_on_proc_exit --no_console_stats --track_pc_latency --qpc_time_ms");
        if (!p.WaitForExit(1000)) return new Recorder(at, p);
        using (p) throw new InvalidOperationException($"PresentMon stopped right away with code {p.ExitCode}");
    }

    /// <summary>
    /// PresentMon keeps most frames in memory and writes them when its session is stopped. That takes a while after a long run, so it gets
    /// two minutes. Closing it earlier would silently cut off the recording.
    /// </summary>
    public void Stop()
    {
        if (program.HasExited) return;
        using (Process stop = Programs.StartHidden(at.PresentMon, $"--terminate_existing_session --session_name {at.Session}"))
            if (!stop.WaitForExit(30000)) Programs.Kill(stop);
        if (program.WaitForExit(120000)) return;
        Programs.Kill(program);
        using (Process logman = Programs.StartHidden("logman.exe", $"stop {at.Session} -ets")) logman.WaitForExit(10000);
        throw new IOException("PresentMon did not finish writing the recording");
    }

    public void Dispose() => program.Dispose();

    // ---------- the PC's millisecond counter, which the recordings use ----------

    public static double Counter => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Turns a time of a recording into a clock time.</summary>
    public static DateTime ToClock(double counter) => DateTime.Now.AddMilliseconds(counter - Counter);
}
