using System;
using System.Windows;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Parts;

/// <summary>
/// Makes the sky darker behind a text, so that no star or cloud runs through a word. Its edges are soft, so it is no box. It lies behind what it is for and reaches a little out of it, which
/// takes no room.
/// </summary>
sealed class Veil : FrameworkElement
{
    public const double Soft = 28;
    static readonly Brush Full = Look.Frozen(Look.Color("Void")), Left = Side(1, 0, 0, 0), Right = Side(0, 0, 1, 0), Top = Side(0, 1, 0, 0), Bottom = Side(0, 0, 0, 1);
    static readonly Brush[] Corners = { Corner(1, 1), Corner(0, 1), Corner(1, 0), Corner(0, 0) };

    public Veil() { IsHitTestVisible = false; Opacity = 0.9; }

    static GradientStopCollection Steps() { var s = new GradientStopCollection(); for (int i = 0; i <= 8; i++) { double t = i / 8.0; Color c = Look.Color("Void"); s.Add(new GradientStop(Color.FromArgb((byte)(255 * (1 - t * t * (3 - 2 * t))), c.R, c.G, c.B), t)); } return s; }
    static Brush Side(double x0, double y0, double x1, double y1) { var b = new LinearGradientBrush(Steps(), new Point(x0, y0), new Point(x1, y1)); b.Freeze(); return b; }
    static Brush Corner(double x, double y) { var b = new RadialGradientBrush(Steps()) { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = 1, RadiusY = 1 }; b.Freeze(); return b; }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight, s = Soft; if (w <= 0 || h <= 0) return;
        d.DrawRectangle(Full, null, new Rect(0, 0, w, h)); d.DrawRectangle(Left, null, new Rect(-s, 0, s, h)); d.DrawRectangle(Right, null, new Rect(w, 0, s, h)); d.DrawRectangle(Top, null, new Rect(0, -s, w, s)); d.DrawRectangle(Bottom, null, new Rect(0, h, w, s));
        d.DrawRectangle(Corners[0], null, new Rect(-s, -s, s, s)); d.DrawRectangle(Corners[1], null, new Rect(w, -s, s, s)); d.DrawRectangle(Corners[2], null, new Rect(-s, h, s, s)); d.DrawRectangle(Corners[3], null, new Rect(w, h, s, s));
    }
}
