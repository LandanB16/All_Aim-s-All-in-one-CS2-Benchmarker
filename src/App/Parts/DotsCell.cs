using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>What the dots of one value show.</summary>
sealed record DotRow(IReadOnlyList<double> Before, IReadOnlyList<double> After, (double From, double To)? Range);

/// <summary>The dots as a column of a table. All rows have the same scale, which stands in the head of the column.</summary>
static class DotsCell
{
    public static readonly DependencyProperty SpanProperty = DependencyProperty.RegisterAttached("Span", typeof(double), typeof(DotsCell), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.Inherits, (o, _) => { if (o is RunDots dots) Fill(dots); }));
    public static void SetSpan(DependencyObject o, double value) => o.SetValue(SpanProperty, value);
    static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached("Row", typeof(DotRow), typeof(DotsCell), new PropertyMetadata(null, (o, _) => Fill((RunDots)o)));

    static void Fill(RunDots at) { if (at.GetValue(RowProperty) is DotRow r) at.Show(r.Before, r.After, r.Range, (double)at.GetValue(SpanProperty)); else at.Show(Array.Empty<double>(), Array.Empty<double>(), null, 20); }

    public static DataGridColumn Column(string property)
    {
        var dots = new FrameworkElementFactory(typeof(RunDots)); dots.SetBinding(RowProperty, new Binding(property)); dots.SetValue(FrameworkElement.MarginProperty, new Thickness(16, 0, 16, 0));
        return new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = dots }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180, CanUserSort = false, HeaderStyle = Look.Style("ScaleHeader") };
    }

    /// <summary>The head of the column: worse at the left, the baseline in the middle, better at the right.</summary>
    public static object Head(double span)
    {
        var g = new Grid(); void Put(string text, HorizontalAlignment at) => g.Children.Add(new TextBlock { Text = text, HorizontalAlignment = at }); string size = Numbers.Show(span, "0");
        Put($"{size}% worse", HorizontalAlignment.Left); Put("baseline", HorizontalAlignment.Center); g.SizeChanged += (_, e) => g.Children[1].Visibility = e.NewSize.Width < 220 ? Visibility.Collapsed : Visibility.Visible; Put($"{size}% better", HorizontalAlignment.Right); return g;
    }
}
