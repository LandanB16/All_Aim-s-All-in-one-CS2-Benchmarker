using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using Line = System.Windows.Shapes.Line;
using Orientation = System.Windows.Controls.Orientation;
using Typography = System.Windows.Documents.Typography;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace Cs2Benchmark.App.Graphs;

/// <summary>Gives ScottPlot the font of the app, which is not installed in Windows.</summary>
sealed class AppFont : IFontResolver
{
    public const string Name = "Geist"; static bool known;
    readonly Lazy<SKTypeface> regular = new(() => Load("Regular")), bold = new(() => Load("SemiBold"));

    public static void Register() { if (known) return; known = true; ScottPlot.Fonts.FontResolvers.Insert(0, new AppFont()); ScottPlot.Fonts.Default = Name; }

    static SKTypeface Load(string weight)
    {
        using Stream s = Application.GetResourceStream(new Uri($"pack://application:,,,/CS2 Benchmark;component/Fonts/Geist-{weight}.ttf")).Stream; using var copy = new MemoryStream(); s.CopyTo(copy);
        return SKTypeface.FromData(SKData.CreateCopy(copy.ToArray()));
    }

    public SKTypeface? CreateTypeface(string fontName, ScottPlot.FontWeight weight, FontSlant slant, FontSpacing spacing) => fontName == Name ? (weight >= ScottPlot.FontWeight.SemiBold ? bold : regular).Value : null;
    public SKTypeface? CreateTypeface(string fontName, bool bold, bool italic) => fontName == Name ? (bold ? this.bold : regular).Value : null;
}

/// <summary>
/// A graph in the look of the app. ScottPlot draws the axes and the data. What follows the mouse is a layer of WPF above it, so moving the mouse does not
/// draw the data again.
/// </summary>
abstract class Chart : Grid
{
    protected static readonly Thickness Inset = new(48, 12, 16, 26); // all graphs have the same, so that their time axes stand exactly below each other
    protected readonly Plot Plot = new(); protected readonly Canvas Over = new() { ClipToBounds = false, IsHitTestVisible = false };
    readonly SKElement surface = new(); readonly Line guide; readonly Border tip; readonly StackPanel tipRows = new();
    double left, right = 1, bottom, top = 1;

    protected Chart()
    {
        AppFont.Register(); Background = Brushes.Transparent; Focusable = true; FocusVisualStyle = Look.Style("Focus"); ClipToBounds = true;
        ScottPlot.Color C(string name) { Color c = Look.Color(name); return new ScottPlot.Color(c.R, c.G, c.B); }
        Plot.FigureBackground.Color = Plot.DataBackground.Color = C("Panel"); Plot.Grid.MajorLineColor = C("Line"); Plot.Grid.MajorLineWidth = 1; Plot.Axes.Frame(false);
        Plot.Layout.Fixed(new PixelPadding((float)Inset.Left, (float)Inset.Right, (float)Inset.Bottom, (float)Inset.Top));
        foreach (IAxis a in new IAxis[] { Plot.Axes.Bottom, Plot.Axes.Left })
        {
            a.TickLabelStyle.ForeColor = C("Muted"); a.TickLabelStyle.FontName = AppFont.Name; a.TickLabelStyle.FontSize = 12; a.MajorTickStyle.Length = 0; a.MinorTickStyle.Length = 0; a.FrameLineStyle.Width = 0;
        }
        Plot.Axes.Bottom.FrameLineStyle.Width = 1; Plot.Axes.Bottom.FrameLineStyle.Color = C("Edge"); Plot.Grid.XAxisStyle.IsVisible = false;
        surface.PaintSurface += Paint; Children.Add(surface); Children.Add(Over);

        guide = new Line { Stroke = Look.Brush("Strong"), StrokeThickness = 1, SnapsToDevicePixels = true, Visibility = Visibility.Collapsed };
        tip = new Border { Background = Look.Brush("Raised"), BorderBrush = Look.Brush("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 8, 12, 9), Child = tipRows, Visibility = Visibility.Collapsed };
        Over.Children.Add(guide); Panel.SetZIndex(tip, 10); Over.Children.Add(tip);
        SizeChanged += delegate { Redraw(); };
    }

    void Paint(object? sender, SKPaintSurfaceEventArgs e)
    {
        if (ActualWidth < 1 || e.Info.Width < 1) return;
        e.Surface.Canvas.Clear(Look.Color("Panel").ToSKColor()); Plot.ScaleFactor = e.Info.Width / ActualWidth;
        Plot.Render(e.Surface.Canvas, new PixelRect(0, e.Info.Width, e.Info.Height, 0));
    }

    // ---------- places ----------

    protected Rect Area => new(Inset.Left, Inset.Top, Math.Max(1, ActualWidth - Inset.Left - Inset.Right), Math.Max(1, ActualHeight - Inset.Top - Inset.Bottom));
    protected double PixelX(double x) => Area.Left + (x - left) / (right - left) * Area.Width;
    protected double PixelY(double y) => Area.Bottom - (y - bottom) / (top - bottom) * Area.Height;
    protected double ValueX(double pixel) => left + (pixel - Area.Left) / Area.Width * (right - left);
    protected double ValueY(double pixel) => bottom + (Area.Bottom - pixel) / Area.Height * (top - bottom);

    protected void SetAxes(double left, double right, double bottom, double top)
    {
        this.left = left; this.right = right > left ? right : left + 1; this.bottom = bottom; this.top = top > bottom ? top : bottom + 1;
        Plot.Axes.SetLimits(this.left, this.right, this.bottom, this.top);
    }

    /// <summary>Draws the data again. Several calls in a row are drawn once.</summary>
    public void Redraw() { if (ActualWidth < 1) return; Prepare(); surface.InvalidateVisual(); }

    /// <summary>Sets the axes before the data is drawn.</summary>
    protected abstract void Prepare();

    // ---------- what follows the mouse ----------

    protected sealed record TipRow(Color? Key, string Value, string Name);

    protected void ShowGuide(double pixel)
    {
        guide.X1 = guide.X2 = Math.Round(pixel) + 0.5; guide.Y1 = Area.Top; guide.Y2 = Area.Bottom; guide.Visibility = Visibility.Visible;
    }
    protected void HideGuide() => guide.Visibility = tip.Visibility = Visibility.Collapsed;

    /// <summary>The exact values at the mouse. The values lead, the names follow.</summary>
    protected void ShowTip(Point at, string head, IEnumerable<TipRow> rows)
    {
        tipRows.Children.Clear(); tipRows.Children.Add(new TextBlock { Text = head, Style = Look.Style("Caption"), Margin = new Thickness(0, 0, 0, 3) });
        foreach (TipRow r in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            line.Children.Add(new Border { Width = 12, Height = 2, CornerRadius = new CornerRadius(1), Background = r.Key is Color c ? Look.Frozen(c) : Brushes.Transparent, VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var value = new TextBlock { Text = r.Value, FontWeight = FontWeights.SemiBold, FontSize = 13, Foreground = Look.Brush("Ink") }; Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular); line.Children.Add(value);
            line.Children.Add(new TextBlock { Text = r.Name, FontSize = 12.5, Foreground = Look.Brush("Muted"), Margin = new Thickness(8, 0, 0, 0), MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = System.Windows.VerticalAlignment.Center });
            tipRows.Children.Add(line);
        }
        tip.Visibility = Visibility.Visible; tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); Size s = tip.DesiredSize;
        double x = at.X + 16; if (x + s.Width > ActualWidth - 6) x = at.X - 16 - s.Width; // never over the mouse and never cut off
        Canvas.SetLeft(tip, Math.Max(4, x)); Canvas.SetTop(tip, Math.Max(4, Math.Min(ActualHeight - s.Height - 4, at.Y - s.Height / 2)));
    }

    /// <summary>What a screen reader says about the graph.</summary>
    protected void Describe(string name, string text) { System.Windows.Automation.AutomationProperties.SetName(this, name); System.Windows.Automation.AutomationProperties.SetHelpText(this, text); }
}

static class Units
{
    public static string Ms(double v) => double.IsNaN(v) ? "-" : Numbers.Show(v, v < 10 ? "0.00" : "0.0") + " ms";
    public static string Fps(double v) => double.IsNaN(v) ? "-" : Numbers.Show(v, "N0") + " FPS";
    public static string Seconds(double v) => Numbers.Show(v, "0.00") + " s";
    public static string Percent(double v) => Numbers.Show(v, v < 1 ? "0.00" : "0.0") + " %";
    public static SKColor ToSKColor(this Color c) => new(c.R, c.G, c.B, c.A);
}
