using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using static Cs2Benchmark.Latency.Native;

namespace Cs2Benchmark.Latency;

/// <summary>How often a kind of routine ran, and for how long. All times in microseconds.</summary>
sealed class Work
{
    /// <summary>Upper limits of the groups in the report. The last group has none.</summary>
    public static readonly double[] Limits = { 250, 500, 1000, 2000, 4000 };
    public long Count; public double Longest, Total; public readonly long[] Groups = new long[Limits.Length + 1];

    public void Add(double us)
    {
        Count++; Total += us; if (us > Longest) Longest = us; int g = 0; while (g < Limits.Length && us >= Limits[g]) g++; Groups[g]++;
    }
    public void Add(Work o) { Count += o.Count; Total += o.Total; if (o.Longest > Longest) Longest = o.Longest; for (int i = 0; i < Groups.Length; i++) Groups[i] += o.Groups[i]; }
}

sealed class Driver
{
    public string File = "", Path = ""; public ulong From, To; public readonly Work Dpc = new(), Isr = new();
}

sealed class CpuWork { public readonly Work Dpc = new(), Isr = new(); }

sealed class FaultedProgram { public uint Id; public string Name = ""; public long Faults; public double Longest, Total; }

/// <summary>One long DPC or ISR, and when it was. <see cref="At"/> is on the PC's millisecond counter, which the frame recordings use too.</summary>
readonly record struct LongRoutine(double At, double Us, string Driver, int Cpu, bool Isr);

/// <summary>Average and highest of a delay in microseconds.</summary>
sealed class Delay { public long Count; public double Highest, Sum; public double Average => Count > 0 ? Sum / Count : 0; public void Add(double us) { Count++; Sum += us; if (us > Highest) Highest = us; } }

/// <summary>
/// Adds up what the kernel events say between <see cref="Begin"/> and <see cref="End"/>. All calls of <see cref="Read"/> come from one thread, in the order of time, and the results are
/// read when the trace has ended.
/// </summary>
sealed unsafe class Measurement
{
    // the first four bytes tell these classes of events apart
    const uint PerfInfo = 0xce1dbfb4, ThreadClass = 0x3d6fa8d1, ProcessClass = 0x3d6fa8d0, ImageClass = 0x2cb15d1d, FaultClass = 0x3d6fa8d3;
    const int MostLong = 50;

    public readonly Driver Unknown = new() { File = "unknown" };
    public readonly CpuWork[] Cpus; public readonly List<Driver> Drivers = new(); public readonly Dictionary<uint, FaultedProgram> Programs = new(); /* Windows uses the numbers of ended programs again */ public readonly List<FaultedProgram> Ended = new(); public readonly List<LongRoutine> Longest = new();
    /// <summary>From an interrupt of the clock until the kernel handles it in a DPC, and until a waiting program runs.</summary>
    public readonly Delay ToDpc = new(), ToProgram = new();
    /// <summary>Only the interrupts of a line. LatencyMon counts no others, but most devices send messages today.</summary>
    public readonly Work LineIsr = new();
    readonly Dictionary<uint, uint> owner = new(); Driver last; bool sorted;
    long from = long.MaxValue, to = long.MaxValue; readonly double perUs = Stopwatch.Frequency / 1e6;

    // for the time until a program answers: when the clock last interrupted each CPU, and the thread of the probe that waits for it
    const int Ticks = 64; const double Gap = 5; readonly long[][] clock; readonly int[] ticks; readonly (long From, long To)[] busy; Probe? probe; uint waiting; long interrupted; bool ready;

    public Measurement(int cpus) { Cpus = Enumerable.Range(0, cpus).Select(_ => new CpuWork()).ToArray(); clock = Enumerable.Range(0, cpus).Select(_ => new long[Ticks]).ToArray(); ticks = new int[cpus]; busy = new (long, long)[cpus]; last = Unknown; }

    public void Begin(long counter) { to = long.MaxValue; from = counter; }
    public void End(long counter) => to = counter;
    public double Seconds => from == long.MaxValue ? 0 : (Math.Min(to, Stopwatch.GetTimestamp()) - from) / (double)Stopwatch.Frequency;
    public long From => from;
    public void Watch(Probe thread) { waiting = thread.ThreadId; probe = thread; }

    /// <summary>One line for the console while it measures. The numbers can still change in this moment, which does no harm here.</summary>
    public string Now()
    {
        double dpc = 0, isr = 0; foreach (CpuWork c in Cpus) { dpc = Math.Max(dpc, c.Dpc.Longest); isr = Math.Max(isr, c.Isr.Longest); }
        return FormattableString.Invariant($"{Seconds,7:0} s   longest DPC {dpc,8:0.0} µs   longest ISR {isr,8:0.0} µs   longest wait of a program {ToProgram.Highest,8:0.0} µs");
    }

    bool Within(long time) => time >= from && time <= to;

    public void Read(EventRecord* r)
    {
        switch (*(uint*)&r->Provider)
        {
            case PerfInfo:
                switch (r->Opcode)
                {
                    case 66: case 68: case 69: if (r->DataLength >= 16) Dpc(r->Time, *(long*)r->Data, *(ulong*)(r->Data + 8), r->Cpu); break; // threaded, normal and of a timer
                    case 67: case 50: if (r->DataLength >= 16) Isr(r->Time, *(long*)r->Data, *(ulong*)(r->Data + 8), r->Cpu, r->Opcode == 50); break; // of a line, and sent as a message
                    case 79: if (r->Cpu < clock.Length) clock[r->Cpu][ticks[r->Cpu]++ % Ticks] = r->Time; break; // the clock
                }
                break;
            case ThreadClass:
                if (r->Opcode == 36) { if (r->DataLength >= 8) Switch(r->Time, *(uint*)r->Data); }
                else if (r->Opcode == 50) { if (r->DataLength >= 7) Ready(r->Time, *(uint*)r->Data, r->Data[6], r->Cpu); }
                else if (r->Opcode is 1 or 3) { if (r->DataLength >= 8) owner[*(uint*)(r->Data + 4)] = *(uint*)r->Data; }
                break;
            case FaultClass: if (r->Opcode == 32 && r->DataLength >= 40) Fault(r->Time, *(long*)r->Data, *(uint*)(r->Data + 32)); break;
            case ImageClass: if (r->Opcode is 10 or 3 && r->DataLength > 56 && *(uint*)(r->Data + 16) == 0) Image(*(ulong*)r->Data, *(ulong*)(r->Data + 8), WideText(r->Data + 56, r->DataLength - 56)); break;
            case ProcessClass: if (r->Opcode is 1 or 3) Started(r); break;
        }
    }

    // ---------- who is who ----------

    void Image(ulong at, ulong size, string path)
    {
        if (at < 0xFFFF000000000000 || size == 0) return; // a file of a program, not of Windows
        Driver? same = Drivers.FirstOrDefault(d => d.From == at && d.To == at + size); if (same != null) return;
        Drivers.Add(new Driver { File = Path.GetFileName(path), Path = path, From = at, To = at + size }); sorted = false;
    }

    Driver Of(ulong routine)
    {
        if (routine >= last.From && routine < last.To) return last;
        if (!sorted) { Drivers.Sort((a, b) => a.From.CompareTo(b.From)); sorted = true; }
        int low = 0, high = Drivers.Count - 1;
        while (low <= high) { int m = (low + high) / 2; Driver d = Drivers[m]; if (routine < d.From) high = m - 1; else if (routine >= d.To) low = m + 1; else return last = d; }
        return Unknown;
    }

    void Started(EventRecord* r)
    {
        // key, number, parent, session, exit code, page table, flags, then the user and the name of the file
        int at = 40; if (r->DataLength < at + 8) return;
        uint id = *(uint*)(r->Data + 8); at = 36; // the user begins after the flags
        if (*(uint*)(r->Data + at) != 0) { at += 16; if (at + 2 > r->DataLength) return; at += 8 + 4 * r->Data[at + 1]; } else at += 4;
        int end = at; while (end < r->DataLength && r->Data[end] != 0) end++;
        if (at < end) if (Programs.TryGetValue(id, out FaultedProgram? old) && old.Faults > 0) Ended.Add(old); Programs[id] = new FaultedProgram { Id = id, Name = Encoding.Default.GetString(r->Data + at, end - at) };
    }

    static string WideText(byte* from, int bytes) { var s = new string((char*)from, 0, bytes / 2); int end = s.IndexOf('\0'); return end >= 0 ? s.Substring(0, end) : s; }

    // ---------- the numbers ----------

    void Dpc(long end, long start, ulong routine, int cpu)
    {
        if (cpu >= Cpus.Length) return; Busy(cpu, start, end); if (!Within(end)) return;
        double us = (end - start) / perUs; Driver d = Of(routine); d.Dpc.Add(us); Cpus[cpu].Dpc.Add(us); Keep(end, us, d, cpu, false);
    }

    void Isr(long end, long start, ulong routine, int cpu, bool message)
    {
        if (cpu >= Cpus.Length) return; Busy(cpu, start, end); if (!Within(end)) return;
        double us = (end - start) / perUs; Driver d = Of(routine); d.Isr.Add(us); Cpus[cpu].Isr.Add(us); if (!message) LineIsr.Add(us); Keep(end, us, d, cpu, true);
    }

    void Keep(long end, double us, Driver d, int cpu, bool isr)
    {
        if (Longest.Count == MostLong && us <= Longest[MostLong - 1].Us) return;
        if (Longest.Count == MostLong) Longest.RemoveAt(MostLong - 1);
        int i = Longest.Count; while (i > 0 && Longest[i - 1].Us < us) i--;
        Longest.Insert(i, new LongRoutine(end * 1000.0 / Stopwatch.Frequency - us / 1000, us, d.File, cpu, isr));
    }

    void Fault(long end, long start, uint thread)
    {
        if (!Within(end)) return;
        uint id = owner.TryGetValue(thread, out uint o) ? o : uint.MaxValue; if (!Programs.TryGetValue(id, out FaultedProgram? p)) Programs[id] = p = new FaultedProgram { Id = id, Name = id == uint.MaxValue ? "unknown" : $"process {id}" };
        double us = (end - start) / perUs; p.Faults++; p.Total += us; if (us > p.Longest) p.Longest = us;
    }

    // ---------- until a program answers ----------

    /// <summary>The stretch in which a CPU does nothing but DPCs and ISRs. A long one keeps the timers waiting.</summary>
    void Busy(int cpu, long start, long end)
    {
        ref (long From, long To) b = ref busy[cpu];
        if (start - b.To <= Gap * perUs) b = (Math.Min(b.From, start), Math.Max(b.To, end)); else b = (start, end);
    }

    /// <summary>
    /// The clock interrupts a CPU about every half millisecond, and the kernel then looks for timers that are over. Usually the last interrupt before the thread was woken is the one that
    /// did it. When a long DPC kept the CPU busy, the clock interrupted that several times. Then the first of them counts, because the last one would hide exactly the long delays.
    /// </summary>
    void Ready(long time, uint thread, byte flags, int cpu)
    {
        const byte InDpc = 1; if (thread != waiting || probe == null) return;
        ready = false; if ((flags & InDpc) == 0 || cpu >= clock.Length || ticks[cpu] == 0) return; // it was not the timer
        long due = probe.DueBefore(time), first = clock[cpu][(ticks[cpu] - 1) % Ticks]; if (due == 0 || first < due || first > time) return;
        if (busy[cpu].To >= first)
            for (int i = Math.Max(0, ticks[cpu] - Ticks); i < ticks[cpu]; i++) { long t = clock[cpu][i % Ticks]; if (t >= due && t >= busy[cpu].From) { first = t; break; } }
        interrupted = first; ready = true; if (Within(time)) ToDpc.Add((time - first) / perUs);
    }

    void Switch(long time, uint thread)
    {
        if (!ready || thread != waiting) return;
        ready = false; if (Within(time)) ToProgram.Add((time - interrupted) / perUs);
    }
}
