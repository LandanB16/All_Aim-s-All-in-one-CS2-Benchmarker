using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Pages;

/// <summary>What a page shows when there is nothing yet: why, and what to do about it.</summary>
sealed class EmptyCard : Border
{
    public string Title { get; }

    public EmptyCard(string icon, string title, string text, Action? goToTest)
    {
        Title = title; Style = Look.Style("Card"); var parts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30) };
        parts.Children.Add(new Path { Style = Look.Style("Icon"), Data = Look.Icon(icon), Stroke = Look.Brush("Strong"), HorizontalAlignment = HorizontalAlignment.Center, LayoutTransform = new ScaleTransform(2.4, 2.4) });
        parts.Children.Add(new TextBlock { Text = title, Style = Look.Style("EmptyTitle") }); parts.Children.Add(new TextBlock { Text = text, Style = Look.Style("EmptyText") });
        if (goToTest != null) { var go = new Button { Content = "Go to Test", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) }; go.Click += delegate { goToTest(); }; parts.Children.Add(go); }
        Child = parts;
    }
}
