using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>
/// The second window while a demo plays in CS2: it moves through the demo, and marks the parts that are recorded afterwards. It opens on the second screen when there is one.
/// </summary>
sealed class WatchWindow : Dialog
{
    static readonly double[] Speeds = { 0.25, 0.5, 1, 2, 4 }; const double Step = 15; const int MarkKey = 1, PauseKey = 2;
    readonly IWatched game; readonly DemoMatch match; readonly string player; readonly double lead; readonly DemoClock clock; readonly Stopwatch time = Stopwatch.StartNew(); readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(200) }; int? viewed; bool closing;
    internal readonly DemoClips Clips; internal readonly TextBlock Place, About, Total; internal readonly Button Back, Hold, Forward, Whole, Mark, Make, Leave; internal readonly ListBox Rounds; internal readonly ComboBox Speed; internal readonly StackPanel List;

    /// <summary>Whether the marked parts are to be recorded when CS2 has closed.</summary>
    public bool Wanted { get; private set; }

    /// <param name="lead">How many seconds a whole round gets before and after it.</param>
    public WatchWindow(IWatched game, DemoMatch match, string player, double lead) : base(null)
    {
        this.game = game; this.match = match; this.player = player; this.lead = lead; Clips = new(match); clock = new(match.TickRate, match.LastTick > 0 ? match.LastTick : int.MaxValue); Title = "Watch and record"; Width = 390; Height = 700; MaxHeight = SystemParameters.WorkArea.Height; Topmost = true; ShowInTaskbar = true;
        T In<T>(T e, string name) where T : UIElement { AutomationProperties.SetName(e, name); WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; } Button Of(string text, string name, Action click) { Button b = In(new Button { Content = text, Height = 36 }, name); b.Click += delegate { click(); }; return b; }
        Place = Text("CS2 is opening the demo", "Title", new Thickness(0, 0, 0, 4)); Place.FontSize = 19; About = Text($"{DemoMatch.MapName(match.Map)}. It takes up to two minutes.", "Note", new Thickness(0, 0, 0, 14)); AutomationProperties.SetLiveSetting(About, AutomationLiveSetting.Polite);
        Back = Of($"\u2212{Step} s", $"{Step} seconds back", () => Jump(Now - (int)(Step * match.TickRate))); Hold = Of("Pause", "Pause or go on", Toggle); Forward = Of($"+{Step} s", $"{Step} seconds ahead", () => Jump(Now + (int)(Step * match.TickRate)));
        Speed = In(new ComboBox { ItemsSource = Speeds.Select(s => $"{Numbers.Show(s, "0.##")}x").ToList(), SelectedIndex = 2 }, "Speed"); Speed.SelectionChanged += delegate { double s = Speeds[Speed.SelectedIndex]; clock.Run(s, Seconds); game.Speed(s); }; var moves = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -8, 0) }; foreach (Control c in new Control[] { Back, Hold, Forward, Speed }) { c.Margin = new Thickness(0, 0, 8, 0); moves.Children.Add(c); }
        Rounds = In(new ListBox { Margin = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, BorderThickness = default, ItemContainerStyle = RoundLook(), ItemsSource = match.Rounds.Select(r => $"Round {r.Number}   {RecordPage.Minutes((r.To - r.From) / match.TickRate)}").ToList() }, "Rounds. Choose one to go there"); Rounds.SelectionChanged += delegate { if (Rounds.SelectedIndex >= 0 && !following) Jump((int)match.Rounds[Rounds.SelectedIndex].From); };
        Rounds.PreviewMouseLeftButtonUp += delegate { if (!clock.Jumping && Rounds.SelectedIndex is >= 0 and int i && Rounds.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem { IsMouseOver: true }) Jump((int)match.Rounds[i].From); }; // the round that is on is chosen already
        Whole = Of("Add this round", "Add this round to the video", () => { if (DemoClips.RoundAt(match, Now) is MatchRound r) Clips.Add(r, this.lead); ShowClips(); }); Mark = Of("Start here", "Start or end a part of the video here", MarkHere); Mark.ToolTip = "Ctrl+Alt+R, also while CS2 is in front"; Hold.ToolTip = "Ctrl+Alt+P, also while CS2 is in front";
        var adds = new UniformGrid { Rows = 1, Margin = new Thickness(0, 8, -8, 0) }; foreach (Button b in new[] { Whole, Mark }) { b.Margin = new Thickness(0, 0, 8, 0); adds.Children.Add(b); }
        List = new StackPanel(); Total = Text("", "Note", new Thickness(0, 8, 0, 12)); Leave = Of("Close CS2", "Close CS2 without a video", () => End(false)); Make = Of("Make video", "Close CS2 and make the video", () => End(true)); Make.Style = Look.Style("Primary"); Leave.Height = Make.Height = 40; Make.MinWidth = 150; Leave.MinWidth = 110; Make.Margin = new Thickness(10, 0, 0, 0);
        TextBlock Head(string text, double above) => Text(text, "Head", new Thickness(0, above, 0, 8)); Border Boxed(UIElement e) => new() { Style = Look.Style("Inner"), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = e, Padding = new Thickness(10, 6, 10, 6) } };
        var all = new Grid { Margin = new Thickness(22, 20, 22, 20) }; void Row1(UIElement e, double share = 0) { Grid.SetRow(e, all.RowDefinitions.Count); all.RowDefinitions.Add(new RowDefinition { Height = share > 0 ? new GridLength(share, GridUnitType.Star) : GridLength.Auto }); all.Children.Add(e); }
        Row1(Place); Row1(About); Row1(moves); Row1(Head("Go to a round", 16)); Row1(new Border { Style = Look.Style("Inner"), Padding = new Thickness(6), Child = Rounds }, 3); Row1(Head("For the video", 16)); Row1(Boxed(List), 2); Row1(adds); Row1(Total); Row1(Row(Leave, Make)); Content = Framed(all);
        SourceInitialized += delegate { Listen(); }; timer.Tick += delegate { Follow(); }; timer.Start(); Closing += (_, e) => { if (!closing) { e.Cancel = true; End(false); } }; Closed += delegate { timer.Stop(); }; Enable(false); ShowClips();
    }

    /// <summary>A line of the rounds in the colors of the app. Those of Windows are made for a white list.</summary>
    static Style RoundLook()
    {
        var back = new FrameworkElementFactory(typeof(Border), "Back"); back.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent); back.SetValue(Border.CornerRadiusProperty, new CornerRadius(4)); back.SetValue(Border.PaddingProperty, new Thickness(10, 6, 10, 6)); back.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var look = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = back }; void When(DependencyProperty what, bool on, string color) => look.Triggers.Add(new Trigger { Property = what, Value = on, Setters = { new Setter(Border.BackgroundProperty, Look.Brush(color), "Back") } }); When(IsMouseOverProperty, true, "Raised"); When(ListBoxItem.IsSelectedProperty, true, "Hover");
        var style = new Style(typeof(ListBoxItem)); style.Setters.Add(new Setter(ForegroundProperty, Look.Brush("Ink"))); style.Setters.Add(new Setter(TemplateProperty, look)); style.Setters.Add(new Setter(FocusVisualStyleProperty, Look.Style("Focus"))); style.Triggers.Add(new Trigger { Property = IsEnabledProperty, Value = false, Setters = { new Setter(ForegroundProperty, Look.Brush("Quiet")) } }); return style;
    }

    double Seconds => time.Elapsed.TotalSeconds; int Now => clock.Tick(Seconds); bool following;
    void Enable(bool on) { foreach (Control c in new Control[] { Back, Hold, Forward, Speed, Rounds, Whole, Mark }) c.IsEnabled = on; }

    /// <summary>CS2 has said where it is.</summary>
    public void Arrive(int tick)
    {
        if (closing || leaving) return; bool first = !clock.Started; clock.Arrive(tick, Seconds); viewed = DemoClips.RoundAt(match, tick)?.Number; if (first) { Enable(true); About.Text = $"{DemoMatch.MapName(match.Map)}, {match.NameOf(player)}. Mark what you want to have as a video."; }
        Follow();
    }

    void Jump(int tick) { clock.Jump(tick); game.GoTo(clock.Tick(Seconds)); Follow(); }
    void Toggle() { if (!clock.Started) return; clock.Pause(!clock.Paused, Seconds); game.Pause(clock.Paused); Hold.Content = clock.Paused ? "Play" : "Pause"; Follow(); }
    void MarkHere() { if (!clock.Started || clock.Jumping) return; Clips.Mark(Now); ShowClips(); }

    /// <summary>Shows where the demo is. CS2 shows somebody else after a death, so each new round brings the player back.</summary>
    void Follow()
    {
        if (!clock.Started || leaving) return; int now = Now; Place.Text = clock.Jumping ? "Going there ..." : DemoClips.Place(match, now) + (clock.Paused ? ", paused" : ""); Mark.IsEnabled = !clock.Jumping; if (clock.Jumping || DemoClips.RoundAt(match, now) is not MatchRound r) return;
        if (r.Number != viewed && now >= r.From - 3 * match.TickRate) { viewed = r.Number; game.View(); }
        int i = match.Rounds.ToList().IndexOf(r); if (Rounds.SelectedIndex != i) { following = true; Rounds.SelectedIndex = i; Rounds.ScrollIntoView(Rounds.SelectedItem); following = false; }
    }

    void ShowClips()
    {
        List.Children.Clear(); Mark.Content = Clips.Open == null ? "Start here" : "End here"; if (Clips.Open is int from) List.Children.Add(Text($"{DemoClips.Place(match, from)} until ...", "Plain", new Thickness(0, 5, 0, 5)));
        foreach (DemoClip c in Clips.All)
        {
            var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) }; var away = new Button { Content = "Remove", Padding = new Thickness(8, 2, 8, 2) }; AutomationProperties.SetName(away, $"Remove {c.Name}"); away.Click += delegate { Clips.Remove(c); ShowClips(); }; DockPanel.SetDock(away, Dock.Right); line.Children.Add(away);
            TextBlock name = Text($"{c.Name}  ({RecordPage.Minutes((c.To - c.From) / match.TickRate)})", "Plain", default); name.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(name); List.Children.Add(line);
        }
        if (List.Children.Count == 0) List.Children.Add(Text("Nothing yet. Add a whole round, or press Start here and End here while you watch.", "Note", new Thickness(0, 5, 0, 5)));
        var parts = Clips.Parts(); Make.IsEnabled = parts.Count > 0 && Clips.Open == null; Total.Text = parts.Count == 0 ? "The video is made with the settings of the Record page." : $"{RecordPage.Minutes(VideoRequest.Seconds(parts, match.TickRate))} min of video. CS2 closes, then it plays these parts once more to record them.";
    }

    bool leaving;
    void End(bool make) { if (leaving) return; leaving = true; Wanted = make; Enable(false); Leave.IsEnabled = Make.IsEnabled = false; Place.Text = "Closing CS2"; game.Quit(); }

    /// <summary>CS2 is closed, so this window can go too.</summary>
    public void Finish() { closing = true; Close(); }

    // ---------- keys that also work while CS2 is in front ----------

    void Listen()
    {
        const uint Alt = 1, Control = 2, Once = 0x4000; const int HotKey = 0x312; IntPtr h = new WindowInteropHelper(this).Handle; Screens.RegisterHotKey(h, MarkKey, Alt | Control | Once, 'R'); Screens.RegisterHotKey(h, PauseKey, Alt | Control | Once, 'P'); // when another program has them, the buttons still work
        HwndSource.FromHwnd(h)!.AddHook((IntPtr _, int message, IntPtr id, IntPtr _, ref bool handled) => { if (message == HotKey) { handled = true; if (id == (IntPtr)MarkKey) MarkHere(); else if (id == (IntPtr)PauseKey) Toggle(); } return IntPtr.Zero; });
        Closed += delegate { Screens.UnregisterHotKey(h, MarkKey); Screens.UnregisterHotKey(h, PauseKey); };
    }

    /// <summary>On the second screen, or at the right edge of the only one.</summary>
    public void PlaceBesideGame()
    {
        List<(Screens.Area Whole, Screens.Area Work)> all = Screens.All(); if (all.Count == 0) return; Screens.Area a = all[all.Count > 1 ? 1 : 0].Work; double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1; int width = (int)(ActualWidth * scale), height = (int)(ActualHeight * scale);
        Screens.Move(this, all.Count > 1 ? a.Left + (a.Width - width) / 2 : a.Right - width - 16, a.Top + Math.Max(0, (a.Height - height) / 2));
    }
}
