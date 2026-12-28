using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Asks for another name. It stays open until the name can be used.</summary>
sealed class NameDialog : Dialog
{
    internal readonly TextBox Box; internal readonly Button Accept; readonly TextBlock problem;

    /// <param name="use">Uses the name. Returns what is wrong with it, or null when it worked.</param>
    public NameDialog(Window owner, string head, string text, string name, Func<string, string?> use) : base(owner)
    {
        SizeToContent = SizeToContent.Height; Width = 440; TextBlock title = Text(head, "Title", new Thickness(0, 0, 0, 10)); title.FontSize = 19; Box = new TextBox { Text = name, MaxLength = 60 }; AutomationProperties.SetName(Box, "Name");
        problem = Text("", "Note", new Thickness(0, 8, 0, 0)); problem.Foreground = Look.Brush("Alert"); AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Assertive);
        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; Accept = Answer("Rename", true); Accept.Click += delegate { if (use(Box.Text.Trim()) is string wrong) { Look.Tell(problem, wrong); Box.Focus(); } else Close(); };
        StackPanel row = Row(cancel, Accept); row.Margin = new Thickness(0, 22, 0, 0); var parts = new StackPanel { Margin = new Thickness(26, 22, 26, 24) };
        foreach (UIElement e in new UIElement[] { title, Text(text, "Note", new Thickness(0, 0, 0, 12)), Box, problem, row }) parts.Children.Add(e);
        Content = Framed(parts); Loaded += delegate { Box.Focus(); Box.SelectAll(); };
    }
}
