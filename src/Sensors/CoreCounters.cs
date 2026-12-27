using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.PawnIo;
using Microsoft.Win32;

namespace Cs2Benchmark.Sensors;

/// <summary>
/// How long each thread of the CPU was awake, and how much it really did. Every CPU counts both itself: APERF goes on with the real clock and MPERF with the base clock, and both stand
/// still while the core sleeps. LibreHardwareMonitor does not show the second one, so both are read here through its own driver access, in the same moment.
/// </summary>
sealed class CoreCounters : IDisposable
{
    const uint AmdMperf = 0xC00000E7, AmdAperf = 0xC00000E8, IntelMperf = 0xE7, IntelAperf = 0xE8; const double MostMHz = 10000;
    [DllImport("kernel32.dll")] static extern IntPtr SetThreadAffinityMask(IntPtr thread, IntPtr mask);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern uint GetActiveProcessorCount(ushort group);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref int length);

    public sealed class Counter { public string Name = ""; public int Cpu; public double Effective = double.NaN, Awake = double.NaN, Usage = double.NaN; internal long Idle, IdleAt; internal ulong Aperf, Mperf; internal long At; }

    readonly AmdFamily17? amd; readonly IntelMsr? intel; readonly double baseHz; public IReadOnlyList<Counter> Threads { get; } = Array.Empty<Counter>();
    /// <summary>All threads of the CPU, also when its counters cannot be read. Only <see cref="Counter.Usage"/> is known then. Empty with more than 64.</summary>
    public IReadOnlyList<Counter> All { get; } = Array.Empty<Counter>();

    public CoreCounters(bool isAmd, bool isIntel)
    {
        using (RegistryKey? k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) baseHz = Convert.ToDouble(k?.GetValue("~MHz") ?? 0, CultureInfo.InvariantCulture) * 1e6; // Windows measures the base clock when it starts
        if (baseHz <= 0 || GetActiveProcessorCount(0xFFFF) > 64) return; // more are in groups, which this does not know
        All = Layout(); if (isAmd) amd = new AmdFamily17(); else if (isIntel) intel = new IntelMsr(); else return;
        IntPtr before = SetThreadAffinityMask(GetCurrentThread(), (IntPtr)1); if (before == IntPtr.Zero) return;
        bool works; try { works = Read(out ulong a, out ulong m) && a > 0 && m > 0; } finally { SetThreadAffinityMask(GetCurrentThread(), before); }
        if (works) Threads = All;
    }

    /// <summary>The threads of each core, in the order of the cores.</summary>
    static List<Counter> Layout()
    {
        const int Entry = 32; int length = 0; GetLogicalProcessorInformation(IntPtr.Zero, ref length); IntPtr p = Marshal.AllocHGlobal(length); var masks = new List<ulong>();
        try { if (GetLogicalProcessorInformation(p, ref length)) for (int i = 0; i + Entry <= length; i += Entry) if (Marshal.ReadInt32(p, i + 8) == 0) masks.Add((ulong)Marshal.ReadInt64(p, i)); } // 0 is a core
        finally { Marshal.FreeHGlobal(p); }
        var all = new List<Counter>(); int core = 0; bool twice = masks.Any(m => (m & (m - 1)) != 0); // some cores have two threads
        foreach (ulong mask in masks.OrderBy(m => m)) { int[] cpus = Enumerable.Range(0, 64).Where(i => (mask >> i & 1) != 0).ToArray(); for (int t = 0; t < cpus.Length; t++) all.Add(new Counter { Name = $"Core {core}{(twice ? $" T{t}" : "")}", Cpu = cpus[t] }); core++; }
        return all;
    }

    /// <summary>Intel has cores of two kinds, which are counted apart. LibreHardwareMonitor knows which is which and lists them in the same order, so its names are taken when it has as many.</summary>
    public void UseNames(IReadOnlyList<string> cores)
    {
        List<string> own = All.Select(t => t.Name.Split(' ')[1]).Distinct().ToList(); if (own.Count != cores.Count) return;
        foreach (Counter t in All) { string[] words = t.Name.Split(' '); t.Name = cores[own.IndexOf(words[1])] + (words.Length > 2 ? " " + words[2] : ""); }
    }

    bool Read(out ulong aperf, out ulong mperf)
    {
        aperf = 0; mperf = 0;
        return amd != null ? amd.ReadMsr(AmdMperf, out mperf) && amd.ReadMsr(AmdAperf, out aperf) : intel != null && intel.ReadMsr(IntelMperf, out mperf) && intel.ReadMsr(IntelAperf, out aperf);
    }

    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, long[] data, int size, out int needed);

    /// <summary>
    /// The share of the time in which a thread did not run the idle loop of Windows. LibreHardwareMonitor divides by the time that Windows has booked, which goes on in steps of 15.6 ms. Here
    /// it is divided by the time that really passed. While CS2 runs, it is 3 to 5 points more than in HWiNFO64 and than the time awake.
    /// </summary>
    void UpdateUsage()
    {
        const int Performance = 8, Fields = 6; var data = new long[Fields * Environment.ProcessorCount]; if (NtQuerySystemInformation(Performance, data, 8 * data.Length, out _) != 0) { foreach (Counter c in All) c.Usage = double.NaN; return; }
        long now = Stopwatch.GetTimestamp();
        foreach (Counter c in All)
        {
            if (c.Cpu * Fields >= data.Length) continue; long idle = data[Fields * c.Cpu]; if (c.IdleAt != 0) c.Usage = Math.Max(0, Math.Min(100, 100 - 100 * (idle - c.Idle) / 1e7 / ((now - c.IdleAt) / (double)Stopwatch.Frequency))); c.Idle = idle; c.IdleAt = now;
        }
    }

    /// <summary>A counter can only be read on its own CPU, so this thread visits all of them.</summary>
    public void Update()
    {
        UpdateUsage(); if (Threads.Count == 0) return; IntPtr before = IntPtr.Zero, me = GetCurrentThread();
        foreach (Counter c in Threads)
        {
            IntPtr was = SetThreadAffinityMask(me, (IntPtr)(1L << c.Cpu)); if (was == IntPtr.Zero) continue; if (before == IntPtr.Zero) before = was;
            if (!Read(out ulong aperf, out ulong mperf) || aperf == 0 || mperf == 0) /* LibreHardwareMonitor gives 0 when the driver did not answer */ { c.Effective = c.Awake = double.NaN; c.At = 0; continue; }
            long now = Stopwatch.GetTimestamp(); double s = (now - c.At) / (double)Stopwatch.Frequency;
            if (c.At != 0 && aperf >= c.Aperf && mperf >= c.Mperf) { c.Effective = (aperf - c.Aperf) / s / 1e6; c.Awake = Math.Min(100, 100 * (mperf - c.Mperf) / s / baseHz); if (c.Effective > MostMHz) c.Effective = c.Awake = double.NaN; } else c.Effective = c.Awake = double.NaN; // the first time, or after sleep
            c.Aperf = aperf; c.Mperf = mperf; c.At = now;
        }
        if (before != IntPtr.Zero) SetThreadAffinityMask(me, before);
    }

    public void Dispose() { amd?.Close(); intel?.Close(); }
}
