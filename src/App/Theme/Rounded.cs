using System.Windows;
using System.Windows.Media;

namespace Cs2Benchmark.App.Theme;

/// <summary>Cuts the corners of what lies in a rounded card. WPF does not do that itself, so the head of a table would stand out of the card.</summary>
static class Rounded
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(double), typeof(Rounded), new PropertyMetadata(0.0, (o, e) =>
    {
        var part = (FrameworkElement)o; part.SizeChanged -= Cut; if ((double)e.NewValue > 0) part.SizeChanged += Cut;
    }));
    public static void SetRadius(DependencyObject o, double value) => o.SetValue(RadiusProperty, value);
    public static double GetRadius(DependencyObject o) => (double)o.GetValue(RadiusProperty);
    static void Cut(object sender, SizeChangedEventArgs e) { var part = (FrameworkElement)sender; double r = GetRadius(part); var clip = new RectangleGeometry(new Rect(e.NewSize), r, r); clip.Freeze(); part.Clip = clip; }
}
