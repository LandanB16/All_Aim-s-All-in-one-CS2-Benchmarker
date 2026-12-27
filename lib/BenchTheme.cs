using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

/// Draws the night sky and the eclipse as single dots, like a stippled print. Everything is calculated, no picture files.
public static class BenchSky
{
    static double Rand(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; h *= 2246822519; h ^= h >> 13;
            return h / 4294967296.0;
        }
    }
    static double Smooth(double a, double b, double v) { v = Math.Max(0, Math.Min(1, (v - a) / (b - a))); return v * v * (3 - 2 * v); }
    /// Soft random hills between 0 and 1. They start again after "every" steps.
    static double Noise(double x, double y, int seed, int every = 0)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); double fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int xn = xi + 1, yn = yi + 1; if (every > 0) { xn %= every; yn %= every; xi %= every; yi %= every; } // most of the sky does not repeat, and dividing takes time
        double a = Rand(xi, yi, seed), b = Rand(xn, yi, seed), c = Rand(xi, yn, seed), d = Rand(xn, yn, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }
    static double Fbm(double x, double y, int seed, int octaves)
    {
        double sum = 0, size = 0.5, all = 0;
        for (int i = 0; i < octaves; i++) { sum += Noise(x, y, seed + i) * size; all += size; x *= 2.03; y *= 2.03; size *= 0.5; }
        return sum / all;
    }
    static BitmapSource ToBitmap(byte[] p, int w, int h)
    {
        BitmapSource b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, p, w * 4); b.Freeze(); return b;
    }
    /// Lays a color over a pixel. "a" is how much of it covers what is there.
    static void Put(byte[] p, int at, double r, double g, double b, double a)
    {
        if (a < 0.01) return; if (a > 1) a = 1; // fainter is invisible
        p[at] = (byte)(b * a + p[at] * (1 - a)); p[at + 1] = (byte)(g * a + p[at + 1] * (1 - a)); p[at + 2] = (byte)(r * a + p[at + 2] * (1 - a)); p[at + 3] = (byte)(255 * a + p[at + 3] * (1 - a));
    }

    /// Fine dust and four-pointed stars.
    public static BitmapSource Stars(int w, int h)
    {
        byte[] p = new byte[w * h * 4]; Random r = new Random(7);
        for (int i = 0; i < w * h / 480; i++)
        {
            int x = r.Next(w), y = r.Next(h); double a = Math.Pow(r.NextDouble(), 3) * 0.75 + 0.08; Put(p, (y * w + x) * 4, 241, 241, 241, a);
        }
        for (int i = 0; i < w * h / 17000; i++)
        {
            int x = r.Next(w), y = r.Next(h); double s = Math.Pow(r.NextDouble(), 4); int arm = 1 + (int)(s * 11);
            for (int d = -arm; d <= arm; d++)
            {
                double a = Math.Pow(1 - Math.Abs(d) / (arm + 1.0), 1.6) * (0.45 + 0.55 * s);
                if (x + d >= 0 && x + d < w) Put(p, (y * w + x + d) * 4, 255, 255, 255, a);
                if (d != 0 && y + d >= 0 && y + d < h) Put(p, ((y + d) * w + x) * 4, 255, 255, 255, a);
            }
            if (arm > 4) for (int k = 0; k < 4; k++) { int xx = x + (k % 2 == 0 ? 1 : -1), yy = y + (k < 2 ? 1 : -1); if (xx >= 0 && xx < w && yy >= 0 && yy < h) Put(p, (yy * w + xx) * 4, 255, 255, 255, 0.45); }
        }
        return ToBitmap(p, w, h);
    }

    /// Haze in the color of the night, so it is only seen where it dims a star. While it moves, the stars twinkle. Its edges fit together.
    internal static BitmapSource Haze(int size, int grain)
    {
        byte[] p = new byte[size * size * 4];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                double a = 0.85 * Smooth(0.5, 0.75, Noise((double)x / grain, (double)y / grain, 17, size / grain)); int at = (y * size + x) * 4;
                p[at] = p[at + 1] = p[at + 2] = (byte)(6 * a + Rand(x, y, 3)); p[at + 3] = (byte)(255 * a); // rounded up or down at random, otherwise the empty sky would show faint rings
            }
        });
        return ToBitmap(p, size, size);
    }
    /// Thin mist between the clouds.
    internal static BitmapSource Mist(int w, int h)
    {
        byte[] p = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double l = 0.16 * Smooth(0.05, 0.75, (double)y / h) * Math.Pow(Fbm(x / 170.0, y / 46.0, 90, 4), 1.5);
                if (Rand(x, y, 5) < l) Put(p, (y * w + x) * 4, 241, 241, 241, 0.32 + 0.68 * l * 1.3);
            }
        });
        return ToBitmap(p, w, h);
    }
    /// A dim glow, crimson on the left and navy on the right. Its opacity is 0: such a picture covers nothing and only adds its light, so the clouds in front of it stay white.
    internal static BitmapSource Dusk(int w, int h, double scale)
    {
        byte[] p = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double a = 0.26 * Math.Sin(Math.PI * Math.Min(1, (double)y / h * 1.15)), side = Math.Min(1, x * scale / 1300.0); int at = (y * w + x) * 4;
                p[at] = (byte)((47 + 27 * side) * a); p[at + 1] = (byte)((19 + 23 * side) * a); p[at + 2] = (byte)((111 - 85 * side) * a);
            }
        return ToBitmap(p, w, h);
    }
    /// One of four banks of clouds, 0 is the farthest. It is made of round puffs that are lit from above, and its right end leads into its left one, so it can drift forever.
    /// Its dots are dealt out to several pictures. "top" is the first row of them, counted from the top of the "h" rows.
    internal static BitmapSource[] Bank(Random r, int bank, int w, int h, int parts, out int top)
    {
        double[] light = new double[w * h], cover = new double[w * h]; double near = bank / 3.0, far = 300 + 120 * near; int count = (int)(w / (24 + 12 * near)), first = h, last = 0;
        for (int i = 0; i < count; i++)
        {
            double cx = r.NextDouble() * w, end = Smooth(w - 300, w, cx), hill = Fbm(cx / far, bank * 7.3, 40 + bank, 3) * (1 - end) + Fbm((cx - w) / far, bank * 7.3, 40 + bank, 3) * end;
            double size = (16 + 34 * near) * (0.55 + 1.5 * Math.Pow(r.NextDouble(), 2)) * (0.5 + hill), cy = h * (0.42 + 0.19 * bank) - (hill - 0.42) * h * 0.95 + r.NextDouble() * h * 0.10 + size * 0.5;
            double wide = 1.35 + r.NextDouble() * 0.5; int seed = 200 + bank * 1000 + i;
            int y0 = Math.Max(0, (int)(cy - size * 1.2)), y1 = Math.Min(h, (int)(cy + size * 1.2)), x0 = (int)(cx - size * wide * 1.2), x1 = (int)(cx + size * wide * 1.2); first = Math.Min(first, y0); last = Math.Max(last, y1);
            Parallel.For(y0, y1, y =>
            {
                for (int x = x0; x < x1; x++)
                {
                    double dx = (x - cx) / (size * wide), dy = (y - cy) / size, d = Math.Sqrt(dx * dx + dy * dy) + (Fbm(x / 13.0, y / 11.0, seed, 3) - 0.5) * 0.42; if (d >= 1) continue;
                    double z = Math.Sqrt(1 - d * d), lit = Math.Max(0, -dy * 0.86 + dx * 0.16 + z * 0.10), shade = Math.Pow(lit, 2.1) * (0.62 + 0.30 * near) + 0.018; int at = y * w + (x + w) % w;
                    double body = Smooth(1, 0.90, d) * Smooth(1.0, 0.2, dy); // open at the bottom, so puffs run into each other
                    light[at] = light[at] * (1 - body) + shade * body; cover[at] = Math.Max(cover[at], body);
                }
            });
        }
        byte[][] p = new byte[parts][]; for (int n = 0; n < parts; n++) p[n] = new byte[w * (last - first) * 4];
        Parallel.For(first, last, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, at = (i - first * w) * 4; double l = light[i]; Put(p[0], at, 6, 6, 6, cover[i]); // the dark body hides what is behind it
                if (Rand(x, y, 5) < l) Put(p[(int)(Rand(x, y, 6) * parts)], at, 241, 241, 241, 0.32 + 0.68 * Math.Min(1, l * 1.3));
            }
        });
        top = first; return Array.ConvertAll(p, b => ToBitmap(b, w, last - first));
    }

    /// The moon in front of a burning sun. "progress" from 0 to 1 is the part of the rim that burns, clockwise from the top.
    /// The rest of the rim has cold moonlight.
    public static BitmapSource Eclipse(int size, double radius, double progress)
    {
        byte[] p = new byte[size * size * 4]; double c = (size - 1) / 2.0, edge = 0.035;
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                double dx = (x - c) / radius, dy = (y - c) / radius, r = Math.Sqrt(dx * dx + dy * dy); int at = (y * size + x) * 4;
                double turn = Math.Atan2(dx, -dy) / (2 * Math.PI); if (turn < 0) turn += 1; // 0 is the top, clockwise
                double fire = progress >= 1 ? 1 : Smooth(-edge, edge, progress - turn) * Smooth(0, 0.02, progress);
                if (progress < 1) { double start = turn > 0.5 ? turn - 1 : turn; fire = Math.Max(turn > 0.5 ? fire : fire * Smooth(-edge, edge, start), turn > 0.5 ? Smooth(-edge, edge, start) * Smooth(0, 0.02, progress) : 0); } // soft beginning at the top
                double bead = Math.Min(turn, 1 - turn) * 2 * Math.PI; bead = Math.Exp(-bead * bead * 11 - Math.Max(0, r - 1) * 1.6); fire = Math.Max(fire, bead);
                double fade = 1 - Smooth(0.52, 1.0, Math.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c * (0.86 + 0.30 * Fbm(dx * 1.7 + 6, dy * 1.7 + 3, 33, 3))); // never cut off at the edge of the picture
                if (r >= 1)
                {
                    double ux = dx / r, uy = dy / r, far = r - 1;
                    double ray = Fbm(ux * 3.1 + 11, uy * 3.1 + 5, 71, 4), thin = Fbm(ux * 11 + 3, uy * 11 + 8, 75, 3);
                    double lick = Fbm(dx * 2.6 + 9, dy * 2.6 - far * 1.2 + 4, 81, 4);
                    double cold = Math.Exp(-far / (0.10 + 0.55 * Math.Pow(ray, 2.2))) * (0.55 + 0.6 * thin);
                    double hot = Math.Exp(-far / (0.16 + 1.15 * Math.Pow(ray * 0.6 + lick * 0.6, 2.6))) * (0.65 + 0.75 * lick);
                    double glow = Math.Exp(-far / 0.62);
                    double heat = Math.Min(1, hot) * fire, moon = Math.Min(1, cold) * (1 - fire);
                    Put(p, at, 205, 214, 235, 0.20 * glow * glow * (1 - fire) * fade); // soft light
                    Put(p, at, 255, 75, 0, (0.36 * glow + 0.42 * Math.Exp(-far / 0.12)) * fire * fade);
                    if (Rand(x, y, 9) < moon * 0.9 * fade) Put(p, at, 241, 241, 241, 0.40 + 0.6 * moon);
                    if (Rand(x, y, 10) < heat * fade)
                    {
                        double t = heat; // hot is nearly white, then amber, orange and crimson
                        double rr = t > 0.35 ? 255 : 154 + (255 - 154) * t / 0.35, gg = t > 0.35 ? 75 + (238 - 75) * Smooth(0.35, 0.95, t) : 35 + 40 * t / 0.35, bb = t > 0.6 ? 190 * Smooth(0.6, 1, t) : (t < 0.35 ? 71 * (1 - t / 0.35) : 0);
                        Put(p, at, rr, gg, bb, 0.55 + 0.45 * t);
                    }
                    double line = Math.Exp(-far * radius / 1.1); Put(p, at, 255, 255 - 20 * fire, 255 - 75 * fire, line * (0.35 + 0.65 * fire));
                }
                else
                {
                    Put(p, at, 6, 6, 6, 1);
                    double z = Math.Sqrt(Math.Max(0, 1 - r * r)), lit = dx * 0.62 + dy * 0.56 - z * 0.62; // a thin crescent at the lower right
                    double crater = Fbm(dx * 4 + 2, dy * 4 + 7, 95, 4);
                    double light = Math.Pow(Math.Max(0, lit), 0.75) * 1.25 * (0.6 + 0.8 * crater) + 0.030 * crater * z;
                    if (Rand(x, y, 12) < light) Put(p, at, 241, 241, 241, 0.45 + 0.55 * Math.Min(1, light));
                    double rim = Math.Exp(-(1 - r) * radius / 1.6); Put(p, at, 255, 120, 40, 0.55 * rim * fire);
                }
            }
        });
        return ToBitmap(p, size, size);
    }
}

/// The night sky behind the window. Its clouds drift, its stars twinkle and the eclipse breathes, all moved by a single clock.
/// The clock only exists while the sky can be seen and no test runs. It is removed and not paused: WPF keeps drawing for a paused animation, and also for one in a hidden window.
public sealed class BenchNight : FrameworkElement
{
    const int Ground = 420, Parts = 4; const double Long = 1e6; // the height of the clouds, the pictures of each bank, and the seconds a clock can run
    /// The sky drifts slowly, so it asks for fewer frames than the menus. This is still more than the steps of any of its layers, even on a scaled screen.
    public const int FrameRate = 90;
    static readonly double[] Speeds = { 4.3, 7.1, 12.4, 20.7 }; // of the clouds, the farthest bank first, in pixels per second
    /// WPF only takes these two settings from the inside. Sharp keeps the dots as they are, also between two pixels. Otherwise they would be smeared, and flicker while they move.
    sealed class Layer : DrawingVisual { public Layer(bool sharp) { VisualEdgeMode = EdgeMode.Aliased; VisualBitmapScalingMode = sharp ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear; } }
    sealed class Drift { public TranslateTransform At = new TranslateTransform(); public double X, Y, Late; public int Wide, High; } // pixels per second, how many pixels it is late, and the size after which it repeats

    public static readonly DependencyProperty SecondsProperty = DependencyProperty.Register("Seconds", typeof(double), typeof(BenchNight), new PropertyMetadata(0.0, delegate(DependencyObject o, DependencyPropertyChangedEventArgs e) { ((BenchNight)o).Place((double)e.NewValue); }));
    public double Seconds { get { return (double)GetValue(SecondsProperty); } set { SetValue(SecondsProperty, value); } }

    readonly Window window; readonly UIElement glow; readonly int width, height; AnimationClock clock; bool motion, testing, front = true;
    readonly VisualCollection sky; readonly DrawingVisual mist, haze; readonly ContainerVisual ground = new ContainerVisual(); readonly List<Drift> drifts = new List<Drift>();

    /// "glow" is what breathes. The sky is as large as the picture of the stars, and the window shows its lower left part.
    /// The pictures are made once and kept, also while a test runs. Making new ones each time would fill the graphics card, because WPF does not give the old ones back.
    public BenchNight(Window window, UIElement glow, BitmapSource stars)
    {
        this.window = window; this.glow = glow; width = stars.PixelWidth; height = stars.PixelHeight; IsHitTestVisible = false; ClipToBounds = true;
        mist = Paint(BenchSky.Mist(width, Ground), true, null); haze = Paint(BenchSky.Haze(512, 32), false, new Drift { X = 17, Y = 9 }); haze.Opacity = 0;
        sky = new VisualCollection(this); sky.Add(Paint(stars, true, null)); sky.Add(mist); sky.Add(haze); sky.Add(ground); Random r = new Random(11);
        for (int bank = 0; bank < 4; bank++)
        {
            int top; BitmapSource[] pictures = BenchSky.Bank(r, bank, Math.Min(width, 2048 + 256 * bank), Ground, Parts, out top);
            for (int n = 0; n < Parts; n++) { DrawingVisual v = Paint(pictures[n], true, new Drift { X = Speeds[bank], Late = (double)n / Parts }); v.Offset = new Vector(0, top); ground.Children.Add(v); }
        }
        DrawingVisual dusk = new Layer(false); using (DrawingContext d = dusk.RenderOpen()) d.DrawImage(BenchSky.Dusk(width / 4, Ground / 4, 4), new Rect(0, 0, width, Ground)); ground.Children.Add(dusk);
        GC.Collect(); // the numbers the pictures were made from are not needed any more
        window.IsVisibleChanged += delegate { Check(); }; window.StateChanged += delegate { Check(); };
        window.SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(Hook); };
        // a window that opens behind another program gets no message about it
        window.ContentRendered += delegate { if (window.ShowActivated && !IsInFront()) { front = false; Check(); } };
    }
    /// A picture. One that moves is repeated side by side, once more than it takes to fill the sky.
    DrawingVisual Paint(BitmapSource picture, bool sharp, Drift drift)
    {
        DrawingVisual v = new Layer(sharp); int w = picture.PixelWidth, h = picture.PixelHeight, right = drift == null ? w : width + w, bottom = drift == null || drift.Y == 0 ? h : height + h;
        using (DrawingContext d = v.RenderOpen()) for (int y = 0; y < bottom; y += h) for (int x = 0; x < right; x += w) d.DrawImage(picture, new Rect(x, y, w, h));
        if (drift != null) { drift.Wide = w; drift.High = h; v.Transform = drift.At; drifts.Add(drift); } return v;
    }
    protected override int VisualChildrenCount { get { return sky == null ? 0 : sky.Count; } }
    protected override Visual GetVisualChild(int index) { return sky[index]; }
    protected override Size ArrangeOverride(Size size) { mist.Offset = ground.Offset = new Vector(0, Math.Round(size.Height) - Ground); return size; }

    void Place(double seconds)
    {
        haze.Opacity = 1; foreach (Drift d in drifts) { d.At.X = -(d.X * seconds + d.Late) % d.Wide; d.At.Y = -d.Y * seconds % d.High; }
        glow.Opacity = 0.35 - 0.35 * Math.Cos(seconds * Math.PI / 3);
    }
    /// Whether anything should move at all.
    public bool Motion { get { return motion; } set { motion = value; Check(); } }
    /// While a test runs nothing moves, even if the window can be seen.
    public bool Testing { get { return testing; } set { testing = value; Check(); } }
    public bool Moving { get { return clock != null; } }
    /// The frames a second the moving sky asks for.
    public int? Rate { get { return clock == null ? null : Timeline.GetDesiredFrameRate(clock.Timeline); } }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int process);
    [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();
    static bool IsInFront() { int id; GetWindowThreadProcessId(GetForegroundWindow(), out id); return id == GetCurrentProcessId(); }
    IntPtr Hook(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) { if (message == 0x001C) { front = w != IntPtr.Zero; Check(); } return IntPtr.Zero; } // WM_ACTIVATEAPP: another program, such as CS2, came to the front, or this one did
    void Check()
    {
        bool move = motion && !testing && front && window.IsVisible && window.WindowState != WindowState.Minimized; if (move == Moving) return;
        double now = Seconds;
        if (move)
        {
            DoubleAnimation run = new DoubleAnimation(now, now + Long, TimeSpan.FromSeconds(Long));
            Timeline.SetDesiredFrameRate(run, Math.Min(FrameRate, Timeline.GetDesiredFrameRate(run) ?? FrameRate)); // never more than the menus ask for
            clock = run.CreateClock(); ApplyAnimationClock(SecondsProperty, clock);
        }
        else { Seconds = now; clock.Controller.Remove(); clock = null; }
    }
}

/// Every animation, except for the slow sky, asks for 1.25 times the refresh rate of the fastest monitor. WPF draws at most once per refresh, and asking for more makes sure that no refresh goes without a new picture.
public static class BenchRate
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor
    {
        public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int State; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Explicit, Size = 220)] struct Mode { [FieldOffset(68)] public short Size; [FieldOffset(184)] public int Hertz; } // the two parts of DEVMODEW that are needed
    [DllImport("user32.dll")] static extern bool EnumDisplayDevicesW([MarshalAs(UnmanagedType.LPWStr)] string name, int index, ref Monitor monitor, int flags);
    [DllImport("user32.dll")] static extern bool EnumDisplaySettingsW([MarshalAs(UnmanagedType.LPWStr)] string name, int index, ref Mode mode);

    /// 0 if Windows does not say.
    public static int GetRefreshRate()
    {
        int best = 0; Monitor m = new Monitor(); m.Size = Marshal.SizeOf(typeof(Monitor)); Mode now = new Mode(); now.Size = 220;
        for (int i = 0; EnumDisplayDevicesW(null, i, ref m, 0); i++) if (EnumDisplaySettingsW(m.Name, -1, ref now)) best = Math.Max(best, now.Hertz); // -1 is the current mode, and a monitor that is off has none
        return best;
    }
    public static int GetFrameRate(int refreshRate) { return (int)Math.Ceiling((refreshRate > 1 ? refreshRate : 60) * 1.25); } // 0 and 1 stand for an unknown rate
    /// Can only be done once, and before the first animation is made.
    public static void Apply() { Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(GetFrameRate(GetRefreshRate()))); }
}

/// Things WPF cannot do itself: the color of the title bar, and an own button on the taskbar instead of PowerShell's.
public static class BenchTitle
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    public static void SetAppId(string id) { SetCurrentProcessExplicitAppUserModelID(id); }

    /// Colors the title bar as soon as the window has one. Windows 10 ignores what it does not know.
    public static void Paint(Window window, Color back, Color line, Color text)
    {
        window.SourceInitialized += delegate
        {
            IntPtr h = new WindowInteropHelper(window).Handle;
            SetAttribute(h, 20, 1); // dark
            SetAttribute(h, 35, ToColorRef(back)); SetAttribute(h, 34, ToColorRef(line)); SetAttribute(h, 36, ToColorRef(text));
        };
    }
    static void SetAttribute(IntPtr h, int what, int value) { DwmSetWindowAttribute(h, what, ref value, 4); }
    static int ToColorRef(Color c) { return c.R | c.G << 8 | c.B << 16; }
}
