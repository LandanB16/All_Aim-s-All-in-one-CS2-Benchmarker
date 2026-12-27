using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>Asks for the key of a source of data. A key is tried before it is saved, so a wrong one is noticed at once.</summary>
sealed class KeyForm : Border
{
    readonly string source; readonly Func<string> hidden; readonly Action<string> keep; readonly Func<string, Task> test; bool changing;
    internal PasswordBox Box { get; } = new() { MaxLength = 400 }; internal Button SaveIt { get; } = Small("Save and test"); internal Button Remove { get; } = Small("Remove the key"); internal Button Cancel { get; } = Small("Cancel"); internal TextBlock Note { get; } = new() { Style = Look.Style("Note"), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
    /// <summary>The key was saved or removed, or the user keeps the old one.</summary>
    public event Action? Changed;
    /// <summary>Done when the source has answered. For the tests.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    static Button Small(string text) => new() { Content = text, Height = 34, Margin = new Thickness(10, 0, 0, 0) };

    /// <param name="hidden">The saved key, as Windows encrypted it.</param>
    /// <param name="test">Asks the source with the key. An <see cref="InvalidOperationException"/> says what is wrong with it.</param>
    public KeyForm(string source, string title, string text, Func<string> hidden, Action<string> keep, Func<string, Task> test, Action openPage)
    {
        this.source = source; this.hidden = hidden; this.keep = keep; this.test = test; Style = Look.Style("Card"); AutomationProperties.SetName(Box, $"{source} key"); AutomationProperties.SetLiveSetting(Note, AutomationLiveSetting.Polite);
        Button get = Small("Get a key"); get.ToolTip = $"Opens {source} in your browser"; get.Click += delegate { openPage(); }; var line = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; foreach (Button b in new[] { get, SaveIt }) { DockPanel.SetDock(b, Dock.Right); line.Children.Add(b); } line.Children.Add(Box);
        var last = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-10, 8, 0, 0) }; last.Children.Add(Remove); last.Children.Add(Cancel);
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 620, Margin = new Thickness(24, 14, 24, 14) }; foreach (UIElement e in new UIElement[] { new TextBlock { Text = title, Style = Look.Style("EmptyTitle"), Margin = default }, new TextBlock { Text = text, Style = Look.Style("EmptyText"), MaxWidth = 620 }, line, Note, last }) all.Children.Add(e); Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = all };
        Box.PasswordChanged += delegate { SaveIt.IsEnabled = Box.Password.Trim().Length > 0; }; SaveIt.Click += delegate { Saving = Save(); }; Cancel.Click += delegate { Close(""); }; Remove.Click += delegate { keep(""); Close($"The key was removed. {source} is not asked any more."); }; Show("");
    }

    /// <summary>Empty when there is none, or when it cannot be read here.</summary>
    public string Key => Leetify.Show(hidden());
    /// <summary>Nothing can be asked now.</summary>
    public bool Needed => changing || Key.Length == 0;
    /// <summary>The user wants to see the form.</summary>
    public bool Open => changing;

    public void Change() { changing = true; Show(""); Changed?.Invoke(); Box.Focus(); }
    /// <summary>The settings were changed, so nothing is being entered any more.</summary>
    public void Again() { changing = false; Box.Clear(); Show(""); }
    void Close(string note) { changing = false; Box.Clear(); Show(note); Changed?.Invoke(); }

    void Show(string note)
    {
        bool saved = hidden().Length > 0; if (note.Length == 0 && saved && Key.Length == 0) note = "The saved key cannot be read, because it was saved by another Windows user or on another PC. Enter it again.";
        SaveIt.IsEnabled = Box.Password.Trim().Length > 0; Remove.Visibility = saved ? Visibility.Visible : Visibility.Collapsed; Cancel.Visibility = changing ? Visibility.Visible : Visibility.Collapsed; Tell(note);
    }

    void Tell(string note) { Look.Tell(Note, note); Note.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

    async Task Save()
    {
        string key = Box.Password.Trim(); SaveIt.IsEnabled = false; Tell($"Asking {source} ...");
        try { await test(key); } catch (InvalidOperationException e) { Tell($"{e.Message}. The key was not saved."); SaveIt.IsEnabled = true; return; }
        keep(Leetify.Hide(key)); Close("");
    }
}
