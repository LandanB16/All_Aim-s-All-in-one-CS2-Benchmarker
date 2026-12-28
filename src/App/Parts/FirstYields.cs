using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Cs2Benchmark.App.Parts;

/// <summary>Its first child, a table, takes what it needs and then scrolls. What comes after it stands right below, also when the table is short.</summary>
sealed class FirstYields : Panel
{
    protected override Size MeasureOverride(Size room)
    {
        UIElement[] all = InternalChildren.OfType<UIElement>().ToArray(); if (all.Length == 0) return default;
        foreach (UIElement e in all.Skip(1)) e.Measure(new Size(room.Width, double.PositiveInfinity));
        double rest = all.Skip(1).Sum(e => e.DesiredSize.Height); all[0].Measure(new Size(room.Width, Math.Max(0, room.Height - rest)));
        return new Size(double.IsInfinity(room.Width) ? all.Max(e => e.DesiredSize.Width) : room.Width, Math.Min(room.Height, all.Sum(e => e.DesiredSize.Height)));
    }
    protected override Size ArrangeOverride(Size size)
    {
        double y = 0; foreach (UIElement e in InternalChildren) { double h = Math.Min(e.DesiredSize.Height, Math.Max(0, size.Height - y)); e.Arrange(new Rect(0, y, size.Width, h)); y += h; } return size;
    }
}
