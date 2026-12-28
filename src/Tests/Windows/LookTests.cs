using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Cs2Benchmark.App;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.Tests.Windows;

public class LookTests
{
    [Fact]
    public void Text_and_marks_can_be_seen() => WindowHost.Run(() =>
    {
        foreach ((string text, string back) in new[] { ("Ink", "Panel"), ("Ink", "Line"), ("Ink", "Hover"), ("Muted", "Raised"), ("Muted", "Card"), ("Muted", "Panel"), ("Quiet", "Card"), ("Alert", "Card"), ("Alert", "Panel"), ("Win", "Panel"), ("Rim", "Raised"), ("After", "Card"), ("Quiet", "Raised"), ("Void", "Fire"), ("Void", "Glow"), ("Void", "Coal") }) Assert.True(Look.Contrast(Look.Color(text), Look.Color(back)) >= 4.5, $"{text} on {back}");
        foreach (string mark in new[] { "Fire", "Light", "Win", "Loss", "Quiet", "Strong", "Rim", "Before", "Set1", "Set2", "Set3", "Set4", "Set5", "Set6" }) Assert.True(Look.Contrast(Look.Color(mark), Look.Color("Card")) >= 3, mark);
        for (int i = 1; i <= AppModel.SetColors; i++) foreach (double shade in App.Pages.GraphsPage.Shades) Assert.True(Look.Contrast(Look.Shade(Look.Color($"Set{i}"), shade), Look.Color("Card")) >= 3, $"run with shade {shade} of set {i}");
        for (int i = 1; i <= AppModel.SetColors; i++) foreach (var b in App.Graphs.AveragesView.Bars) Assert.True(Look.Contrast(Look.Shade(Look.Color($"Set{i}"), b.Shade), Look.Color("Card")) >= 3, $"{b.Name} of set {i}");
        Assert.Equal("#ff4b00", Look.ToHex(Look.Color("Fire"))); Assert.Equal(Look.Color("Fire"), Look.Shade(Look.Color("Fire"), 0)); Assert.Equal(System.Windows.Media.Colors.White, Look.Shade(Look.Color("Fire"), 1));
    });

    /// <summary>Ember is for the one main action of a page and for the fire, so it says "press here" everywhere.</summary>
    [Fact]
    public void Ember_is_only_for_the_main_action()
    {
        foreach (string f in Layouts().Where(f => !f.EndsWith("Colors.xaml"))) foreach (Match m in Regex.Matches(File.ReadAllText(f), @"[^\n]*StaticResource (Fire|Glow|Coal)(Color)?\}[^\n]*")) Assert.True(m.Value.Contains("Value=\"{StaticResource Fire}\"/><Setter Property=\"Foreground\" Value=\"{StaticResource Void}\"") || m.Value.Contains("CornerRadius=\"23\"") || m.Value.Contains("PART_Indicator") || m.Value.Contains("Ellipse.Fill"), $"{Path.GetFileName(f)}: {m.Value.Trim()}");
    }

    static IEnumerable<string> Layouts() => ParityTests.Repository() is string repo ? Directory.GetFiles(Path.Combine(repo, "src", "App"), "*.xaml", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\")) : Array.Empty<string>();

    [Fact]
    public void Colors_are_only_named_in_one_file() { foreach (string f in Layouts().Where(f => !f.EndsWith("Colors.xaml"))) Assert.DoesNotMatch("\"#(?!..000000\")[0-9a-fA-F]{6,8}\"", File.ReadAllText(f)); /* black with an opacity is only a mask */ }

    /// <summary>Everything that moves ends by itself. With animations off, a way back that lets go of its value would leave a button lit.</summary>
    [Fact]
    public void No_animation_repeats_and_every_way_back_works_without_motion()
    {
        foreach (string f in Layouts())
        {
            string text = File.ReadAllText(f); Assert.DoesNotContain("RepeatBehavior", text); Assert.DoesNotContain("AutoReverse", text);
            foreach (XElement board in XDocument.Parse(text).Descendants().Where(e => e.Name.LocalName == "Storyboard" && (string?)e.Attribute("FillBehavior") == "Stop")) Assert.DoesNotContain(board.Elements(), e => e.Attribute("To") != null);
        }
    }

    // ---------- sky and eclipse ----------

    static void Keep(string measured) { if (Environment.GetEnvironmentVariable("CS2BENCH_PICTURES") is string f) { Directory.CreateDirectory(f); File.AppendAllText(Path.Combine(f, "background.txt"), measured + "\n"); } }

    static byte[] Pixel(BitmapSource b, int x, int y) { var p = new byte[4]; b.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0); return p; }

    /// <summary>How much more red than blue the rim has, at a part of a full turn from the top.</summary>
    static int Heat(BitmapSource b, double turn) { int n = b.PixelWidth; double a = turn * 2 * Math.PI; byte[] p = Pixel(b, (int)(n / 2.0 + Math.Sin(a) * n * 0.193), (int)(n / 2.0 - Math.Cos(a) * n * 0.193)); return p[2] - p[0]; }

    [Theory]
    [InlineData(300, 1)]
    [InlineData(450, 1.5)]
    public void The_eclipse_burns_as_far_as_the_progress(int size, double density) =>
        Assert.Equal("000 100 111", string.Join(" ", new[] { 0, 0.4, 1 }.Select(p => { BitmapSource e = SkyPainter.Eclipse(size, size * 0.19, p, density); return string.Concat(new[] { 0.2, 0.6, 0.9 }.Select(t => Heat(e, t) > 40 ? 1 : 0)); })));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1.25, 1.25)]
    [InlineData(1.5, 1.5)]
    [InlineData(2, 1)]
    [InlineData(2.5, 1.25)]
    [InlineData(3, 1)]
    public void Every_dot_has_a_whole_number_of_pixels(double scale, double density) { Assert.Equal(density, SkyPictures.DensityFor(scale)); Assert.Equal(Math.Floor(scale), scale / SkyPictures.DensityFor(scale), 9); }

    /// <summary>How long the sky takes to be painted, and how much memory its pictures need.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_sky_is_painted_quickly(double scale)
    {
        var t = System.Diagnostics.Stopwatch.StartNew(); SkyPictures p = SkyPictures.Paint(1920, 1080, scale); t.Stop(); double size = p.Clouds.SelectMany(c => c.Pictures).Concat(new[] { p.Stars, p.Mist, p.Haze, p.Dusk }).Sum(b => 4.0 * b.PixelWidth * b.PixelHeight) / (1 << 20);
        string measured = $"sky at {100 * scale} %: {t.ElapsedMilliseconds} ms, {size:0} MB"; Keep(measured); Assert.True(size < 130 && t.ElapsedMilliseconds < 20000, measured);
    }

    [Fact]
    public void Animations_ask_for_a_quarter_more_than_the_screen_shows() => WindowHost.Run(() =>
    {
        Assert.Equal(new[] { 300, 180, 75, 74, 75 }, new[] { 240, 144, 60, 59, 0 }.Select(FrameRate.For)); Assert.Equal(FrameRate.For(FrameRate.RefreshRate()), Timeline.GetDesiredFrameRate(new DoubleAnimation()));
    });

    static int BrightDots(Visual v) { var r = new RenderTargetBitmap(300, 200, 96, 96, PixelFormats.Pbgra32); r.Render(v); var p = new byte[240000]; r.CopyPixels(p, 1200, 0); int n = 0; for (int i = 1; i < p.Length; i += 4) if (p[i] > 150) n++; return n; }

    /// <summary>Whether WPF is about to draw again. It keeps this to itself.</summary>
    internal static bool WillDraw()
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; Type context = typeof(CompositionTarget).Assembly.GetType("System.Windows.Media.MediaContext")!; object now = context.GetProperty("CurrentMediaContext", Hidden)!.GetValue(null)!, times = context.GetProperty("TimeManager", Hidden)!.GetValue(now)!;
        return ((TimeSpan)times.GetType().GetMethod("GetNextTickNeeded", Hidden)!.Invoke(times, null)!).Ticks >= 0;
    }

    [Fact]
    public void The_sky_moves_only_when_it_can_be_seen() => WindowHost.Run(async () =>
    {
        var w = new Window { Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual, Width = 300, Height = 200, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None }; var sky = new NightSky(w) { Breath = new Border() }; w.Content = sky;
        sky.Show(SkyPictures.Paint(1920, 1080, 1)); sky.Arrange(new Rect(0, 0, 300, 200)); int still = BrightDots(sky); sky.Seconds = 0.02; int moved = BrightDots(sky); Assert.True(still > 300 && Math.Abs((double)moved / still - 1) < 0.05, $"{still} {moved}"); sky.Seconds = 0; // the dots stay sharp between two pixels
        sky.Motion = true; Assert.False(sky.Moving); w.Show(); Assert.True(sky.Moving); await Task.Delay(600); Assert.True(sky.Seconds > 0.1); Assert.True(WillDraw()); Assert.Equal(Math.Min(90, FrameRate.For(FrameRate.RefreshRate())), sky.Rate);
        sky.Testing = true; double at = sky.Seconds; await Task.Delay(300); Assert.False(sky.Moving); Assert.False(sky.HasAnimatedProperties); Assert.Equal(at, sky.Seconds); Assert.False(WillDraw(), "a test runs, but WPF wants to draw");
        w.Hide(); sky.Testing = false; await Task.Delay(300); Assert.False(sky.Moving); Assert.False(WillDraw(), "the window is hidden, but WPF wants to draw"); w.Show(); await Task.Delay(300); Assert.True(sky.Moving); Assert.InRange(sky.Seconds, at, at + 2); w.Close();
    });

    [Fact]
    public void The_window_of_a_running_test_does_nothing()
    {
        using var tmp = new TempFolder(); Samples.Few(tmp.Path);
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(tmp.Path); await Task.Delay(1500); w.OpenGraphs(); await Task.Delay(1000);
            w.Night.Testing = true; w.Hide(); await Task.Delay(1500); using var self = System.Diagnostics.Process.GetCurrentProcess(); TimeSpan before = self.TotalProcessorTime; for (int i = 0; i < 20; i++) w.Test.Say("a line that the test writes");
            await Task.Delay(5000); self.Refresh(); double used = (self.TotalProcessorTime - before).TotalMilliseconds; string measured = $"{used:0} ms of processor time in 5 seconds while hidden"; Keep(measured);
            Assert.False(WillDraw()); Assert.True(used < 60, measured); Assert.DoesNotContain("a line", w.Test.Log.Text); // nothing is laid out until the window can be seen again
            w.Night.Testing = false; w.Show(); await Task.Delay(200); Assert.Contains("a line that the test writes", w.Test.Log.Text); w.Close();
        });
    }
}
