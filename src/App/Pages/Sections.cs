using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Pages;

/// <summary>What a page puts into the title bar of the window: what it is about, for example the two tests that are compared.</summary>
interface ITopBar { UIElement? TopBar { get; } }

/// <summary>A page with an eclipse, whose light breathes with the sky.</summary>
interface IEclipsePage { UIElement Breath { get; } }

/// <summary>A part of a page that has buttons for the row with the names of the parts.</summary>
interface IToolRow { UIElement ToolRow { get; } }

/// <summary>Two or three parts that answer the same question, on one page. A part is only made when it is wanted.</summary>
sealed class Sections : UserControl, ITopBar
{
    readonly List<(string Name, Func<UserControl> Make)> parts; readonly Dictionary<string, AdornerDecorator> made = new(); readonly Border host = new(), tools = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; readonly ListBox names = new() { Style = Look.Style("Segments"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };

    public Sections(string title, params (string Name, Func<UserControl> Make)[] parts)
    {
        this.parts = parts.ToList(); AutomationProperties.SetName(names, title); foreach ((string name, _) in parts) names.Items.Add(name);
        names.SelectionChanged += delegate { if (names.SelectedItem is string name) Open(name); };
        var head = new DockPanel { Margin = new Thickness(0, 10, 0, 14), MinHeight = 34 }; DockPanel.SetDock(names, Dock.Left); head.Children.Add(names); head.Children.Add(tools); var rows = new DockPanel(); DockPanel.SetDock(head, Dock.Top); rows.Children.Add(head); rows.Children.Add(host);
        var all = new Grid(); all.Children.Add(new Veil { Margin = new Thickness(0, 14, 0, 26) }); all.Children.Add(rows); Content = all; names.SelectedIndex = 0;
    }

    /// <summary>Another part is shown, so the title bar can need something else.</summary>
    public event Action? Changed;
    public UIElement? TopBar => (Now as ITopBar)?.TopBar;
    public UserControl? Now => (host.Child as AdornerDecorator)?.Child as UserControl;
    /// <summary>The parts that were opened already.</summary>
    public IEnumerable<UserControl> Made => made.Values.Select(m => (UserControl)m.Child);
    public ListBox Names => names;

    void Open(string name)
    {
        if (!made.TryGetValue(name, out AdornerDecorator? page)) made[name] = page = new AdornerDecorator { Style = Look.Style("Page"), Child = parts.First(p => p.Name == name).Make() };
        host.Child = page; tools.Child = null; tools.Child = (page.Child as IToolRow)?.ToolRow; Changed?.Invoke();
    }

    public UserControl Show(string name) { names.SelectedItem = name; return Now!; }

    /// <summary>A part can be switched off in the settings. With a single one left there is nothing to choose.</summary>
    public void Offer(string name, bool on)
    {
        if (!on && Equals(names.SelectedItem, name)) names.SelectedIndex = 0;
        if (on && !names.Items.Contains(name)) names.Items.Add(name); else if (!on) names.Items.Remove(name);
        names.Visibility = names.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }
}
