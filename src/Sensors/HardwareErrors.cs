using System;
using System.Diagnostics.Eventing.Reader;
using System.Threading;

namespace Cs2Benchmark.Sensors;

/// <summary>Counts the hardware errors that Windows writes into its log (WHEA) from now on. An unstable overclock often shows up there before anything crashes.</summary>
sealed class HardwareErrors : IDisposable
{
    readonly EventLogWatcher? watcher; int count;
    public double Count => watcher == null ? double.NaN : count;

    public HardwareErrors()
    {
        try { watcher = new EventLogWatcher(new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger']]]")); watcher.EventRecordWritten += (_, e) => { if (e.EventRecord != null) { Interlocked.Increment(ref count); e.EventRecord.Dispose(); } }; watcher.Enabled = true; }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { watcher?.Dispose(); watcher = null; } // the log is switched off
    }

    public void Dispose() => watcher?.Dispose();
}
