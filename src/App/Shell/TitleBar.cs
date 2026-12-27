using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Shell;

/// <summary>
/// What WPF cannot do itself: a dark frame around the window, an own button on the taskbar, and the menu with window layouts that Windows 11 shows over
/// the maximize button.
/// </summary>
static class TitleBar
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    public static void SetAppId(string id) => SetCurrentProcessExplicitAppUserModelID(id);

    /// <summary>Colors the frame as soon as the window has one. Windows 10 ignores what it does not know.</summary>
    public static void Paint(Window window) => window.SourceInitialized += delegate
    {
        const int Dark = 20, Border = 34, Caption = 35, Text = 36; IntPtr h = new WindowInteropHelper(window).Handle;
        void Set(int what, int value) => DwmSetWindowAttribute(h, what, ref value, 4);
        int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
        Set(Dark, 1); Set(Caption, Ref(Look.Color("Void"))); Set(Border, Ref(Look.Color("Edge"))); Set(Text, Ref(Look.Color("Ink")));
    };

    /// <summary>
    /// Windows 11 only shows its layouts when the window says that the mouse is over its maximize button. Then WPF does not get the mouse there any more,
    /// so this also shows the button as hovered and presses it.
    /// </summary>
    public static void OfferLayouts(Window window, Button maximize) => window.SourceInitialized += delegate
    {
        const int HitTest = 0x84, MouseLeave = 0x2A2, ButtonDown = 0xA1, ButtonUp = 0xA2, OnMaximize = 9;
        HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)!.AddHook((IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) =>
        {
            switch (message)
            {
                case HitTest when maximize.IsVisible:
                    long at = l.ToInt64(); Point p = maximize.PointFromScreen(new Point((short)(at & 0xFFFF), (short)(at >> 16 & 0xFFFF)));
                    bool over = p.X >= 0 && p.Y >= 0 && p.X < maximize.ActualWidth && p.Y < maximize.ActualHeight; maximize.Tag = over ? "Over" : null;
                    if (over) { handled = true; return (IntPtr)OnMaximize; }
                    break;
                case MouseLeave: maximize.Tag = null; break;
                case ButtonDown when w == (IntPtr)OnMaximize: handled = true; break; // otherwise Windows would draw its own old button
                case ButtonUp when w == (IntPtr)OnMaximize: handled = true; maximize.Tag = null; window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; break;
            }
            return IntPtr.Zero;
        });
    };
}
