using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Graphs;

/// <summary>
/// Two columns of graphs. A wide graph takes both. While one is dragged by its head the others make room, and everything glides to its new place.
/// </summary>
sealed class Board : Panel
{
    const double Gap = 12, Narrow = 720; // below this width everything stands in one column
    readonly Dictionary<UIElement, Rect> places = new(); GraphPanel? held; Point grab; bool dragging; ScrollViewer? scroll; readonly DispatcherTimer edge = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) }; // only while a graph is dragged

    public Board() => edge.Tick += delegate { ScrollAtEdge(); };

    /// <summary>The user has changed the order.</summary>
    public event Action? Reordered;

    public void Add(GraphPanel p)
    {
        p.RenderTransform = new TranslateTransform(); Children.Add(p);
        p.Head.MouseLeftButtonDown += (_, e) => { held = p; grab = e.GetPosition(p); dragging = false; p.Head.CaptureMouse(); };
        p.Head.MouseMove += (_, e) => Drag(p, e.GetPosition(this)); p.Head.MouseLeftButtonUp += delegate { LetGo(); }; p.Head.LostMouseCapture += delegate { LetGo(); };
    }

    public IEnumerable<GraphPanel> Panels => Children.OfType<GraphPanel>();

    public void Move(GraphPanel p, int by)
    {
        int from = Children.IndexOf(p), to = Math.Max(0, Math.Min(Children.Count - 1, from + by)); if (from == to) return;
        MoveTo(p, to); Reordered?.Invoke();
    }

    void MoveTo(GraphPanel p, int to) { Children.Remove(p); Children.Insert(to, p); }

    // ---------- layout ----------

    /// <summary>Where each graph stands. Graphs in the same row have the same height, so the rows stay straight.</summary>
    List<(GraphPanel Panel, Rect Place)> Plan(double width)
    {
        var result = new List<(GraphPanel, Rect)>(); bool one = width < Narrow; double half = (width - Gap) / 2, y = 0; List<GraphPanel> all = Panels.ToList();
        for (int i = 0; i < all.Count; i++)
        {
            GraphPanel a = all[i]; GraphPanel? b = !one && !a.Setting.Wide && i + 1 < all.Count && !all[i + 1].Setting.Wide ? all[i + 1] : null;
            double high = Math.Max(a.WantedHeight, b?.WantedHeight ?? 0); result.Add((a, new Rect(0, y, b == null ? width : half, high))); // a narrow graph without a neighbor takes the whole row
            if (b != null) { result.Add((b, new Rect(half + Gap, y, half, high))); i++; }
            y += high + Gap;
        }
        return result;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 1000 : available.Width, bottom = 0;
        foreach ((GraphPanel p, Rect r) in Plan(width)) { p.Measure(r.Size); bottom = Math.Max(bottom, r.Bottom); }
        return new Size(width, bottom);
    }

    protected override Size ArrangeOverride(Size size)
    {
        foreach ((GraphPanel p, Rect r) in Plan(size.Width))
        {
            p.Arrange(r); bool known = places.TryGetValue(p, out Rect old); places[p] = r;
            if (known && old.TopLeft != r.TopLeft && p != held) Glide(p, old.TopLeft - r.TopLeft);
        }
        foreach (UIElement gone in places.Keys.Where(k => !Children.Contains(k)).ToList()) places.Remove(gone);
        return size;
    }

    static void Glide(UIElement p, Vector from)
    {
        var t = (TranslateTransform)p.RenderTransform; Vector start = from + new Vector(t.X, t.Y); IEasingFunction soft = (IEasingFunction)Application.Current.FindResource("Soft");
        void Run(DependencyProperty what, double value) => t.BeginAnimation(what, new DoubleAnimation(value, 0, Look.Time("Calm")) { EasingFunction = soft, FillBehavior = FillBehavior.Stop });
        t.X = t.Y = 0; Run(TranslateTransform.XProperty, start.X); Run(TranslateTransform.YProperty, start.Y);
    }

    // ---------- dragging ----------

    void Drag(GraphPanel p, Point at)
    {
        if (held != p) return;
        if (!dragging)
        {
            Point start = places[p].TopLeft + (Vector)grab; if ((at - start).Length < 6) return;
            dragging = true; scroll = ScrollerOf(this); edge.Start(); SetZIndex(p, 5); p.Opacity = 0.92; p.BorderBrush = Look.Brush("Fire");
        }
        // the graph whose middle is closest to the dragged one gives up its place
        Point middle = at - (Vector)grab + new Vector(p.ActualWidth / 2, p.ActualHeight / 2); int from = Children.IndexOf(p), to = from; double nearest = (Center(places[p]) - middle).Length;
        foreach (GraphPanel other in Panels.ToList()) if (other != p) { double d = (Center(places[other]) - middle).Length; if (d < nearest) { nearest = d; to = Children.IndexOf(other); } }
        if (to != from) { MoveKeepingMouse(p, to); UpdateLayout(); }
        var t = (TranslateTransform)p.RenderTransform; Point place = places[p].TopLeft; t.X = at.X - grab.X - place.X; t.Y = at.Y - grab.Y - place.Y;
    }

    /// <summary>Close to the upper or lower edge the page scrolls by itself, so a graph can be moved further than what can be seen.</summary>
    void ScrollAtEdge()
    {
        if (held == null || !dragging || scroll == null) return;
        double y = Mouse.GetPosition(scroll).Y; const double Edge = 48; double by = y < Edge ? y - Edge : y > scroll.ActualHeight - Edge ? y - scroll.ActualHeight + Edge : 0; if (by == 0) return;
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + Math.Max(-Edge, Math.Min(Edge, by)) * 0.35); scroll.UpdateLayout(); Drag(held, Mouse.GetPosition(this));
    }
    static ScrollViewer? ScrollerOf(DependencyObject? o) { while (o is not null and not ScrollViewer) o = VisualTreeHelper.GetParent(o); return o as ScrollViewer; }

    static Point Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>Taking a graph out of the board and putting it back ends the capture of the mouse, which must not end the dragging.</summary>
    void MoveKeepingMouse(GraphPanel p, int to) { GraphPanel? was = held; held = null; MoveTo(p, to); held = was; p.Head.CaptureMouse(); }

    void LetGo()
    {
        if (held is not GraphPanel p) return;
        held = null; if (p.Head.IsMouseCaptured) p.Head.ReleaseMouseCapture(); if (!dragging) return;
        dragging = false; edge.Stop(); SetZIndex(p, 0); p.Opacity = 1; p.ClearValue(Border.BorderBrushProperty); Glide(p, default); Reordered?.Invoke();
    }
}
