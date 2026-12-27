using System;
using System.Runtime.InteropServices;

namespace Cs2Benchmark.Latency;

/// <summary>The event tracing of Windows, as evntrace.h and evntcons.h describe it.</summary>
static unsafe class Native
{
    public const uint RealTime = 0x100, SystemLogger = 0x02000000, EventRecordMode = 0x10000000, RawTimestamp = 0x1000, TracedGuid = 0x20000, QueryPerformanceClock = 1;
    public const uint Processes = 1, Threads = 2, Images = 4, Switches = 0x10, Dpcs = 0x20, Interrupts = 0x40, Readied = 0x800, HardFaults = 0x2000;
    public const uint ControlStop = 1, ControlQuery = 0;
    public const int NotFound = 4201, NoPrivilege = 5, MoreData = 234;
    /// <summary>More kinds of events than fit into the old flags. The interrupts of the clock are what xperf calls CLOCKINT.</summary>
    public const int EnableFlagsInformation = 4, FlagGroups = 8, ClockGroup = 2; public const uint ClockInterrupts = 0x40000;
    public const ulong InvalidTrace = ulong.MaxValue;

    [StructLayout(LayoutKind.Sequential)]
    public struct Properties
    {
        public uint Size, ProviderId; public ulong Historical; public long TimeStamp; public Guid Guid; public uint Clock, Flags;
        public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags; public int AgeLimit;
        public uint Buffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost; public IntPtr LoggerThread; public uint LogFileNameOffset, LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventRecord
    {
        public ushort Size, HeaderType, Flags, Property; public uint ThreadId, ProcessId; public long Time; public Guid Provider;
        public ushort Id; public byte Version, Channel, Level, Opcode; public ushort Task; public ulong Keyword, Times; public Guid Activity;
        public ushort CpuOrMore; public ushort LoggerId, ExtendedCount, DataLength; public IntPtr Extended; public byte* Data; public IntPtr Context;
        /// <summary>Newer versions of Windows use both bytes for the number of the CPU and say so with a flag. Older ones have something else in the second byte.</summary>
        public readonly int Cpu => (Flags & 0x200) != 0 ? CpuOrMore : CpuOrMore & 0xFF;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LogFile
    {
        public IntPtr LogFileName, LoggerName; public long CurrentTime; public uint BuffersRead, Mode; fixed byte currentEvent[88]; fixed byte header[280];
        public IntPtr BufferCallback; public uint BufferSize, Filled, EventsLost; public IntPtr EventCallback; public uint IsKernelTrace; public IntPtr Context;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void EventCallback(EventRecord* record);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW")] public static extern int StartTrace(out ulong handle, string name, Properties* properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW")] public static extern int ControlTrace(ulong handle, string? name, Properties* properties, uint code);
    [DllImport("advapi32.dll")] public static extern int TraceQueryInformation(ulong handle, int what, uint* value, uint size, out uint needed);
    [DllImport("advapi32.dll")] public static extern int TraceSetInformation(ulong handle, int what, uint* value, uint size);
    [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)] public static extern ulong OpenTrace(ref LogFile file);
    [DllImport("advapi32.dll")] public static extern int ProcessTrace(ulong* handles, uint count, IntPtr start, IntPtr end);
    [DllImport("advapi32.dll")] public static extern int CloseTrace(ulong handle);

    /// <summary>.NET Framework only counts the CPUs of one group, which has 64 at most.</summary>
    public static int CpuCount => (int)GetActiveProcessorCount(0xFFFF);
    [DllImport("kernel32.dll")] static extern uint GetActiveProcessorCount(ushort group);
    public delegate bool ConsoleHandler(uint what);
    [DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(ConsoleHandler handler, bool add);
    [DllImport("avrt.dll", CharSet = CharSet.Unicode)] public static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref uint index);
    [DllImport("avrt.dll")] public static extern bool AvSetMmThreadPriority(IntPtr handle, int priority);
    [DllImport("avrt.dll")] public static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr CreateWaitableTimerExW(IntPtr security, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr routine, IntPtr argument, bool resume);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)] public struct Memory { public uint Size, Load; public ulong Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref Memory memory);
}
