using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>A window in the look of the app, without a title bar of Windows. It can be moved by its upper part.</summary>
class Dialog : Window
{
    protected Dialog(Window? owner)
    {
        Style = Look.Style("Window"); Title = "CS2 Benchmark"; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; Owner = owner; Icon = owner?.Icon;
        WindowStartupLocation = owner == null ? WindowStartupLocation.Manual : WindowStartupLocation.CenterOwner; Background = Look.Brush("CardFill");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 56, ResizeBorderThickness = default, GlassFrameThickness = new Thickness(0, 1, 0, 0), CornerRadius = default, UseAeroCaptionButtons = false });
        TitleBar.Paint(this); if (owner != null) TextOptions.SetTextFormattingMode(this, TextOptions.GetTextFormattingMode(owner));
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && owner != null) { e.Handled = true; Close(); } };
    }

    protected static Button Answer(string text, bool primary)
    {
        var b = new Button { Content = text, Height = 38, MinWidth = 120, Margin = new Thickness(10, 0, 0, 0) };
        if (primary) { b.Style = Look.Style("Primary"); b.IsDefault = true; }
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    protected static TextBlock Text(string text, string style, Thickness margin) => new() { Text = text, Style = Look.Style(style), Margin = margin, TextWrapping = TextWrapping.Wrap };

    protected static StackPanel Row(params UIElement[] parts) { var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; foreach (UIElement p in parts) row.Children.Add(p); return row; }

    protected UIElement Framed(UIElement content) => new Border { BorderBrush = Look.Brush("Edge"), BorderThickness = new Thickness(1), Child = content };
}

/// <summary>A question or a message.</summary>
sealed class QuestionDialog : Dialog
{
    QuestionDialog(Window owner, string head, string text, string yes, string? no) : base(owner)
    {
        SizeToContent = SizeToContent.WidthAndHeight; MinWidth = 400; MaxWidth = 520;
        Button accept = Answer(yes, true); accept.Click += delegate { DialogResult = true; };
        var parts = new StackPanel { Margin = new Thickness(26, 22, 26, 24) }; TextBlock title = Text(head, "Title", new Thickness(0, 0, 0, 10)); title.FontSize = 19;
        TextBlock body = Text(text, "Note", new Thickness(0, 0, 0, 24)); body.FontSize = 13.5; body.LineHeight = 20;
        parts.Children.Add(title); parts.Children.Add(body);
        if (no == null) parts.Children.Add(Row(accept)); else { Button refuse = Answer(no, false); refuse.IsCancel = true; parts.Children.Add(Row(refuse, accept)); }
        Content = Framed(parts); Loaded += delegate { accept.Focus(); };
        System.Windows.Automation.AutomationProperties.SetHelpText(this, text);
    }

    /// <summary>Returns whether the first answer was chosen.</summary>
    public static bool Ask(Window owner, string head, string text, string yes, string no) => new QuestionDialog(owner, head, text, yes, no).ShowDialog() == true;
    public static void Tell(Window owner, string head, string text) => new QuestionDialog(owner, head, text, "OK", null).ShowDialog();
}

/// <summary>A message at the top of the screen between two runs. It takes no focus, needs no click and does not move.</summary>
sealed class NoticeWindow : Dialog
{
    public NoticeWindow(string text) : base(null)
    {
        SizeToContent = SizeToContent.WidthAndHeight; MaxWidth = 540; WindowStyle = WindowStyle.None; ShowActivated = false; Topmost = true; Focusable = false; IsHitTestVisible = false;
        TextBlock t = Text(text, "Title", new Thickness(24, 18, 24, 20)); t.FontSize = 15; Content = Framed(t);
        Loaded += delegate { Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2; Top = 40; };
    }
}
