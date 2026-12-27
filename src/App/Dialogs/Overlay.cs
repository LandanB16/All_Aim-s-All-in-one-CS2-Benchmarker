using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>The screens of the PC, in real pixels.</summary>
static class Screens
{
    [StructLayout(LayoutKind.Sequential)] public struct Area { public int Left, Top, Right, Bottom; public int Width => Right - Left; public int Height => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] struct About { public int Size; public Area Whole, Work; public uint Flags; }
    delegate bool Found(IntPtr screen, IntPtr dc, IntPtr area, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, Found found, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr screen, ref About about);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint with, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);

    /// <summary>The main one comes first. That is where CS2 opens.</summary>
    public static List<(Area Whole, Area Work)> All()
    {
        var all = new List<(Area Whole, Area Work, bool Main)>(); Found found = (screen, _, _, _) => { var a = new About { Size = Marshal.SizeOf<About>() }; if (GetMonitorInfo(screen, ref a)) all.Add((a.Whole, a.Work, (a.Flags & 1) != 0)); return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, found, IntPtr.Zero); GC.KeepAlive(found); return all.OrderByDescending(a => a.Main).Select(a => (a.Whole, a.Work)).ToList();
    }

    /// <summary>Moves a window without giving it the focus.</summary>
    public static void Move(Window window, int x, int y) { const uint KeepSize = 1, KeepOrder = 4, NoFocus = 0x10; SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero, x, y, 0, 0, KeepSize | KeepOrder | NoFocus); }
}

/// <summary>Latency and load above CS2. Every click goes through it to the game, and it never takes the focus.</summary>
sealed class Overlay : Window
{
    readonly Dictionary<string, TextBlock> values = new(); internal string Shown => string.Join(", ", values.Select(v => $"{v.Key} {v.Value.Text}"));

    public Overlay(WatchChoice choice)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; IsHitTestVisible = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual; Title = "CS2 Benchmark overlay";
        var table = new Grid(); table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        foreach ((string name, string value) in new LiveReading(null, null, null, null).Lines().Where(v => choice.Shows(v.Name)))
        {
            int row = table.RowDefinitions.Count; table.RowDefinitions.Add(new RowDefinition()); var label = new TextBlock { Text = name, Foreground = Look.Brush("Muted"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2) }; var number = new TextBlock { Text = value, Foreground = Look.Brush("Ink"), FontSize = 14, FontFamily = (FontFamily)Application.Current.Resources["Mono"], TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, row); Grid.SetRow(number, row); Grid.SetColumn(number, 1); table.Children.Add(label); table.Children.Add(number); values[name] = number;
        }
        Color back = Look.Color("Card"); back.A = 0xD8; Content = new Border { Background = new SolidColorBrush(back), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8, 14, 8), Child = table };
        SourceInitialized += delegate { const int Extended = -20, Through = 0x20, Tool = 0x80, NoFocus = 0x08000000; IntPtr h = new WindowInteropHelper(this).Handle; Screens.SetWindowLong(h, Extended, Screens.GetWindowLong(h, Extended) | Through | Tool | NoFocus); };
    }

    public void Say(LiveReading r) { foreach ((string name, string value) in r.Lines()) if (values.TryGetValue(name, out TextBlock? t)) t.Text = value; }

    /// <summary>At the left edge, below the radar and above the health.</summary>
    public void Place(Screens.Area screen) => Screens.Move(this, screen.Left + screen.Width / 80, screen.Top + screen.Height * 45 / 100);
}
