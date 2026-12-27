using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Cs2Benchmark.App.Shell;

/// <summary>Lets the button in the taskbar light up until the user comes back to the window.</summary>
static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size; public IntPtr Window; public int What, Times, Pause; }
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref Info info);
    const int CaptionAndButton = 3, UntilInFront = 12;

    public static void Call(Window window)
    {
        if (window.IsActive || new WindowInteropHelper(window).Handle is var h && h == IntPtr.Zero) return;
        var i = new Info { Size = Marshal.SizeOf(typeof(Info)), Window = h, What = CaptionAndButton | UntilInFront, Times = 3 }; FlashWindowEx(ref i);
    }
}
