using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Threading;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>Everything that the question marks say, in one list that can be searched.</summary>
sealed class GuideDialog : Dialog
{
    internal readonly TextBox Search = new() { MaxLength = 60 }; internal readonly StackPanel List = new() { Margin = new Thickness(18, 4, 18, 16) }; readonly ScrollViewer scroll;

    /// <param name="page">The page whose part is shown first, or null for the beginning.</param>
    public GuideDialog(Window owner, string? page = null) : base(owner)
    {
        Title = "Guide"; Width = 680; Height = 700; MaxHeight = SystemParameters.WorkArea.Height; TextBlock head = Text("Guide", "Title", new Thickness(0, 0, 0, 4)); head.FontSize = 19; AutomationProperties.SetName(Search, "Search in the guide");
        TextBlock about = Text("What every setting and number means. The \"?\" beside a setting shows its part, and so does the key F1.", "Note", new Thickness(0, 0, 0, 14)); TextBlock label = Text("Search", "Plain", new Thickness(0, 0, 10, 0)); label.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(label, Dock.Left); row.Children.Add(label); row.Children.Add(Search); WindowChrome.SetIsHitTestVisibleInChrome(Search, true);
        Button close = Answer("Close", true); close.IsCancel = true; close.Click += delegate { Close(); }; StackPanel bottom = Row(close); bottom.Margin = new Thickness(0, 18, 0, 0); scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = List };
        var all = new DockPanel { Margin = new Thickness(26, 22, 26, 24) }; foreach (FrameworkElement e in new FrameworkElement[] { head, about, row }) { DockPanel.SetDock(e, Dock.Top); all.Children.Add(e); }
        DockPanel.SetDock(bottom, Dock.Bottom); all.Children.Add(bottom); all.Children.Add(new Border { Style = Look.Style("Inner"), Child = scroll }); Content = Framed(all);
        Search.TextChanged += delegate { Fill(); scroll.ScrollToTop(); }; Fill();
        Loaded += delegate { Search.Focus(); Dispatcher.BeginInvoke(new System.Action(() => { if (List.Children.OfType<TextBlock>().FirstOrDefault(t => Equals(t.Tag, page)) is TextBlock t) scroll.ScrollToVerticalOffset(t.TranslatePoint(default, List).Y); }), DispatcherPriority.Loaded); };
    }

    void Fill()
    {
        List.Children.Clear(); IReadOnlyList<GuideEntry> found = Guide.Find(Search.Text); if (found.Count == 0) { List.Children.Add(Text("Nothing in the guide has these words.", "Note", new Thickness(0, 12, 0, 0))); return; }
        foreach (IGrouping<string, GuideEntry> page in found.GroupBy(e => e.Page))
        {
            TextBlock head = Text(page.Key, "Title", new Thickness(0, 16, 0, 2)); head.FontSize = 16; head.Tag = page.Key; List.Children.Add(head);
            foreach (GuideEntry e in page) { TextBlock title = Text(e.Title, "Head", new Thickness(0, 10, 0, 2)); List.Children.Add(title); List.Children.Add(Text(e.Text, "Note", default)); }
        }
    }
}
