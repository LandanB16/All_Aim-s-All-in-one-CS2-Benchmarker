using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Cs2Benchmark.App.Theme;

/// <summary>All pictures of the sky for one size and one screen. They are calculated beside the window, so it opens without waiting.</summary>
sealed class SkyPictures
{
    public const int Ground = 420, Parts = 4, Banks = 4; // the height of the clouds, and the pictures of each bank
    public double Density { get; private init; }
    public BitmapSource Stars { get; private init; } = null!;
    public BitmapSource Mist { get; private init; } = null!;
    public BitmapSource Haze { get; private init; } = null!;
    public BitmapSource Dusk { get; private init; } = null!;
    public IReadOnlyList<(BitmapSource[] Pictures, double Top)> Clouds { get; private init; } = Array.Empty<(BitmapSource[], double)>();

    /// <summary>
    /// Dots for each unit of WPF, so that every dot has a whole number of pixels: 1.5 at 150 %, where a dot is one pixel, and 1 at 200 %, where it is
    /// two. More dots than that would only take memory.
    /// </summary>
    public static double DensityFor(double scale) => scale / Math.Max(1, Math.Floor(scale));

    /// <param name="width">The size of the sky in units of WPF.</param>
    /// <param name="height"></param>
    /// <param name="scale">The scaling of the screen, for example 1.5.</param>
    public static SkyPictures Paint(double width, double height, double scale)
    {
        double density = DensityFor(scale); int Dots(double units) => (int)Math.Round(units * density);
        int w = Dots(width), ground = Dots(Ground); var random = new Random(11); var clouds = new List<(BitmapSource[], double)>();
        for (int bank = 0; bank < Banks; bank++)
        {
            BitmapSource[] pictures = SkyPainter.Bank(random, bank, Dots(Math.Min(width, 2048 + 256 * bank)), ground, Parts, density, out int top);
            clouds.Add((pictures, top / density));
        }
        int grain = Dots(32);
        return new SkyPictures
        {
            Density = density, Stars = SkyPainter.Stars(w, Dots(height), density), Mist = SkyPainter.Mist(w, ground, density), Haze = SkyPainter.Haze(16 * grain, grain),
            Dusk = SkyPainter.Dusk((int)width / 4, Ground / 4, 4), Clouds = clouds
        };
    }
}

/// <summary>
/// The night sky behind the window. Its clouds drift, its stars twinkle and the eclipse breathes, all moved by a single clock. The clock only exists
/// while the sky can be seen and no test runs. It is removed and not paused: WPF keeps drawing for a paused animation, and also for one in a hidden
/// window.
/// </summary>
sealed class NightSky : FrameworkElement
{
    const double Long = 1e6; // the seconds a clock can run
    /// <summary>The sky drifts slowly, so it asks for fewer frames than the menus. This is still more than the steps of any of its layers.</summary>
    public const int MostFrames = 90;
    static readonly double[] Speeds = { 4.3, 7.1, 12.4, 20.7 }; // of the clouds, the farthest bank first, in units per second

    /// <summary>
    /// WPF only takes these two settings from the inside. Sharp keeps the dots as they are, also between two pixels. Otherwise they would be smeared, and
    /// flicker while they move.
    /// </summary>
    sealed class Layer : DrawingVisual { public Layer(bool sharp) { VisualEdgeMode = EdgeMode.Aliased; VisualBitmapScalingMode = sharp ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear; } }
    /// <summary>Units per second, how many dots it is late, and the size after which it repeats.</summary>
    sealed class Drift { public readonly TranslateTransform At = new(); public double X, Y, Late, Wide, High; }

    public static readonly DependencyProperty SecondsProperty = DependencyProperty.Register(nameof(Seconds), typeof(double), typeof(NightSky), new PropertyMetadata(0.0, (o, e) => { var n = (NightSky)o; if (!n.stopping) n.Place((double)e.NewValue); }));
    public double Seconds { get => (double)GetValue(SecondsProperty); set => SetValue(SecondsProperty, value); }

    readonly Window window; UIElement? breath; readonly VisualCollection layers; readonly List<Drift> drifts = new();
    AnimationClock? clock; DrawingVisual? mist, haze; ContainerVisual? ground;
    bool motion, testing, stopping, front = true; double shown, width, height; int painting;

    /// <param name="window">The sky only moves while this window can be seen.</param>
    public NightSky(Window window)
    {
        this.window = window; layers = new VisualCollection(this); IsHitTestVisible = false; ClipToBounds = true;
        window.IsVisibleChanged += delegate { Check(); }; window.StateChanged += delegate { Check(); };
        window.SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)!.AddHook(Hook); };
    }

    /// <summary>Paints the sky beside the window and lets it fade in.</summary>
    public async void PaintAsync(double scale)
    {
        int turn = ++painting; double w = Math.Max(1920, SystemParameters.VirtualScreenWidth), h = Math.Max(1080, SystemParameters.VirtualScreenHeight);
        SkyPictures pictures = await Task.Run(() => SkyPictures.Paint(w, h, scale));
        if (turn != painting) return; // the window has moved to another screen meanwhile
        Show(pictures);
        if (Motion) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.6)) { FillBehavior = FillBehavior.Stop });
    }

    /// <summary>The pictures are kept while a test runs. Making new ones each time would fill the graphics card, because WPF does not give the old ones back at once.</summary>
    internal void Show(SkyPictures p)
    {
        layers.Clear(); drifts.Clear(); double unit = 1 / p.Density; width = p.Stars.PixelWidth * unit; height = p.Stars.PixelHeight * unit;
        mist = Layered(p.Mist, unit, true, null); haze = Layered(p.Haze, unit, false, new Drift { X = 17, Y = 9 }); haze.Opacity = 0; ground = new ContainerVisual();
        foreach (Visual v in new Visual[] { Layered(p.Stars, unit, true, null), mist, haze, ground }) layers.Add(v);
        for (int bank = 0; bank < p.Clouds.Count; bank++)
            for (int n = 0; n < p.Clouds[bank].Pictures.Length; n++)
            {
                DrawingVisual v = Layered(p.Clouds[bank].Pictures[n], unit, true, new Drift { X = Speeds[bank], Late = unit * n / p.Clouds[bank].Pictures.Length });
                v.Offset = new Vector(0, p.Clouds[bank].Top); ground.Children.Add(v);
            }
        DrawingVisual dusk = new Layer(false); using (DrawingContext d = dusk.RenderOpen()) d.DrawImage(p.Dusk, new Rect(0, 0, width, SkyPictures.Ground));
        ground.Children.Add(dusk);
        InvalidateArrange(); Place(shown);
    }

    /// <summary>A picture. One that moves is repeated side by side, once more than it takes to fill the sky.</summary>
    DrawingVisual Layered(BitmapSource picture, double unit, bool sharp, Drift? drift)
    {
        DrawingVisual v = new Layer(sharp); double w = picture.PixelWidth * unit, h = picture.PixelHeight * unit, right = drift == null ? w : width + w, bottom = drift == null || drift.Y == 0 ? h : height + h;
        using (DrawingContext d = v.RenderOpen()) for (double y = 0; y < bottom - 0.01; y += h) for (double x = 0; x < right - 0.01; x += w) d.DrawImage(picture, new Rect(x, y, w, h));
        if (drift != null) { drift.Wide = w; drift.High = h; v.Transform = drift.At; drifts.Add(drift); }
        return v;
    }

    protected override int VisualChildrenCount => layers.Count;
    protected override Visual GetVisualChild(int index) => layers[index];
    protected override Size ArrangeOverride(Size size)
    {
        if (mist != null && ground != null) mist.Offset = ground.Offset = new Vector(0, Math.Round(size.Height) - SkyPictures.Ground);
        return size;
    }

    void Place(double seconds)
    {
        shown = seconds; if (haze != null) haze.Opacity = 1;
        foreach (Drift d in drifts) { d.At.X = -(d.X * seconds + d.Late) % d.Wide; d.At.Y = -d.Y * seconds % d.High; }
        if (breath != null) breath.Opacity = 0.35 - 0.35 * Math.Cos(seconds * Math.PI / 3);
    }

    /// <summary>What breathes: the light around the eclipse of the page that is shown.</summary>
    public UIElement? Breath { get => breath; set { breath = value; Place(shown); } }
    /// <summary>Whether anything should move at all.</summary>
    public bool Motion { get => motion; set { motion = value; Check(); } }
    /// <summary>While a test runs nothing moves, even if the window can be seen.</summary>
    public bool Testing { get => testing; set { testing = value; Check(); } }
    public bool Moving => clock != null;
    /// <summary>The frames a second the moving sky asks for.</summary>
    public int? Rate => clock == null ? null : Timeline.GetDesiredFrameRate(clock.Timeline);

    /// <summary>Another program, such as CS2, came to the front, or this one did.</summary>
    IntPtr Hook(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) { const int ActivateApp = 0x1C; if (message == ActivateApp) { front = w != IntPtr.Zero; Check(); } return IntPtr.Zero; }

    void Check()
    {
        bool move = motion && !testing && front && window.IsVisible && window.WindowState != WindowState.Minimized; if (move == Moving) return;
        if (move)
        {
            var run = new DoubleAnimation(shown, shown + Long, TimeSpan.FromSeconds(Long));
            Timeline.SetDesiredFrameRate(run, Math.Min(MostFrames, Timeline.GetDesiredFrameRate(run) ?? MostFrames)); // never more than the menus ask for
            clock = run.CreateClock(); ApplyAnimationClock(SecondsProperty, clock);
        }
        else
        {
            // taking the clock away must not move anything: the sky goes on later from where it stands
            AnimationClock old = clock!; clock = null; stopping = true; ApplyAnimationClock(SecondsProperty, null); old.Controller!.Remove(); Seconds = shown; stopping = false;
        }
    }
}
