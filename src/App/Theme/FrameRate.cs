using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Animation;

namespace Cs2Benchmark.App;

/// <summary>
/// Every animation, except for the slow sky, asks for 1.25 times the refresh rate of the fastest monitor. WPF draws at most once per refresh, and
/// asking for more makes sure that no refresh goes without a new picture.
/// </summary>
static class FrameRate
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor
    {
        public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int State; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Explicit, Size = 220)] struct Mode { [FieldOffset(68)] public short Size; [FieldOffset(184)] public int Hertz; } // the two parts of DEVMODEW that are needed
    [DllImport("user32.dll")] static extern bool EnumDisplayDevicesW([MarshalAs(UnmanagedType.LPWStr)] string? name, int index, ref Monitor monitor, int flags);
    [DllImport("user32.dll")] static extern bool EnumDisplaySettingsW([MarshalAs(UnmanagedType.LPWStr)] string? name, int index, ref Mode mode);

    /// <summary>The refresh rate of the fastest monitor. 0 if Windows does not say.</summary>
    public static int RefreshRate()
    {
        int best = 0; Monitor m = new Monitor(); m.Size = Marshal.SizeOf(typeof(Monitor)); Mode now = new Mode(); now.Size = 220;
        for (int i = 0; EnumDisplayDevicesW(null, i, ref m, 0); i++) if (EnumDisplaySettingsW(m.Name, -1, ref now)) best = Math.Max(best, now.Hertz); // -1 is the current mode, and a monitor that is off has none
        return best;
    }
    public static int For(int refreshRate) { return (int)Math.Ceiling((refreshRate > 1 ? refreshRate : 60) * 1.25); } // 0 and 1 stand for an unknown rate
    /// <summary>Can only be done once, and before the first animation is made.</summary>
    public static void Apply() { Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(For(RefreshRate()))); }
}
