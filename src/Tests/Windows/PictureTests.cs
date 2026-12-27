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

    static T? Page<T>(MainWindow w) where T : class => ((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child as T;
}
