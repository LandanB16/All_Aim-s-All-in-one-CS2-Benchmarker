using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The states of the pages that a tour through the app does not show. With CS2BENCH_PICTURES they are saved to be looked at; without it this only checks that each can be shown.</summary>
public class StatePictures
{
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Theory]
    [InlineData(1000, 640)]
    [InlineData(1320, 880)]
    public void Benchmark(double width, double height) => WindowHost.Run(async () =>
    {
        using var tmp = new TempFolder(); string pictures = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES") ?? tmp["pictures"]; MainWindow? now = null; void Save(string name) => WindowHost.Picture((FrameworkElement)now!.Content, Path.Combine(pictures, $"state-{width}-{name}.png"));
        now = WindowHost.Open(tmp["nothing"], width, height); await Task.Delay(3000); Assert.Equal(("First, measure your PC as it is", "baseline"), (now.Test.Ask.Text, now.Test.Label.Text)); Save("first"); await WindowHost.Shut(now);
        Samples.Few(tmp["some"]); now = WindowHost.Open(tmp["some"], width, height); TestPage t = now.Test; await Task.Delay(3000); Assert.Equal("What are you changing?", t.Ask.Text); Assert.True(t.Start.IsVisible);
        Click(t.ChangeDemo); await Task.Delay(400); Save("demo"); Click(t.DemoDone); Click(t.MoreOptions); await Task.Delay(400); Save("more"); Click(t.MoreDone);
        now.Model.Settings.Turns = Turns.Begin(t.Chosen with { Label = "undervolt -20" }, Array.Empty<string>(), 1).Next(); now.Model.Reload(); await Task.Delay(400); Assert.Equal("Now make your change", t.Ask.Text); Save("waiting"); Click(t.GiveUp); Assert.Null(now.Model.Settings.Turns); Assert.Equal("What are you changing?", t.Ask.Text); await WindowHost.Shut(now);
    });
}
