using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Path = System.IO.Path;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>
/// Makes the pictures of the window for the README, from the real app. CS2BENCH_README is the folder for them and CS2BENCH_RESULTS a folder with real
/// dust2_results.csv and results.csv. Without the first one this does nothing. The graphs show made-up recordings, and the README says so.
/// </summary>
public class ReadmePictures
{
    const double Dots = 1.5;

    [Fact]
    public void Make_the_pictures_of_the_readme()
    {
        if (Environment.GetEnvironmentVariable("CS2BENCH_README") is not string folder || Environment.GetEnvironmentVariable("CS2BENCH_RESULTS") is not string results) return;
        using var tmp = new TempFolder(); foreach (string f in Directory.GetFiles(results, "*.csv")) File.Copy(f, tmp[Path.GetFileName(f)]); string samples = tmp["samples"]; Samples.Make(samples);
        WindowHost.Run(async () =>
        {
            void Save(FrameworkElement part, string name) => WindowHost.Picture(part, Path.Combine(folder, name + ".png"), Dots);
            MainWindow w = WindowHost.Open(tmp.Path, 1333, 880); await Task.Delay(1500); w.Test.Label.Text = "baseline"; w.Test.Demo.IsChecked = false; await Task.Delay(400);
            var page = (Grid)w.Content; var marks = new Canvas { IsHitTestVisible = false }; Grid.SetRowSpan(marks, 9); Grid.SetColumnSpan(marks, 9); page.Children.Add(marks); page.UpdateLayout(); int number = 0;
            foreach (FrameworkElement e in new FrameworkElement[] { w.Test.Dust2, w.Test.Runs, w.Test.Label, w.Test.High, w.Test.Apps, w.Test.Start })
            {
                Point middle = e.TranslatePoint(new Point(0, e.ActualHeight / 2), page), right = w.Test.Start.TranslatePoint(new Point(w.Test.Start.ActualWidth, 0), page); var mark = new Grid { Width = 30, Height = 30 }; mark.Children.Add(new Ellipse { Fill = Look.Brush("Fire"), Stroke = Look.Brush("Void"), StrokeThickness = 2 });
                mark.Children.Add(new TextBlock { Text = $"{++number}", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Look.Brush("Void"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); Canvas.SetLeft(mark, right.X + 6); Canvas.SetTop(mark, middle.Y - 15); marks.Children.Add(mark);
            }
            await Task.Delay(200); Save(page, "step-setup"); page.Children.Remove(marks);
            w.NavResults.IsChecked = true; await Task.Delay(300); ((ResultsPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child).Which.SelectedIndex = 0; await Task.Delay(900); Save(page, "step-results"); w.NavCompare.IsChecked = true; await Task.Delay(900); Save(page, "step-compare");
            var compare = (ComparePage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child; compare.Look.SelectedItem = Comparison.AllViews[1]; await Task.Delay(600); Save(page, "features-compare");
            var question = new App.Dialogs.QuestionDialog(w, "Take your hands off the mouse and keyboard", "One small mouse movement is forgiven. The second one, or any key, click or turn of the wheel, stops all tests.\n\nThis window hides itself and comes back at the end. To stop early, press any key.", "Start", "Cancel"); question.Show(); await Task.Delay(400); var asked = (FrameworkElement)question.Content; asked.UpdateLayout();
            var all = new StackPanel { Width = 1333, Background = Look.Brush("Void") }; all.Children.Add(new Border { Width = asked.ActualWidth, Height = asked.ActualHeight, Margin = new Thickness(0, 40, 0, 10), CornerRadius = new CornerRadius(10), BorderBrush = Look.Brush("Edge"), BorderThickness = new Thickness(1), Background = new VisualBrush(asked) { Stretch = Stretch.None } });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 26) }; all.Children.Add(row);
            foreach (int percent in new[] { 0, 25, 50, 75, 100 }) { var one = new StackPanel { Width = 256 }; one.Children.Add(new Image { Source = SkyPainter.Eclipse(384, 384 * 0.19, percent / 100.0, Dots), Width = 256, Height = 256 }); one.Children.Add(new TextBlock { Text = $"{percent}%", Style = Look.Style("Title"), Foreground = Look.Brush("Ink"), HorizontalAlignment = HorizontalAlignment.Center }); row.Children.Add(one); }
            all.Measure(new Size(1333, double.PositiveInfinity)); all.Arrange(new Rect(all.DesiredSize)); Save(all, "step-hands"); question.Close(); w.Close();
            MainWindow g = WindowHost.Open(samples, 1333, 1080); await Task.Delay(1200); g.NavGraphs.IsChecked = true; var graphs = (GraphsPage)((System.Windows.Documents.AdornerDecorator)g.PageHost.Child).Child; await graphs.Loading; await Task.Delay(900); Save((FrameworkElement)g.Content, "graphs"); graphs.State.NextStutter(1); await Task.Delay(600); Save((FrameworkElement)g.Content, "graphs-stutter"); g.Close();
        });
    }
}
