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
    const uint AmdMperf = 0xC00000E7, AmdAperf = 0xC00000E8, IntelMperf = 0xE7, IntelAperf = 0xE8;
    [DllImport("kernel32.dll")] static extern IntPtr SetThreadAffinityMask(IntPtr thread, IntPtr mask);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref int length);

    public sealed class Counter { public string Name = ""; public int Cpu; public double Effective = double.NaN, Awake = double.NaN; internal ulong Aperf, Mperf; internal long At; }

    readonly AmdFamily17? amd; readonly IntelMsr? intel; readonly double baseHz; public IReadOnlyList<Counter> Threads { get; } = Array.Empty<Counter>();

    public CoreCounters(bool isAmd, bool isIntel)
    {
        using (RegistryKey? k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) baseHz = Convert.ToDouble(k?.GetValue("~MHz") ?? 0, CultureInfo.InvariantCulture) * 1e6; // Windows measures the base clock when it starts
        if (baseHz <= 0 || Environment.ProcessorCount > 64) return; // more are in groups, which this does not know
        if (isAmd) amd = new AmdFamily17(); else if (isIntel) intel = new IntelMsr(); else return;
        List<Counter> all = Layout(); IntPtr before = SetThreadAffinityMask(GetCurrentThread(), (IntPtr)1); if (before == IntPtr.Zero) return;
        bool works; try { works = Read(out ulong a, out ulong m) && a > 0 && m > 0; } finally { SetThreadAffinityMask(GetCurrentThread(), before); }
        if (works) Threads = all;
    }

    /// <summary>The threads of each core, in the order of the cores.</summary>
    static List<Counter> Layout()
    {
        const int Entry = 32; int length = 0; GetLogicalProcessorInformation(IntPtr.Zero, ref length); IntPtr p = Marshal.AllocHGlobal(length); var masks = new List<ulong>();
        try { if (GetLogicalProcessorInformation(p, ref length)) for (int i = 0; i + Entry <= length; i += Entry) if (Marshal.ReadInt32(p, i + 8) == 0) masks.Add((ulong)Marshal.ReadInt64(p, i)); } // 0 is a core
        finally { Marshal.FreeHGlobal(p); }
        var all = new List<Counter>(); int core = 0;
        foreach (ulong mask in masks.OrderBy(m => m)) { int[] cpus = Enumerable.Range(0, 64).Where(i => (mask >> i & 1) != 0).ToArray(); for (int t = 0; t < cpus.Length; t++) all.Add(new Counter { Name = $"Core {core}{(cpus.Length > 1 ? $" T{t}" : "")}", Cpu = cpus[t] }); core++; }
        return all;
    }

    /// <summary>Intel has cores of two kinds, which are counted apart. LibreHardwareMonitor knows which is which and lists them in the same order, so its names are taken when it has as many.</summary>
    public void UseNames(IReadOnlyList<string> cores)
    {
        List<string> own = Threads.Select(t => t.Name.Split(' ')[1]).Distinct().ToList(); if (own.Count != cores.Count) return;
        foreach (Counter t in Threads) { string[] words = t.Name.Split(' '); t.Name = cores[own.IndexOf(words[1])] + (words.Length > 2 ? " " + words[2] : ""); }
    }

    bool Read(out ulong aperf, out ulong mperf)
    {
        aperf = 0; mperf = 0;
        return amd != null ? amd.ReadMsr(AmdMperf, out mperf) && amd.ReadMsr(AmdAperf, out aperf) : intel != null && intel.ReadMsr(IntelMperf, out mperf) && intel.ReadMsr(IntelAperf, out aperf);
    }

    /// <summary>A counter can only be read on its own CPU, so this thread visits all of them.</summary>
    public void Update()
    {
        if (Threads.Count == 0) return; IntPtr before = IntPtr.Zero, me = GetCurrentThread();
        foreach (Counter c in Threads)
        {
            IntPtr was = SetThreadAffinityMask(me, (IntPtr)(1L << c.Cpu)); if (was == IntPtr.Zero) continue; if (before == IntPtr.Zero) before = was;
            if (!Read(out ulong aperf, out ulong mperf)) { c.Effective = c.Awake = double.NaN; c.At = 0; continue; }
            long now = Stopwatch.GetTimestamp(); double s = (now - c.At) / (double)Stopwatch.Frequency;
            if (c.At != 0 && aperf >= c.Aperf && mperf >= c.Mperf) { c.Effective = (aperf - c.Aperf) / s / 1e6; c.Awake = Math.Min(100, 100 * (mperf - c.Mperf) / s / baseHz); } else c.Effective = c.Awake = double.NaN; // the first time, or after sleep
            c.Aperf = aperf; c.Mperf = mperf; c.At = now;
        }
        if (before != IntPtr.Zero) SetThreadAffinityMask(me, before);
    }

    public void Dispose() { amd?.Close(); intel?.Close(); }
}
