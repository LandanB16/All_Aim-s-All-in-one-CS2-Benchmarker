using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Puts windows where they belong, in real pixels.</summary>
static class Screens
{
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out ScreenArea area);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint with, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);

    /// <summary>Moves a window without giving it the focus.</summary>
    public static void Move(Window window, int x, int y) { const uint KeepSize = 1, KeepOrder = 4, NoFocus = 0x10; SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero, x, y, 0, 0, KeepSize | KeepOrder | NoFocus); }

    /// <summary>Puts a window above all others, without giving it the focus. One that is on top already can still be below CS2, which is on top too while it changes its mode.</summary>
    public static void Raise(IntPtr window) { const uint KeepSize = 1, KeepPlace = 2, NoFocus = 0x10; SetWindowPos(window, (IntPtr)(-1), 0, 0, 0, 0, KeepSize | KeepPlace | NoFocus); }
}

/// <summary>Latency and load above CS2. Every click goes through it to the game, and it never takes the focus. It is a window of its own beside the game, see <see cref="GameWindow"/>.</summary>
sealed class Overlay : Window
{
    readonly Dictionary<string, TextBlock> values = new(); internal string Shown => string.Join(", ", values.Select(v => $"{v.Key} {v.Value.Text}")); internal readonly TextBlock Note = new() { Foreground = Look.Brush("Ink"), FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxWidth = 210, Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };

    public Overlay(WatchChoice choice)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; IsHitTestVisible = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual; Title = "CS2 Benchmark overlay";
        var table = new Grid(); table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        foreach ((string name, string value) in new LiveReading(null, null, null, null).Lines().Where(v => choice.Shows(v.Name)))
        {
            int row = table.RowDefinitions.Count; table.RowDefinitions.Add(new RowDefinition()); var label = new TextBlock { Text = name, Foreground = Look.Brush("Muted"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2) }; var number = new TextBlock { Text = value, Foreground = Look.Brush("Ink"), FontSize = 14, FontFamily = (FontFamily)Application.Current.Resources["Mono"], TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, row); Grid.SetRow(number, row); Grid.SetColumn(number, 1); table.Children.Add(label); table.Children.Add(number); values[name] = number;
        }
        Color back = Look.Color("Card"); back.A = 0xD8; Content = new Border { Background = new SolidColorBrush(back), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8, 14, 8), Child = new StackPanel { Children = { table, Note } } };
        SourceInitialized += delegate { const int Extended = -20, Through = 0x20, Tool = 0x80, NoFocus = 0x08000000; IntPtr h = new WindowInteropHelper(this).Handle; Screens.SetWindowLong(h, Extended, Screens.GetWindowLong(h, Extended) | Through | Tool | NoFocus); };
    }

    public void Say(LiveReading r) { foreach ((string name, string value) in r.Lines()) if (values.TryGetValue(name, out TextBlock? t)) t.Text = value; }

    /// <summary>Its place and size in real pixels. Windows and WPF give it the scale of the monitor on which it is, so both can change after a move.</summary>
    internal ScreenArea Bounds { get { double x = VisualTreeHelper.GetDpi(this).DpiScaleX; Screens.GetWindowRect(Handle, out ScreenArea r); return r with { Right = r.Left + (int)(ActualWidth * x), Bottom = r.Top + (int)(ActualHeight * x) }; } }
    internal IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Does what the guide says.</summary>
    public void Follow(OverlayGuide guide)
    {
        if (Note.Text != guide.Note) { Note.Text = guide.Note; Note.Visibility = guide.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        if (guide.Shown) { ScreenArea now = Bounds; if ((now.Left, now.Top) != guide.At) Screens.Move(this, guide.At.X, guide.At.Y); if (Visibility != Visibility.Visible) Visibility = Visibility.Visible; if (guide.Raise) Screens.Raise(Handle); } else if (Visibility == Visibility.Visible) Visibility = Visibility.Hidden;
    }
}

/// <summary>
/// Keeps the overlay and the window beside the game at the window of CS2 while a demo is watched. It looks four times a second, which costs next to nothing, and only while the demo is
/// open. During a test there is none.
/// </summary>
sealed class GameFollower
{
    readonly string root; readonly DemoWatch game; readonly WatchWindow beside; readonly WatchChoice choice; readonly OverlayGuide guide = new(); readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(250) }; readonly ScreenArea expected; GameWindow? window; LiveStats? stats; bool plays, seen, ended;
    public Overlay? Above { get; private set; }

    public GameFollower(string root, DemoWatch game, WatchWindow beside, WatchChoice choice)
    {
        this.root = root; this.game = game; this.beside = beside; this.choice = choice; ScreenInfo screen = game.Screen; expected = screen.Whole; beside.PlaceBesideGame(screen); clock.Tick += delegate { Look(); }; clock.Start();
    }

    /// <summary>The demo plays, so there is something to measure. CS2 can have started behind this app, and only then it is brought to the front: another program that the user has opened meanwhile stays there.</summary>
    public void Arrived()
    {
        if (plays || ended) return; plays = true; if (choice.HasOverlay) { Overlay above = Above = new Overlay(choice) { Visibility = Visibility.Hidden }; new WindowInteropHelper(above).EnsureHandle(); stats = new LiveStats(root, reading => above.Dispatcher.BeginInvoke(new Action(() => { if (!ended) above.Say(reading); }))); }
        Look(); if (window is { InFront: false } && WindowTools.ForegroundProcess() == Process.GetCurrentProcess().Id) window.BringToFront();
    }

    void Look()
    {
        if (window is not { Exists: true }) window = GameWindow.Find(); IntPtr front = WindowTools.Foreground(), side = new WindowInteropHelper(beside).Handle, over = Above?.Handle ?? IntPtr.Zero; GameView? view = window?.Look(over);
        if (!plays) { if (view != null && !seen) { seen = true; if (view.Monitor != expected) beside.PlaceBesideGame(window!.Screen); } return; } // it still loads, and can be small meanwhile
        ScreenArea size = Above?.Bounds ?? default; guide.Look(view, front != IntPtr.Zero && (front == side || front == over), (size.Width, size.Height), game.Saved); Above?.Follow(guide); beside.Say(choice.HasOverlay ? guide.Note : "");
        if (window?.IsAbove(side) == true && beside.WindowState != WindowState.Minimized) Screens.Raise(side);
    }

    /// <summary>CS2 is closed. To end the measuring takes a moment.</summary>
    public async Task End() { ended = true; clock.Stop(); Above?.Close(); Above = null; if (stats != null) await Task.Run(stats.Dispose); }
}
