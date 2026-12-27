using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Parity;

/// <summary>
/// One flight over the Dust2 map in the real CS2, at the user's own resolution, during which the originals and our programs measure the same seconds. The game is started, watched and closed
/// with the engine's own parts, and its settings are put back the same way as after a test.
/// </summary>
static class GameParity
{
    public static void Run(string folder, string frames, string latency, string sensors, bool withSensors, bool withLatency)
    {
        Directory.CreateDirectory(folder); string state = Path.Combine(folder, "state"); Directory.CreateDirectory(state); var at = new Installation { StateFolder = state, Session = "CS2BenchParity", OwnLatency = latency }; var report = new Reporter(m => Console.WriteLine(m.Text)); string In(string name) => Path.Combine(folder, name);
        if (Programs.IsRunning("cs2") || !Programs.IsRunning("steam")) throw new InvalidOperationException("CS2 must be closed and Steam open");
        using var stop = new StopSignal("CS2Parity-" + Guid.NewGuid().ToString("N")); Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Stop(false); }; var video = new VideoSettings(at); video.Keep(); DateTime from = default, to = default;
        try { if (withSensors) new HwInfo(at, report, stop).During(In("sensors-original.csv"), () => { Fly(); return 0; }); else Fly(); }
        finally { report.Safely("putting back your CS2 video settings", () => { if (video.Restore()) report.Say("CS2 had changed your video settings file. It was put back."); }); }

        FrameParity.Compare(In("frames-original.csv"), In("frames-ours.csv"), In("frames.md"));
        if (withSensors) SensorParity.Compare(In("sensors-original.csv"), In("sensors-ours.csv"), from, to, In("sensors.md"));
        if (withLatency) LatencyParity.Compare(In("latency-original"), In("latency-ours"), (to - from).TotalSeconds, In("latency.md"));

        void Fly()
        {
            bool existed = File.Exists(at.ConsoleLog); if (existed) File.Delete(at.ConsoleLog); var log = new LogReader(at.ConsoleLog); var steps = new RunSteps(); GameWatch? game = null; Process? ours = null, logger = null; Recorder? recorder = null; LatencyMon? latmon = null; OwnLatency? own = null;
            try
            {
                recorder = Recorder.Start(at, new OwnTools(), In("frames-original.csv")); ours = Programs.StartHidden(frames, $"--process_name cs2.exe --output_file \"{In("frames-ours.csv")}\" --session_name CS2BenchParityOwn --stop_existing_session --terminate_on_proc_exit --no_console_stats --track_pc_latency --qpc_time_ms", In("frames-ours.out.txt"), In("frames-ours.err.txt"));
                if (withSensors) { logger = Process.Start(new ProcessStartInfo(sensors, $"--control --output \"{In("sensors-ours.csv")}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!; if (logger.StandardOutput.ReadLine() != "logging") throw new InvalidOperationException("cs2-sensors did not start"); }
                if (withLatency) { own = OwnLatency.Open(at, In("latency-ours"), stop); latmon = LatencyMon.Open(at, stop); }
                using (Process.Start(new ProcessStartInfo(at.Steam, $"-applaunch 730 -condebug +map_workshop {Installation.MapId} de_dust2") { UseShellExecute = false })) { }
                var clock = Stopwatch.StartNew(); Stopwatch? flight = null; bool measured = false, ended = false;
                while (!ended)
                {
                    stop.Wait(flight != null ? 200 : 25); if (game == null) game = GameWatch.Find(at.Times); else if (game.HasEnded) throw new InvalidOperationException("CS2 closed too early"); else { game.CheckAlive(); if (flight == null) game.Show(); game.CloseSteamWindows(); }
                    foreach (string line in log.ReadNew()) { RunStep step = steps.Read(line); if (step == RunStep.Flight) { flight = Stopwatch.StartNew(); from = DateTime.Now; latmon?.StartMeasuring(); own?.StartMeasuring(); Console.WriteLine("The flight began"); } else if (step == RunStep.End) ended = true; }
                    if (flight != null && !measured && flight.Elapsed.TotalSeconds >= at.Times.Dust2Measured) { measured = true; to = DateTime.Now; latmon?.StopMeasuring(); own?.StopMeasuring(); }
                    if (flight == null && clock.Elapsed.TotalSeconds > at.Times.Dust2Load) throw new TimeoutException("The flight did not begin"); if (flight?.Elapsed.TotalSeconds > at.Times.Dust2Finish) throw new TimeoutException("The flight did not end");
                }
                if (!measured) { to = DateTime.Now; latmon?.StopMeasuring(); own?.StopMeasuring(); }
                if (withLatency) { latmon!.Save(In("latency-original")); own!.Save(In("latency-ours")); }
            }
            finally
            {
                report.Safely("closing LatencyMon", () => { latmon?.Close(); own?.Close(); });
                report.Safely("closing CS2", () => { using Process? p = Programs.Find("cs2"); if (p == null) return; IntPtr w = WindowTools.MainWindow(p.Id); if (w != IntPtr.Zero) WindowTools.Close(w); if (!p.WaitForExit(20000)) Programs.Kill(p); });
                report.Safely("ending the recordings", () => { recorder?.Stop(); if (ours != null && !ours.WaitForExit(60000)) { using (Process end = Programs.StartHidden(frames, "--terminate_existing_session --session_name CS2BenchParityOwn")) end.WaitForExit(30000); if (!ours.WaitForExit(30000)) Programs.Kill(ours); } });
                report.Safely("ending the log of our sensors", () => { if (logger == null || logger.HasExited) return; logger.StandardInput.WriteLine("stop"); if (!logger.WaitForExit(10000)) Programs.Kill(logger); });
                report.Safely("saving the console log", () => { log.ReadNew(); File.WriteAllLines(In("console.txt"), log.Lines); if (!existed && File.Exists(at.ConsoleLog)) File.Delete(at.ConsoleLog); });
                game?.Dispose(); recorder?.Dispose(); latmon?.Dispose(); own?.Dispose(); ours?.Dispose(); logger?.Dispose();
            }
        }
    }
}
