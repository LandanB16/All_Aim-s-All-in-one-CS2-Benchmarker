using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Shows what runs in the background. The user chooses what to close.</summary>
sealed class CloseAppsDialog : Dialog
{
    readonly List<(CheckBox Box, RunningApp App)> rows = new(); readonly CheckBox hide; readonly Button ok; readonly AppChoice last;

    public IReadOnlyList<RunningApp> Chosen => rows.Where(r => r.Box.IsChecked == true).Select(r => r.App).ToList();
    public bool HideOthers => hide.IsChecked == true;

    /// <summary>What the next time begins with.</summary>
    public AppChoice Choice => last.With(HideOthers, rows.Select(r => new KeyValuePair<string, bool>(r.App.Name, r.Box.IsChecked == true)));

    /// <param name="last">What was chosen the last time. An app that is new begins ticked when it has no window.</param>
    public CloseAppsDialog(Window owner, IReadOnlyList<RunningApp> apps, AppChoice? last = null) : base(owner)
    {
        this.last = last ??= new AppChoice();
        Title = "Close background apps"; Width = 580; Height = 660; MaxHeight = SystemParameters.WorkArea.Height;
        List<RunningApp> close = apps.Where(a => a.Keep == null).OrderBy(a => a.HasWindow).ThenByDescending(a => a.Megabytes).ToList();

        var list = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
        foreach (RunningApp a in close)
        {
            var line = new DockPanel(); var size = new TextBlock { Text = Size(a.Megabytes), Style = Look.Style("Caption"), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(size, Dock.Right);
            line.Children.Add(size); line.Children.Add(new TextBlock { Text = a.Title + (a.HasWindow ? "  (open on your screen)" : ""), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0) });
            var box = new CheckBox { IsChecked = last.Apps.TryGetValue(a.Name, out bool ticked) ? ticked : !a.HasWindow, Content = line, ToolTip = Tip(Describe(a)), HorizontalContentAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(box, a.Title);
            rows.Add((box, a)); list.Children.Add(box);
        }
        if (close.Count == 0) list.Children.Add(Text("Nothing runs that could be closed.", "Note", new Thickness(0, 6, 0, 6)));

        TextBlock head = Text(close.Count > 0 ? "Choose what to close" : "No background apps are running", "Title", new Thickness(0, 0, 0, 6)); head.FontSize = 19;
        TextBlock about = Text("They come back when you press the button again or close the benchmark. Save your work first. Point at an app to see how it is closed.", "Note", new Thickness(0, 0, 0, 14));
        List<string> kept = apps.Where(a => a.Keep is not null and not AppFinder.PartOfWindows and not AppFinder.Protected).Select(a => $"{a.Title} ({a.Keep})").Distinct().ToList();
        TextBlock stays = Text($"Always stays open: Windows{string.Concat(kept.Select(k => ", " + k))}.", "Note", new Thickness(0, 14, 0, 6));
        stays.ToolTip = Tip("These are never closed. Windows and drivers need theirs, Steam starts CS2, closing an anti-cheat can block you from playing, overclocking and fan tools hold your settings, and a terminal may be working on something.");
        hide = new CheckBox { IsChecked = last.Hide, Margin = new Thickness(0, 6, 0, 4), Content = new TextBlock { Text = "Hide the windows and icons of everything that stays open", TextWrapping = TextWrapping.Wrap } };
        TextBlock warning = Text("Save your work before you turn this on. An app whose window cannot be hidden is closed too, by force if needed.", "Note", new Thickness(28, 0, 0, 18));
        hide.ToolTip = Tip("Minimizes every window you can see and moves the icons beside the clock behind the arrow. Nothing is closed by that.\n\nA window that is still visible afterwards gets a normal request to close. After 4 seconds its app is ended by force. The apps under 'Always stays open' are only minimized.");

        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; ok = Answer("", true); ok.MinWidth = 140; ok.Click += delegate { DialogResult = true; };
        foreach (CheckBox box in rows.Select(r => r.Box).Append(hide)) { box.Checked += delegate { Update(); }; box.Unchecked += delegate { Update(); WindowChrome.SetIsHitTestVisibleInChrome(box, true); }; }

        var bottom = new StackPanel(); foreach (UIElement e in new UIElement[] { stays, hide, warning, Row(cancel, ok) }) bottom.Children.Add(e);
        var top = new StackPanel(); top.Children.Add(head); top.Children.Add(about);
        var all = new DockPanel { Margin = new Thickness(26, 22, 26, 24) }; DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        all.Children.Add(top); all.Children.Add(bottom); all.Children.Add(new Border { Style = Look.Style("Inner"), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } });
        Content = Framed(all); Update();
    }

    void Update() { int n = Chosen.Count; ok.Content = n > 0 ? $"Close {n} {(n == 1 ? "app" : "apps")}" : HideOthers ? "Only hide" : "Close"; ok.IsEnabled = n > 0 || HideOthers; }

    static string Size(long megabytes) => megabytes >= 1000 ? $"{Core.Numbers.Show(megabytes / 1000.0, "0.0")} GB" : $"{megabytes} MB";

    static TextBlock Tip(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 400 };

    static string Describe(RunningApp a) =>
        $"{a.Name}, {a.Processes.Count} {(a.Processes.Count == 1 ? "process" : "processes")}\n{a.Path}\n\n" + (a.HasWindow
            ? "Open on your screen. It gets a normal request to close and may ask you to save something. This step does not force it."
            : "Runs in the background. It gets a normal request to close. It is ended by force only if it ignores that and does nothing for 10 seconds. If it is still busy after 30 seconds, it stays open.")
        + "\n\nIt is started again when you bring the apps back. Chats, downloads, syncing or sounds of this app stop until then.";
}
