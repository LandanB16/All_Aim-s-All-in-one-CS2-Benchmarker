using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cs2Benchmark.App.Theme;

/// <summary>The colors of Colors.xaml for code.</summary>
static class Look
{
    public static SolidColorBrush Brush(string name) => (SolidColorBrush)Application.Current.FindResource(name);
    public static Color Color(string name) => (Color)Application.Current.FindResource(name + "Color");
    public static Style Style(string name) => (Style)Application.Current.FindResource(name);
    public static Geometry Icon(string name) => (Geometry)Application.Current.FindResource("Icon" + name);
    public static Duration Time(string name) => (Duration)Application.Current.FindResource(name);

    /// <summary>Shows a text. A screen reader says it when it is a new one.</summary>
    public static void Tell(TextBlock at, string text)
    {
        if (at.Text == text) return; at.Text = text;
        if (text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) UIElementAutomationPeer.CreatePeerForElement(at)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    public static Color FromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static string ToHex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
    public static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    /// <summary>A color moved towards white (above 0) or black (below 0). With it, the runs of one set can be told apart.</summary>
    public static Color Shade(Color c, double amount)
    {
        byte Mix(byte from) => (byte)Math.Round(amount >= 0 ? from + (255 - from) * amount : from * (1 + amount));
        return System.Windows.Media.Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B));
    }

    /// <summary>How well one color can be seen on another: 4.5 or more is good for text, 3 or more for marks.</summary>
    public static double Contrast(Color a, Color b)
    {
        double Light(Color c)
        {
            double Part(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
