using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Theme;

/// <summary>
/// The question marks beside the settings. In XAML a control only names its topic. The mark itself is no stop for the Tab key, because there are many of them: with the keyboard, F1 explains
/// what has the focus.
/// </summary>
static class Help
{
    public static readonly DependencyProperty TopicProperty = DependencyProperty.RegisterAttached("Topic", typeof(string), typeof(Help), new PropertyMetadata(null));
    public static string? GetTopic(DependencyObject of) => (string?)of.GetValue(TopicProperty);
    public static void SetTopic(DependencyObject of, string topic) => of.SetValue(TopicProperty, topic);

    static readonly Popup popup = new() { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom, VerticalOffset = 2 };
    /// <summary>What is explained now, for the tests.</summary>
    internal static Popup Shown => popup;

    /// <summary>Puts a question mark beside everything on a page that names a topic. Called once, when the page has been built.</summary>
    public static void AddTo(FrameworkElement page)
    {
        foreach (FrameworkElement e in Named(page).ToList()) Wrap(e, GetTopic(e)!);
        page.PreviewKeyDown += (_, k) =>
        {
            if (k.Key != Key.F1) return;
            for (DependencyObject? at = Keyboard.FocusedElement as DependencyObject; at != null; at = LogicalTreeHelper.GetParent(at) ?? (at as FrameworkElement)?.TemplatedParent) if (at is FrameworkElement e && (GetTopic(e) ?? (e.Tag as Mark)?.Topic) is string topic) { k.Handled = true; Show(e, topic); return; }
        };
    }

    static IEnumerable<FrameworkElement> Named(DependencyObject of)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(of)) if (child is DependencyObject d) { if (d is FrameworkElement e && GetTopic(e) != null && (e.Parent as FrameworkElement)?.Tag is not Mark) yield return e; /* a part of a page can have its marks already */ foreach (FrameworkElement deeper in Named(d)) yield return deeper; }
    }

    /// <summary>A text has its mark right behind it. Everything else has it at the right edge, so that all marks are in one line.</summary>
    static void Wrap(FrameworkElement e, string topic)
    {
        if (e.Parent is not Panel at) throw new InvalidOperationException($"The question mark for {topic} needs a panel around it"); int place = at.Children.IndexOf(e); at.Children.RemoveAt(place); bool text = e is TextBlock;
        var row = new DockPanel { Margin = e.Margin, VerticalAlignment = e.VerticalAlignment, HorizontalAlignment = text ? HorizontalAlignment.Left : e.HorizontalAlignment, Tag = new Mark(topic) }; e.Margin = default; e.VerticalAlignment = VerticalAlignment.Center;
        foreach (DependencyProperty p in new[] { Grid.RowProperty, Grid.ColumnProperty, Grid.ColumnSpanProperty, DockPanel.DockProperty }) row.SetValue(p, e.GetValue(p));
        Button mark = MarkFor(topic); mark.Margin = new Thickness(8, 0, 0, 0); mark.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(UIElement.Visibility)) { Source = e }); if (e is Control) AutomationProperties.SetHelpText(e, Guide.Of(topic).Text);
        DockPanel.SetDock(mark, Dock.Right); row.Children.Add(mark); row.Children.Add(e); at.Children.Insert(place, row);
    }

    sealed record Mark(string Topic);

    public static Button MarkFor(string topic)
    {
        GuideEntry entry = Guide.Of(topic); var b = new Button { Style = Look.Style("HelpMark"), Content = "?", Tag = topic, ToolTip = new TextBlock { Text = entry.Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 } };
        AutomationProperties.SetName(b, $"What is this: {entry.Title}"); b.Click += delegate { Show(b, topic); }; return b;
    }

    static void Show(FrameworkElement below, string topic)
    {
        GuideEntry entry = Guide.Of(topic); var text = new StackPanel { Width = 320 }; Window? window = Window.GetWindow(below); popup.IsOpen = false;
        text.Children.Add(new TextBlock { Text = entry.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }); text.Children.Add(new TextBlock { Text = entry.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 19 });
        if (window is not (null or GuideDialog))
        {
            var more = new Hyperlink(new Run("Open the whole guide")) { Foreground = Look.Brush("Glow"), TextDecorations = null }; more.Click += delegate { popup.IsOpen = false; new GuideDialog(window, entry.Page).ShowDialog(); };
            text.Children.Add(new TextBlock(more) { Margin = new Thickness(0, 10, 0, 0) });
        }
        var box = new Border { Style = Look.Style("Flyout"), Padding = new Thickness(16, 13, 16, 14), Child = text }; box.KeyDown += (_, k) => { if (k.Key == Key.Escape) { k.Handled = true; popup.IsOpen = false; } };
        popup.PlacementTarget = below; popup.Child = box; popup.IsOpen = true;
    }
}
