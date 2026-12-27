using System;
using System.Diagnostics;
using System.Threading;
using static Cs2Benchmark.Latency.Native;

namespace Cs2Benchmark.Latency;

/// <summary>
/// A thread that sleeps on a precise timer again and again, with the priority that Windows gives to programs for sound. Below it, the threads of a game would keep it waiting. The trace says when the kernel routine that wakes it began and when the thread ran, so no driver is
/// needed to know how long a program waits.
/// </summary>
sealed class Probe : IDisposable
{
    const uint HighResolution = 2, AllAccess = 0x1F0003; const int PauseMs = 2, Kept = 8192; // so many are kept, because the trace is read up to a few seconds later
    readonly Thread thread; readonly ManualResetEventSlim known = new(); readonly long[] set = new long[Kept]; volatile int count; volatile bool stop; uint id;

    public Probe() { thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "probe" }; thread.Start(); known.Wait(5000); }

    public uint ThreadId => id;

    /// <summary>When the timer that was running at this moment was meant to end. 0 when it is not known.</summary>
    public long DueBefore(long time)
    {
        int n = count; for (int i = n - 1; i >= 0 && i > n - Kept; i--) if (set[i % Kept] is long at && at <= time) return at + PauseMs * Stopwatch.Frequency / 1000;
        return 0;
    }

    void Run()
    {
        const int Critical = 2; Thread.BeginThreadAffinity(); id = GetCurrentThreadId(); uint task = 0; IntPtr sound = AvSetMmThreadCharacteristicsW("Pro Audio", ref task); if (sound != IntPtr.Zero) AvSetMmThreadPriority(sound, Critical); known.Set();
        IntPtr timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, HighResolution, AllAccess); if (timer == IntPtr.Zero) return;
        try { while (!stop) { long due = -10000 * PauseMs; /* in steps of 100 ns */ set[count % Kept] = Stopwatch.GetTimestamp(); count++; if (!SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) return; WaitForSingleObject(timer, 1000); } }
        finally { CloseHandle(timer); if (sound != IntPtr.Zero) AvRevertMmThreadCharacteristics(sound); }
    }

    public void Dispose() { stop = true; thread.Join(2000); known.Dispose(); }
}
