using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace Cs2Benchmark.App.Shell;

/// <summary>
/// Files that are dropped on the window. The app runs as administrator, and Windows does not let Explorer drop anything on such a window in the usual way. The older message for dropped
/// files can be allowed, and it only arrives when WPF has not asked for the usual way.
/// </summary>
static class FileDrop
{
    internal const int Dropped = 0x233; const int Data = 0x4A, GlobalData = 0x49, Allow = 1;

    [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr window, bool accept);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int DragQueryFile(IntPtr drop, uint index, StringBuilder? name, int size);
    [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
    [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr status);
    [DllImport("ole32.dll")] static extern int RevokeDragDrop(IntPtr window);

    public static void Connect(Window window, Action<IReadOnlyList<string>> take)
    {
        window.SourceInitialized += delegate
        {
            IntPtr handle = new WindowInteropHelper(window).Handle; RevokeDragDrop(handle); foreach (int message in new[] { Dropped, Data, GlobalData }) ChangeWindowMessageFilterEx(handle, (uint)message, Allow, IntPtr.Zero); DragAcceptFiles(handle, true);
            HwndSource.FromHwnd(handle)!.AddHook((IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) => { if (message != Dropped) return IntPtr.Zero; handled = true; List<string> files = Names(w); window.Dispatcher.BeginInvoke(new Action(() => take(files))); return IntPtr.Zero; }); // Explorer waits until this message was answered
        };
    }

    static List<string> Names(IntPtr drop)
    {
        var all = new List<string>(); try { int count = DragQueryFile(drop, uint.MaxValue, null, 0); for (uint i = 0; i < count; i++) { var name = new StringBuilder(DragQueryFile(drop, i, null, 0) + 1); DragQueryFile(drop, i, name, name.Capacity); all.Add(name.ToString()); } } finally { DragFinish(drop); }
        return all;
    }
}
