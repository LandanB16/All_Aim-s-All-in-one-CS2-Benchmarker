using System;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Pages;

/// <summary>What a page shows when there is nothing yet: why, and the button that changes it. It lies on the dark moon, which waits for the first test.</summary>
sealed class EmptyCard : Grid
{
    /// <summary>As large as there is room. The words have to fit on its disc.</summary>
    public static double SizeFor(Size room) => Math.Max(480, Math.Min(620, Math.Min(room.Height + 120, room.Width + 160)));

    public string Title { get; }
    /// <summary>What it says, for the tests.</summary>
    public string Says { get; }

    public EmptyCard(string title, string text, string? action = null, Action? act = null)
    {
        Title = title; Says = text; var moon = new Eclipse { Light = RimLight.Pale, Size = 620 }; Children.Add(moon); SizeChanged += (_, e) => moon.Size = SizeFor(e.NewSize);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = 250 };
        words.Children.Add(new TextBlock { Text = title, Style = Look.Style("EmptyTitle"), Margin = new Thickness(0) }); words.Children.Add(new TextBlock { Text = text, Style = Look.Style("EmptyText"), FontSize = 14, LineHeight = 21, Margin = new Thickness(0, 8, 0, 0) });
        if (act != null) { var go = new Button { Content = action, Style = Look.Style("Primary"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) }; go.Click += delegate { act(); }; words.Children.Add(go); }
        Children.Add(words);
    }
}
