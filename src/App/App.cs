using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App;

/// <summary>The window's program: the look, the settings and the results that all pages share.</summary>
public sealed class App : Application
{
    readonly string home;
    public App(string home) { this.home = home; ShutdownMode = ShutdownMode.OnMainWindowClose; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        FrameRate.Apply();
        LoadLook(this, Motion.WindowsAllowsIt);
        TitleBar.SetAppId("CS2Benchmark");
        string root = ResultsHome.Of(home, out string? problem); var model = new AppModel(root) { Home = home }; model.OfferOwnTools(); if (problem != null) model.SayFirst(problem);
        var window = new MainWindow(model); model.RestartWanted += () => { window.Closed += delegate { StartAgain(); }; window.Close(); };
        DispatcherUnhandledException += (_, error) => { error.Handled = true; window.ReportProblem(error.Exception); };
        MainWindow = window; window.Closed += delegate { model.Checks.Stop(); };
        window.Show(); model.Checks.Start();
    }

    static void StartAgain()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(typeof(App).Assembly.Location, $"{Program.After} {System.Diagnostics.Process.GetCurrentProcess().Id}") { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { MessageBox.Show($"CS2 Benchmark could not start again by itself. Please open it.\n\n{e.Message}", "CS2 Benchmark"); }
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
