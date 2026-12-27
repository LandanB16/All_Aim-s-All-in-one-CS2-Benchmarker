using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Measures CS2 while a demo is watched: the latency and the FPS with PresentMon, and how busy the processor and the graphics card are with the counters of Windows.
/// Nothing of it touches the game. It is never on during a test, because it costs a few FPS.
/// </summary>
public sealed class LiveStats : IDisposable
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    [StructLayout(LayoutKind.Sequential)] struct CounterItem { public IntPtr Name; public uint Status; public double Value; }

    readonly Action<LiveReading> heard; readonly LiveFrames frames = new(); readonly object gate = new(); readonly Stopwatch clock = Stopwatch.StartNew(); readonly Timer timer; readonly string program, session; Process? recorder; IntPtr query, engines; long idle, all; bool ended;

    /// <param name="heard">Gets a reading twice a second, on a thread of its own.</param>
    public LiveStats(string root, Action<LiveReading> heard) : this(Installation.For(root), heard) { }

    internal LiveStats(Installation at, Action<LiveReading> heard)
    {
        this.heard = heard; program = File.Exists(at.OwnFrames) ? at.OwnFrames : at.PresentMon; session = at.Session + "Live"; Cpu();
        if (File.Exists(program)) try
        {
            // the lines come through a pipe, so nothing is written to the disk
            recorder = Process.Start(new ProcessStartInfo(program, $"--process_name cs2.exe --output_stdout --session_name {session} --stop_existing_session --terminate_on_proc_exit --no_console_stats --track_pc_latency") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            if (recorder != null) { recorder.OutputDataReceived += (_, e) => { if (e.Data != null) lock (gate) frames.Add(e.Data, clock.Elapsed.TotalSeconds); }; recorder.BeginOutputReadLine(); }
        }
        catch (Win32Exception) { } // the rest can still be shown
        if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) query = IntPtr.Zero; else if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0) engines = IntPtr.Zero; else PdhCollectQueryData(query);
        timer = new Timer(delegate { Look(); }, null, 500, Timeout.Infinite); // it only starts again when it is done
    }

    void Look()
    {
        LiveReading r; lock (gate) { if (ended) return; (double? fps, double? latency) = frames.Read(clock.Elapsed.TotalSeconds); r = new(latency, fps, Cpu(), Gpu()); }
        heard(r); lock (gate) if (!ended) timer.Change(500, Timeout.Infinite);
    }

    /// <summary>Percent of all cores since the last time.</summary>
    double? Cpu()
    {
        if (!GetSystemTimes(out long i, out long k, out long u)) return null; long total = k + u - all, rest = i - idle; bool first = all == 0; (idle, all) = (i, k + u); // the time of the kernel has the idle time in it
        return first || total <= 0 ? null : Math.Max(0, Math.Min(100, 100.0 * (total - rest) / total));
    }

    double? Gpu()
    {
        const uint AsDouble = 0x200, MoreData = 0x800007D2; if (engines == IntPtr.Zero || PdhCollectQueryData(query) != 0) return null;
        uint size = 0; if (PdhGetFormattedCounterArrayW(engines, AsDouble, ref size, out _, IntPtr.Zero) != MoreData || size == 0) return null;
        IntPtr memory = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(engines, AsDouble, ref size, out uint count, memory) != 0) return null; var list = new List<(string, double)>(); int one = Marshal.SizeOf<CounterItem>();
            for (int n = 0; n < count; n++) { var item = Marshal.PtrToStructure<CounterItem>(memory + n * one); if (item.Status <= 1) list.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value)); } // an engine that is new has no value yet
            return GpuLoad.Of(list);
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    public void Dispose()
    {
        lock (gate) { if (ended) return; ended = true; if (query != IntPtr.Zero) PdhCloseQuery(query); } timer.Dispose(); if (recorder == null) return;
        try { using Process stop = Programs.StartHidden(program, $"--terminate_existing_session --session_name {session}"); if (!stop.WaitForExit(5000)) Programs.Kill(stop); } catch (Win32Exception) { }
        if (!recorder.WaitForExit(5000)) Programs.Kill(recorder); recorder.Dispose();
    }
}
