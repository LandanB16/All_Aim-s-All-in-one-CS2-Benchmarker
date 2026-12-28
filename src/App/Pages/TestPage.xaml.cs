using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>
/// The first page: what is changed on the PC, and whether it helped. It measures before the change and after it, because the same PC can differ by several percent within a day. Afterwards the
/// answer opens on Compare.
/// </summary>
partial class TestPage : UserControl, IEclipsePage
{
    readonly AppModel model; readonly MainWindow window; readonly BackgroundApps background; readonly StringBuilder unseen = new();
    /// <summary>The tests that run at this moment.</summary>
    internal TestSession? Session { get; set; }
    string asked = "", said = ""; // the demo when Start was pressed, and what the end of the last test said
    bool busy, broughtBack; double progress;
    enum Side { Sun, Demo, More }

    public UIElement Breath => Sun.Breath;

    public TestPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; background = new BackgroundApps(model.Root); InitializeComponent(); Help.AddTo(this); Rows.Connect(model); Rows.CompareWanted += (a, b) => model.ShowPair(model.PairTest, a, b);
        for (int i = 1; i <= BenchPlan.MostRuns; i++) Runs.Items.Add(i);
        LastTest last = model.Settings.Testing; Runs.SelectedItem = last.Runs; (Wide.Text, High.Text) = ($"{last.Width}", $"{last.Height}"); Picker.Connect(model, false); Dust2.IsChecked = last.Dust2 || !last.Demo; Demo.IsChecked = last.Demo; OwnRes.IsChecked = last.OwnResolution; Ranked.IsChecked = !last.RankedOff; WarmUp.IsChecked = last.WarmUp;
        if (File.Exists(last.File)) Picker.Restore(last); else Picker.File = EngineChecks.NewestDemo(); // the next test measures the same as the last one, so that they can be compared
        Heavy.Connect(Picker); Heavy.Wanted += async delegate { await MeasureRounds(); }; Ranked.Click += delegate { ShowSize(); ShowLastUsed(); };
        UseLast.Click += delegate { OwnRes.IsChecked = model.Settings.Testing.OwnResolution; Ranked.IsChecked = model.Settings.Testing.AsRanked; Picker.Restore(model.Settings.Testing); OwnRes.Focus(); }; OwnRes.Click += delegate { ShowLastUsed(); };
        foreach (CheckBox b in new[] { Dust2, Demo, Details, HwEnd, WarmUp, HwOnly, Already }) { b.Checked += delegate { UpdateOptions(); }; b.Unchecked += delegate { UpdateOptions(); }; }
        foreach (TextBox b in new[] { Wide, High }) b.TextChanged += delegate { UpdateOptions(); }; Label.TextChanged += delegate { LabelHint.Visibility = Label.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; ShowProblem(""); }; LabelHint.Visibility = Visibility.Visible;
        Demo.Checked += delegate { if (Picker.State is DemoState.None or DemoState.NotThere && IsLoaded) Open(Side.Demo); }; ChangeDemo.Click += delegate { Open(Side.Demo); }; DemoDone.Click += delegate { Open(Side.Sun); ChangeDemo.Focus(); }; MoreOptions.Click += delegate { Open(MoreSide.IsVisible ? Side.Sun : Side.More); }; MoreDone.Click += delegate { Open(Side.Sun); MoreOptions.Focus(); };
        Runs.SelectionChanged += delegate { UpdateOptions(); }; Picker.Changed += delegate { if (Picker.File != asked.TrimEnd()) ShowProblem(""); UpdateStart(); ShowSize(); ShowLastUsed(); };
        Start.Click += async delegate { await StartTests(); }; Stop.Click += delegate { Session?.Stop(); }; GiveUp.Click += delegate { DropTurns(); }; Apps.Click += async delegate { await CloseOrBringBack(); };
        LowerView.SelectionChanged += delegate { bool log = LowerView.SelectedItem == LogTab; NoTests.Visibility = !log && Empty ? Visibility.Visible : Visibility.Collapsed; Rows.Visibility = log ? Visibility.Collapsed : Visibility.Visible; Log.Visibility = log ? Visibility.Visible : Visibility.Collapsed; if (log) { LogTab.Content = "Log"; Log.ScrollToEnd(); } }; AllResults.Click += delegate { window.NavResults.IsChecked = true; };
        window.IsVisibleChanged += delegate { ShowUnseen(); }; void Want() => Picker.Wanted = IsVisible && Demo.IsChecked == true; IsVisibleChanged += delegate { Want(); }; Demo.Checked += delegate { Want(); }; Demo.Unchecked += delegate { Want(); };
        void NameTools() { OwnTools t = model.Settings.Tools; Details.ToolTip = $"{t.LatencyProgram} run after the scored ones"; HwEnd.ToolTip = $"{t.SensorProgram} run at the very end"; HwOnly.Content = $"Only the {t.SensorProgram} run, for a test that you have"; HwNote.Text = $"{t.SensorProgram} costs some FPS, so its runs never count. Write the name of the test it belongs to."; ShowSize(); }
        NameTools(); model.ToolsChanged += delegate { NameTools(); ShowLastUsed(); UpdateOptions(); }; model.ResultsChanged += delegate { ShowState(); };
        model.Said += Say; if (model.FirstProblem is string problem) Say(problem); model.TurnsWanted += MeasureInTurns; model.SensorsWanted += AddSensors;
        if (Pending is Turns saved && saved.Advanced(model.Root) is var really && really.Done != saved.Done) Pending = really.Finished ? null : really; // the app or the PC crashed after the last run and before that was saved
        LowerView.SelectedIndex = 0; Room.Watch(this, Fit); UpdateOptions(); UpdateAppButton(); ShowState(); ShowNewest(); Loaded += async delegate { if (!broughtBack) { broughtBack = true; await Repair(); } };
    }

    static string NewName() => DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture);

    /// <summary>In a low window the explanations fold away. In a narrow one the eclipse gets smaller.</summary>
    void Fit(Room room)
    {
        low = room.Low; DetailsTime.Visibility = HwTime.Visibility = room.Width < 860 ? Visibility.Collapsed : Visibility.Visible; room.Fit(Ask); Lead.Visibility = room.Low ? Visibility.Collapsed : Visibility.Visible; Dust2Why.Visibility = DemoWhy.Visibility = room.Low ? Visibility.Collapsed : Visibility.Visible; Options.Margin = new Thickness(0, room.Low ? 6 : 16, 0, 0); Label.FontSize = room.Low ? 20 : 24; Label.MinHeight = room.Low ? 34 : 42;
        WithHead.Margin = AlsoHead.Margin = new Thickness(0, room.Low ? 8 : 18, 0, room.Low ? 0 : 6); Baseline.Margin = new Thickness(0, room.Low ? 6 : 12, 0, 0); Already.Margin = new Thickness(0, room.Low ? 2 : 8, 0, 0); AppsRow.Margin = new Thickness(0, room.Low ? 2 : 8, 0, 0); StartRow.Margin = new Thickness(0, room.Low ? 10 : 20, 0, 0); Lower.Margin = new Thickness(0, room.Low ? 12 : 26, 0, 0);
        AskHost.MaxHeight = Math.Max(260, room.Height - 30 - (room.Low ? 124 : 170)); LimitSide(); // so Start is always there, and the options above it scroll when there is really no room
        Sun.Size = Math.Max(260, Math.Min(room.Low ? 380 : 560, Math.Min((Math.Min(room.Width, 1480) - 40) * 0.465 + 110, room.Height - 210)));
    }
    bool low; Side side;
    void LimitSide() => SideHost.MaxHeight = side == Side.Demo ? double.PositiveInfinity : AskHost.MaxHeight;

    void Open(Side side)
    {
        this.side = side; Grid.SetRowSpan(SideHost, side == Side.Demo ? 2 : 1); Grid.SetColumnSpan(Lower, side == Side.Demo ? 1 : 3); LimitSide(); // the rounds of a demo need all the height there is
        SunSide.Visibility = side == Side.Sun ? Visibility.Visible : Visibility.Hidden; DemoSide.Visibility = side == Side.Demo ? Visibility.Visible : Visibility.Collapsed; MoreSide.Visibility = side == Side.More ? Visibility.Visible : Visibility.Collapsed;
        if (side == Side.Demo) Picker.FileBox.Focus(); else if (side == Side.More) Runs.Focus();
    }

    /// <summary>A demo was given to this page.</summary>
    internal void ShowDemo() { Demo.IsChecked = true; Open(Side.Demo); }

    // ---------- what is asked ----------

    /// <summary>What was begun and is not finished: the PC was measured, and now the change has to be made. It is in the settings, so a restart of Windows does not lose it.</summary>
    internal Turns? Pending { get => model.Settings.Turns; set { model.Settings.Turns = value; model.SaveSettings(); } }
    bool Empty => model.Sets(TestKind.Dust2).Count == 0 && model.Sets(TestKind.Demo).Count == 0;
    TestKind Kind => Dust2.IsChecked == true || Demo.IsChecked != true ? TestKind.Dust2 : TestKind.Demo;
    /// <summary>Measuring once is enough for the very first test, when the change was made already, and for a sensor run.</summary>
    bool Once => Empty || Already.IsChecked == true || HwOnly.IsChecked == true;

    void ShowState()
    {
        if (Session != null) return;
        NoTests.Visibility = Empty && LowerView.SelectedItem != LogTab ? Visibility.Visible : Visibility.Collapsed; AllResults.Visibility = Empty ? Visibility.Collapsed : Visibility.Visible; bool waiting = Pending != null, first = Empty && !waiting; NameBox.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible; Options.IsEnabled = !busy; Choices.Visibility = MoreOptions.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible; Steps.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed; GiveUp.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        if (Pending is Turns t)
        {
            Look.Tell(Ask, t.NextIsAfter ? "Now make your change" : t.Done == 0 ? "Set your PC back first" : "Now undo your change"); Lead.Text = $"{t.Todo} If Windows has to restart for it, this page is here again afterwards."; Steps.Show(t, model);
        }
        else { Look.Tell(Ask, first ? "First, measure your PC as it is" : "What are you changing?"); Lead.Text = first ? "CS2 opens and plays by itself. Later you change one thing on your PC, and the app says if it helped." : "It measures your PC, lets you make the change, and measures again."; if (first && Label.Text.Length == 0) Label.Text = "baseline"; else if (!first && Label.Text == "baseline") Label.Text = ""; }
        UpdateOptions();
    }

    static double? Average(RunSet set) => set.Runs.Select(r => r.Row.Number("AvgFps")).OfType<double>().ToList() is { Count: > 0 } all ? all.Average() : null;

    /// <summary>How old the baseline is that a single test would be compared with, and why a fresh one is better.</summary>
    void ShowBaseline()
    {
        RunSet? b = Pending == null && !Empty && HwOnly.IsChecked != true ? model.SetOf(Kind, Newest(Kind)) : null; Baseline.Visibility = b != null ? Visibility.Visible : Visibility.Collapsed; if (b == null) return;
        (string age, string? weaker) = BaselineAge.Of(b, DateTime.Now, PcState.Read(BenchPlan.Folder(model.Root, Kind, b.Label)), today); BaselineText.Inlines.Clear(); BaselineText.ToolTip = weaker;
        BaselineText.Inlines.Add(new Run($"{b.Label} is {age}. ") { Foreground = Look.Brush(weaker != null ? "After" : "Muted"), FontWeight = FontWeights.Medium });
        BaselineText.Inlines.Add(new Run(Already.IsChecked == true ? weaker ?? "The test is compared with it." : "A fresh one is measured first.") { Foreground = Look.Brush("Muted") });
    }
    /// <summary>The set that a single test is compared with: the newest one, because it says most about the PC as it was until now.</summary>
    string? Newest(TestKind test) => model.Sets(test).FirstOrDefault(s => s.Runs.Count > 0)?.Label;
    /// <summary>How the PC is set up now. Null until it was read, which takes a moment.</summary>
    PcState? today;

    // ---------- settings ----------

    internal BenchOptions Chosen => HwOnly.IsChecked == true && forSet is BenchOptions s && s.Label == Label.Text.Trim() ? s with { HwInfoOnly = true, Tools = model.Settings.Tools with { Demos = s.Tools.Demos }, HighPower = model.Settings.HighPower } : new()
    {
        Dust2 = Dust2.IsChecked == true, Demo = Demo.IsChecked == true, HwInfoOnly = HwOnly.IsChecked == true, HwInfoAtEnd = HwEnd.IsChecked == true, Details = Details.IsChecked == true, OwnResolution = OwnRes.IsChecked == true,
        Label = Label.Text.Trim() is { Length: > 0 } name ? name : NewName(), Runs = (int)Runs.SelectedItem, Width = Wide.Text.Trim(), Height = High.Text.Trim(), DemoFile = Picker.File, FormerNames = string.Join("|", model.ProRecords.FormerNamesOf(Picker.File)), DemoChoice = Picker.Choice with { AsRanked = AsRanked }, /* rounds that are measured between before and after do not change the test */ Tools = model.Settings.Tools, LatencyRuns = model.Settings.LatencyRuns, HighPower = model.Settings.HighPower, WarmUp = WarmUp.IsChecked == true
    };

    /// <summary>What Start does now: the next step of what was begun, a new test before and after, or one test.</summary>
    internal (BenchOptions Options, Turns? Turns) Planned { get { if (Pending is Turns t) return (t.NextOptions, t); BenchOptions o = Chosen; if (Once) return (o, null); Turns n = Turns.Begin(o with { Label = BenchPlan.FreeName(o.Label, o, model.Root) }, model.Root, 1); return (n.NextOptions, n); } }

    void UpdateOptions()
    {
        if (Runs.SelectedItem == null) return;
        Dust2Options.Visibility = Dust2.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; WarmUp.IsEnabled = Beside.IsEnabled = HwOnly.IsChecked != true && Pending == null; Dust2Size.Text = $"{Wide.Text.Trim()} x {High.Text.Trim()}"; int extra = model.Settings.LatencyRuns; DetailsTime.Text = $"+{(Dust2.IsChecked == true ? 3 : 2) * extra} min"; HwTime.Text = $"+{(Dust2.IsChecked == true ? 3 : 2)} min";
        ShowProblem(""); ShowBaseline(); UpdateStart();
    }

    /// <summary>Start can only be pressed when there is something to test. Else the line beside it says what is missing.</summary>
    void UpdateStart()
    {
        if (Session != null || Runs.SelectedItem == null) return;
        (BenchOptions o, Turns? turns) = Planned; List<PlanStep> plan = BenchPlan.Make(o, model.Root); string missing = o.Demo != true || Pending != null ? "" : Picker.Unpacking ? "Unpacking the demo ..." : Picker.State switch { DemoState.None => "Choose a demo first.", DemoState.NotThere => "The demo file does not exist.", DemoState.NoManager => $"The demo test needs {model.Settings.Tools.DemoProgram}.", DemoState.Broken => "This demo cannot be tested. Choose another one.", DemoState.WrongPlace => EngineChecks.DemoPathHelp(Picker.File) + ".", _ => "" };
        DemoWhat.Text = Picker.State switch { DemoState.Ready => $"{Path.GetFileNameWithoutExtension(Picker.File)}{(Picker.Measures is DemoRound r ? $", round {r.Round}" : Picker.Part.Test == DemoPart.FullBuy ? ", full buy" : "")}", DemoState.Reading => "reading it ...", DemoState.None => "none chosen", _ => Path.GetFileNameWithoutExtension(Picker.File) }; ChangeDemo.Content = Picker.State == DemoState.None ? "Open a demo" : "Change";
        double seconds = turns?.SecondsLeft(model.Root) ?? plan.Sum(s => s.Seconds); int minutes = (int)Math.Ceiling(seconds / 60), now = (int)Math.Ceiling(plan.Sum(s => s.Seconds) / 60);
        Start.IsEnabled = !busy && plan.Count > 0 && missing.Length == 0; Start.Content = Pending is Turns t ? $"{(t.NextIsAfter ? "I made it" : "It is as before")}, measure, {now} min" : $"Start, {minutes} min";
        string what = o.HwInfoOnly ? "One run that is not scored." : turns != null && Pending == null ? $"{o.Runs} {(o.Runs == 1 ? "run" : "runs")} before your change and {o.Runs} after it." : Pending is { } p ? $"Step {p.Done + 1} of {p.Steps}." : $"{o.Runs} scored {(o.Runs == 1 ? "run" : "runs")}.";
        Look.Tell(Estimate, missing.Length > 0 ? missing : plan.Count == 0 ? "Choose at least one test." : $"{what} CS2 opens by itself. Hands off: a key stops the test.");
    }

    /// <summary>The round is tested with the settings of its measurement. Only our own player of demos can do that.</summary>
    bool AsRanked => Ranked.IsChecked == true && CanBeAsRanked;
    bool CanBeAsRanked => Picker.Ranking != null && Picker.Part.Test == DemoPart.Utility && model.Settings.Tools.Demos;

    void ShowSize()
    {
        Ranked.Visibility = CanBeAsRanked ? Visibility.Visible : Visibility.Collapsed; OwnRes.Visibility = AsRanked ? Visibility.Collapsed : Visibility.Visible;
        SizeNote.Text = AsRanked ? "At 1280 x 720 with little work for the graphics card, so the CPU decides the FPS." : $"Off: the resolution set in CS Demo Manager{(model.Settings.Tools.Demos ? ", or your own when there is none" : "")}.";
    }

    /// <summary>Says whether the demo test measures the same as the last one. Else the two cannot be compared.</summary>
    void ShowLastUsed()
    {
        LastTest t = model.Settings.Testing; if (t.File.Length == 0 || Picker.State == DemoState.Reading) { LastUsed.Visibility = Visibility.Collapsed; return; }
        DemoRound? now = Picker.Measures; bool there = File.Exists(t.File), same = Picker.File.Equals(t.File, StringComparison.OrdinalIgnoreCase) && Picker.Part.Test == t.Part && AsRanked == t.AsRanked && (AsRanked || (OwnRes.IsChecked == true) == t.OwnResolution) && (t.Part == DemoPart.FullBuy ? Picker.Player == t.Player : now != null && (now.Round, now.Player) == (t.Round, t.Player) && (t.Start == 0 || t.Start == now.StartTick));
        LastUsedText.Text = same ? "This is what your last demo test measured, so the two can be compared." : $"Your last demo test: {Path.GetFileName(t.File)}, {(t.Part == DemoPart.FullBuy ? "full buy" : $"round {t.Round}")}{(t.PlayerName.Length > 0 ? $", {t.PlayerName}" : "")}, {(t.AsRanked ? "played as when its rounds were measured" : t.OwnResolution ? "your own resolution" : $"the resolution of CS Demo Manager{(model.Settings.Tools.Demos ? " or your own" : "")}")}. {(there ? "Only the same part can be compared." : "This file is not there any more.")}";
        UseLast.Visibility = !same && there ? Visibility.Visible : Visibility.Collapsed; LastUsed.Visibility = Visibility.Visible;
    }

    /// <param name="measured">The demo test has at least one finished run. One that was stopped before leaves nothing to compare with.</param>
    internal void Remember(BenchOptions o, bool measured)
    {
        LastTest t = model.Settings.Testing with { Dust2 = o.Dust2, Demo = o.Demo, Runs = o.Runs, WarmUp = o.WarmUp }; if (o.Dust2 && int.TryParse(o.Width, out int w) && int.TryParse(o.Height, out int h)) t = t with { Width = w, Height = h }; DemoChoice c = o.DemoChoice; bool shown = Picker.File.Equals(o.DemoFile, StringComparison.OrdinalIgnoreCase); DemoRound? r = shown && Picker.Measures is DemoRound m && (!c.Decided || c.Round == m.Round && (c.Player.Length == 0 || c.Player == m.Player)) ? Picker.Measures : null; // another demo or round can be open by now
        if (o.Demo && measured) t = t with { File = o.DemoFile, Part = o.DemoChoice.Part, Round = r?.Round ?? c.Round, Start = c.Start, Player = r?.Player ?? (c.Decided ? c.Player : Picker.Player), PlayerName = r?.PlayerName ?? (shown ? Picker.Match?.NameOf(c.Decided ? c.Player : Picker.Player) : null) ?? "", RankedOff = CanBeAsRanked && !c.AsRanked, OwnResolution = o.OwnResolution, AsRanked = o.DemoChoice.AsRanked };
        model.Settings.Testing = t; model.SaveSettings(); ShowLastUsed();
    }

    void ShowProblem(string text) { Problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Problem, text); }

    // ---------- before and after ----------

    void DropTurns() { Pending = null; Already.IsChecked = false; ShowState(); }

    /// <summary>Compare was not certain. Both tests get more runs, one after the other and twice, so that neither has the better hour.</summary>
    async void MeasureInTurns(TestKind test, string before, string after)
    {
        if (!await OpenDemoOf(test, after)) return; HwOnly.IsChecked = false;
        string problem = ""; try { Pending = Turns.Again(Chosen, model.Root, test, before, after, match: Picker.Match); } catch (Exception e) when (e is ArgumentException || Errors.OfFile(e)) { problem = e.Message.Split('\r', '\n')[0]; } ShowState(); if (problem.Length > 0) ShowProblem(problem);
    }

    /// <summary>A set that has no sensor run gets one. It plays what the set played.</summary>
    async void AddSensors(TestKind test, string label)
    {
        if (!await OpenDemoOf(test, label)) return; Pending = null; HwOnly.IsChecked = true; Label.Text = label; try { forSet = SetOptions.Like(Chosen, model.Root, test, label, Picker.Match); } catch (Exception e) when (Errors.OfFile(e)) { ShowState(); ShowProblem($"The results could not be read: {e.Message}"); return; } ShowState(); Start.Focus();
    }
    /// <summary>What the sensors are recorded for. It counts as long as its name stays in the box.</summary>
    BenchOptions? forSet;

    /// <summary>Goes to this page with the test of a set, and opens its demo. False when it cannot be measured again, or when the user wants to keep what was begun.</summary>
    async Task<bool> OpenDemoOf(TestKind test, string label)
    {
        window.ShowTest(); if (Session != null || busy) return false;
        if (Pending is { Done: > 0 } begun && !QuestionDialog.Ask(window, "Another comparison is not finished", $"{begun.Before} was measured, and {begun.After} still waits for its turn. Its runs stay in Results, but it will not be continued.", "Leave it", "Keep it")) return false;
        Pending = null; forSet = null; Dust2.IsChecked = test == TestKind.Dust2; Demo.IsChecked = test == TestKind.Demo; if (test == TestKind.Dust2) return true;
        string name = SetOptions.DemoOf(ResultFile.Runs(model.Table(test), label)), problem; SetBusy(true, "Opening the demo of this test ...");
        try { string? file = await Task.Run(() => model.FileOfDemo(name)); if (file != null) await Picker.Load(file); problem = file == null ? $"The demo {name} of this test was not found on this PC, so it cannot be measured again." : Picker.Match == null ? Picker.Problem.Length > 0 ? Picker.Problem : $"The demo {name} could not be read." : ""; } finally { SetBusy(false, ""); }
        ShowState(); if (problem.Length > 0) ShowProblem(problem); return problem.Length == 0;
    }

    // ---------- the eclipse ----------

    /// <summary>The newest result on the disc, how it compares, and the three numbers beside it.</summary>
    void ShowNewest()
    {
        LastStats.Children.Clear(); NewestScore? n = model.Newest; Sun.Light = RimLight.Fire; Sun.Progress = progress; LastTitle.Inlines.Clear();
        if (n == null) { Sun.Inside = Number("no test yet", "", 20); LastTitle.Text = "The disc will show the average FPS of your last test."; return; }
        TestKind test = n.Test == nameof(TestKind.Demo) ? TestKind.Demo : TestKind.Dust2; Sun.Inside = Number(n.AvgFps is double fps ? Numbers.Show(fps, "N0") : "-", $"average FPS, {(test == TestKind.Dust2 ? "Dust2" : "demo round")}\n{n.Label}", 52);
        if (model.PairOf(test) is (string before, string after) && after == n.Label && before != after && PairAnswer.Of(model.Table(test), before, after) is { Comparable: true } a)
        {
            if (a.Tone == Tone.None || a.Value != "Average FPS") LastTitle.Inlines.Add(new Run($"Too close to call against {before}"));
            else { LastTitle.Inlines.Add(new Run($"{Numbers.Show(Math.Abs(a.Percent), "0.0")}% {(a.Percent < 0 ? "slower" : "faster")}") { Foreground = Look.Brush(a.Tone == Tone.Win ? "Win" : "Alert") }); LastTitle.Inlines.Add(new Run($" than {before}{(a.Certain ? "" : ", not certain")}")); }
        }
        else LastTitle.Text = $"{n.Runs} {(n.Runs == 1 ? "run" : "runs")}";
        foreach ((double? value, string format, string name) in new[] { (n.Low1, "N0", "1% low"), (n.Low01, "N0", "0.1% low"), (n.LatencyMs, "0.00 ms", "latency") })
        {
            var part = new StackPanel { Margin = new Thickness(16, 0, 16, 0) }; part.Children.Add(new TextBlock { Style = Look.Style("Title"), Text = value is double v2 ? Numbers.Show(v2, format) : "-" }); part.Children.Add(new TextBlock { Style = Look.Style("Note"), Text = name }); LastStats.Children.Add(part);
        }
    }

    static UIElement Number(string number, string below, double size)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; box.Children.Add(new TextBlock { Text = number, Style = Look.Style("Title"), FontSize = size, TextAlignment = TextAlignment.Center }); if (below.Length > 0) box.Children.Add(new TextBlock { Text = below, Style = Look.Style("Note"), FontSize = 13.5, LineHeight = 19, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210, Margin = new Thickness(0, 6, 0, 0) });
        return new Viewbox { Child = box, StretchDirection = StretchDirection.DownOnly };
    }

    TextBlock? percent;
    /// <summary>How far the tests are. The disc has the percentage, and its rim burns as far.</summary>
    void SetProgress(double value, string step)
    {
        progress = value; Sun.Progress = value; if (Session == null) return; string text = $"{Math.Floor(value * 100):0}%"; if (percent != null && percent.IsVisible) { percent.Text = text; } else { UIElement disc = Number(text, "", 52); percent = (TextBlock)((StackPanel)((Viewbox)disc).Child).Children[0]; Sun.Inside = disc; }
        Look.Tell(LastTitle, step);
    }

    // ---------- the log ----------

    /// <summary>Adds a line to the log. While the window is hidden the lines are only collected, so nothing is laid out or drawn.</summary>
    public void Say(string text)
    {
        unseen.Append(text.Replace("\n", "\r\n")).Append("\r\n");
        if (window.IsVisible || !window.IsLoaded) ShowUnseen();
    }

    /// <summary>Whether the user sees the log now.</summary>
    internal bool LogIsOpen => LowerView.SelectedItem == LogTab;

    void ShowUnseen() { if (unseen.Length == 0) return; Log.AppendText(unseen.ToString()); unseen.Clear(); Log.ScrollToEnd(); if (Session != null || asked.Length > 0) LowerView.SelectedItem = LogTab; else if (LowerView.SelectedItem != LogTab) LogTab.Content = "Log, new"; }

    // ---------- the tests ----------

    async Task StartTests()
    {
        using IDisposable quiet = model.Quiet(); await model.Checks.Done; // nothing works beside a test, and the demo keeps its name from here on
        if (busy || Session != null) return; asked = Picker.File + " ";
        if (model.Recording) { ShowProblem("A demo is open in CS2, or a video is being recorded on the Demos page. Wait until it is done"); return; }
        if (Label.Text.Trim().Length == 0 && Pending == null) Label.Text = NewName(); // a name is no reason to keep anybody from testing
        (BenchOptions options, Turns? turns) = Planned; List<PlanStep> plan = BenchPlan.Make(options, model.Root); List<string> problems = Pending is Turns begun ? begun.Problems(model.Root) : BenchPlan.Problems(Chosen, model.Root); // the name of the change too, before half of it is measured
        string? doubt = null, against = turns == null && !options.HwInfoOnly ? Newest(Kind) : null; /* the page has named it */ if (problems.Count == 0)
        {
            // Every chosen test checks everything it needs now, so a problem does not show only after the first one.
            SetBusy(true, "Checking ..."); Log.Clear(); // before the repair, because what it says must stay
            try
            {
                await looking;
                foreach (string line in await Task.Run(() => EngineChecks.Repair(model.Root))) Say(line);
                if (options.Demo && Pending == null) { await Picker.Done; (options, turns) = Planned; plan = BenchPlan.Make(options, model.Root); if (Picker.Problem.Length > 0) problems.Add(Picker.Problem); } // the round and the player are known only when the demo was read
                if (problems.Count == 0) problems = await Task.Run(() => plan.SelectMany(s => EngineChecks.Problems(s.Request)).Distinct().ToList());
                if (problems.Count == 0 && Pending is { Done: > 0 } next) { TestKind test = next.Options.Dust2 ? TestKind.Dust2 : TestKind.Demo; try { doubt = await Task.Run(() => next.Doubt(model.Root, EngineChecks.Today(model.Root, test, PcState.Read(BenchPlan.Folder(model.Root, test, next.Before))))); } catch (Exception e) when (Errors.OfFile(e)) { } } // then nobody can tell, as with most changes
            }
            catch (Exception e) { problems = new() { e.Message }; }
            finally { SetBusy(false, ""); }
        }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) { Start.Focus(); return; } // it was disabled while everything was checked

        if (Pending is { Done: > 0 } step && doubt != null)
        {
            if (!QuestionDialog.Ask(window, step.NextIsAfter ? "Did you make the change?" : "Did you undo the change?", $"{doubt} Measuring it like this would make the answer wrong.", "Measure anyway", "Go back")) return;
        }
        if (!QuestionDialog.Ask(window, "Take your hands off the mouse and keyboard", $"{InputCounter.Rule(model.Settings.Forgiven)}\n\nThis window hides itself and comes back at the end. To stop early, press any key.", "Start", "Cancel")) return;
        await RunTests(plan, options, turns, against);
    }

    internal async Task RunTests(IReadOnlyList<PlanStep> plan, BenchOptions options, Turns? turns, string? against = null)
    {
        if (turns != null) Pending = turns; // from here on a restart goes on with it
        (SessionResult? result, string? problem) = await Play(plan, $"Measuring {options.Label}"); bool good = problem == null && result is { Stopped: false, Failed.Count: 0 }, clean = good && result!.Problems.Count == 0;
        model.Reload(); Remember(options, !options.HwInfoOnly && model.Sets(TestKind.Demo).Any(s => s.Label == options.Label)); Picker.Resume();
        Turns? next = turns?.Advanced(model.Root, result is not { Stopped: false }); /* what is really in the results counts, also when the end went wrong */ bool nothing = turns is { Done: 0 } && !good && !model.Sets(options.Dust2 ? TestKind.Dust2 : TestKind.Demo).Any(s => s.Label == options.Label); Pending = next is { Finished: true } || nothing ? null : next; // a test that measured nothing at all leaves nothing to go on with
        SetRunning(false, ""); if (good && Pending == null) { Label.Text = ""; Already.IsChecked = HwOnly.IsChecked = false; } ShowState(); ShowNewest(); if (!clean) ShowEnd(said + (turns != null && Pending?.Done == turns.Done ? ". Press the button to do this step again." : "")); TellInput(result, "Runs that were already finished are saved.", "Repeat it if its numbers look odd.");
        if (clean && Pending == null && !options.HwInfoOnly) Answer(options, next, against);
    }

    /// <summary>Only for tests of this window, which play nothing.</summary>
    internal Func<IReadOnlyList<PlanStep>, Task<SessionResult>>? Pretend;

    /// <summary>Runs the plan while this window is hidden, and brings the window back.</summary>
    async Task<(SessionResult? Result, string? Problem)> Play(IReadOnlyList<PlanStep> plan, string title)
    {
        Session = new TestSession(plan, Dispatcher, model.Settings.Forgiven); NoticeWindow? notice = null; SessionResult? result = null; string? problem = null;
        Session.Said += Say; Session.Progressed += (text, share) => SetProgress(share, text);
        Session.Warn += async () =>
        {
            notice = new NoticeWindow(InputCounter.Moved(Math.Max(1, Session?.Moves ?? 1), model.Settings.Forgiven)); notice.Show();
            await Task.Delay(3000); notice?.Close(); notice = null; // gone before CS2 starts again
        };
        Open(Side.Sun); SetRunning(true, title); SetProgress(0, "Starting CS2"); model.Forget(); Picker.Pause();
        window.Night.Testing = true; window.Hide(); // from here on nothing in this window moves or is drawn
        try { result = await (Pretend != null ? Pretend(plan) : Session.Run()); }
        catch (Exception e) { problem = e.Message; }
        notice?.Close(); notice = null; Session = null; percent = null; bool clean = problem == null && result is { Stopped: false, Failed.Count: 0, Problems.Count: 0 }; progress = result is { Stopped: false } ? 1 : 0; said = Summary(result, problem);
        window.Night.Testing = false; window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate();
        if (result is not { Stopped: true }) { if (model.Settings.EndSound) (clean ? System.Media.SystemSounds.Asterisk : System.Media.SystemSounds.Exclamation).Play(); Taskbar.Call(window); }
        return (result, problem);
    }

    void ShowEnd(string text) { ShowProblem(text); LowerView.SelectedItem = LogTab; }

    void TellInput(SessionResult? result, string stays, string moved)
    {
        if (result?.StoppedByInput != null) QuestionDialog.Tell(window, "It was stopped", $"Input was detected: {result.StoppedByInput}. {(result.Problems.Count > 0 ? $"Look at this:\n\n{string.Join("\n", result.Problems)}\n\n" : "Your settings were put back. ")}{stays}");
        else if (result?.Moved == true) QuestionDialog.Tell(window, "The mouse was moved", $"Everything was finished, but the log shows when it happened. {moved}");
    }

    // ---------- the heaviest rounds of a demo ----------

    /// <summary>Measures all rounds of the chosen demo, or goes on with a measurement that was stopped. It is no test and changes no results.</summary>
    internal async Task MeasureRounds()
    {
        using IDisposable quiet = model.Quiet(); await model.Checks.Done; if (busy || Session != null) return;
        if (model.Recording) { ShowProblem("A demo is open in CS2, or a video is being recorded on the Demos page. Wait until it is done"); return; }
        SetBusy(true, "Checking ..."); Log.Clear(); PlanStep? step = null; List<string> problems;
        try
        {
            await Picker.Done; DemoMatch match = Picker.Match ?? throw new InvalidOperationException(Picker.Problem.Length > 0 ? Picker.Problem : "Choose a demo first"); BenchOptions options = Chosen;
            (step, problems, List<string> repaired) = await Task.Run(() => { List<string> done = EngineChecks.Repair(model.Root); PlanStep s = BenchPlan.MakeRanking(options, model.Root, match); return (s, EngineChecks.Problems(s.Request), done); }); foreach (string line in repaired) Say(line);
        }
        catch (Exception e) { problems = new() { e.Message }; }
        finally { SetBusy(false, ""); }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0 || step == null) return; int minutes = (int)Math.Ceiling(step.Seconds / 60);
        if (Pretend == null && !QuestionDialog.Ask(window, "Take your hands off the mouse and keyboard", $"{InputCounter.Rule(model.Settings.Forgiven)}\n\nCS2 opens once and plays the rounds for about {minutes} minutes. To stop early, press any key. What was measured until then stays, and you can go on later.", "Start", "Cancel")) return;
        (SessionResult? result, string? problem) = await Play(new[] { step }, "Finding the heaviest round"); Picker.ForgetPart(); Picker.Resume(); await Picker.Done; SetRunning(false, ""); ShowState(); ShowNewest(); Open(Side.Demo); progress = 0; Sun.Progress = 0;
        if (problem != null || result is { Failed.Count: > 0 } or { Problems.Count: > 0 }) ShowEnd(said); TellInput(result, "The rounds that were finished are saved, and you can go on later.", "A round that was disturbed was played again.");
    }

    /// <summary>The answer opens by itself, when there is one: after both sides were measured, or when the new test has a baseline.</summary>
    void Answer(BenchOptions options, Turns? turns, string? against)
    {
        TestKind test = options.Dust2 ? TestKind.Dust2 : TestKind.Demo;
        if (turns != null) model.ShowPair(test, turns.Before, turns.After);
        else if ((against ?? model.PairOf(test)?.Before) is string before && before != options.Label && model.Sets(test).Any(s => s.Label == options.Label)) model.ShowPair(test, before, options.Label);
    }

    static string Summary(SessionResult? r, string? problem)
    {
        if (r == null) return $"The tests could not be run: {problem}";
        if (r.Problems.Count > 0) return $"{(r.Stopped ? "Stopped" : "Finished")}, but look at this: {string.Join(" ", r.Problems)}";
        if (r.StoppedByInput != null) return "Stopped, because input was detected";
        if (r.Stopped) return "Stopped. Your settings were put back";
        return r.Failed.Count > 0 ? $"Finished, but this did not work: {string.Join("; ", r.Failed)}" : "All tests are done";
    }

    void SetRunning(bool on, string title)
    {
        Options.Visibility = on ? Visibility.Collapsed : Visibility.Visible; Start.Visibility = on ? Visibility.Collapsed : Visibility.Visible; Stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed; MoreOptions.Visibility = on ? Visibility.Collapsed : Visibility.Visible; LastStats.Visibility = on ? Visibility.Hidden : Visibility.Visible; if (!on) return;
        GiveUp.Visibility = Visibility.Collapsed; ShowProblem(""); Look.Tell(Ask, title); Lead.Text = "CS2 plays by itself. This window comes back at the end."; Look.Tell(Estimate, "Stopping puts your settings back. Runs that are finished stay."); LowerView.SelectedItem = LogTab;
    }

    void SetBusy(bool on, string text) { busy = on; Options.IsEnabled = Apps.IsEnabled = !on; UpdateStart(); if (on) Look.Tell(Estimate, text); Mouse.OverrideCursor = on ? Cursors.AppStarting : null; if (!on && closeWhenReady) { closeWhenReady = false; Dispatcher.BeginInvoke(new Action(window.Close), DispatcherPriority.Background); } }

    /// <summary>Puts back what an earlier test or a crash left behind.</summary>
    async Task Repair()
    {
        using IDisposable quiet = model.Quiet(); // the demos are not checked at the same time. They would take this for a running test and wait a whole minute
        SetBusy(true, "Checking what an earlier test left behind ..."); // no test may begin before this is done
        try { foreach (string line in await Task.Run(() => EngineChecks.Repair(model.Root))) Say(line); } catch (Exception e) { Say($"Problem while putting back earlier settings: {e.Message}"); }
        if (background.HasSomethingToBringBack) await BringBack(); else SetBusy(false, "");
        await (looking = LookAtPc());
    }
    /// <summary>Reads how the PC is set up. No test begins before it is done, because nothing may happen beside one.</summary>
    async Task LookAtPc() { try { today = await Task.Run(() => EngineChecks.Today(model.Root, Kind0)); ShowBaseline(); } catch (Exception e) when (Errors.OfFile(e)) { } } // then only the age of the baseline is known
    Task looking = Task.CompletedTask;
    TestKind Kind0 => model.Settings.Testing.Dust2 ? TestKind.Dust2 : TestKind.Demo;

    // ---------- background apps ----------

    void UpdateAppButton() { bool closed = background.HasSomethingToBringBack; Apps.Content = closed ? "Bring them back" : "Close some first"; AppsText.Text = closed ? "Background apps are closed." : "Other programs can disturb a test."; }

    async Task CloseOrBringBack()
    {
        if (busy) return;
        if (background.HasSomethingToBringBack) { await BringBack(); window.Activate(); return; }
        SetBusy(true, "Looking for background apps ..."); List<RunningApp> apps;
        try { apps = await Task.Run(AppFinder.Find); } catch (Exception e) { Say($"The running apps could not be listed: {e.Message}"); return; } finally { SetBusy(false, ""); }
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
        finally { SetBusy(false, ""); UpdateAppButton(); }
    }

    /// <summary>Returns what the user has to do.</summary>
    async Task<List<string>> BringBack()
    {
        SetBusy(true, "Bringing your apps back ..."); List<string> problems;
        try { (List<string> done, problems) = await Task.Run(background.BringBack); foreach (string line in done.Concat(problems)) Say(line); }
        catch (Exception e) { problems = new() { $"Problem while bringing the apps back: {e.Message}" }; Say(problems[0]); }
        finally { SetBusy(false, ""); UpdateAppButton(); }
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
        if (busy) { closeWhenReady = true; Look.Tell(Estimate, "Closing as soon as this is done ..."); return false; } // for example, apps that are just being closed have to come back afterwards
        if (Session != null) { if (!asking) Dispatcher.BeginInvoke(new Action(AskToStop), DispatcherPriority.Background); return false; } // a window that is just closing can neither be shown nor ask
        if (!background.HasSomethingToBringBack) return true;
        Dispatcher.BeginInvoke(new Action(async () => { List<string> problems = await BringBack(); if (problems.Count > 0) QuestionDialog.Tell(window, "Not everything came back", string.Join("\n\n", problems)); closing = true; window.Close(); }), DispatcherPriority.Background);
        return false;
    }
}
