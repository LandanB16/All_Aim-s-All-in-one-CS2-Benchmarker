using System;
using System.Windows;
using System.Windows.Controls;

namespace Cs2Benchmark.App.Graphs;

/// <summary>Tiles of the same width next to each other. When there is not enough room for their numbers, they go into another row.</summary>
sealed class TilePanel : Panel
{
    const double Gap = 10, Least = 144;

    static int Columns(double width, int count)
    {
        int most = Math.Max(1, (int)((width + Gap) / (Least + Gap))); if (count <= most) return Math.Max(1, count);
        int rows = (count + most - 1) / most; return (count + rows - 1) / rows; // spread evenly: five tiles are three and two, not four and one
    }

    /// <summary>How wide each tile is in a panel of this width.</summary>
    public double Each(double width) { int n = Columns(width, InternalChildren.Count); return (width - Gap * (n - 1)) / n; }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 1000 : available.Width, height = 0, row = 0; int n = Columns(width, InternalChildren.Count); double each = (width - Gap * (n - 1)) / n;
        for (int i = 0; i < InternalChildren.Count; i++) { InternalChildren[i].Measure(new Size(each, double.PositiveInfinity)); row = Math.Max(row, InternalChildren[i].DesiredSize.Height); if (i % n == n - 1 || i == InternalChildren.Count - 1) { height += row + (height > 0 ? Gap : 0); row = 0; } }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        int n = Columns(size.Width, InternalChildren.Count); double each = (size.Width - Gap * (n - 1)) / n, y = 0;
        for (int i = 0; i < InternalChildren.Count; i += n)
        {
            double row = 0; for (int k = i; k < Math.Min(i + n, InternalChildren.Count); k++) row = Math.Max(row, InternalChildren[k].DesiredSize.Height);
            for (int k = i; k < Math.Min(i + n, InternalChildren.Count); k++) InternalChildren[k].Arrange(new Rect((k - i) * (each + Gap), y, each, row));
            y += row + Gap;
        }
        return size;
    }
}
