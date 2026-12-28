using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>Chooses the tests, starts them, and shows how they go.</summary>
partial class TestPage : UserControl
{
    readonly AppModel model; readonly MainWindow window; readonly BackgroundApps background; readonly StringBuilder unseen = new();
    /// <summary>The tests that run at this moment.</summary>
    internal TestSession? Session { get; set; }
    string asked = ""; // the demo when Start was pressed
    bool busy, broughtBack; double scale = 1, moonSize, moonStep = -1, progress; bool logShown; int painting;

    public UIElement MoonGlow => MoonGlowImage;

    public TestPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; background = new BackgroundApps(model.Root); InitializeComponent(); Help.AddTo(this);
        for (int i = 1; i <= BenchPlan.MostRuns; i++) Runs.Items.Add(i);
        LastTest last = model.Settings.Testing; Runs.SelectedItem = last.Runs; (Wide.Text, High.Text) = ($"{last.Width}", $"{last.Height}"); Label.Text = NewName(); Picker.Connect(model, false); Dust2.IsChecked = last.Dust2 || !last.Demo; Demo.IsChecked = last.Demo; OwnRes.IsChecked = last.OwnResolution; WarmUp.IsChecked = last.WarmUp;
        if (File.Exists(last.File)) Picker.Restore(last); else Picker.File = EngineChecks.NewestDemo(); // the next test measures the same as the last one, so that they can be compared
        Demo.Checked += delegate { Dispatcher.BeginInvoke(new Action(() => DemoOptions.BringIntoView(new Rect(0, 0, 1, 150))), DispatcherPriority.Loaded); }; UseLast.Click += delegate { OwnRes.IsChecked = model.Settings.Testing.OwnResolution; Picker.Restore(model.Settings.Testing); OwnRes.Focus(); }; OwnRes.Click += delegate { ShowLastUsed(); };
        foreach (CheckBox b in new[] { Dust2, Demo, Details, HwEnd, WarmUp }) { b.Checked += delegate { UpdateOptions(); }; b.Unchecked += delegate { UpdateOptions(); }; }
        foreach (RadioButton b in new[] { Full, HwOnly }) b.Checked += delegate { UpdateOptions(); };
        Runs.SelectionChanged += delegate { UpdateOptions(); }; Picker.Changed += delegate { if (Picker.File != asked) ShowProblem(""); UpdateStart(); ShowLastUsed(); };
        Start.Click += async delegate { await StartTests(); }; Stop.Click += delegate { Session?.Stop(); }; Apps.Click += async delegate { await CloseOrBringBack(); };
        Stage.SizeChanged += delegate { ShowMoon(); }; window.IsVisibleChanged += delegate { ShowUnseen(); }; window.StateChanged += delegate { ShowMoon(); };
        void NameTools() { OwnTools t = model.Settings.Tools; Details.Content = $"{t.LatencyProgram} run after them"; HwEnd.Content = $"{t.SensorProgram} run at the very end"; HwOnly.Content = $"Only the {t.SensorProgram} tests"; HwNote.Text = $"{t.SensorProgram} costs some FPS, so its runs never count."; SizeNote.Text = $"Off: the resolution set in CS Demo Manager{(t.Demos ? ", or your own when there is none" : "")}."; }
        NameTools(); model.ToolsChanged += delegate { NameTools(); ShowLastUsed(); UpdateOptions(); };
        model.Said += Say; if (model.FirstProblem is string problem) Say(problem);
        Arrange(Log.Text.Length > 0); UpdateOptions(); UpdateAppButton(); ShowNewest(); Loaded += async delegate { if (!broughtBack) { broughtBack = true; await Repair(); } };
    }

    static string NewName() => DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture);

    // ---------- settings ----------

    internal BenchOptions Chosen => new()
    {
        Dust2 = Dust2.IsChecked == true, Demo = Demo.IsChecked == true, HwInfoOnly = HwOnly.IsChecked == true, HwInfoAtEnd = HwEnd.IsChecked == true, Details = Details.IsChecked == true, OwnResolution = OwnRes.IsChecked == true,
        Label = Label.Text.Trim(), Runs = (int)Runs.SelectedItem, Width = Wide.Text.Trim(), Height = High.Text.Trim(), DemoFile = Picker.File, DemoChoice = Picker.Choice, Tools = model.Settings.Tools, LatencyRuns = model.Settings.LatencyRuns, HighPower = model.Settings.HighPower, WarmUp = WarmUp.IsChecked == true
    };

    void UpdateOptions()
    {
        if (Runs.SelectedItem == null) return;
        FullOptions.IsEnabled = Full.IsChecked == true; Dust2Options.Visibility = Dust2.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; WarmUp.IsEnabled = Full.IsChecked == true; DemoOptions.Visibility = Demo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; // only what matters for the chosen tests
        ShowProblem(""); UpdateStart();
    }

    /// <summary>Start can only be pressed when there is something to test. Else the line above it says what is missing.</summary>
    void UpdateStart()
    {
        List<PlanStep> plan = BenchPlan.Make(Chosen, model.Root); int starts = plan.Sum(s => s.Units); string missing = Demo.IsChecked != true ? "" : Picker.State switch { DemoState.None => "Choose a demo first.", DemoState.NotThere => "The demo file does not exist.", DemoState.NoManager => $"The demo test needs {model.Settings.Tools.DemoProgram}.", DemoState.Broken => "This demo cannot be tested. Choose another one.", DemoState.WrongPlace => EngineChecks.DemoPathHelp(Picker.File) + ".", _ => "" };
        Start.IsEnabled = Options.IsEnabled && plan.Count > 0 && missing.Length == 0; Look.Tell(Estimate, missing.Length > 0 ? missing : plan.Count > 0 ? $"CS2 starts {starts} {(starts == 1 ? "time" : "times")}. Takes about {Math.Ceiling(plan.Sum(s => s.Seconds) / 60)} minutes." : "Choose at least one test.");
    }

    /// <summary>Says whether the demo test measures the same as the last one. Else the two cannot be compared.</summary>
    void ShowLastUsed()
    {
        LastTest t = model.Settings.Testing; if (t.File.Length == 0 || Picker.State == DemoState.Reading) { LastUsed.Visibility = Visibility.Collapsed; return; }
        DemoRound? now = Picker.Measures; bool there = File.Exists(t.File), same = Picker.File.Equals(t.File, StringComparison.OrdinalIgnoreCase) && Picker.Part.Test == t.Part && (OwnRes.IsChecked == true) == t.OwnResolution && (t.Part == DemoPart.FullBuy ? Picker.Player == t.Player : now != null && (now.Round, now.Player) == (t.Round, t.Player));
        LastUsedText.Text = same ? "This is what your last demo test measured, so the two can be compared." : $"Your last demo test: {Path.GetFileName(t.File)}, {(t.Part == DemoPart.FullBuy ? "full buy" : $"round {t.Round}")}{(t.PlayerName.Length > 0 ? $", {t.PlayerName}" : "")}, {(t.OwnResolution ? "your own resolution" : $"the resolution of CS Demo Manager{(model.Settings.Tools.Demos ? " or your own" : "")}")}. {(there ? "Only the same part can be compared." : "This file is not there any more.")}";
        UseLast.Visibility = !same && there ? Visibility.Visible : Visibility.Collapsed; LastUsed.Visibility = Visibility.Visible;
    }

    /// <param name="measured">The demo test has at least one finished run. One that was stopped before leaves nothing to compare with.</param>
    internal void Remember(BenchOptions o, bool measured)
    {
        LastTest t = model.Settings.Testing with { Dust2 = o.Dust2, Demo = o.Demo, Runs = o.Runs, WarmUp = o.WarmUp }; if (o.Dust2 && int.TryParse(o.Width, out int w) && int.TryParse(o.Height, out int h)) t = t with { Width = w, Height = h }; DemoRound? r = Picker.Measures;
        if (o.Demo && measured) t = t with { File = o.DemoFile, Part = o.DemoChoice.Part, Round = r?.Round ?? 0, Player = r?.Player ?? Picker.Player, PlayerName = r?.PlayerName ?? Picker.Match?.NameOf(Picker.Player) ?? "", OwnResolution = o.OwnResolution };
        model.Settings.Testing = t; model.SaveSettings(); ShowLastUsed();
    }

    void ShowProblem(string text) { Problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Problem, text); }

    // ---------- the eclipse ----------

    public void UseScreen(double scale) { this.scale = scale; moonSize = 0; ShowMoon(); }

    /// <summary>
    /// The part of its rim that burns is the progress. It is only drawn when something changed and the window can be seen, and it is calculated beside the
    /// window.
    /// </summary>
    async void ShowMoon()
    {
        if (window.WindowState == WindowState.Minimized || !window.IsVisible || Stage.ActualHeight == 0) return;
        double size = logShown ? 240 : Math.Round(Math.Max(240, Math.Min(520, Stage.ActualHeight - 260)) / 20) * 20, step = Math.Floor(progress * 200) / 200;
        if (size == moonSize && step == moonStep) return;
        moonSize = size; moonStep = step; int turn = ++painting; double density = SkyPictures.DensityFor(scale); int dots = (int)Math.Round(size * density);
        BitmapSource picture = await Task.Run(() => SkyPainter.Eclipse(dots, dots * 0.19, step, density));
        if (turn != painting) return; // the progress went on meanwhile
        Moon.Width = Moon.Height = MoonGlowImage.Width = MoonGlowImage.Height = dots / density; Moon.Source = picture;
    }

    /// <summary>Without a log the eclipse stands alone in the middle. With one it moves to the left, so the log has room.</summary>
    void UpdateStage()
    {
        bool log = Log.Text.Length > 0; if (log == logShown) return;
        Arrange(log);
    }

    void Arrange(bool log)
    {
        logShown = log; HeroRow.Height = log ? GridLength.Auto : new GridLength(1, GridUnitType.Star); LogRow.Height = new GridLength(log ? 1 : 0, GridUnitType.Star);
        DockPanel.SetDock(MoonBox, log ? Dock.Left : Dock.Top); Hero.HorizontalAlignment = log ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        HeroText.MaxWidth = log ? double.PositiveInfinity : 620; HeroText.HorizontalAlignment = log ? HorizontalAlignment.Stretch : HorizontalAlignment.Center; Status.TextAlignment = log ? TextAlignment.Left : TextAlignment.Center;
        ShowMoon();
    }

    void SetProgress(double value) { progress = value; Bar.Value = value; Percent.Text = $"{Math.Floor(value * 100):0}%"; ShowMoon(); }

    /// <summary>The newest result as large numbers, like the statistics of a profile.</summary>
    void ShowNewest()
    {
        LastStats.Children.Clear(); NewestScore? n = model.Newest; Last.Visibility = n != null ? Visibility.Visible : Visibility.Collapsed; if (n == null) return;
        LastTitle.Text = $"Newest result: {n.Test}, {n.Label}, average of {n.Runs} {(n.Runs == 1 ? "run" : "runs")}";
        foreach ((double? value, string format, string name) in new[] { (n.AvgFps, "N0", "Average FPS"), (n.Low1, "N0", "1% low"), (n.Low01, "N0", "0.1% low"), (n.LatencyMs, "0.00", "Latency (ms)") })
        {
            var part = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            part.Children.Add(new TextBlock { Style = Look.Style("Title"), FontSize = 28, Text = value is double v ? Numbers.Show(v, format) : "-" }); part.Children.Add(new TextBlock { Style = Look.Style("Note"), Text = name });
            LastStats.Children.Add(part);
        }
    }

    // ---------- the log ----------

    /// <summary>Adds a line to the log. While the window is hidden the lines are only collected, so nothing is laid out or drawn.</summary>
    public void Say(string text)
    {
        unseen.Append(text.Replace("\n", "\r\n")).Append("\r\n");
        if (window.IsVisible || !window.IsLoaded) ShowUnseen();
    }

    void ShowUnseen()
    {
        if (unseen.Length > 0) { Log.AppendText(unseen.ToString()); unseen.Clear(); Log.ScrollToEnd(); UpdateStage(); }
        if (window.IsVisible) ShowMoon();
    }

    // ---------- the tests ----------

    async Task StartTests()
    {
        using IDisposable quiet = model.Quiet(); await model.Checks.Done; // nothing works beside a test, and the demo keeps its name from here on
        if (busy || Session != null) return; asked = Picker.File;
        if (model.Recording) { ShowProblem("A demo is open in CS2, or a video is being recorded on the Record page. Wait until it is done"); return; }
        BenchOptions options = Chosen; List<PlanStep> plan = BenchPlan.Make(options, model.Root); List<string> problems = BenchPlan.Problems(options, model.Root);
        if (problems.Count == 0)
        {
            // Every chosen test checks everything it needs now, so a problem does not show only after the first one.
            SetBusy(true, "Checking ..."); Log.Clear(); UpdateStage(); // before the repair, because what it says must stay
            try
            {
                foreach (string line in await Task.Run(() => EngineChecks.Repair(model.Root))) Say(line);
                if (options.Demo) { await Picker.Done; options = Chosen; plan = BenchPlan.Make(options, model.Root); if (Picker.Problem.Length > 0) problems.Add(Picker.Problem); } // the round and the player are known only when the demo was read
                if (problems.Count == 0) problems = await Task.Run(() => plan.SelectMany(s => EngineChecks.Problems(s.Request)).Distinct().ToList());
            }
            catch (Exception e) { problems = new() { e.Message }; }
            finally { SetBusy(false, "Ready"); }
        }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) { Start.Focus(); return; } // it was disabled while everything was checked

        if (!QuestionDialog.Ask(window, "Take your hands off the mouse and keyboard", $"{InputCounter.Rule(model.Settings.Forgiven)}\n\nThis window hides itself and comes back at the end. To stop early, press any key.", "Start", "Cancel")) return;
        await RunTests(plan, options);
    }

    async Task RunTests(IReadOnlyList<PlanStep> plan, BenchOptions options)
    {
        Session = new TestSession(plan, Dispatcher, model.Settings.Forgiven); NoticeWindow? notice = null; SessionResult? result = null; string? problem = null;
        Session.Said += Say; Session.Progressed += (text, share) => { Look.Tell(Status, text); SetProgress(share); };
        Session.Warn += async () =>
        {
            notice = new NoticeWindow(InputCounter.Moved(Math.Max(1, Session?.Moves ?? 1), model.Settings.Forgiven)); notice.Show();
            await Task.Delay(3000); notice?.Close(); notice = null; // gone before CS2 starts again
        };
        SetRunning(true); SetProgress(0); model.Forget(); Picker.Pause();
        window.Night.Testing = true; window.Hide(); // from here on nothing in this window moves or is drawn
        try { result = await Session.Run(); }
        catch (Exception e) { problem = e.Message; }
        notice?.Close(); notice = null; Session = null;

        SetRunning(false); SetProgress(result is { Stopped: false } ? 1 : 0); Look.Tell(Status, Summary(result, problem));
        window.Night.Testing = false; window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate();
        if (result is not { Stopped: true }) { if (model.Settings.EndSound) (problem == null && result is { Failed.Count: 0, Problems.Count: 0 } ? System.Media.SystemSounds.Asterisk : System.Media.SystemSounds.Exclamation).Play(); Taskbar.Call(window); }
        model.Reload(); ShowNewest(); Label.Text = NewName(); Remember(options, !options.HwInfoOnly && model.Sets(TestKind.Demo).Any(s => s.Label == options.Label)); Picker.Resume();
        if (result?.StoppedByInput != null) QuestionDialog.Tell(window, "The tests were stopped", $"Input was detected: {result.StoppedByInput}. {(result.Problems.Count > 0 ? $"Look at this:\n\n{string.Join("\n", result.Problems)}\n\n" : "Your settings were put back. ")}Runs that were already finished are saved.");
        else if (result?.Moved == true) QuestionDialog.Tell(window, "The mouse was moved", "The tests were finished, but the log shows during which run it happened. Repeat it if its numbers look odd.");
    }

    static string Summary(SessionResult? r, string? problem)
    {
        if (r == null) return $"The tests could not be run: {problem}";
        if (r.Problems.Count > 0) return $"{(r.Stopped ? "Stopped" : "Finished")}, but look at this: {string.Join(" ", r.Problems)}";
        if (r.StoppedByInput != null) return "Stopped, because input was detected";
        if (r.Stopped) return "Stopped. Your settings were put back";
        return r.Failed.Count > 0 ? $"Finished, but this did not work: {string.Join("; ", r.Failed)}" : "All tests are done";
    }

    void SetRunning(bool on)
    {
        Options.IsEnabled = Apps.IsEnabled = !on; UpdateStart(); Stop.Visibility = BarRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Last.Visibility = on ? Visibility.Collapsed : Last.Visibility;
    }

    void SetBusy(bool on, string text) { busy = on; Options.IsEnabled = Apps.IsEnabled = !on; UpdateStart(); Look.Tell(Status, text); Mouse.OverrideCursor = on ? Cursors.AppStarting : null; if (!on && closeWhenReady) { closeWhenReady = false; Dispatcher.BeginInvoke(new Action(window.Close), DispatcherPriority.Background); } }

    /// <summary>Puts back what an earlier test or a crash left behind.</summary>
    async Task Repair()
    {
        SetBusy(true, "Checking what an earlier test left behind ..."); // no test may begin before this is done
        try { foreach (string line in await Task.Run(() => EngineChecks.Repair(model.Root))) Say(line); } catch (Exception e) { Say($"Problem while putting back earlier settings: {e.Message}"); }
        if (background.HasSomethingToBringBack) await BringBack(); else SetBusy(false, "Ready");
    }

    // ---------- background apps ----------

    void UpdateAppButton() => Apps.Content = background.HasSomethingToBringBack ? "Bring background apps back" : "Close background apps";

    async Task CloseOrBringBack()
    {
        if (busy) return;
        if (background.HasSomethingToBringBack) { await BringBack(); window.Activate(); return; }
        SetBusy(true, "Looking for background apps ..."); List<RunningApp> apps;
        try { apps = await Task.Run(AppFinder.Find); } catch (Exception e) { Say($"The running apps could not be listed: {e.Message}"); return; } finally { SetBusy(false, "Ready"); }
        var d = new CloseAppsDialog(window, apps, model.Settings.Background); if (d.ShowDialog() != true) return; model.Settings.Background = d.Choice; model.SaveSettings();
        IReadOnlyList<RunningApp> chosen = d.Chosen; bool hide = d.HideOthers; SetBusy(true, "Closing background apps ...");
        try
        {
            if (chosen.Count > 0)
            {
                (List<string> closed, List<string> open) = await Task.Run(() => background.Close(chosen));
                if (closed.Count > 0) Say($"Closed: {string.Join(", ", closed)}");
                if (open.Count > 0) Say($"Still open: {string.Join(", ", open)}. It may still be working or asking you to save something.");
            }
            if (hide)
            {
                (List<string> forced, List<string> icons) = await Task.Run(background.Hide);
                if (forced.Count > 0) Say($"Closed, because the window could not be hidden: {string.Join(", ", forced)}");
                Say($"The windows of the other apps were minimized. {(icons.Count > 0 ? $"Icons hidden beside the clock: {string.Join(", ", icons)}" : "All icons beside the clock were already hidden")}");
            }
        }
        catch (Exception e) { Say($"Problem while closing the apps: {e.Message}"); }
        finally { SetBusy(false, "Ready"); UpdateAppButton(); }
    }

    /// <summary>Returns what the user has to do.</summary>
    async Task<List<string>> BringBack()
    {
        SetBusy(true, "Bringing your apps back ..."); List<string> problems;
        try { (List<string> done, problems) = await Task.Run(background.BringBack); foreach (string line in done.Concat(problems)) Say(line); }
        catch (Exception e) { problems = new() { $"Problem while bringing the apps back: {e.Message}" }; Say(problems[0]); }
        finally { SetBusy(false, "Ready"); UpdateAppButton(); }
        return problems;
    }

    // ---------- closing the window ----------

    bool closing, closeWhenReady, asking;

    void AskToStop()
    {
        if (Session == null) { window.Close(); return; }
        asking = true; if (!window.IsVisible) window.Show(); // the question belongs to this window and would stay hidden with it
        bool stop = QuestionDialog.Ask(window, "A test is running", "Stop it and put your settings back?", "Stop the test", "Keep running"); asking = false;
        if (Session != null) { if (stop) Session.Stop(); else window.Hide(); }
    }

    /// <summary>The window may only close when no test runs and all apps are back. If that takes a moment, it closes by itself afterwards.</summary>
    public bool MayClose()
    {
        if (closing) return true;
        if (busy) { closeWhenReady = true; Status.Text = "Closing as soon as this is done ..."; return false; } // for example, apps that are just being closed have to come back afterwards
        if (Session != null) { if (!asking) Dispatcher.BeginInvoke(new Action(AskToStop), DispatcherPriority.Background); return false; } // a window that is just closing can neither be shown nor ask
        if (!background.HasSomethingToBringBack) return true;
        Dispatcher.BeginInvoke(new Action(async () => { List<string> problems = await BringBack(); if (problems.Count > 0) QuestionDialog.Tell(window, "Not everything came back", string.Join("\n\n", problems)); closing = true; window.Close(); }), DispatcherPriority.Background);
        return false;
    }
}
