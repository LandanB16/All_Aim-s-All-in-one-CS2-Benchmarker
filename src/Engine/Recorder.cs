using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Records every frame of CS2 with PresentMon, either the one of CapFrameX or our own build of it.</summary>
sealed class Recorder : IDisposable
{
    readonly Installation at; readonly Process program; readonly string file, name, output, errors;

    Recorder(Installation at, OwnTools tools, Process program, string csv) { this.at = at; file = at.Recorder(tools); name = tools.FrameProgram; this.program = program; output = csv + ".out.txt"; errors = csv + ".err.txt"; }

    /// <summary>What PresentMon said about frames that it could not record. Known after <see cref="Stop"/>, and empty when it has all of them.</summary>
    public string Lost { get; private set; } = "";

    public static Recorder Start(Installation at, OwnTools tools, string csv)
    {
        Process p = Programs.StartHidden(at.Recorder(tools), $"--process_name cs2.exe --output_file \"{csv}\" --session_name {at.Session} --stop_existing_session --terminate_on_proc_exit --no_console_stats --track_pc_latency --qpc_time_ms", csv + ".out.txt", csv + ".err.txt");
        var recorder = new Recorder(at, tools, p, csv); if (!p.WaitForExit(1000)) return recorder;
        using (p) throw new InvalidOperationException($"{tools.FrameProgram} stopped right away with code {p.ExitCode}. {recorder.TakeText()}".Trim());
    }

    /// <summary>
    /// PresentMon keeps most frames in memory and writes them when its session is stopped. That takes a while after a long run, so it gets
    /// two minutes. Closing it earlier would silently cut off the recording.
    /// </summary>
    public void Stop()
    {
        try { End(); }
        finally
        {
            Lost = string.Join(" ", TakeText().Split('\n').Where(l => Regex.IsMatch(l, @"\b(lost|overflow\w*)\b", RegexOptions.IgnoreCase)).Select(l => l.Trim()).Distinct());
        }
    }

    /// <summary>Everything PresentMon has written about itself. The files are not needed afterwards.</summary>
    string TakeText()
    {
        string all = "";
        foreach (string file in new[] { errors, output })
            try { if (File.Exists(file)) { all += File.ReadAllText(file) + "\n"; File.Delete(file); } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only its messages; the recording itself is checked later
        return all.Trim();
    }

    void End()
    {
        if (program.HasExited) return;
        using (Process stop = Programs.StartHidden(file, $"--terminate_existing_session --session_name {at.Session}"))
            if (!stop.WaitForExit(30000)) Programs.Kill(stop);
        if (program.WaitForExit(120000)) return;
        Programs.Kill(program);
        using (Process logman = Programs.StartHidden("logman.exe", $"stop {at.Session} -ets")) logman.WaitForExit(10000);
        throw new IOException($"{name} did not finish writing the recording");
    }

    public void Dispose() => program.Dispose();

    // ---------- the PC's millisecond counter, which the recordings use ----------

    public static double Counter => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Turns a time of a recording into a clock time.</summary>
    public static DateTime ToClock(double counter) => DateTime.Now.AddMilliseconds(counter - Counter);
}
