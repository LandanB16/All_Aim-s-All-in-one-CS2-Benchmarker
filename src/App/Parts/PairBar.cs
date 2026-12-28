using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Shell;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>Which two tests a page is about, in the title bar of the window. It is the same on Compare and on Graphs, and changing it on one changes the other.</summary>
sealed class PairBar : StackPanel
{
    readonly AppModel model; readonly Ellipse dotBefore = Dot("Before", new Thickness(6, 0, 8, 0)), dotAfter = Dot("After", new Thickness(18, 0, 8, 0)); readonly bool ownColors; readonly TextBlock runsBefore = Count(), runsAfter = Count(); bool filling;
    public ListBox Which { get; } = new() { Style = Look.Style("Segments"), VerticalAlignment = VerticalAlignment.Center };
    public ComboBox Before { get; } = Names("Before");
    public ComboBox After { get; } = Names("After");

    /// <param name="ownColors">The dots have the colors of the two sets, as in the graphs, and not those of before and after.</param>
    public PairBar(AppModel model, bool ownColors = false)
    {
        this.model = model; this.ownColors = ownColors; Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Left; WindowChrome.SetIsHitTestVisibleInChrome(this, true); AutomationProperties.SetName(Which, "Test");
        foreach (string name in new[] { "Dust2", "Demo round" }) Which.Items.Add(new ListBoxItem { Content = name });
        foreach (UIElement e in new UIElement[] { Which, dotBefore, Before, runsBefore, dotAfter, After, runsAfter }) Children.Add(e);
        Which.SelectionChanged += delegate { if (!filling && Which.SelectedIndex >= 0) model.UsePair(Which.SelectedIndex == 1 ? TestKind.Demo : TestKind.Dust2); };
        foreach (ComboBox b in new[] { Before, After }) b.SelectionChanged += delegate { if (!filling && Before.SelectedItem is string x && After.SelectedItem is string y) model.UsePair(model.PairTest, x, y); };
        model.PairChanged += Fill; Fill();
    }

    static TextBlock Count() => new() { Style = Look.Style("Caption"), Foreground = Look.Brush("Quiet"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    static Ellipse Dot(string color, Thickness margin) => new() { Width = 9, Height = 9, Fill = Look.Brush(color), VerticalAlignment = VerticalAlignment.Center, Margin = margin };
    static ComboBox Names(string name) { var b = new ComboBox { MinWidth = 96, MaxWidth = 210, Height = 30, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, name); return b; }

    /// <summary>The user gave a set another color.</summary>
    public void ShowColors() { if (ownColors && model.Pair is (string a, string b)) { dotBefore.Fill = Look.Frozen(model.ColorOf(model.PairTest, a)); dotAfter.Fill = Look.Frozen(model.ColorOf(model.PairTest, b)); } }

    void Fill()
    {
        ShowColors(); filling = true;
        try
        {
            TestKind test = model.PairTest; Which.SelectedIndex = test == TestKind.Demo ? 1 : 0; IReadOnlyList<string> names = model.Comparable(test); Before.ItemsSource = names; After.ItemsSource = names; (string Before, string After)? pair = model.PairOf(test);
            Before.SelectedItem = pair?.Before; After.SelectedItem = pair?.After; foreach (UIElement e in Children.OfType<UIElement>().Where(e => e != Which)) e.Visibility = names.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ((ListBoxItem)Which.Items[0]).IsEnabled = test == TestKind.Dust2 || model.Comparable(TestKind.Dust2).Count > 0; ((ListBoxItem)Which.Items[1]).IsEnabled = test == TestKind.Demo || model.Comparable(TestKind.Demo).Count > 0;
            foreach ((TextBlock at, string? label) in new[] { (runsBefore, pair?.Before), (runsAfter, pair?.After) }) at.Text = model.SetOf(test, label)?.Runs.Count is int n ? n == 1 ? "1 run" : $"{n} runs" : "no scored run";
        }
        finally { filling = false; }
    }

    protected override Size MeasureOverride(Size room)
    {
        bool wide = room.Width > 640; runsBefore.Visibility = runsAfter.Visibility = wide && Before.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed; double most = double.IsInfinity(room.Width) ? 210 : Math.Max(96, Math.Min(210, (room.Width - (wide ? 330 : 220)) / 2)); Before.MaxWidth = After.MaxWidth = most;
        return base.MeasureOverride(room);
    }
}
