using System;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cs2Benchmark.App.Theme;

/// <summary>
/// Draws the night sky and the eclipse as single dots, like a stippled print. Everything is calculated, there are no picture files. The shapes are
/// those of the PowerShell version. What is new is "density": how many dots there are for each unit of WPF. With it, a dot is always a whole
/// number of pixels, also on an enlarged screen. Before, Windows stretched the picture there, and the dots became uneven.
/// </summary>
/// <summary>What the rim of the eclipse says: the fire of a test or of something worse, moonlight blue for better, and pale light when nothing is certain.</summary>
enum RimLight { Fire, Moon, Pale }

static class SkyPainter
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
    /// <summary>Soft random hills between 0 and 1. They start again after "every" steps.</summary>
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
    /// <summary>Lays a color over a pixel. "a" is how much of it covers what is there.</summary>
    static void Put(byte[] p, int at, double r, double g, double b, double a)
    {
        if (a < 0.01) return; if (a > 1) a = 1; // fainter is invisible
        p[at] = (byte)(b * a + p[at] * (1 - a)); p[at + 1] = (byte)(g * a + p[at + 1] * (1 - a)); p[at + 2] = (byte)(r * a + p[at + 2] * (1 - a)); p[at + 3] = (byte)(255 * a + p[at + 3] * (1 - a));
    }

    /// <summary>Fine dust and four-pointed stars.</summary>
    public static BitmapSource Stars(int w, int h, double density)
    {
        byte[] p = new byte[w * h * 4]; Random r = new Random(7);
        for (int i = 0; i < w * h / 480; i++)
        {
            int x = r.Next(w), y = r.Next(h); double a = Math.Pow(r.NextDouble(), 3) * 0.75 + 0.08; Put(p, (y * w + x) * 4, 241, 241, 241, a);
        }
        for (int i = 0; i < w * h / (17000 * density * density); i++)
        {
            int x = r.Next(w), y = r.Next(h); double s = Math.Pow(r.NextDouble(), 4); int arm = 1 + (int)(s * 11 * density);
            for (int d = -arm; d <= arm; d++)
            {
                double a = Math.Pow(1 - Math.Abs(d) / (arm + 1.0), 1.6) * (0.45 + 0.55 * s);
                if (x + d >= 0 && x + d < w) Put(p, (y * w + x + d) * 4, 255, 255, 255, a);
                if (d != 0 && y + d >= 0 && y + d < h) Put(p, ((y + d) * w + x) * 4, 255, 255, 255, a);
            }
            if (arm > 4 * density) for (int k = 0; k < 4; k++) { int xx = x + (k % 2 == 0 ? 1 : -1), yy = y + (k < 2 ? 1 : -1); if (xx >= 0 && xx < w && yy >= 0 && yy < h) Put(p, (yy * w + xx) * 4, 255, 255, 255, 0.45); }
        }
        return ToBitmap(p, w, h);
    }

    /// <summary>Haze in the color of the night, so it is only seen where it dims a star. While it moves, the stars twinkle. Its edges fit together.</summary>
    public static BitmapSource Haze(int size, int grain)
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
    /// <summary>Thin mist between the clouds.</summary>
    public static BitmapSource Mist(int w, int h, double density)
    {
        byte[] p = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double l = 0.16 * Smooth(0.05, 0.75, (double)y / h) * Math.Pow(Fbm(x / (170.0 * density), y / (46.0 * density), 90, 4), 1.5);
                if (Rand(x, y, 5) < l) Put(p, (y * w + x) * 4, 241, 241, 241, 0.32 + 0.68 * l * 1.3);
            }
        });
        return ToBitmap(p, w, h);
    }
    /// <summary>
    /// A dim glow, crimson on the left and navy on the right. Its opacity is 0: such a picture covers nothing and only adds its light, so the clouds in
    /// front of it stay white.
    /// </summary>
    public static BitmapSource Dusk(int w, int h, double scale)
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
    /// <summary>
    /// One of four banks of clouds, 0 is the farthest. It is made of round puffs that are lit from above, and its right end leads into its left one, so
    /// it can drift forever. Its dots are dealt out to several pictures. "top" is the first row of them, counted from the top of the "h" rows.
    /// </summary>
    public static BitmapSource[] Bank(Random r, int bank, int w, int h, int parts, double density, out int top)
    {
        double[] light = new double[w * h], cover = new double[w * h]; double near = bank / 3.0, far = (300 + 120 * near) * density; int count = (int)(w / ((24 + 12 * near) * density)), first = h, last = 0;
        for (int i = 0; i < count; i++)
        {
            double cx = r.NextDouble() * w, end = Smooth(w - 300 * density, w, cx), hill = Fbm(cx / far, bank * 7.3, 40 + bank, 3) * (1 - end) + Fbm((cx - w) / far, bank * 7.3, 40 + bank, 3) * end;
            double size = density * (16 + 34 * near) * (0.55 + 1.5 * Math.Pow(r.NextDouble(), 2)) * (0.5 + hill), cy = h * (0.42 + 0.19 * bank) - (hill - 0.42) * h * 0.95 + r.NextDouble() * h * 0.10 + size * 0.5;
            double wide = 1.35 + r.NextDouble() * 0.5; int seed = 200 + bank * 1000 + i;
            int y0 = Math.Max(0, (int)(cy - size * 1.2)), y1 = Math.Min(h, (int)(cy + size * 1.2)), x0 = (int)(cx - size * wide * 1.2), x1 = (int)(cx + size * wide * 1.2); first = Math.Min(first, y0); last = Math.Max(last, y1);
            Parallel.For(y0, y1, y =>
            {
                for (int x = x0; x < x1; x++)
                {
                    double dx = (x - cx) / (size * wide), dy = (y - cy) / size, d = Math.Sqrt(dx * dx + dy * dy) + (Fbm(x / (13.0 * density), y / (11.0 * density), seed, 3) - 0.5) * 0.42; if (d >= 1) continue;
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

    /// <summary>
    /// The moon in front of a burning sun. "progress" from 0 to 1 is the part of the rim that burns, clockwise from the top. The rest of the rim has cold
    /// moonlight. Size and radius are in dots.
    /// </summary>
    public static BitmapSource Eclipse(int size, double radius, double progress, double density = 1, RimLight light = RimLight.Fire)
    {
        byte[] p = new byte[size * size * 4]; double c = (size - 1) / 2.0, edge = 0.035; bool blue = light == RimLight.Moon; if (light == RimLight.Pale) progress = 0;
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                double dx = (x - c) / radius, dy = (y - c) / radius, r = Math.Sqrt(dx * dx + dy * dy); int at = (y * size + x) * 4;
                double turn = Math.Atan2(dx, -dy) / (2 * Math.PI); if (turn < 0) turn += 1; // 0 is the top, clockwise
                double fire = progress >= 1 ? 1 : Smooth(-edge, edge, progress - turn) * Smooth(0, 0.02, progress);
                if (progress < 1) { double start = turn > 0.5 ? turn - 1 : turn; fire = Math.Max(turn > 0.5 ? fire : fire * Smooth(-edge, edge, start), turn > 0.5 ? Smooth(-edge, edge, start) * Smooth(0, 0.02, progress) : 0); } // soft beginning at the top
                double bead = Math.Min(turn, 1 - turn) * 2 * Math.PI; bead = Math.Exp(-bead * bead * 11 - Math.Max(0, r - 1) * 1.6); if (light == RimLight.Fire) fire = Math.Max(fire, bead);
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
                    double shine = (0.36 * glow + 0.42 * Math.Exp(-far / 0.12)) * fire * fade; if (blue) Put(p, at, 52, 104, 214, shine); else Put(p, at, 255, 75, 0, shine);
                    if (Rand(x, y, 9) < moon * 0.9 * fade) Put(p, at, 241, 241, 241, 0.40 + 0.6 * moon);
                    if (Rand(x, y, 10) < heat * fade)
                    {
                        double t = heat; // hot is nearly white, then amber, orange and crimson
                        double rr = t > 0.35 ? 255 : 154 + (255 - 154) * t / 0.35, gg = t > 0.35 ? 75 + (238 - 75) * Smooth(0.35, 0.95, t) : 35 + 40 * t / 0.35, bb = t > 0.6 ? 190 * Smooth(0.6, 1, t) : (t < 0.35 ? 71 * (1 - t / 0.35) : 0);
                        if (blue) { double w = Smooth(0.35, 0.95, t); (rr, gg, bb) = t > 0.35 ? (84 + 146 * w, 140 + 102 * w, 255) : (26 + 58 * t / 0.35, 42 + 98 * t / 0.35, 96 + 159 * t / 0.35); }
                        Put(p, at, rr, gg, bb, 0.55 + 0.45 * t);
                    }
                    double line = Math.Exp(-far * radius / (1.1 * density)); Put(p, at, blue ? 255 - 45 * fire : 255, 255 - 20 * fire, blue ? 255 : 255 - 75 * fire, line * (0.35 + 0.65 * fire));
                }
                else
                {
                    Put(p, at, 6, 6, 6, 1);
                    double z = Math.Sqrt(Math.Max(0, 1 - r * r)), lit = dx * 0.62 + dy * 0.56 - z * 0.62; // a thin crescent at the lower right
                    double crater = Fbm(dx * 4 + 2, dy * 4 + 7, 95, 4);
                    double light = Math.Pow(Math.Max(0, lit), 0.75) * 1.25 * (0.6 + 0.8 * crater) + 0.030 * crater * z;
                    if (Rand(x, y, 12) < light) Put(p, at, 241, 241, 241, 0.45 + 0.55 * Math.Min(1, light));
                    double rim = Math.Exp(-(1 - r) * radius / (1.6 * density)); if (blue) Put(p, at, 90, 140, 255, 0.55 * rim * fire); else Put(p, at, 255, 120, 40, 0.55 * rim * fire);
                }
            }
        });
        return ToBitmap(p, size, size);
    }
}
