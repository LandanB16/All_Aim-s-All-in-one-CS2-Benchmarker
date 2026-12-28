using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cs2Benchmark.App.Shell;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Runs WPF for the tests: one thread with one application, because there can only be one in a process.</summary>
static class WindowHost
{
    static readonly Lazy<Dispatcher> Thread1 = new(() =>
    {
        Dispatcher? d = null; Thread? t = null; using var ready = new ManualResetEvent(false);
        // Without this the thread still waits for messages when the tests are over. .NET then tries for 10 seconds to abort it, and sometimes never comes back
        AppDomain.CurrentDomain.DomainUnload += delegate { d?.InvokeShutdown(); t?.Join(10000); };
        t = new Thread(() =>
        {
            App.FrameRate.Apply(); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; App.App.LoadLook(app, true);
            d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d)); ready.Set(); Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); return d!;
    });

    public static void Run(Action test) => Thread1.Value.Invoke(test);
    public static void Run(Func<Task> test) => Thread1.Value.InvokeAsync(test).Task.Unwrap().GetAwaiter().GetResult();

    /// <summary>The window of the app with results from a folder. It is shown outside of the screen.</summary>
    public static MainWindow Open(string root, double width = 1320, double height = 880, bool show = true, Engine.PandaScore? pandaScore = null, Engine.Faceit? faceit = null)
    {
        var w = new MainWindow(new AppModel(root, pandaScore: pandaScore, faceit: faceit)) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false }; if (show) w.Show(); return w;
    }

    /// <summary>
    /// Closes a window and waits until it is really closed. A window that is still busy with its start closes later, and saves its settings then. That would replace what a
    /// test has written for the next window.
    /// </summary>
    public static Task Shut(Window w) { var closed = new TaskCompletionSource<bool>(); w.Closed += delegate { closed.TrySetResult(true); }; w.Close(); return closed.Task; }

    /// <summary>
    /// Every column has the room it asks for, no table is wider than its place, so nothing has to be scrolled sideways, and the columns fill it. The columns
    /// find their widths after a window was drawn, which takes a while on a busy computer.
    /// </summary>
    public static async Task TablesFit(DependencyObject of)
    {
        for (var since = Stopwatch.StartNew(); ; await Task.Delay(50)) try { AssertTablesFit(of); return; } catch (Xunit.Sdk.XunitException) when (since.Elapsed.TotalSeconds < 5) { }
    }

    static void AssertTablesFit(DependencyObject of)
    {
        DataGrid[] all = Tables(of).ToArray(); Assert.NotEmpty(all);
        foreach (DataGrid t in all)
        {
            DataGridColumn[] seen = t.Columns.Where(c => c.Visibility == Visibility.Visible).ToArray(); Assert.All(seen, c => Assert.True(c.ActualWidth >= c.MinWidth, $"{c.Header} is too narrow: {c.ActualWidth} of {c.MinWidth}")); Assert.InRange(seen.Sum(c => c.ActualWidth), seen.Any(c => c.Width.IsStar) ? t.ActualWidth - 24 : 1, t.ActualWidth); // the rest of the place is used too
        }
    }

    static IEnumerable<DataGrid> Tables(DependencyObject of)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++) { DependencyObject c = VisualTreeHelper.GetChild(of, i); if (c is DataGrid { IsVisible: true } t) yield return t; else foreach (DataGrid below in Tables(c)) yield return below; }
    }

    public static void Picture(FrameworkElement part, string file, double scale = 1)
    {
        part.UpdateLayout(); var b = new RenderTargetBitmap((int)(part.ActualWidth * scale), (int)(part.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(part);
        Save(b, file);
    }

    public static void Save(BitmapSource picture, string file)
    {
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture)); Directory.CreateDirectory(Path.GetDirectoryName(file)!); using FileStream s = File.Create(file); png.Save(s);
    }
}
