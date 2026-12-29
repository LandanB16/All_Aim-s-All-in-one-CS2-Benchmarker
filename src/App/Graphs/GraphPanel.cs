using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Path = System.Windows.Shapes.Path;

namespace Cs2Benchmark.App.Graphs;

/// <summary>A graph on the board: its head can be dragged, and its menu changes the size, moves, saves and removes it.</summary>
sealed class GraphPanel : Border
{
    readonly StackPanel readout = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }; readonly TextBlock title; readonly DockPanel headRow; readonly GraphState state;
    public PanelSetting Setting { get; private set; }
    public UIElement Graph { get; }
    public FrameworkElement Head { get; }

    /// <summary>The size was changed.</summary>
    public event Action<GraphPanel>? Changed;
    public event Action<GraphPanel>? Removed;
    /// <summary>Moves the panel by this many places.</summary>
    public event Action<GraphPanel, int>? Moved;
    public event Action<string>? Said;

    public GraphPanel(PanelSetting setting, GraphState state, UIElement graph)
    {
        this.state = state; Setting = setting; Graph = graph; Style = Look.Style("Card"); CornerRadius = new CornerRadius(8); if (graph is TimeChart t) t.Readout += ShowReadout;
        var grip = new Path { Style = Look.Style("Icon"), Data = Look.Icon("Grip"), StrokeThickness = 2, Opacity = 0.55, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
        title = new TextBlock { Text = PanelText.Title(setting.Kind), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        var menu = new Button { Style = Look.Style("IconButton"), Content = new Path { Style = Look.Style("Icon"), Data = Look.Icon("More"), StrokeThickness = 2.2 }, ToolTip = "Size, place and more", VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(menu, $"Menu of {title.Text}"); menu.Click += delegate { OpenMenu(menu); };
        var head = new DockPanel { Height = 40, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Margin = new Thickness(6, 0, 4, 0), ToolTip = new TextBlock { Text = PanelText.About(setting.Kind) + "\n\nDrag it here to move the graph.", TextWrapping = TextWrapping.Wrap, MaxWidth = 360 } }; ToolTipService.SetInitialShowDelay(head, 900);
        var unit = new TextBlock { Text = PanelText.Unit(setting.Kind), Style = Look.Style("Caption"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 1, 0, 0) };
        DockPanel.SetDock(menu, Dock.Right); foreach (UIElement e in new UIElement[] { grip, title, unit }) DockPanel.SetDock(e, Dock.Left); foreach (UIElement e in new UIElement[] { menu, grip, title, unit, readout }) head.Children.Add(e); Head = headRow = head; menu.Cursor = Cursors.Arrow;
        var all = new DockPanel(); DockPanel.SetDock(head, Dock.Top); all.Children.Add(head); all.Children.Add(Edge()); all.Children.Add(new Border { Child = graph, Margin = setting.Kind is PanelKind.Averages or PanelKind.Slowest ? new Thickness(6, 0, 6, 8) : new Thickness(0, 0, 0, 4) }); Child = all;
        AutomationProperties.SetName(this, title.Text); ContextMenuOpening += (_, e) => { e.Handled = true; OpenMenu(menu); };
    }

    public double WantedHeight => Setting.Pixels > 0 ? Setting.Pixels : Setting.Height switch { PanelHeight.Small => 210, PanelHeight.Large => 380, _ => 290 };

    /// <summary>
    /// The lower edge, which can be dragged to any height. While it is dragged only the board is laid out again. The height is saved when the mouse lets go,
    /// because saving at every pixel would write the settings a hundred times.
    /// </summary>
    Border Edge()
    {
        var edge = new Border { Height = 8, Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "Drag to make this graph higher or lower", Child = new Border { Width = 34, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Look.Brush("Strong"), Opacity = 0.55, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) } };
        DockPanel.SetDock(edge, Dock.Bottom); ToolTipService.SetInitialShowDelay(edge, 900); double from = 0, high = 0; bool sizing = false;
        void End() { if (!sizing) return; sizing = false; if (edge.IsMouseCaptured) edge.ReleaseMouseCapture(); Resized(); }
        edge.MouseLeftButtonDown += (_, e) => { if (Parent is not IInputElement board) return; e.Handled = true; sizing = true; from = e.GetPosition(board).Y; high = ActualHeight; edge.CaptureMouse(); };
        edge.MouseMove += (_, e) => { if (sizing && Parent is UIElement board) Resize(high + e.GetPosition(board).Y - from); };
        edge.MouseLeftButtonUp += delegate { End(); }; edge.LostMouseCapture += delegate { End(); };
        return edge;
    }

    /// <summary>The height stays as it is now.</summary>
    internal void Resized() => Changed?.Invoke(this);

    /// <summary>Gives the graph a height of its own, within what makes sense. It is not saved by this.</summary>
    internal void Resize(double pixels)
    {
        double height = Math.Round(Math.Max(PanelSetting.LeastPixels, Math.Min(PanelSetting.MostPixels, pixels))); if (height == Setting.Pixels) return;
        Setting = Setting with { Pixels = height }; (Parent as UIElement)?.InvalidateMeasure();
    }

    void ShowReadout(IReadOnlyList<(Color Key, string Text)> values)
    {
        readout.Children.Clear();
        if (((UIElement)Graph).IsMouseOver) // the values are beside the mouse there, so this is the place to say what the mouse can do
        {
            var hint = new TextBlock { Text = "Wheel zooms, drag moves, Shift + drag zooms in, Ctrl + drag measures, double-click shows all", Style = Look.Style("Caption"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) }; readout.Children.Add(hint); Fit(); return;
        }
        foreach ((Color key, string text) in values)
        {
            readout.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = Look.Frozen(key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 5, 0) });
            var t = new TextBlock { Text = text, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }; Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); readout.Children.Add(t);
        }
        Fit();
    }

    /// <summary>Half a number or half a sentence would be worse than none.</summary>
    void Fit()
    {
        double used = 0; foreach (UIElement e in headRow.Children) if (e != readout) used += e.DesiredSize.Width; readout.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (readout.DesiredSize.Width > headRow.ActualWidth - used) readout.Children.Clear();
    }

    void Set(PanelSetting setting) { Setting = setting; Changed?.Invoke(this); }

    /// <summary>The graph shows another sensor from now on.</summary>
    public void Choose(string sensor) => Set(Setting with { Sensor = sensor });

    void OpenMenu(UIElement at)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string text, Action run, bool? on = null) { var i = new MenuItem { Header = text, IsChecked = on == true }; i.Click += delegate { run(); }; menu.Items.Add(i); }
        Add("Full width", () => Set(Setting with { Wide = !Setting.Wide }), Setting.Wide); menu.Items.Add(new Separator());
        foreach (PanelHeight h in new[] { PanelHeight.Small, PanelHeight.Medium, PanelHeight.Large }) Add(h switch { PanelHeight.Small => "Low", PanelHeight.Large => "High", _ => "Medium height" }, () => Set(Setting with { Height = h, Pixels = 0 }), Setting.Pixels == 0 && Setting.Height == h);
        menu.Items.Add(new Separator()); Add("Move forward", () => Moved?.Invoke(this, -1)); Add("Move back", () => Moved?.Invoke(this, 1)); menu.Items.Add(new Separator()); Add("Save as picture ...", SavePicture); Add("Remove", () => Removed?.Invoke(this)); menu.IsOpen = true;
    }

    // ---------- picture ----------

    void SavePicture()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "Picture (*.png)|*.png", FileName = $"{title.Text}.png" }; if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        try { SaveWithNames(d.FileName); Said?.Invoke($"Saved: {d.FileName}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Said?.Invoke($"The picture could not be saved: {e.Message}"); }
    }

    /// <summary>The graph with twice as many dots as on the screen, and below it which color belongs to which run.</summary>
    internal void SaveWithNames(string file) { void Now() => Draw(file); if (Graph is Chart c) c.WhileSharp(Sharp, Now); else Now(); }

    const double Sharp = 2;
    void Draw(string file)
    {
        const double Row = 26; var names = new List<(ShownRun Run, FormattedText Text, Point At)>(); double x = 16, y = ActualHeight + 17;
        foreach (ShownRun r in state.Runs)
        {
            var name = new FormattedText(r.Name, Numbers.Invariant, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.FindResource("Text"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13, Look.Brush("Ink"), Sharp) { MaxTextWidth = Math.Max(40, ActualWidth - 50), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            if (x > 16 && x + 15 + name.Width > ActualWidth - 16) { x = 16; y += Row; } names.Add((r, name, new Point(x, y))); x += name.Width + 40;
        }
        var all = new Rect(0, 0, ActualWidth, y + 17); var copy = new DrawingVisual();
        using (DrawingContext c = copy.RenderOpen())
        {
            c.DrawRectangle(Look.Brush("Void"), null, all); c.DrawRectangle(new VisualBrush(this) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, ActualWidth, ActualHeight));
            foreach ((ShownRun r, FormattedText name, Point at) in names) { c.DrawEllipse(Look.Frozen(r.Color), null, new Point(at.X + 4, at.Y), 4.5, 4.5); c.DrawText(name, new Point(at.X + 15, at.Y - name.Height / 2)); }
        }
        var picture = new RenderTargetBitmap((int)(all.Width * Sharp), (int)(all.Height * Sharp), 96 * Sharp, 96 * Sharp, PixelFormats.Pbgra32); picture.Render(copy);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture)); using FileStream s = File.Create(file); png.Save(s);
    }
}
