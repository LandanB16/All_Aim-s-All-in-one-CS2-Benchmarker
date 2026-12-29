using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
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
    /// <summary>All graphs have the same left and right, so that their time axes stand exactly below each other.</summary>
    protected static readonly Thickness Normal = new(48, 12, 16, 26);
    protected Thickness Inset { get; private set; }
    protected readonly Plot Plot = new(); protected readonly Canvas Over = new() { ClipToBounds = false, IsHitTestVisible = false };
    readonly SKElement drawing = new(); readonly Color back = Look.Color("Card"); readonly Line guide; readonly Border tip; readonly StackPanel tipRows = new();
    double left, right = 1, bottom, top = 1;

    protected Chart(Thickness? inset = null)
    {
        Inset = inset ?? Normal; AppFont.Register(); Background = Brushes.Transparent; Focusable = true; FocusVisualStyle = Look.Style("Focus"); ClipToBounds = true;
        // WPF scrolls to what gets the focus. After a click the page would move away under the mouse, and the click would become a drag.
        RequestBringIntoView += (_, e) => { if (Mouse.LeftButton == MouseButtonState.Pressed) e.Handled = true; };
        ScottPlot.Color C(string name) { Color c = Look.Color(name); return new ScottPlot.Color(c.R, c.G, c.B); }
        Plot.FigureBackground.Color = Plot.DataBackground.Color = C("Card"); Plot.Grid.MajorLineColor = C("Line"); Plot.Grid.MajorLineWidth = 1; Plot.Axes.Frame(false);
        SetInset(Inset);
        foreach (IAxis a in new IAxis[] { Plot.Axes.Bottom, Plot.Axes.Left })
        {
            a.TickLabelStyle.ForeColor = C("Muted"); a.TickLabelStyle.FontName = AppFont.Name; a.TickLabelStyle.FontSize = 12; a.MajorTickStyle.Length = 0; a.MinorTickStyle.Length = 0; a.FrameLineStyle.Width = 0;
        }
        Plot.Axes.Bottom.FrameLineStyle.Width = 1; Plot.Axes.Bottom.FrameLineStyle.Color = C("Edge"); Plot.Grid.XAxisStyle.IsVisible = false;
        drawing.PaintSurface += Paint; Children.Add(drawing); Children.Add(Over);

        guide = new Line { Stroke = Look.Brush("Strong"), StrokeThickness = 1, SnapsToDevicePixels = true, Visibility = Visibility.Collapsed };
        tip = new Border { Background = Look.Brush("Raised"), BorderBrush = Look.Brush("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 8, 12, 9), Child = tipRows, Visibility = Visibility.Collapsed };
        Over.Children.Add(guide); Panel.SetZIndex(tip, 10); Over.Children.Add(tip);
        SizeChanged += delegate { Redraw(); };
    }

    void Paint(object? sender, SKPaintSurfaceEventArgs e)
    {
        if (ActualWidth < 1 || e.Info.Width < 1) return;
        e.Surface.Canvas.Clear(back.ToSKColor()); Plot.ScaleFactor = e.Info.Width / ActualWidth;
        Plot.Render(e.Surface.Canvas, new PixelRect(0, e.Info.Width, e.Info.Height, 0));
    }

    /// <summary>How much room there is around the data, for a graph that can be lower at times.</summary>
    protected void SetInset(Thickness inset) { Inset = inset; Plot.Layout.Fixed(new PixelPadding((float)inset.Left, (float)inset.Right, (float)inset.Bottom, (float)inset.Top)); }

    // ---------- places ----------

    protected Rect Area => new(Inset.Left, Inset.Top, Math.Max(1, ActualWidth - Inset.Left - Inset.Right), Math.Max(1, ActualHeight - Inset.Top - Inset.Bottom));
    protected double PixelX(double x) => Area.Left + (x - left) / (right - left) * Area.Width;
    protected double PixelY(double y) => Area.Bottom - (y - bottom) / (top - bottom) * Area.Height;
    /// <summary>Where a value is drawn.</summary>
    internal Point PointOf(double x, double y) => new(PixelX(x), PixelY(y));
    protected double ValueX(double pixel) => left + (pixel - Area.Left) / Area.Width * (right - left);
    protected double ValueY(double pixel) => bottom + (Area.Bottom - pixel) / Area.Height * (top - bottom);

    protected void SetAxes(double left, double right, double bottom, double top)
    {
        this.left = left; this.right = right > left ? right : left + 1; this.bottom = bottom; this.top = top > bottom ? top : bottom + 1;
        Plot.Axes.SetLimits(this.left, this.right, this.bottom, this.top);
    }

    /// <summary>Draws the graph with more dots than the screen has while something takes a picture of it.</summary>
    public void WhileSharp(double sharp, Action picture)
    {
        int w = (int)(ActualWidth * sharp), h = (int)(ActualHeight * sharp); if (w < 1 || h < 1) return;
        using var dots = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var canvas = new SKCanvas(dots)) { canvas.Clear(back.ToSKColor()); Plot.ScaleFactor = sharp; Plot.Render(canvas, new PixelRect(0, w, h, 0)); }
        var over = new Image { Source = dots.ToWriteableBitmap(), Stretch = Stretch.Fill }; Children.Insert(1, over); UpdateLayout(); try { picture(); } finally { Children.Remove(over); }
    }

    /// <summary>Draws the data again. Several calls in a row are drawn once.</summary>
    public void Redraw() { if (ActualWidth < 1) return; Prepare(); drawing.InvalidateVisual(); }

    /// <summary>Sets the axes before the data is drawn.</summary>
    protected abstract void Prepare();

    // ---------- what follows the mouse ----------

    protected void ShowGuide(double pixel)
    {
        guide.X1 = guide.X2 = Math.Round(pixel) + 0.5; guide.Y1 = Area.Top; guide.Y2 = Area.Bottom; guide.Visibility = Visibility.Visible; tip.Visibility = Visibility.Collapsed;
    }
    protected void HideGuide() => guide.Visibility = tip.Visibility = Visibility.Collapsed;

    /// <summary>A line of the tooltip: the color of the run, one or two values, and the name.</summary>
    protected sealed record TipRow(Color? Key, string Name, params string[] Values);

    /// <summary>The exact values at the mouse. The values lead, the names follow. <paramref name="heads"/> says what the values are when there are several.</summary>
    protected void ShowTip(Point at, string head, IReadOnlyList<TipRow> rows, params string[] heads)
    {
        tipRows.Children.Clear(); tipRows.Children.Add(new TextBlock { Text = head, Style = Look.Style("Caption"), Margin = new Thickness(0, 0, 0, 3) });
        var grid = new Grid(); int values = rows.Count > 0 ? rows.Max(r => r.Values.Length) : 0; for (int i = 0; i < values + 2; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); int line = 0;
        void Put(UIElement e, int column) { SetRow(e, line); SetColumn(e, column); grid.Children.Add(e); }
        if (heads.Length > 0) { grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); for (int i = 0; i < heads.Length; i++) Put(new TextBlock { Text = heads[i], Style = Look.Style("Caption"), TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 1, 12, 0) }, i + 1); line++; }
        foreach (TipRow r in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Put(new Border { Width = 12, Height = 2, CornerRadius = new CornerRadius(1), Background = r.Key is Color c ? Look.Frozen(c) : Brushes.Transparent, VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, 0);
            for (int i = 0; i < r.Values.Length; i++) { var value = new TextBlock { Text = r.Values[i], FontWeight = FontWeights.SemiBold, FontSize = 13, Foreground = Look.Brush("Ink"), TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 1, 12, 1) }; Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular); Put(value, i + 1); }
            Put(new TextBlock { Text = r.Name, FontSize = 12.5, Foreground = Look.Brush("Muted"), MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = System.Windows.VerticalAlignment.Center }, values + 1); line++;
        }
        tipRows.Children.Add(grid); tip.Visibility = Visibility.Visible; tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); Size s = tip.DesiredSize;
        double x = at.X + 16; if (x + s.Width > ActualWidth - 6) x = at.X - 16 - s.Width; // never over the mouse and never cut off
        Canvas.SetLeft(tip, Math.Max(4, x)); Canvas.SetTop(tip, Math.Max(4, Math.Min(ActualHeight - s.Height - 4, at.Y - s.Height / 2)));
        Tell($"{head}. {string.Join(". ", rows.Select(r => $"{r.Name}: {string.Join(", ", r.Values.Select((v, i) => heads.Length > i ? $"{heads[i]} {v}" : v))}"))}");
    }

    // ---------- screen readers ----------

    /// <summary>WPF tells a screen reader nothing about a panel, so a graph has to say itself what it is and what it shows.</summary>
    sealed class Peer : FrameworkElementAutomationPeer, IValueProvider
    {
        readonly Chart chart; public Peer(Chart chart) : base(chart) => this.chart = chart;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetLocalizedControlTypeCore() => "graph";
        protected override string GetClassNameCore() => "Graph";
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.Value ? this : base.GetPattern(pattern);
        public bool IsReadOnly => true;
        public string Value => chart.told;
        public void SetValue(string value) => throw new InvalidOperationException();
    }

    string told = "";
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>The values at the moment that is pointed to. A screen reader says them while the arrow keys move through the graph.</summary>
    protected void Tell(string values)
    {
        if (values == told) return;
        string before = told; told = values; if (IsKeyboardFocused && UIElementAutomationPeer.FromElement(this) is AutomationPeer p) p.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, values);
    }

    /// <summary>What a screen reader says about the graph.</summary>
    protected void Describe(string name, string text) { System.Windows.Automation.AutomationProperties.SetName(this, name); System.Windows.Automation.AutomationProperties.SetHelpText(this, text); }
}

static class Units
{
    public static string Ms(double v) => double.IsNaN(v) ? "-" : Numbers.Show(v, v < 10 ? "0.00" : "0.0") + " ms";
    public static string Fps(double v) => double.IsNaN(v) ? "-" : Numbers.Show(v, "#,0") + " FPS";
    public static string Seconds(double v) => Numbers.Show(v, "0.00") + " s";
    public static string Percent(double v) => Numbers.Show(v, v < 1 ? "0.00" : "0.0") + " %";
    public static SKColor ToSKColor(this Color c) => new(c.R, c.G, c.B, c.A);
}
