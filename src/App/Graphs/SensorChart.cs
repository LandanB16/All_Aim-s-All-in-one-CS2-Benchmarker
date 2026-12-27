using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>One sensor over time. The wheel zooms, dragging moves, a double click shows everything.</summary>
sealed class SensorChart : Chart
{
    double[] x = Array.Empty<double>(), y = Array.Empty<double>(); string name = "", unit = ""; double from, to = 1; Point? pressed; double pressedFrom, keyAt = -1;

    public SensorChart() : base("Card")
    {
        Cursor = Cursors.Cross; Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.##") + " s", MinimumTickSpacing = 60 }; Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = v => Numbers.Show(v, "#,0.###"), MinimumTickSpacing = 26 };
        MouseWheel += (_, e) => { double at = ValueX(e.GetPosition(this).X), f = Math.Pow(0.8, e.Delta / 120.0); View(at - (at - from) * f, at + (to - at) * f); e.Handled = true; };
        MouseLeftButtonDown += (_, e) => { Focus(); if (e.ClickCount == 2) { View(0, double.MaxValue); return; } pressed = e.GetPosition(this); pressedFrom = from; CaptureMouse(); }; MouseLeftButtonUp += delegate { ReleaseMouseCapture(); }; LostMouseCapture += delegate { pressed = null; Cursor = Cursors.Cross; };
        MouseMove += (_, e) => { Point p = e.GetPosition(this); if (pressed is Point a) { HideGuide(); Cursor = Cursors.ScrollWE; double wide = to - from, start = Math.Max(0, Math.Min(Length - wide, pressedFrom + (a.X - p.X) / Area.Width * wide)); View(start, start + wide); } else At(p); }; MouseLeave += delegate { HideGuide(); };
        LostKeyboardFocus += delegate { HideGuide(); };
        KeyDown += (_, e) => { double wide = to - from, middle = (from + to) / 2; bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); if (e.Key is Key.Left or Key.Right) { int way = e.Key == Key.Left ? -1 : 1; if (shift) { double start = Math.Max(0, Math.Min(Length - wide, from + way * wide / 4)); View(start, start + wide); } else { keyAt = Math.Max(from, Math.Min(to, (keyAt < from || keyAt > to ? middle : keyAt) + way * wide / 100)); At(new Point(PixelX(keyAt), Area.Top + Area.Height / 2)); } } else if (e.Key is Key.Add or Key.OemPlus) View(middle - wide * 0.35, middle + wide * 0.35); else if (e.Key is Key.Subtract or Key.OemMinus) View(middle - wide * 0.7, middle + wide * 0.7); else if (e.Key == Key.Home) View(0, double.MaxValue); else return; e.Handled = true; };
    }

    double Length => x.Length > 0 ? Math.Max(0.001, x[^1]) : 1;

    public void Clear() => Show(Array.Empty<double>(), Array.Empty<double>(), "", "");

    public void Show(double[] seconds, double[] values, string name, string unit)
    {
        x = seconds; y = values; this.name = name; this.unit = unit; HideGuide(); Plot.Clear(); if (x.Length > 0) Plot.PlottableList.Add(new RunLine(x, y, Look.Color("Fire"), 0));
        double[] known = y.Where(v => !double.IsNaN(v)).ToArray(); Describe(name, known.Length > 0 ? $"From {Numbers.Show(known.Min(), "0.###")} to {Numbers.Show(known.Max(), "0.###")} {unit}, average {Numbers.Show(known.Average(), "0.###")}. Arrow keys move through the time, plus and minus zoom, Home shows everything" : "No values"); View(0, double.MaxValue);
    }

    void View(double a, double b) { from = Math.Max(0, a); to = Math.Min(Length, Math.Max(from + Math.Min(1, Length), b)); from = Math.Max(0, Math.Min(from, to - Math.Min(1, Length))); Redraw(); }

    protected override void Prepare()
    {
        double low = double.MaxValue, high = double.MinValue; for (int i = 0; i < x.Length; i++) if (x[i] >= from && x[i] <= to && !double.IsNaN(y[i])) { low = Math.Min(low, y[i]); high = Math.Max(high, y[i]); }
        if (low > high) { low = 0; high = 1; } double room = high > low ? (high - low) * 0.12 : Math.Max(0.5, Math.Abs(high) * 0.1); SetAxes(from, to, low >= 0 ? Math.Max(0, low - room) : low - room, high + room);
    }

    void At(Point p)
    {
        if (x.Length == 0 || p.X < Area.Left || p.X > Area.Right) { HideGuide(); return; }
        double at = ValueX(p.X); int i = Array.BinarySearch(x, at); if (i < 0) i = ~i; i = Math.Min(x.Length - 1, i); if (i > 0 && at - x[i - 1] < x[i] - at) i--;
        ShowGuide(PixelX(x[i])); ShowTip(p, Units.Seconds(x[i]), new[] { new TipRow(Look.Color("Fire"), name, double.IsNaN(y[i]) ? "-" : $"{Numbers.ShowValue(y[i], unit)} {unit}") });
    }
}
