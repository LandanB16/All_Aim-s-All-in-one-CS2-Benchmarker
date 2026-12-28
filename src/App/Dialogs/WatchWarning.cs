using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Says what happens before a demo opens in CS2: the game runs without VAC, and a window lies above it.</summary>
sealed class WatchWarning : Dialog
{
    internal readonly CheckBox Overlay, Never; internal readonly Button Accept;

    readonly WatchChoice before;
    public WatchWarning(Window owner, WatchChoice choice) : base(owner)
    {
        before = choice;
        SizeToContent = SizeToContent.Height; Width = 500; TextBlock title = Text("Before your demo opens in CS2", "Title", new Thickness(0, 0, 0, 12)); title.FontSize = 19; Accept = Answer("Open the demo", true); Accept.Click += delegate { DialogResult = true; };
        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; StackPanel row = Row(cancel, Accept); row.Margin = new Thickness(0, 22, 0, 0); var parts = new StackPanel { Margin = new Thickness(26, 22, 26, 24) }; parts.Children.Add(title);
        foreach (string t in new[]
        {
            "CS2 starts with -insecure, so VAC is off and you cannot join a match. Close CS2 and start it again before you play.",
            "It opens in Fullscreen Windowed, so that the overlay is visible above it, whatever you use in your matches. Your own CS2 settings stay as they are.",
            "The overlay shows latency, CPU and GPU load above the game. It is a window of its own, reads nothing out of CS2 and changes nothing in it. It only shows while you watch a demo from here, and never in a match.",
            "We cannot say how every anti-cheat sees an overlay. Close the demo and this app before you start FACEIT or another anti-cheat."
        }) { TextBlock line = Text(t, "Note", new Thickness(0, 0, 0, 10)); line.FontSize = 13.5; line.LineHeight = 20; parts.Children.Add(line); }
        Overlay = Box("Show the overlay", choice.Overlay); Never = Box("Do not show this again", false); parts.Children.Add(Overlay); parts.Children.Add(Never); parts.Children.Add(row); Content = Framed(parts); Loaded += delegate { Accept.Focus(); };
    }

    static CheckBox Box(string text, bool on) { var b = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 6, 0, 0) }; AutomationProperties.SetName(b, text); System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true); return b; }

    public WatchChoice Choice => before with { Overlay = Overlay.IsChecked == true, Warn = Never.IsChecked != true };
}
