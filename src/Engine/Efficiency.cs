using System;
using System.Diagnostics;
using System.Runtime;
using System.Threading;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Makes this program as small as possible while a test runs. Windows then lets the thread work on the efficient cores at a low clock, and gives the
/// memory this program does not touch to the game.
/// This is only done for the thread and never for the whole process: Windows passes the priority of a process on to every program it starts, and CS2
/// is one of them in the demo test.
/// </summary>
public static class Efficiency
{
    const int ThreadPowerThrottling = 3; const uint ExecutionSpeed = 1;

    /// <summary>Call it on the thread that should be quiet. Returns whether Windows accepted it. Before Windows 10 1709 there is no efficiency mode, and the test runs all the same.</summary>
    public static bool Quiet(bool on)
    {
        Thread.CurrentThread.Priority = on ? ThreadPriority.BelowNormal : ThreadPriority.Normal;
        var state = new PowerThrottling { Version = 1, ControlMask = on ? ExecutionSpeed : 0, StateMask = on ? ExecutionSpeed : 0 }; // with an empty mask Windows decides itself again
        bool accepted = SetThreadInformation(GetCurrentThread(), ThreadPowerThrottling, ref state, 12);
        if (on) GiveMemoryBack();
        return accepted;
    }

    static void GiveMemoryBack()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using Process self = Process.GetCurrentProcess();
        EmptyWorkingSet(self.Handle);
    }
}
