using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>
/// One setting in a long list: its name, its question mark, in words how it stands, and what it is set with. It says whether it was changed and can be put back alone. When it does
/// nothing at the moment it is gray and says why, and a wrong value is named right here.
/// </summary>
sealed class SettingRow : Border
{
    readonly TextBlock name, state = new() { Style = Look.Style("Note") }; readonly Run says = new(); readonly Hyperlink back; readonly FrameworkElement editor; readonly bool wide;

    public string Key { get; }
    public string Title { get; }
    /// <summary>What the search looks in first: the name, and what can be chosen.</summary>
    public string Names { get; }
    /// <summary>The same with what its question mark says.</summary>
    public string Words { get; }
    /// <summary>What gets the keyboard, and what a screen reader reads.</summary>
    public Control Box { get; }
    /// <summary>How the setting stands, in words.</summary>
    public string State => says.Text;
    public bool IsIdle { get; private set; }

    /// <summary>The editor is so small that it stays beside the name in a narrow list too.</summary>
    public bool Slim { get; init; }
    /// <summary>Shows the value of now in the box.</summary>
    public Action Show { get; init; } = delegate { };
    public Func<bool> IsChanged { get; init; } = () => false;
    public Action PutBack { get; init; } = delegate { };
    /// <summary>What is said while nothing is wrong, by whether it was changed.</summary>
    public Func<bool, string> Say { get; init; } = changed => changed ? "Changed." : "Standard";
    /// <summary>Why it does nothing with the other settings, or null.</summary>
    public Func<string?> Idle { get; init; } = () => null;

    /// <param name="topic">What its question mark explains. Null for what explains itself.</param>
    /// <param name="wide">The editor needs the whole width, so it stands under the name.</param>
    /// <param name="words">More words for the search.</param>
    public SettingRow(string key, string title, string? topic, Control box, FrameworkElement editor, bool wide = false, string words = "")
    {
        Key = key; Title = title; Box = box; this.editor = editor; this.wide = wide; string help = topic == null ? "" : Guide.Of(topic).Text; Names = $"{title} {words}"; Words = $"{Names} {help}"; BorderBrush = Look.Brush("Line"); BorderThickness = new Thickness(0, 1, 0, 0); Padding = new Thickness(0, 13, 0, 13); MinHeight = 62;
        name = new TextBlock { Text = title, Style = Look.Style("Plain"), FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; var head = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
        if (topic != null) { Button mark = Help.MarkFor(topic); mark.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(mark, Dock.Right); head.Children.Add(mark); Help.SetTopic(box, topic); AutomationProperties.SetHelpText(box, help); } head.Children.Add(name);
        if (AutomationProperties.GetName(box).Length == 0) AutomationProperties.SetName(box, title);
        back = new Hyperlink(new Run("Put back")) { Foreground = Look.Brush("Ink"), FocusVisualStyle = Look.Style("Focus") }; AutomationProperties.SetName(back, $"Put back: {title}"); back.Click += delegate { PutBack(); Box.Focus(); }; state.Inlines.Add(says); // the link goes away, so the keyboard has to be somewhere
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; texts.Children.Add(head); texts.Children.Add(state); editor.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.Children.Add(texts); grid.Children.Add(editor); Child = grid; Stack(false);
    }

    /// <summary>In a narrow list everything stands under its name.</summary>
    public void Stack(bool narrow)
    {
        bool under = narrow && !Slim || wide; Grid.SetRow(editor, under ? 1 : 0); Grid.SetColumn(editor, under ? 0 : 1); Grid.SetColumnSpan(editor, under ? 2 : 1); editor.HorizontalAlignment = wide ? HorizontalAlignment.Stretch : under ? HorizontalAlignment.Left : HorizontalAlignment.Right; editor.Margin = under ? new Thickness(0, 8, 0, 0) : new Thickness(20, 0, 0, 0);
    }

    /// <summary>Says how the setting stands now.</summary>
    /// <param name="wrong">What is wrong with what stands in the box, or null.</param>
    public void Tell(string? wrong)
    {
        string? idle = Idle(); bool changed = IsChanged(); IsIdle = idle != null; if (idle != null) wrong = null; // what does nothing cannot be wrong
        says.Text = wrong != null ? wrong.TrimEnd('.') + "." : idle != null ? $"Does nothing now. {idle}{(changed ? " Changed." : "")}" : Say(changed); state.Foreground = Look.Brush(wrong != null ? "Alert" : idle != null ? "Quiet" : changed ? "Ink" : "Muted");
        editor.IsEnabled = name.IsEnabled = idle == null; AutomationProperties.SetItemStatus(Box, says.Text); bool offer = changed || wrong != null; if (offer == state.Inlines.Contains(back)) return;
        if (offer) { state.Inlines.Add(new Run("  ")); state.Inlines.Add(back); } else while (state.Inlines.Count > 1) state.Inlines.Remove(state.Inlines.LastInline);
    }

    /// <summary>As if the link was clicked, for the tests.</summary>
    internal void ClickPutBack() { if (!state.Inlines.Contains(back)) throw new InvalidOperationException($"{Title} cannot be put back"); back.DoClick(); }
}
