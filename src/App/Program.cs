using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App;

static class Program
{
    /// <summary>The PowerShell version uses the same name, so the two versions never run at the same time.</summary>
    const string OnlyOne = @"Local\CS2BenchmarkWindow";

    /// <summary>The app was started again by itself. It waits until the old one, which has this number, is gone.</summary>
    public const string After = "--after";
    static void WaitFor(int process) { try { using var p = System.Diagnostics.Process.GetProcessById(process); p.WaitForExit(30_000); } catch (ArgumentException) { } catch (InvalidOperationException) { } }

    public static string Home => Path.GetDirectoryName(typeof(Program).Assembly.Location)!;

    [STAThread]
    static int Main(string[] arguments)
    {
        Installation.Home = Home;
        // The engine must not load anything of the window, so the window is only mentioned in methods of their own.
        if (arguments.Length == 4 && arguments[0] == EngineMain.Switch) return RunEngine(arguments[1], arguments[2], arguments[3]);
        if (arguments.Length == 2 && arguments[0] == After && int.TryParse(arguments[1], out int old)) WaitFor(old);
        using var only = new Mutex(true, OnlyOne, out bool first);
        if (first) return RunWindow();
        SayItIsOpen(); return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunEngine(string request, string stop, string window) => EngineMain.Run(request, stop, window);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunWindow()
    {
        try { return new App(Home).Run(); }
        catch (Exception e) { MessageBox.Show($"The benchmark window could not open:\n\n{e.Message}", "CS2 Benchmark", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void SayItIsOpen() => MessageBox.Show("The benchmark is already open. You find its window in the taskbar.\n\nWhile a test runs the window is hidden. Press any key to stop the test and bring it back.", "CS2 Benchmark", MessageBoxButton.OK, MessageBoxImage.Information);
}
