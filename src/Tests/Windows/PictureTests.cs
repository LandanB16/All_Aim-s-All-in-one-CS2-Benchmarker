using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Opens every page and takes a picture of it. The pictures are only kept when CS2BENCH_PICTURES names a folder for them.</summary>
public class PictureTests
{
    static readonly string? Folder = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES");

    [Fact]
    public void Every_page_opens()
    {
        using var tmp = new TempFolder(); string root = Folder != null ? Path.Combine(Folder, "samples") : tmp["samples"], pictures = Folder ?? tmp["pictures"]; Samples.Make(root); File.Delete(Path.Combine(root, AppSettings.FileName));
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); var said = new List<string>(); await Task.Delay(2500); double scale = double.TryParse(Environment.GetEnvironmentVariable("CS2BENCH_SCALE"), out double s) ? s : 1;
            void Save(string name) => WindowHost.Picture((FrameworkElement)w.Content, Path.Combine(pictures, name + ".png"), scale);
            Save("1-test");
            foreach ((RadioButton b, string name) in new[] { (w.NavResults, "2-results"), (w.NavGraphs, "3-graphs"), (w.NavCompare, "4-compare"), (w.NavSensors, "5-sensors"), (w.NavSettings, "6-settings") })
            {
                b.IsChecked = true; await Task.Delay(400); if (Page<GraphsPage>(w) is GraphsPage g) { await g.Loading; await Task.Delay(500); } else await Task.Delay(600); Save(name);
                if (Page<GraphsPage>(w) is GraphsPage graphs)
                {
                    graphs.State.NextStutter(1); graphs.State.Point((graphs.State.From + graphs.State.To) / 2 + 0.05); await Task.Delay(500); Save("3-graphs-stutter"); graphs.State.Pick(null); graphs.State.ShowAll(); graphs.State.Point(null);
                }
            }
            if (Folder != null) WindowHost.Save(App.Theme.SkyPainter.Eclipse(1024, 330, 1, 4), Path.Combine(pictures, "icon.png"));
            Assert.True(new FileInfo(Path.Combine(pictures, "3-graphs.png")).Length > 50000); w.Test.Say("x"); w.Close();
        });
    }

    /// <summary>What only shows up sometimes: menus, dialogs, a running test, the smallest window, an app without results.</summary>
    [Fact]
    public void Menus_dialogs_and_empty_pages()
    {
        using var tmp = new TempFolder(); string root = Folder != null ? Path.Combine(Folder, "samples") : tmp["samples"], pictures = Folder ?? tmp["pictures"]; Samples.Make(root); File.Delete(Path.Combine(root, AppSettings.FileName));
        WindowHost.Run(async () =>
        {
            void Save(FrameworkElement part, string name) => WindowHost.Picture(part, Path.Combine(pictures, name + ".png"));
            MainWindow w = WindowHost.Open(root, 1000, 640); await Task.Delay(1500); Save((FrameworkElement)w.Content, "7-smallest-test"); w.NavGraphs.IsChecked = true; var g = Page<GraphsPage>(w)!; await g.Loading; await Task.Delay(500); Save((FrameworkElement)w.Content, "7-smallest-graphs");
            w.NavSensors.IsChecked = true; await Task.Delay(700); var sensors = (SensorsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; sensors.Other.SelectedItem = sensors.Other.Items.OfType<SensorsPage.Second>().First(s => s.Value?.Sensor == "CPU (Tctl/Tdie)"); sensors.High.Text = "Marked with \"!\": GPU Temperature reached 84 \u00B0C, and many graphics cards lower their clock from here on."; sensors.High.Visibility = Visibility.Visible; await Task.Delay(300); Save((FrameworkElement)w.Content, "7-smallest-sensors-two"); sensors.Other.SelectedIndex = 0; sensors.High.Visibility = Visibility.Collapsed;
            foreach ((RadioButton b, string name) in new[] { (w.NavResults, "7-smallest-results"), (w.NavCompare, "7-smallest-compare"), (w.NavSensors, "7-smallest-sensors") }) { b.IsChecked = true; await Task.Delay(700); Save((FrameworkElement)w.Content, name); await WindowHost.TablesFit(w); w.Width = 1320; await Task.Delay(100); await WindowHost.TablesFit(w); w.Width = 1000; await Task.Delay(100); await WindowHost.TablesFit(w); }
            w.NavGraphs.IsChecked = true; await g.Loading; await Task.Delay(300);
            foreach ((Button b, string name) in new[] { (g.Customize, "8-menu-customize"), (g.Views, "8-menu-views"), (g.Chips.Children.OfType<Button>().Last(), "8-menu-runs") })
            {
                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(500); if (g.Menu.Child is FrameworkElement menu) { menu.Measure(new Size(400, 700)); Save(menu, name); } g.Menu.IsOpen = false;
            }
            w.Width = 1320; w.Height = 880; w.NavTest.IsChecked = true; w.Test.Say("== Dust2, scored runs ==\nYour saved resolution is 1280x960, the test runs at 1280x960\nRun 1 of 3 ...\n  1212.4 FPS average, 370.4 1% low, 321.2 0.1% low, longest frame 8.41 ms, start frame 22.6 ms\nRun 2 of 3 ..."); await Task.Delay(800); Save((FrameworkElement)w.Content, "9-log"); w.Close();
            MainWindow none = WindowHost.Open(tmp["nothing"]); await Task.Delay(1200); none.NavGraphs.IsChecked = true; await Task.Delay(600); Save((FrameworkElement)none.Content, "9-empty-graphs"); none.NavCompare.IsChecked = true; await Task.Delay(600); Save((FrameworkElement)none.Content, "9-empty-compare");
            var question = new App.Dialogs.QuestionDialog(none, "Take your hands off the mouse and keyboard", "One small mouse movement is forgiven. The second one, or any key, click or turn of the wheel, stops all tests.\n\nThis window hides itself and comes back at the end. To stop early, press any key.", "Start", "Cancel"); question.Show(); await Task.Delay(400); Save((FrameworkElement)question.Content, "9-question"); question.Close();
            Engine.RunningApp Sample(string title, long size, bool window, string? keep = null) => new() { Name = title, Title = title, Path = $@"C:\{title}.exe", Megabytes = size, HasWindow = window, Keep = keep }; var apps = new App.Dialogs.CloseAppsDialog(none, new[] { Sample("Discord", 612, false), Sample("Spotify", 388, true), Sample("Microsoft OneDrive", 142, false), Sample("Google Chrome", 1904, true), Sample("Steam", 210, false, "Steam"), Sample("MSI Afterburner", 40, false, "GPU overclock tool") }); apps.Show(); await Task.Delay(400); Save((FrameworkElement)apps.Content, "9-close-apps"); apps.Close(); none.Close();
        });
    }

    static T? Page<T>(MainWindow w) where T : class => ((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child as T;
}
