using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Shell;

namespace Cs2Benchmark.App;

/// <summary>The window's program: the look, the settings and the results that all pages share.</summary>
public sealed class App : Application
{
    readonly string root;
    public App(string root) { this.root = root; ShutdownMode = ShutdownMode.OnMainWindowClose; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        FrameRate.Apply();
        LoadLook(this, Motion.WindowsAllowsIt);
        TitleBar.SetAppId("CS2Benchmark");
        var model = new AppModel(root);
        var window = new MainWindow(model);
        DispatcherUnhandledException += (_, error) => { error.Handled = true; window.ReportProblem(error.Exception); };
        MainWindow = window;
        window.Show();
    }

    /// <summary>If nothing may move, every animation takes no time.</summary>
    internal static void LoadLook(Application app, bool motion)
    {
        Duration Time(double seconds) => new(TimeSpan.FromSeconds(motion ? seconds : 0));
        app.Resources["Quick"] = Time(0.12); app.Resources["Calm"] = Time(0.2);
        // Geist comes with the app, so it looks the same on every PC
        var home = new Uri("pack://application:,,,/CS2 Benchmark;component/"); app.Resources["Text"] = new FontFamily(home, "./Fonts/#Geist, Segoe UI Variable Text, Segoe UI"); app.Resources["Mono"] = new FontFamily(home, "./Fonts/#Geist Mono, Cascadia Mono, Consolas");
        foreach (string file in new[] { "Colors", "Controls" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(home, $"Theme/{file}.xaml") });
    }
}

/// <summary>Whether things may move. Windows has a switch for it: Settings, Accessibility, Visual effects, Animation effects.</summary>
static class Motion
{
    public static bool WindowsAllowsIt => SystemParameters.ClientAreaAnimation;
}
