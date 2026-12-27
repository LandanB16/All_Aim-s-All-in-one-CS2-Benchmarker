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

    public MainWindow(AppModel model)
    {
        this.model = model; InitializeComponent(); TitleBar.Paint(this); TitleBar.OfferLayouts(this, Maximize);
        Test = new TestPage(model, this); Night = new NightSky(this, Test.MoonGlow); Sky.Child = Night;
        pages = new()
        {
            (NavTest, () => Test), (NavResults, () => new ResultsPage(model)), (NavGraphs, () => new GraphsPage(model)), (NavCompare, () => new ComparePage(model)), (NavSensors, () => new SensorsPage(model)), (NavSettings, () => new SettingsPage(model, this))
        };
        foreach ((RadioButton button, _) in pages) button.Checked += delegate { Show(button); };
        for (int i = 0; i < pages.Count; i++) { RadioButton b = pages[i].Button; InputBindings.Add(new KeyBinding(new Command(() => b.IsChecked = true), Key.D1 + i, ModifierKeys.Control)); }
        Minimize.Click += delegate { WindowState = WindowState.Minimized; }; Maximize.Click += delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }; CloseButton.Click += delegate { Close(); };
        StateChanged += delegate { Fit(); }; SourceInitialized += delegate { UseScreen(VisualTreeHelper.GetDpi(this).DpiScaleX); }; DpiChanged += (_, e) => UseScreen(e.NewDpi.DpiScaleX);
        model.GraphsWanted += (test, runs) => { NavGraphs.IsChecked = true; ((GraphsPage)made[NavGraphs].Child).Show(test, runs); };
        Restore(); UpdateMotion(); NavTest.IsChecked = true;
        // the mark can only move to its place when the navigation has one
        Loaded += delegate { MovePill(pages.First(p => p.Button.IsChecked == true).Button, false); };
    }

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
        PageHost.Child = page; MovePill(button, true);
    }

    internal void ShowTest() => NavTest.IsChecked = true;

    void MovePill(RadioButton button, bool animate)
    {
        if (!button.IsLoaded) return;
        double y = button.TranslatePoint(new Point(0, (button.ActualHeight - Pill.Height) / 2), (UIElement)Pill.Parent).Y;
        var move = new DoubleAnimation(y, animate ? Look.Time("Calm") : new Duration(TimeSpan.Zero)) { EasingFunction = (IEasingFunction)FindResource("Soft") };
        PillAt.BeginAnimation(TranslateTransform.YProperty, move);
    }

    // ---------- screen ----------

    /// <summary>Small text is sharpest when its letters stand on whole pixels. On an enlarged screen their exact shape and distance look better.</summary>
    void UseScreen(double scale)
    {
        TextOptions.SetTextFormattingMode(this, scale < 1.25 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        Mark.Source = SkyPainter.Eclipse(192, 60, 1); Icon ??= SkyPainter.Eclipse(64, 19, 1);
        Night.PaintAsync(scale); Test.UseScreen(scale);
    }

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
        if (model.Settings.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>Without a graphics card that helps drawing, a moving sky would keep the processor busy, so it stands still.</summary>
    internal void UpdateMotion() => Night.Motion = model.Settings.AnimatedSky && Motion.WindowsAllowsIt && RenderCapability.Tier >= 0x10000;

    // ---------- the end ----------

    internal void ReportProblem(Exception e) => Test.Say($"Problem in this window: {e.Message}");

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (e.Cancel) return;
        if (!Test.MayClose()) { e.Cancel = true; return; }
        model.Settings.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { model.Settings.WindowWidth = Width; model.Settings.WindowHeight = Height; }
        model.SaveSettings();
    }
}
