using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Everything that can be set for a recording and is not on the page itself. The rows are made from <see cref="VideoOptions.All"/>.</summary>
sealed class RecordOptionsDialog : Dialog
{
    /// <summary>One row. It is gray while it does nothing with the other choices.</summary>
    sealed record Line(VideoOption Option, FrameworkElement Row, Action Show);

    const string Other = "Something else ..."; readonly VideoRecorder recorder; readonly List<Line> lines = new(); readonly Dictionary<string, string> wrong = new(); readonly TextBlock problem; bool filling;
    internal readonly Button Accept, Reset; internal readonly TextBox Fps; internal readonly Dictionary<string, Control> Boxes = new(); internal readonly List<(PlayerLook Player, TextBox Name, CheckBox Kills, CheckBox Highlight, CheckBox Voice)> People = new();

    /// <summary>What the user has chosen.</summary>
    public VideoOptions Options { get; }
    public int Rate { get; private set; }
    public IReadOnlyList<PlayerLook> Players => People.Select(p => p.Player with { Name = p.Name.Text.Trim() == p.Player.Original ? "" : p.Name.Text.Trim(), Kills = p.Kills.IsChecked == true, Highlight = p.Highlight.IsChecked == true, Voice = p.Voice.IsChecked == true }).ToList();

    /// <param name="players">Everybody in the demo, or empty when none was chosen yet.</param>
    public RecordOptionsDialog(Window owner, VideoOptions options, int fps, VideoRecorder recorder, bool voices, IReadOnlyList<PlayerLook> players) : base(owner)
    {
        Options = options.Copy(); Rate = fps; this.recorder = recorder; Title = "Recording options"; Width = 720; Height = 760; MaxHeight = SystemParameters.WorkArea.Height; var list = new StackPanel { Margin = new Thickness(18, 0, 18, 16) };
        Fps = new TextBox { Text = $"{fps}", Width = 90, MaxLength = 4, HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(Fps, "Frames per second"); Fps.TextChanged += delegate { bool good = int.TryParse(Fps.Text.Trim(), out int n) && n is >= 1 and <= 1000; if (good) Rate = n; Check("fps", good ? null : "Frames per second: enter a number from 1 to 1000"); };
        foreach (IGrouping<string, VideoOption> group in VideoOptions.All.GroupBy(o => o.Group))
        {
            list.Children.Add(Text(group.Key, "Head", new Thickness(0, 18, 0, 6))); if (group.Key == VideoOptions.File) list.Children.Add(Row("Frames per second", Beside(Fps, ""), "Record.Size"));
            foreach (VideoOption o in group) { (FrameworkElement box, Action show) = Box(o); FrameworkElement row = Row(o.Name, box, o.Key); lines.Add(new Line(o, row, show)); list.Children.Add(row); }
        }
        list.Children.Add(Text("Players", "Head", new Thickness(0, 18, 0, 6))); list.Children.Add(PlayerRows(players, voices));

        TextBlock head = Text("Recording options", "Title", new Thickness(0, 0, 0, 4)); head.FontSize = 19; TextBlock about = Text($"What you do not change is as in CS Demo Manager. Gray options do nothing with your other choices{(recorder == VideoRecorder.Hlae ? "" : " or only work with HLAE")}.", "Note", new Thickness(0, 0, 0, 14));
        problem = Text("", "Note", new Thickness(0, 12, 0, 0)); problem.Foreground = Look.Brush("Alert"); AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Assertive);
        Button cancel = Answer("Cancel", false); cancel.IsCancel = true; Accept = Answer("Use these", true); Accept.Click += delegate { DialogResult = true; }; Reset = Answer("Back to standard", false); Reset.Margin = default; Reset.Click += delegate { Options.Reset(); wrong.Clear(); ShowAll(); };
        var bottom = new DockPanel { Margin = new Thickness(0, 18, 0, 0) }; DockPanel.SetDock(Reset, Dock.Left); bottom.Children.Add(Reset); bottom.Children.Add(Row(cancel, Accept));
        var all = new DockPanel { Margin = new Thickness(26, 22, 26, 24) }; foreach (FrameworkElement e in new FrameworkElement[] { head, about }) { DockPanel.SetDock(e, Dock.Top); all.Children.Add(e); } foreach (FrameworkElement e in new FrameworkElement[] { bottom, problem }) { DockPanel.SetDock(e, Dock.Bottom); all.Children.Add(e); }
        all.Children.Add(new Border { Style = Look.Style("Inner"), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } }); Content = Framed(all); ShowAll();
    }

    static FrameworkElement Row(string name, FrameworkElement box, string topic)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), MinHeight = 32 }; TextBlock label = Text(name, "Plain", new Thickness(0, 0, 12, 0)); label.Width = 200; label.VerticalAlignment = VerticalAlignment.Center; Button mark = Help.MarkFor(topic); mark.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(label, Dock.Left); DockPanel.SetDock(mark, Dock.Right); row.Children.Add(label); row.Children.Add(mark); row.Children.Add(box); return row;
    }

    static FrameworkElement Beside(FrameworkElement box, string unit) { var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(box); if (unit.Length > 0) { TextBlock t = Text(unit, "Note", new Thickness(10, 0, 0, 0)); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t); } return row; }

    void Take(VideoOption o, string value) { if (filling) return; Check(o.Key, Options.Set(o.Key, value)); ShowAll(o.Key); }

    void Check(string key, string? what) { if (what == null) wrong.Remove(key); else wrong[key] = what; ShowProblem(); }

    void ShowProblem()
    {
        // what is gray cannot be wrong
        string text = wrong.Where(w => VideoOptions.All.All(o => o.Key != w.Key) || Options.Counts(w.Key, recorder)).Select(w => w.Value).FirstOrDefault() ?? Options.Problem ?? ""; Look.Tell(problem, text); problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Accept.IsEnabled = text.Length == 0; Reset.IsEnabled = Options.Changes + wrong.Count > 0;
    }

    /// <param name="except">The row in which the user is just writing.</param>
    void ShowAll(string? except = null)
    {
        filling = true; foreach (Line l in lines) { if (l.Option.Key != except) l.Show(); l.Row.IsEnabled = Options.Counts(l.Option.Key, recorder); } filling = false; ShowProblem();
    }

    (FrameworkElement, Action) Box(VideoOption o)
    {
        void Known(Control c) { AutomationProperties.SetName(c, o.Name); AutomationProperties.SetHelpText(c, o.Help); Help.SetTopic(c, o.Key); Boxes[o.Key] = c; WindowChrome.SetIsHitTestVisibleInChrome(c, true); }
        switch (o.Kind)
        {
            case OptionKind.Switch:
                var tick = new CheckBox { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }; Known(tick); tick.Click += delegate { Take(o, tick.IsChecked == true ? "true" : "false"); }; return (tick, () => tick.IsChecked = Options.On(o.Key));
            case OptionKind.Number:
                var number = new TextBox { Width = 90, MaxLength = 7 }; Known(number); number.TextChanged += delegate { Take(o, number.Text); }; return (Beside(number, o.Unit), () => number.Text = Options[o.Key]);
            case OptionKind.Choice:
                var choice = new ComboBox { Width = 290, HorizontalAlignment = HorizontalAlignment.Left }; Known(choice); var typed = new TextBox { Width = 290, MaxLength = 40, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed }; AutomationProperties.SetName(typed, $"{o.Name}, as FFmpeg calls it");
                var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; both.Children.Add(choice); both.Children.Add(typed); IReadOnlyList<(string Value, string Name)> all = Array.Empty<(string, string)>();
                choice.SelectionChanged += delegate { if (filling || choice.SelectedIndex < 0) return; bool own = choice.SelectedIndex >= all.Count; typed.Visibility = own ? Visibility.Visible : Visibility.Collapsed; if (own) { typed.Text = Options[o.Key]; typed.Focus(); typed.SelectAll(); } else Take(o, all[choice.SelectedIndex].Value); };
                typed.TextChanged += delegate { Take(o, typed.Text); };
                return (both, () => { all = Options.Choices(o.Key); choice.Items.Clear(); foreach ((_, string name) in all) choice.Items.Add(name); if (o.Free) choice.Items.Add(Other); choice.SelectedIndex = Enumerable.Range(0, all.Count).First(i => all[i].Value == Options[o.Key]); typed.Visibility = Visibility.Collapsed; });
            default:
                var text = new TextBox { MaxLength = 400, VerticalAlignment = VerticalAlignment.Center }; Known(text); text.TextChanged += delegate { Take(o, text.Text); }; if (o.Kind == OptionKind.Text) return (text, () => text.Text = Options[o.Key]);
                var browse = new Button { Content = "Browse", Height = 32, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 0, 12, 0) }; AutomationProperties.SetName(browse, $"Choose: {o.Name}"); DockPanel.SetDock(browse, Dock.Right); var row = new DockPanel(); row.Children.Add(browse); row.Children.Add(text);
                browse.Click += delegate
                {
                    if (o.Kind == OptionKind.File) { string name = o.Key == VideoOptions.HlaeFile ? "HLAE.exe" : "ffmpeg.exe"; var d = new Microsoft.Win32.OpenFileDialog { Filter = $"{name}|{name}|Programs (*.exe)|*.exe" }; if (d.ShowDialog(this) == true) text.Text = d.FileName; }
                    else try { if (FolderDialog.Ask(this, o.Name, text.Text) is string folder) text.Text = folder; } catch (System.Runtime.InteropServices.COMException) { Check(o.Key, "Windows could not show its folder dialog. Type the folder instead"); }
                };
                return (row, () => text.Text = Options[o.Key]);
        }
    }

    FrameworkElement PlayerRows(IReadOnlyList<PlayerLook> players, bool voices)
    {
        if (players.Count == 0) return Text("Choose a demo first. Then you can rename its players here, hide or highlight their kills, and mute them.", "Note", default); bool hlae = recorder == VideoRecorder.Hlae;
        var all = new StackPanel(); all.Children.Add(Text($"For this demo only. {(hlae ? "" : "Names and kills need HLAE. ")}{(voices ? "" : "Voices need \"Player voices\" on the page.")}".TrimEnd(), "Note", new Thickness(0, 0, 0, 8)));
        foreach (PlayerLook p in players)
        {
            CheckBox Tick(string text, bool on, bool can) { var c = new CheckBox { Content = text, IsChecked = on, IsEnabled = can, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(c, $"{text}: {p.Original}"); return c; }
            var name = new TextBox { Text = p.Shown, Width = 230, MaxLength = 40, IsEnabled = hlae, ToolTip = $"In the demo: {p.Original}" }; AutomationProperties.SetName(name, $"Name of {p.Original}"); CheckBox kills = Tick("Kills", p.Kills, hlae), highlight = Tick("Highlight", p.Highlight, hlae), voice = Tick("Voice", p.Voice, voices);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) }; foreach (UIElement e in new UIElement[] { name, kills, highlight, voice }) row.Children.Add(e); all.Children.Add(row); People.Add((p, name, kills, highlight, voice));
        }
        return all;
    }
}
