using System;
using System.Diagnostics;
using System.Runtime;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Makes this program as small as possible while a test runs. Windows then lets it work on the efficient cores at a low clock, ignores
/// wishes for a precise timer, and gives the memory it does not touch to the game.
/// </summary>
public static class Efficiency
{
    const int PowerThrottlingInformation = 4; const uint ExecutionSpeed = 1, IgnoreTimerResolution = 4;

    /// <summary>Returns whether Windows accepted it. Before Windows 10 1709 there is no efficiency mode, and the test runs all the same.</summary>
    public static bool Quiet(bool on)
    {
        using Process self = Process.GetCurrentProcess();
        self.PriorityClass = on ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
        bool accepted = Throttle(self, on, ExecutionSpeed | IgnoreTimerResolution) || Throttle(self, on, ExecutionSpeed); // the second part needs Windows 11
        if (on) GiveMemoryBack(self);
        return accepted;
    }

    static bool Throttle(Process self, bool on, uint what)
    {
        var state = new PowerThrottling { Version = 1, ControlMask = on ? what : 0, StateMask = on ? what : 0 }; // with an empty mask Windows decides itself again
        return SetProcessInformation(self.Handle, PowerThrottlingInformation, ref state, 12);
    }

    static void GiveMemoryBack(Process self)
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        EmptyWorkingSet(self.Handle);
    }
}
