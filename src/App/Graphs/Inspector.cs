using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>Everything about the frame the user clicked on: how long it took, what the CPU and GPU did meanwhile, and what most likely was the limit.</summary>
sealed class Inspector : Border
{
    readonly GraphState state; readonly StackPanel body = new() { Margin = new Thickness(18, 14, 18, 18) };

    public Inspector(GraphState state)
    {
        this.state = state; Style = Look.Style("Card"); Width = 292; Margin = new Thickness(14, 0, 0, 0); Visibility = Visibility.Collapsed;
        Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Focusable = false }; AutomationProperties.SetName(this, "Chosen frame"); AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        state.PickedChanged += Update; state.LimitsChanged += Update; state.RunsChanged += Update; // the number of stutters and the color can be others then
    }

    /// <summary>WPF tells a screen reader nothing about a Border.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer : FrameworkElementAutomationPeer { public Peer(Inspector i) : base(i) { } protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group; protected override string GetClassNameCore() => nameof(Inspector); }

    static TextBlock Text(string text, string style, double above = 0) => new() { Text = text, Style = Look.Style(style), Margin = new Thickness(0, above, 0, 0), TextWrapping = TextWrapping.Wrap };

    static Button IconButton(string icon, string name, Action click)
    {
        var b = new Button { Style = Look.Style("IconButton"), Content = new System.Windows.Shapes.Path { Style = Look.Style("Icon"), Data = Look.Icon(icon) }, ToolTip = name }; AutomationProperties.SetName(b, name); b.Click += delegate { click(); }; return b;
    }

    /// <summary>Where the note about the chosen frame is written.</summary>
    internal TextBox? NoteBox { get; private set; }

    void Update()
    {
        Visibility = state.Picked != null ? Visibility.Visible : Visibility.Collapsed; body.Children.Clear(); NoteBox = null; if (state.Picked is not PickedFrame p) return;
        FrameDetails d = p.Run.Data.Details(p.Index);

        var head = new DockPanel(); Button close = IconButton("Close", "Close", () => state.Pick(null)); close.Margin = new Thickness(0, -4, -8, 0); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
        var name = new StackPanel { Orientation = Orientation.Horizontal }; name.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Look.Frozen(state.Runs.FirstOrDefault(r => r.Data == p.Run.Data)?.Color ?? p.Run.Color), Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        name.Children.Add(new TextBlock { Text = p.Run.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190, VerticalAlignment = VerticalAlignment.Center }); head.Children.Add(name); body.Children.Add(head);
        body.Children.Add(Text($"Frame {Numbers.Show(d.Index + 1, "N0")} at {Units.Seconds(d.Seconds)}", "Caption", 2));

        TextBlock big = Text(Units.Ms(d.FrameMs), "Title", 14); big.FontSize = 32; body.Children.Add(big);
        body.Children.Add(Text(d.Times >= 1.5 ? $"{Numbers.Show(d.Times, "0.0")} times as long as usual here ({Units.Ms(d.UsualMs)})" : $"About as long as usual here ({Units.Ms(d.UsualMs)})", "Note"));

        double most = Math.Max(d.FrameMs, Math.Max(double.IsNaN(d.CpuMs) ? 0 : d.CpuMs, double.IsNaN(d.GpuMs) ? 0 : d.GpuMs)); var bars = new StackPanel { Margin = new Thickness(0, 16, 0, 0) }; body.Children.Add(bars);
        bars.Children.Add(Bar("Frame", d.FrameMs, most, Look.Brush("Muted"))); bars.Children.Add(Bar("CPU", d.CpuMs, most, Look.Brush(d.Limit == FrameLimit.Cpu ? "Fire" : "Strong"))); bars.Children.Add(Bar("GPU", d.GpuMs, most, Look.Brush(d.Limit == FrameLimit.Gpu ? "Fire" : "Strong")));
        body.Children.Add(Text(d.Reason, "Note", 12)); body.Children.Add(Text($"Latency: {Units.Ms(d.LatencyMs)}", "Note", 8));

        IReadOnlyList<PickedFrame> all = state.Stutters(); int at = -1; for (int i = 0; i < all.Count; i++) if (all[i].Run.Data == p.Run.Data && all[i].Index == p.Index) at = i;
        var walk = new DockPanel { Margin = new Thickness(-6, 16, -6, 0) }; Button back = IconButton("Left", "Stutter before (Page up)", () => state.NextStutter(-1)), next = IconButton("Right", "Next stutter (Page down)", () => state.NextStutter(1)); back.IsEnabled = next.IsEnabled = all.Count > 0;
        DockPanel.SetDock(back, Dock.Left); DockPanel.SetDock(next, Dock.Right); walk.Children.Add(back); walk.Children.Add(next);
        walk.Children.Add(new TextBlock { Text = at >= 0 ? $"Stutter {at + 1} of {all.Count}" : all.Count == 0 ? "No stutters" : $"{all.Count} stutters", Style = Look.Style("Caption"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); body.Children.Add(walk);

        // What the user knows about this frame and the recording does not: "alt-tabbed", "smoke on B". It is saved while it is written, so nothing can be lost.
        body.Children.Add(Text("Your note about this frame", "Caption", 16)); var note = new TextBox { Text = state.NoteOf(p), MaxLength = MomentNotes.Longest, TextWrapping = TextWrapping.Wrap, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0) }; AutomationProperties.SetName(note, "Your note about this frame");
        PickedFrame frame = p; note.TextChanged += delegate { state.WriteNote(frame, note.Text); }; body.Children.Add(note); NoteBox = note; body.Children.Add(Text("It stays with the set and stands as a flag in the frame time.", "Caption", 4));
        AutomationProperties.SetName(this, $"Chosen frame: {p.Run.Name}, {Units.Seconds(d.Seconds)}. Took {Units.Ms(d.FrameMs)}, usual here {Units.Ms(d.UsualMs)}. CPU {Units.Ms(d.CpuMs)}, GPU {Units.Ms(d.GpuMs)}, latency {Units.Ms(d.LatencyMs)}. {d.Reason}"); (UIElementAutomationPeer.FromElement(this) ?? UIElementAutomationPeer.CreatePeerForElement(this))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    static Grid Bar(string name, double value, double most, Brush brush)
    {
        var g = new Grid { Height = 24 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        g.Children.Add(new TextBlock { Text = name, Style = Look.Style("Caption"), VerticalAlignment = VerticalAlignment.Center });
        var track = new Grid { VerticalAlignment = VerticalAlignment.Center }; double share = double.IsNaN(value) || most <= 0 ? 0 : value / most; track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, share), GridUnitType.Star) }); track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - share), GridUnitType.Star) });
        track.Children.Add(new Border { Height = 8, Background = brush, CornerRadius = new CornerRadius(0, 3, 3, 0) }); Grid.SetColumn(track, 1); g.Children.Add(track);
        var text = new TextBlock { Text = Units.Ms(value), FontSize = 12.5, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular); Grid.SetColumn(text, 2); g.Children.Add(text);
        return g;
    }
}
