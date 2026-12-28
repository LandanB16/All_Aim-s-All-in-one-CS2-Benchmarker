using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The graphs with a real mouse and keyboard, as somebody uses them. The window is on the screen for these.</summary>
public class MouseTests
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
    const uint LeftDown = 2, LeftUp = 4, WheelTurn = 0x800, KeyUp = 2; const byte Shift = 0xA0, Ctrl = 0xA2; // the left ones, because WPF does not know "one of the two"

    sealed class Hand
    {
        readonly TimeChart chart; public Hand(TimeChart chart) => this.chart = chart;
        public Point At; // in the graph
        public async Task Move(Point to) { At = to; Point p = chart.PointToScreen(to); SetCursorPos((int)Math.Round(p.X), (int)Math.Round(p.Y)); mouse_event(1, 0, 0, 0, IntPtr.Zero); await Task.Delay(45); }
        public async Task Glide(double dx, double dy, int steps = 8) { Point from = At; for (int i = 1; i <= steps; i++) await Move(new Point(from.X + dx * i / steps, from.Y + dy * i / steps)); }
        public async Task Down() { mouse_event(LeftDown, 0, 0, 0, IntPtr.Zero); await Task.Delay(45); }
        /// <summary>Shift is pressed right before the button, because Wine forgets a key of a program when the mouse moves.</summary>
        public async Task ShiftDown() { keybd_event(Shift, 0, 0, IntPtr.Zero); await Down(); }
        public async Task CtrlDown() { keybd_event(Ctrl, 0, 0, IntPtr.Zero); await Down(); }
        public async Task Up() { mouse_event(LeftUp, 0, 0, 0, IntPtr.Zero); await Task.Delay(60); }
        public async Task Click(Point at) { await Task.Delay(600); await Move(at); await Down(); await Up(); } // the wait keeps two clicks from being a double-click
        public async Task DoubleClick(Point at) { await Task.Delay(600); await Move(at); for (int i = 0; i < 2; i++) { mouse_event(LeftDown, 0, 0, 0, IntPtr.Zero); mouse_event(LeftUp, 0, 0, 0, IntPtr.Zero); await Task.Delay(180); } }
        public async Task Wheel(int clicks) { mouse_event(WheelTurn, 0, 0, clicks * 120, IntPtr.Zero); await Task.Delay(80); }
        public static async Task Key(Key key) { byte k = (byte)KeyInterop.VirtualKeyFromKey(key); keybd_event(k, 0, 0, IntPtr.Zero); keybd_event(k, 0, KeyUp, IntPtr.Zero); await Task.Delay(80); }
        /// <summary>What a screen reader is told, which is the same as the tooltip.</summary>
        public string Told => ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(chart).GetPattern(PatternInterface.Value)).Value;
    }

    static void WithMouse(Func<GraphsPage, TimeChart, Hand, Task> test)
    {
        using var tmp = new TempFolder(); Samples.Few(tmp.Path); new AppSettings { Graphs = new GraphSetup { Overview = false, PartNumbers = false } }.Save(tmp.Path); // the screen of the checks is 768 pixels high, and with them the lower half of the first graph is below it
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(tmp.Path, 1000, 720, false); w.Left = 0; w.Top = 0; w.ShowActivated = true; w.Topmost = true; w.Show(); w.Activate();
            try
            {
                w.NavGraphs.IsChecked = true; var g = (GraphsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; await g.Loading; await Task.Delay(400);
                var chart = (TimeChart)g.Panels.Panels.First(p => p.Setting.Kind == PanelKind.FrameTime).Graph; await test(g, chart, new Hand(chart));
            }
            finally { keybd_event(Shift, 0, KeyUp, IntPtr.Zero); keybd_event(Ctrl, 0, KeyUp, IntPtr.Zero); mouse_event(LeftUp, 0, 0, 0, IntPtr.Zero); SetCursorPos(1, 1); w.Close(); }
        });
    }

    static (ShownRun Run, int Index, double Second, double Ms) Longest(GraphState s) => s.Runs.Select(r => { int i = r.Data.LongestBetween(0.5, r.Data.Length - 0.5); return (r, i, r.Data.Seconds[i], r.Data.FrameMs[i]); }).OrderByDescending(p => p.Item4).First();

    [WindowsFact]
    public void The_values_at_a_peak_are_those_of_the_peak() => WithMouse(async (g, chart, hand) =>
    {
        (ShownRun run, int index, double second, double ms) = Longest(g.State); Assert.True(ms > g.State.StutterMs); await hand.Move(chart.PointOf(second, ms / 2)); Assert.Contains(Units.Ms(ms), hand.Told); Assert.Contains("average", hand.Told); // far away: the longest frame here, not any
        await hand.Move(chart.PointOf(second, ms)); Assert.Contains("Stutter at", hand.Told); Assert.Contains(Units.Ms(ms), hand.Told); await hand.Click(chart.PointOf(second, ms)); Assert.True(chart.ShowsRing); await Task.Delay(700); Assert.Equal(new PickedFrame(run, index), g.State.Picked); Assert.True(chart.ShowsRing); // the ring at once, the details when it is no double-click
    });

    [WindowsFact]
    public void Ctrl_and_drag_measures_a_part_and_moves_nothing() => WithMouse(async (g, chart, hand) =>
    {
        g.State.SetView(4, 6); await Task.Delay(100); await hand.Move(chart.PointOf(4.5, 1)); await hand.CtrlDown(); await hand.Glide(120, 0); await hand.Up(); keybd_event(Ctrl, 0, KeyUp, IntPtr.Zero); await Task.Delay(80);
        Assert.Equal((4, 6), (g.State.From, g.State.To)); Assert.NotNull(g.State.Selection); (double from, double to) = g.State.Selection!.Value; Assert.InRange(from, 4.45, 4.55); Assert.InRange(to, from + 0.1, 6); Assert.True(chart.ShowsMeasured);
        await Task.Delay(700); Assert.Null(g.State.Picked); /* it was no click */ await Hand.Key(Key.Escape); Assert.Null(g.State.Selection); Assert.False(chart.ShowsMeasured);
    });

    [WindowsFact]
    public void A_double_click_shows_everything_and_nothing_else() => WithMouse(async (g, chart, hand) =>
    {
        foreach (double at in new[] { 3, 3.95 }) { g.State.SetView(2, 4); await Task.Delay(100); await hand.DoubleClick(chart.PointOf(at, 1)); Assert.True(g.State.ShowsAll); Assert.False(chart.ShowsRing); await Task.Delay(700); Assert.Null(g.State.Picked); } // also where the details would have pushed the graph away
        g.State.SetView(2, 4); await Task.Delay(100); await hand.Click(chart.PointOf(3.95, 1)); await Task.Delay(700); Assert.NotNull(g.State.Picked); Assert.Equal((2, 4), (g.State.From, g.State.To)); // one click still opens them
    });

    [WindowsFact]
    public void A_limit_stays_under_the_mouse() => WithMouse(async (g, chart, hand) =>
    {
        double before = g.State.StutterMs, second = g.State.Length * 0.52; await hand.Move(chart.PointOf(second, before)); await hand.Down(); await hand.Glide(0, 40); double there = g.State.StutterMs; Assert.True(there < before, $"{before} to {there}");
        for (int i = 0; i < 12; i++) await hand.Glide(i % 2 == 0 ? 3 : -3, 0, 1); Assert.Equal(there, g.State.StutterMs); await hand.Up(); Assert.Equal(there, g.State.StutterMs); Assert.Null(g.State.Picked);
    });

    [WindowsFact]
    public void A_stutter_just_above_the_limit_can_be_clicked() => WithMouse(async (g, chart, hand) =>
    {
        (ShownRun run, int index, double second, double ms) = Longest(g.State); g.State.SetLimits(Math.Round(ms - 0.1, 1), null, true); await Task.Delay(100); double limit = g.State.StutterMs; await hand.Click(chart.PointOf(second, ms)); await Task.Delay(700); Assert.Equal(new PickedFrame(run, index), g.State.Picked); Assert.Equal(limit, g.State.StutterMs);
    });

    [WindowsFact]
    public void Drag_moves_shift_and_drag_zooms_and_the_wheel_does_both() => WithMouse(async (g, chart, hand) =>
    {
        double wide; g.State.SetView(4, 6); await Task.Delay(100); await hand.Move(chart.PointOf(5, 0.5)); await hand.Down(); await hand.Glide(-60, 0); await hand.Up(); Assert.True(g.State.From > 4.05); Assert.Equal(2, g.State.To - g.State.From, 6); Assert.Null(g.State.Picked);
        await hand.Move(chart.PointOf(5, 0.5)); await hand.ShiftDown(); await hand.Glide(0, 50); await hand.Up(); Assert.Equal(2, g.State.To - g.State.From, 6); // straight down is no part of the time
        await hand.Move(chart.PointOf(4.8, 0.5)); await hand.ShiftDown(); await hand.Glide(120, 0); await hand.Up(); keybd_event(Shift, 0, KeyUp, IntPtr.Zero); wide = g.State.To - g.State.From; Assert.InRange(g.State.From, 4.7, 4.9); Assert.True(wide < 1.5);
        await hand.Wheel(1); Assert.True(g.State.To - g.State.From < wide); g.State.ShowAll(); await Task.Delay(100); double top = g.Scroll.VerticalOffset; await Task.Delay(400); await hand.Wheel(-2); Assert.True(g.Scroll.VerticalOffset > top); // nothing more to see, so the page moves
        g.Scroll.ScrollToTop(); g.State.SetView(1, g.State.Length); await Task.Delay(400); await hand.Move(chart.PointOf(20, 0.5)); await hand.Wheel(-1); Assert.True(g.State.ShowsAll); await hand.Wheel(-1); Assert.Equal(0, g.Scroll.VerticalOffset); // but not while the same turn still zooms out
    });

    [WindowsFact]
    public void Keys_read_the_graph_and_close_the_menus() => WithMouse(async (g, chart, hand) =>
    {
        await hand.Move(new Point(10, -60)); await Task.Delay(200); g.State.Point(null); chart.Focus(); await Task.Delay(100); await Hand.Key(Key.Right); string first = hand.Told; Assert.Contains(g.State.Runs[0].Name, first); await Hand.Key(Key.Right); Assert.NotEqual(first, hand.Told); await Hand.Key(Key.PageDown); Assert.NotNull(g.State.Picked);
        double at = g.State.Picked!.Run.Data.Seconds[g.State.Picked.Index]; Assert.Equal(at, g.State.Cursor); await Hand.Key(Key.Left); Assert.InRange(g.State.Cursor!.Value, g.State.From, at); await Hand.Key(Key.OemPlus); Assert.InRange(at, g.State.From, g.State.To); // the keys go on from the stutter
        g.State.Pick(null); g.State.ShowAll(); await hand.Click(chart.PointOf(30, 0.5)); await hand.Move(new Point(10, -60)); await Task.Delay(700); Assert.Null(g.State.Cursor); g.State.Pick(null); // a graph that was clicked does not keep its tooltip
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(chart); Assert.Contains("Frame time", peer.GetName()); Assert.Contains("stutters over", peer.GetHelpText());
        g.Customize.Focus(); g.Customize.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(300); Popup? open = OpenPopup(); Assert.NotNull(open); await Hand.Key(Key.Escape); await Task.Delay(150); Assert.False(open!.IsOpen); Assert.True(g.Customize.IsKeyboardFocused);
    });

    static Popup? OpenPopup() => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => (s.RootVisual as FrameworkElement)?.Parent as Popup).FirstOrDefault(p => p?.IsOpen == true);
}
