using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Shell;

/// <summary>The window: its title bar, the navigation, and the night sky behind everything.</summary>
partial class MainWindow : Window
{
    readonly AppModel model; readonly List<(RadioButton Button, Func<UserControl> Make)> pages; readonly Dictionary<RadioButton, AdornerDecorator> made = new();
    internal TestPage Test { get; }
    internal NightSky Night { get; }
    internal AppModel Model => model;

    public MainWindow(AppModel model)
    {
        this.model = model; InitializeComponent(); BitmapFrame icon = BitmapFrame.Create(new Uri("pack://application:,,,/CS2 Benchmark;component/Icon.ico")); Icon = icon; Mark.Source = icon.Decoder.Frames.First(f => f.PixelWidth == 48); TitleBar.Paint(this); TitleBar.OfferLayouts(this, Maximize);
        Test = new TestPage(model, this); Night = new NightSky(this) { Breath = Test.Breath }; Sky.Child = Night;
        pages = new()
        {
            (NavBenchmark, () => Test), (NavCompare, () => new ComparePage(model)), (NavGraphs, () => Watched(new Sections("Graphs", (Frames, () => new GraphsPage(model)), (Heat, () => new SensorsPage(model))))),
            (NavResults, () => new ResultsPage(model)), (NavDemos, () => Watched(MakeDemos())), (NavSettings, () => new SettingsPage(model, this))
        };
        foreach ((RadioButton button, _) in pages) button.Checked += delegate { Show(button); };
        for (int i = 0; i < pages.Count; i++) { RadioButton b = pages[i].Button; InputBindings.Add(new KeyBinding(new Command(() => { if (b.Visibility == Visibility.Visible) b.IsChecked = true; }), Key.D1 + i, ModifierKeys.Control)); }
        Minimize.Click += delegate { WindowState = WindowState.Minimized; }; Maximize.Click += delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }; CloseButton.Click += delegate { Close(); };
        StateChanged += delegate { if (WindowState != WindowState.Minimized) maximized = WindowState == WindowState.Maximized; Fit(); }; SourceInitialized += delegate { UseScreen(VisualTreeHelper.GetDpi(this).DpiScaleX); }; DpiChanged += (_, e) => UseScreen(e.NewDpi.DpiScaleX);
        IsVisibleChanged += delegate { double now = VisualTreeHelper.GetDpi(this).DpiScaleX; if (IsVisible && painted > 0 && now != painted) UseScreen(now); };
        model.TestWanted += ShowTest; model.CompareWanted += () => NavCompare.IsChecked = true; model.Said += Tell; CloseNotice.Click += delegate { Notice.Visibility = Visibility.Collapsed; };
        model.GraphsWanted += (test, runs) => { NavGraphs.IsChecked = true; ((GraphsPage)Of<Sections>(NavGraphs)!.Show(Frames)).Show(test, runs); };
        model.DemoWanted += (file, round, forVideo) =>
        {
            if (forVideo) { NavDemos.IsChecked = true; ((RecordPage)Of<Sections>(NavDemos)!.Show(Record)).Picker.Choose(file, round); }
            else { ShowTest(); Test.Demo.IsChecked = true; Test.Picker.Choose(file, round); }
        };
        model.ProChanged += () => Of<Sections>(NavDemos)?.Offer(Pro, model.Settings.Pro.Shown);
        FileDrop.Connect(this, OpenDropped); Restore(); UpdateMotion(); NavBenchmark.IsChecked = true;
        // the mark can only move to its place when the navigation has one
        Loaded += delegate { MovePill(pages.First(p => p.Button.IsChecked == true).Button, false); };
    }

    const string Frames = "Frames", Heat = "Heat and clocks", Record = "Watch and record", Pro = "Pro matches";
    Sections MakeDemos() { var s = new Sections("Demos", (Record, () => new RecordPage(model, this)), (Pro, () => new ProPage(model))); s.Offer(Pro, model.Settings.Pro.Shown); return s; }
    Sections Watched(Sections s) { s.Changed += delegate { if (PageHost.Child is AdornerDecorator { Child: Sections now } && now == s) TopHost.Child = s.TopBar; }; return s; }
    /// <summary>A page that was opened already, or null.</summary>
    internal T? Of<T>(RadioButton button) where T : UserControl => made.TryGetValue(button, out AdornerDecorator? page) ? page.Child as T : null;
    /// <summary>The part of a page with several, which is made when it is needed.</summary>
    internal T Open<T>(RadioButton button, string part) where T : UserControl { button.IsChecked = true; return (T)Of<Sections>(button)!.Show(part); }
    /// <summary>What is shown at this moment. Of a page with several parts it is the part.</summary>
    internal UserControl Page => ((AdornerDecorator)PageHost.Child).Child is Sections s ? s.Now! : (UserControl)((AdornerDecorator)PageHost.Child).Child;
    internal GraphsPage OpenGraphs() => Open<GraphsPage>(NavGraphs, Frames);
    internal SensorsPage OpenHeat() => Open<SensorsPage>(NavGraphs, Heat);
    internal RecordPage OpenRecord() => Open<RecordPage>(NavDemos, Record);
    internal ProPage OpenPro() => Open<ProPage>(NavDemos, Pro);

    /// <summary>Every page and every part of one, in the order of the navigation.</summary>
    internal IReadOnlyList<(string Name, Action Open)> Everywhere => new (string, Action)[]
    {
        ("benchmark", () => NavBenchmark.IsChecked = true), ("compare", () => NavCompare.IsChecked = true), ("graphs", () => OpenGraphs()), ("heat", () => OpenHeat()), ("results", () => NavResults.IsChecked = true), ("record", () => OpenRecord()), ("pro", () => OpenPro()), ("settings", () => NavSettings.IsChecked = true)
    };

    sealed class Command : ICommand
    {
        readonly Action run; public Command(Action run) => this.run = run;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }

    // ---------- pages ----------

    void Show(RadioButton button)
    {
        if (!made.TryGetValue(button, out AdornerDecorator? page))
            made[button] = page = new AdornerDecorator { Style = Look.Style("Page"), Child = pages.First(p => p.Button == button).Make() };
        foreach ((RadioButton other, _) in pages) if (other != button) other.IsChecked = false; // the settings are not in the same group
        PageHost.Child = page; TopHost.Child = (page.Child as ITopBar)?.TopBar; Night.Breath = (page.Child as IEclipsePage)?.Breath; MovePill(button, true);
    }

    /// <summary>The newest message stands at the bottom of every page until somebody closes it, unless the log is open, which says it too.</summary>
    void Tell(string text)
    {
        if (NavBenchmark.IsChecked == true && Test.LogIsOpen) return;
        bool saved = text.StartsWith("Saved", StringComparison.Ordinal) || text.StartsWith("Copied", StringComparison.Ordinal); NoticeSign.Data = Look.Icon(saved ? "Info" : "Problem"); NoticeSign.Stroke = Look.Brush(saved ? "Muted" : "Alert"); NoticeText.Text = text; Notice.Visibility = Visibility.Visible; System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(NoticeText)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    /// <summary>A demo that is dropped on the window opens where the user is. On a page that needs none, the Demos page shows it.</summary>
    internal void OpenDropped(IReadOnlyList<string> files)
    {
        if (files.FirstOrDefault(Engine.ProDemos.IsDemo) is not string demo) { Tell("Only a demo can be dropped here: a .dem file, or a packed one that ends with .zst, .gz, .rar, .zip or .7z."); return; }
        if (Test.Session != null || model.Recording) { Tell("CS2 is playing now. Drop the demo again when it is done."); return; }
        if (NavBenchmark.IsChecked == true) { Test.ShowDemo(); _ = Test.Picker.Open(demo); } else if (NavDemos.IsChecked == true && Page is ProPage pro) pro.TakeIn(demo); else _ = OpenRecord().Picker.Open(demo);
    }

    internal void ShowTest() => NavBenchmark.IsChecked = true;

    void MovePill(RadioButton button, bool animate)
    {
        if (!button.IsLoaded) return;
        double y = button.TranslatePoint(new Point(0, (button.ActualHeight - Pill.Height) / 2), (UIElement)Pill.Parent).Y;
        var move = new DoubleAnimation(y, animate ? Look.Time("Calm") : new Duration(TimeSpan.Zero)) { EasingFunction = (IEasingFunction)FindResource("Soft") };
        PillAt.BeginAnimation(TranslateTransform.YProperty, move);
    }

    // ---------- screen ----------

    /// <summary>CS2 can change the resolution, and Windows then tells the hidden window about it. It paints nothing beside a test, only when it is seen again.</summary>
    void UseScreen(double scale) { if (Night.Testing) return; painted = scale; Night.PaintAsync(scale); }
    double painted;

    /// <summary>A maximized window is larger than its screen by the size of its frame.</summary>
    void Fit()
    {
        bool full = WindowState == WindowState.Maximized; Everything.Margin = full ? new Thickness(7) : default;
        Maximize.Content = Geometry.Parse(full ? "M 0.5,2.5 H 7.5 V 9.5 H 0.5 Z M 2.5,2.5 V 0.5 H 9.5 V 7.5 H 7.5" : "M 0.5,0.5 H 9.5 V 9.5 H 0.5 Z");
        System.Windows.Automation.AutomationProperties.SetName(Maximize, full ? "Restore" : "Maximize");
    }

    void Restore()
    {
        Rect area = SystemParameters.WorkArea; MinHeight = Math.Min(MinHeight, area.Height); MinWidth = Math.Min(MinWidth, area.Width); // otherwise the title bar could be outside of a small screen
        Width = Math.Max(MinWidth, Math.Min(model.Settings.WindowWidth ?? Width, area.Width)); Height = Math.Max(MinHeight, Math.Min(model.Settings.WindowHeight ?? Height, area.Height));
        maximized = model.Settings.Maximized; if (maximized) WindowState = WindowState.Maximized;
    }
    bool maximized; // also while the window is minimized

    /// <summary>Without a graphics card that helps drawing, a moving sky would keep the processor busy, so it stands still.</summary>
    internal void UpdateMotion() => Night.Motion = model.Settings.AnimatedSky && Motion.WindowsAllowsIt && RenderCapability.Tier >= 0x10000;

    // ---------- the end ----------

    internal void ReportProblem(Exception e) => model.Say($"Problem in this window: {e.Message}");

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (e.Cancel) return;
        RecordPage? record = Of<Sections>(NavDemos)?.Made.OfType<RecordPage>().FirstOrDefault(); if (record?.MayClose() == false || !Test.MayClose()) { e.Cancel = true; return; }
        record?.KeepChoices(); model.Settings.Maximized = maximized;
        Rect size = WindowState == WindowState.Normal ? new Rect(0, 0, Width, Height) : RestoreBounds; if (!size.IsEmpty) { model.Settings.WindowWidth = size.Width; model.Settings.WindowHeight = size.Height; } // the size before it was maximized or minimized
        model.SaveSettings();
    }
}
