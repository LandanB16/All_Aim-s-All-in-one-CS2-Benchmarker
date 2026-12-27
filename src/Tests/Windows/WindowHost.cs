using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
        Dispatcher? d = null; using var ready = new ManualResetEvent(false);
        var t = new Thread(() =>
        {
            App.FrameRate.Apply(); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; App.App.LoadLook(app, true);
            d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d)); ready.Set(); Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); return d!;
    });

    public static void Run(Action test) => Thread1.Value.Invoke(test);
    public static void Run(Func<Task> test) => Thread1.Value.InvokeAsync(test).Task.Unwrap().GetAwaiter().GetResult();

    /// <summary>The window of the app with results from a folder. It is shown outside of the screen.</summary>
    public static MainWindow Open(string root, double width = 1320, double height = 880, bool show = true)
    {
        var w = new MainWindow(new AppModel(root)) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false }; if (show) w.Show(); return w;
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
