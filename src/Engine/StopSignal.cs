using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Cs2Benchmark.Engine;

/// <summary>The user stopped the test. Every cleanup step still runs.</summary>
public sealed class StoppedException : Exception
{
    public StoppedException(bool byInput) : base(byInput ? "Input was detected" : "You stopped the test") { }
}

/// <summary>
/// Lets the window stop the engine, which is another process. It is an event of Windows: waiting for it costs nothing, and it is noticed at
/// once. There are two of them, because after input CS2 is ended without asking it first.
/// </summary>
public sealed class StopSignal : IDisposable
{
    readonly EventWaitHandle stop, input; readonly Process? owner; readonly WaitHandle[] all;

    /// <param name="name">The same in both processes.</param>
    /// <param name="owner">The window. When it is gone, nobody watches the mouse and keyboard any more, so that stops the test too.</param>
    public StopSignal(string name, Process? owner = null)
    {
        stop = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + name + "-stop");
        input = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + name + "-input");
        this.owner = owner; all = owner == null ? new WaitHandle[] { stop } : new WaitHandle[] { stop, new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(owner.Handle, false) } };
    }

    public void Stop(bool byInput) { if (byInput) input.Set(); stop.Set(); }

    public bool IsStopped => WaitHandle.WaitAny(all, 0) != WaitHandle.WaitTimeout;
    public bool ByInput => stop.WaitOne(0) && input.WaitOne(0);

    public void Check() => Wait(0);

    /// <summary>Waits, and ends early with an error when the test is stopped.</summary>
    public void Wait(int milliseconds) { if (WaitHandle.WaitAny(all, milliseconds) != WaitHandle.WaitTimeout) throw new StoppedException(ByInput); }

    public void Dispose() { foreach (WaitHandle h in all) h.Dispose(); input.Dispose(); owner?.Dispose(); }
}

/// <summary>
/// Shows all processes that a test runs, or that somebody puts settings back. Only one of them can happen at a time: otherwise a window that was opened
/// again would put settings back in the middle of a test. Windows takes the mark away when its process ends, whatever happened.
/// </summary>
public sealed class TestMark : IDisposable
{
    readonly Mutex mutex;
    TestMark(Mutex mutex) => this.mutex = mutex;

    /// <summary>Waits until no test runs and takes the mark, or returns null after this time. It has to be given back by the same thread.</summary>
    public static TestMark? Take(double seconds)
    {
        var mutex = new Mutex(false, @"Local\CS2BenchmarkTest");
        bool mine; try { mine = mutex.WaitOne(TimeSpan.FromSeconds(seconds)); } catch (AbandonedMutexException) { mine = true; } // the last test was ended from outside
        if (mine) return new TestMark(mutex);
        mutex.Dispose(); return null;
    }

    public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
}
