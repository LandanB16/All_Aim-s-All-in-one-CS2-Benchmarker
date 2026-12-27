using System;
using System.Threading;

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
    readonly EventWaitHandle stop, input;

    public StopSignal(string name)
    {
        stop = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + name + "-stop");
        input = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + name + "-input");
    }

    public void Stop(bool byInput) { if (byInput) input.Set(); stop.Set(); }

    public bool IsStopped => stop.WaitOne(0);
    public bool ByInput => IsStopped && input.WaitOne(0);

    public void Check() { if (IsStopped) throw new StoppedException(ByInput); }

    /// <summary>Waits, and ends early with an error when the test is stopped.</summary>
    public void Wait(int milliseconds) { if (stop.WaitOne(milliseconds)) throw new StoppedException(ByInput); }

    public void Dispose() { stop.Dispose(); input.Dispose(); }
}
