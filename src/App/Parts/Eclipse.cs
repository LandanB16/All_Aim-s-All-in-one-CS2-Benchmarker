using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Parts;

/// <summary>
/// The instrument of the app. Its dark disc holds the most important number, and the part of its rim that burns is the progress of a test. It is calculated beside the window, and only when
/// something changed and somebody can see it, so it costs nothing while a test runs.
/// </summary>
sealed class Eclipse : Grid
{
    /// <summary>The disc has this share of the whole picture. The rest is its light.</summary>
    public const double Disc = 0.51;
    const int Steps = 200;
    readonly Image picture = new() { Stretch = Stretch.Fill, IsHitTestVisible = false }, breath = new() { Stretch = Stretch.Fill, Opacity = 0, IsHitTestVisible = false }; readonly Border inside = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    double progress, size = 560; RimLight light; (int Dots, double Density, double Step, RimLight Light) drawn; int painting;

    public Eclipse()
    {
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        foreach (Image i in new[] { picture, breath }) { RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.NearestNeighbor); Children.Add(i); }
        Children.Add(inside); IsVisibleChanged += delegate { Paint(); }; Loaded += delegate { Paint(); }; Room();
    }

    /// <summary>What comes and goes with the breath of the sky.</summary>
    public UIElement Breath => breath;
    /// <summary>What stands on the disc.</summary>
    public UIElement? Inside { get => inside.Child; set => inside.Child = value; }
    /// <summary>The width of the whole picture, with its light.</summary>
    public double Size { get => size; set { value = Math.Round(value / 20) * 20; if (value == size) return; size = value; Room(); Paint(); } }
    /// <summary>From 0 to 1.</summary>
    public double Progress { get => progress; set { progress = Math.Max(0, Math.Min(1, value)); Paint(); } }
    public RimLight Light { get => light; set { light = value; Paint(); } }
    /// <summary>What is drawn at this moment, for the tests.</summary>
    internal BitmapSource? Picture => picture.Source as BitmapSource;
    internal double DrawnProgress => drawn.Step;

    void Room() { Width = Height = size; inside.Width = inside.Height = Math.Floor(size * Disc * 0.76); }

    async void Paint()
    {
        if (!IsVisible || Window.GetWindow(this) is { WindowState: WindowState.Minimized }) return;
        double density = SkyPictures.DensityFor(VisualTreeHelper.GetDpi(this).DpiScaleX), step = Math.Floor(progress * Steps) / Steps; int dots = (int)Math.Round(size * density); var wanted = (dots, density, step, light);
        if (wanted == drawn) return;
        drawn = wanted; int turn = ++painting; BitmapSource made = await Task.Run(() => SkyPainter.Eclipse(dots, dots * Disc / 2, step, density, wanted.light));
        if (turn != painting) return; // it went on meanwhile
        if (picture.Source == null) picture.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, Look.Time("Calm")) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        picture.Source = breath.Source = made;
    }

    protected override void OnDpiChanged(DpiScale before, DpiScale after) { base.OnDpiChanged(before, after); Paint(); }
}
