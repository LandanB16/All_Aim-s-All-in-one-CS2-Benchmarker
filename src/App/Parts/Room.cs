using System;
using System.Windows;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Parts;

/// <summary>How much room a page has. A small window is not only narrow: at 150 % a screen of 1920 x 1080 has 640 rows for it.</summary>
sealed record Room(double Width, double Height)
{
    /// <summary>Explanations fold away, headlines get smaller, and only tables scroll.</summary>
    public bool Low => Height < 740;
    public bool Narrow => Width < 1000;

    /// <summary>Tells a page about its room, now and whenever it changes between the steps that matter.</summary>
    public static void Watch(FrameworkElement page, Action<Room> tell)
    {
        page.SizeChanged += (_, e) => tell(new Room(e.NewSize.Width, e.NewSize.Height)); if (page.ActualWidth > 0) tell(new Room(page.ActualWidth, page.ActualHeight));
    }

    /// <summary>The size of a headline for this room.</summary>
    public void Fit(System.Windows.Controls.TextBlock headline) { headline.FontSize = Low ? 28 : 38; headline.LineHeight = Low ? 33 : 43; }
}
