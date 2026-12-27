using System;
using System.Windows;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Pages;

/// <summary>
/// The change of a value as a bar: to the right it went up, to the left it went down. The color says whether that is good. The same is written beside it in
/// the columns Change and Result.
/// </summary>
sealed class ChangeBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(ComparedValue), typeof(ChangeBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public ComparedValue? Value { get => (ComparedValue?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The percentage at which a bar has its full length. It is set on the table and is the same for all of its bars.</summary>
    public static readonly DependencyProperty FullProperty = DependencyProperty.RegisterAttached("Full", typeof(double), typeof(ChangeBar), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public static void SetFull(DependencyObject o, double value) => o.SetValue(FullProperty, value);
    /// <summary>Whether there is a better and a worse at all.</summary>
    public static readonly DependencyProperty JudgedProperty = DependencyProperty.RegisterAttached("Judged", typeof(bool), typeof(ChangeBar), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public static void SetJudged(DependencyObject o, bool value) => o.SetValue(JudgedProperty, value);

    protected override void OnRender(DrawingContext d)
    {
        double middle = Math.Round(ActualWidth / 2), high = 12, y = Math.Round((ActualHeight - high) / 2);
        d.DrawRectangle(Look.Brush("Edge"), null, new Rect(middle, 0, 1, ActualHeight));
        if (Value?.Percent is not double percent || percent == 0) return;
        double full = (double)GetValue(FullProperty), wide = Math.Max(2, Comparison.BarShare(percent, full) * (middle - 2)); Brush color = Look.Brush(!(bool)GetValue(JudgedProperty) ? "Fire" : Value.Tone switch { Tone.Win => "Win", Tone.Loss => "Alert", _ => "Quiet" });
        d.DrawRoundedRectangle(color, null, percent > 0 ? new Rect(middle + 1, y, wide, high) : new Rect(middle - wide, y, wide, high), 2, 2);
        if (Math.Abs(percent) <= full) return;
        // longer than the others can be: the end is cut off, as a hint that it goes on
        double end = percent > 0 ? middle + 1 + wide - 7 : middle - wide + 4; var cut = new Pen(Look.Brush("CardFill"), 2); d.DrawLine(cut, new Point(end + 3, y - 1), new Point(end - 1, y + high + 1));
    }
}
