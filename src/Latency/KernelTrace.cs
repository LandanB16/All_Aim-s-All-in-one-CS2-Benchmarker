using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using static Cs2Benchmark.Latency.Native;

namespace Cs2Benchmark.Latency;

/// <summary>
/// A tracing session of our own for the events of the Windows kernel. Windows allows several of them at once, so it disturbs no other tool. A session goes on when its program is
/// ended by force, so an old one with the same name is stopped first.
/// </summary>
sealed unsafe class KernelTrace : IDisposable
{
    readonly string name; readonly EventCallback callback; readonly Thread reader; readonly ulong session, trace; readonly IntPtr namePointer; int stopped;

    /// <summary>Events that Windows had to drop because they came too fast. Known after <see cref="Stop"/>.</summary>
    public uint Lost { get; private set; }
    /// <summary>What went wrong while the events were read.</summary>
    public Exception? Error { get; private set; }

    /// <param name="onEvent">Called on a thread of its own, in the order of time.</param>
    public KernelTrace(string name, uint flags, EventCallback onEvent)
    {
        this.name = name; StopOld(name);
        callback = r => { if (Error != null) return; try { onEvent(r); } catch (Exception e) { Error = e; } }; // an exception must not go through Windows
        Properties* p = NewProperties(name, flags);
        try
        {
            int code = StartTrace(out session, name, p);
            if (code == NoPrivilege) throw new UnauthorizedAccessException("Tracing needs administrator rights");
            if (code != 0) throw new Win32Exception(code, $"The trace could not be started: {new Win32Exception(code).Message}");
        }
        finally { Marshal.FreeHGlobal((IntPtr)p); }
        uint* groups = stackalloc uint[FlagGroups]; // without the clock only the delays are unknown, so an error is no reason to stop
        if (TraceQueryInformation(session, EnableFlagsInformation, groups, 4 * FlagGroups, out _) == 0) { groups[ClockGroup] |= ClockInterrupts; TraceSetInformation(session, EnableFlagsInformation, groups, 4 * FlagGroups); }
        namePointer = Marshal.StringToHGlobalUni(name);
        var file = new LogFile { LoggerName = namePointer, Mode = RealTime | EventRecordMode | RawTimestamp, EventCallback = Marshal.GetFunctionPointerForDelegate(callback) };
        trace = OpenTrace(ref file);
        if (trace == InvalidTrace) { int code = Marshal.GetLastWin32Error(); StopOld(name); Marshal.FreeHGlobal(namePointer); throw new Win32Exception(code, $"The trace could not be read: {new Win32Exception(code).Message}"); }
        reader = new Thread(() => { ulong t = trace; int code = ProcessTrace(&t, 1, IntPtr.Zero, IntPtr.Zero); if (code != 0) Error ??= new Win32Exception(code); }) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "trace" };
        reader.Start();
    }

    static Properties* NewProperties(string name, uint flags)
    {
        int size = sizeof(Properties) + 2 * (name.Length + 1) + 2048; var p = (Properties*)Marshal.AllocHGlobal(size); for (int i = 0; i < size; i++) ((byte*)p)[i] = 0;
        p->Size = (uint)size; p->Guid = Guid.NewGuid(); p->Clock = QueryPerformanceClock; p->Flags = TracedGuid; p->LogFileMode = RealTime | SystemLogger; p->EnableFlags = flags;
        p->BufferSize = 256; p->MinimumBuffers = 64; p->MaximumBuffers = 512; p->FlushTimer = 1; p->LoggerNameOffset = (uint)sizeof(Properties); // sizes in KB, up to 128 MB for bursts
        return p;
    }

    /// <summary>Ends a session with this name. Returns false when there is none.</summary>
    public static bool StopOld(string name)
    {
        Properties* p = NewProperties(name, 0); int code; try { code = ControlTrace(0, name, p, ControlStop); } finally { Marshal.FreeHGlobal((IntPtr)p); }
        if (code is 0 or MoreData) return true; if (code == NotFound) return false;
        if (code == NoPrivilege) throw new UnauthorizedAccessException("Ending a trace needs administrator rights");
        throw new Win32Exception(code, $"The old trace could not be ended: {new Win32Exception(code).Message}");
    }

    /// <summary>Ends the session and waits until every event was read.</summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref stopped, 1) != 0) return;
        Properties* p = NewProperties(name, 0);
        try
        {
            int code = ControlTrace(session, null, p, ControlStop); if (code is 0 or MoreData) Lost = p->EventsLost + p->RealTimeBuffersLost;
            else Error ??= new InvalidOperationException(code == NotFound ? "another program ended the trace before its time" : new Win32Exception(code).Message); // then a part of the time is missing, and the numbers would look good
        }
        finally { Marshal.FreeHGlobal((IntPtr)p); }
        if (!reader.Join(30000)) Error ??= new TimeoutException("Windows did not deliver the end of the trace");
        CloseTrace(trace); Marshal.FreeHGlobal(namePointer);
    }

    public void Dispose() { Stop(); GC.KeepAlive(callback); }
}
