using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

partial class SettingsPage : UserControl
{
    public SettingsPage(AppModel model, MainWindow window)
    {
        InitializeComponent(); Help.AddTo(this); Sky.IsChecked = model.Settings.AnimatedSky && Motion.WindowsAllowsIt; Sky.IsEnabled = Motion.WindowsAllowsIt; Where.Text = model.Root; Where.ToolTip = model.Root; Version.Text = $"CS2 Benchmark {typeof(SettingsPage).Assembly.GetName().Version!.ToString(3)}";
        SkyNote.Text = Motion.WindowsAllowsIt ? "Clouds drift and stars twinkle while this window is in front. It always stands still while a test runs or another program is in front." : "Animations are switched off in Windows: Settings, Accessibility, Visual effects.";
        void Change() { model.Settings.AnimatedSky = Sky.IsChecked == true; window.UpdateMotion(); model.SaveSettings(); }
        Sky.Checked += delegate { Change(); }; Sky.Unchecked += delegate { Change(); }; Open.Click += delegate { Folders.Open(model.Root, model); }; OpenGuide.Click += delegate { new Dialogs.GuideDialog(Window.GetWindow(this)!).ShowDialog(); };
        HighPower.IsChecked = model.Settings.HighPower; void Power() { model.Settings.HighPower = HighPower.IsChecked == true; model.SaveSettings(); } HighPower.Checked += delegate { Power(); }; HighPower.Unchecked += delegate { Power(); };
        foreach (int n in InputCounter.Choices) Forgiven.Items.Add(new ComboBoxItem { Tag = n, Content = n switch { InputCounter.AnyMovement => "No movement stops it", 0 => "Any movement stops it", 1 => "The 2nd movement stops it", _ => $"The {n + 1}th movement stops it" } });
        Forgiven.SelectedIndex = Math.Max(0, InputCounter.Choices.ToList().IndexOf(model.Settings.Forgiven)); Forgiven.SelectionChanged += delegate { if (Forgiven.SelectedItem is ComboBoxItem { Tag: int n }) { model.Settings.Forgiven = n; model.SaveSettings(); } };
        for (int n = 1; n <= BenchPlan.MostLatencyRuns; n++) LatencyRuns.Items.Add(new ComboBoxItem { Content = n == 1 ? "1 run" : $"{n} runs" });
        LatencyRuns.SelectedIndex = model.Settings.LatencyRuns - 1; LatencyRuns.SelectionChanged += delegate { model.Settings.LatencyRuns = LatencyRuns.SelectedIndex + 1; model.Use(model.Settings.Tools); }; // the Test page shows how long it takes
        EndSound.IsChecked = model.Settings.EndSound; void Sound() { model.Settings.EndSound = EndSound.IsChecked == true; model.SaveSettings(); } EndSound.Checked += delegate { Sound(); }; EndSound.Unchecked += delegate { Sound(); };
        void Usable() { WatchOverlay.IsEnabled = WatchWarn.IsEnabled = WatchOffered.IsChecked == true; OverlayValues.IsEnabled = WatchOverlay.IsEnabled && WatchOverlay.IsChecked == true; }
        bool showing = false; void ShowWatching() { showing = true; WatchOverlay.IsChecked = model.Settings.Watching.Overlay; WatchWarn.IsChecked = model.Settings.Watching.Warn; WatchOffered.IsChecked = model.Settings.Watching.Offered; foreach (CheckBox b in OverlayValues.Children) b.IsChecked = model.Settings.Watching.Shows((string)b.Content); Usable(); showing = false; } void Watching() { if (showing) return; model.Settings.Watching = new() { Overlay = WatchOverlay.IsChecked == true, Warn = WatchWarn.IsChecked == true, Offered = WatchOffered.IsChecked == true, Without = string.Join(",", OverlayValues.Children.Cast<CheckBox>().Where(b => b.IsChecked != true).Select(b => b.Content)) }; Usable(); model.SaveSettings(); }
        ShowWatching(); Loaded += delegate { ShowWatching(); }; /* the warning itself can change them */ foreach (CheckBox b in OverlayValues.Children.Cast<CheckBox>().Concat(new[] { WatchOffered, WatchOverlay, WatchWarn })) { b.Checked += delegate { Watching(); }; b.Unchecked += delegate { Watching(); }; }
        ChangeFolder.Click += async delegate { try { if (FolderDialog.Ask(window, "Where should your results be?", model.Root) is string chosen) await MoveTo(model, window, chosen, (head, text, yes) => QuestionDialog.Ask(window, head, text, yes, "Cancel")); } catch (System.Runtime.InteropServices.COMException e) { Look.Tell(Where, $"The folder could not be chosen: {e.Message}"); } };
        SaveSettings.Click += delegate { var d = new Microsoft.Win32.SaveFileDialog { FileName = "cs2-benchmark-my-settings.json", Filter = "Settings (*.json)|*.json" }; if (d.ShowDialog(window) == true) Export(model, d.FileName); };
        LoadSettings.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Filter = "Settings (*.json)|*.json" }; if (d.ShowDialog(window) == true) Import(model, d.FileName, (head, text, yes) => QuestionDialog.Ask(window, head, text, yes, "Cancel")); };
        LookForUpdate.Click += async delegate { await FindUpdate(); }; GetUpdate.Click += delegate { Links.Open(Release.Page, model); };
        Loaded += delegate { ResetColors.IsEnabled = model.Settings.Colors.Count > 0; }; ResetColors.Click += delegate { model.Settings.Colors.Clear(); model.SaveSettings(); ResetColors.IsEnabled = false; model.Reload(); };
        Installation at = Installation.For(model.Root); OwnTools now = model.Settings.Tools;
        Tool(model, OwnLatency, OwnLatencyNote, at.OwnLatency, now.Latency, (t, on) => t with { Latency = on }); Tool(model, OwnSensors, OwnSensorsNote, at.OwnSensors, now.Sensors, (t, on) => t with { Sensors = on });
        Tool(model, OwnFrames, OwnFramesNote, at.OwnFrames, now.Frames, (t, on) => t with { Frames = on }); Tool(model, OwnDemos, OwnDemosNote, at.OwnDemo, now.Demos, (t, on) => t with { Demos = on });
        ShowNeeded(model); Loaded += delegate { ShowNeeded(model); }; model.ToolsChanged += delegate { ShowNeeded(model); };
        UseLeetify.IsChecked = model.Settings.UseLeetify; void Asking() { model.Settings.UseLeetify = UseLeetify.IsChecked == true; model.SaveSettings(); } UseLeetify.Checked += delegate { Asking(); }; UseLeetify.Unchecked += delegate { Asking(); };
        UpdateLeetify(model); LeetifyKey.PasswordChanged += delegate { UpdateLeetify(model); }; LeetifyGet.Click += delegate { Links.Open(Leetify.KeyPage, model); }; LeetifySave.Click += async delegate { await SaveLeetify(model); };
        LeetifyRemove.Click += delegate { model.Settings.LeetifyKey = ""; model.SaveSettings(); LeetifyKey.Clear(); UpdateLeetify(model); SayLeetify("The key was removed. Leetify is not asked any more."); };
        ShowPro(model); ListGroups();
    }

    /// <summary>The list at the left jumps to a group, and shows in which one the page is.</summary>
    void ListGroups()
    {
        List<TextBlock> heads = List.Children.OfType<TextBlock>().ToList(); foreach (TextBlock h in heads) Groups.Items.Add(h.Text); bool following = false; Groups.SelectedIndex = 0; double TopOf(TextBlock h) => h.TranslatePoint(new Point(0, 0), List).Y;
        Groups.SelectionChanged += delegate { if (!following && Groups.SelectedIndex >= 0) Scroll.ScrollToVerticalOffset(TopOf(heads[Groups.SelectedIndex])); };
        Scroll.ScrollChanged += delegate { int at = heads.FindLastIndex(h => TopOf(h) <= Scroll.VerticalOffset + 40); if (at < 0 || Groups.IsKeyboardFocusWithin) return; following = true; Groups.SelectedIndex = at; following = false; };
        Scroll.SizeChanged += delegate { List.Margin = new Thickness(0, 0, 18, Math.Max(18, Scroll.ActualHeight - (List.ActualHeight - TopOf(heads[heads.Count - 1])))); }; // so the last group can stand at the top too
        Parts.Room.Watch(this, room => { Heading.FontSize = room.Low ? 28 : 38; Heading.LineHeight = room.Low ? 33 : 43; });
    }

    /// <summary>The switches of the Pro events page. What belongs to a part that is off cannot be changed.</summary>
    void ShowPro(AppModel model)
    {
        ProChoice p = model.Settings.Pro; ProShown.IsChecked = p.Shown; ProWeb.IsChecked = p.Web; ProAds.IsChecked = p.BlockAds; ProCookies.IsChecked = p.AnswerCookies; ProTables.IsChecked = p.Tables;
        void Usable() { ProWeb.IsEnabled = ProTables.IsEnabled = ProShown.IsChecked == true; ProAds.IsEnabled = ProCookies.IsEnabled = ProWeb.IsEnabled && ProWeb.IsChecked == true; }
        void Change() { model.UsePro(new ProChoice { Shown = ProShown.IsChecked == true, Web = ProWeb.IsChecked == true, BlockAds = ProAds.IsChecked == true, AnswerCookies = ProCookies.IsChecked == true, Tables = ProTables.IsChecked == true }); Usable(); }
        Usable(); foreach (CheckBox b in new[] { ProShown, ProWeb, ProAds, ProCookies, ProTables }) { b.Checked += delegate { Change(); }; b.Unchecked += delegate { Change(); }; }
    }

    /// <summary>Connects the switch of one of our own programs. Each of them has such a line above. Without its program it cannot be switched on, and the note says why.</summary>
    void Tool(AppModel model, CheckBox box, TextBlock note, string program, bool on, Func<OwnTools, bool, OwnTools> with)
    {
        string usual = note.Text; box.IsChecked = on; void Change() { model.Use(with(model.Settings.Tools, box.IsChecked == true)); Check(); }
        void Check() { bool there = File.Exists(program); box.IsEnabled = there || box.IsChecked == true; note.Text = there ? usual : $"{Path.GetFileName(program)} is missing in the folder bin\\tools, so this cannot be used. Download CS2 Benchmark again."; } // one that is still on can be switched off
        Check(); Loaded += delegate { Check(); }; box.Checked += delegate { Change(); }; box.Unchecked += delegate { Change(); };
    }

    /// <summary>What the tests need, with what is missing first.</summary>
    void ShowNeeded(AppModel model)
    {
        List<NeededProgram> all = NeededPrograms.For(model.Root, model.Settings.Tools), missing = all.Where(p => !p.Found).ToList(), found = all.Where(p => p.Found).ToList(); Needed.Children.Clear();
        NeededHead.Text = missing.Count == 0 ? "Everything that the tests need is there" : $"{missing.Count} of {all.Count} things that the tests need are missing";
        foreach (NeededProgram p in missing) Needed.Children.Add(new TextBlock { Style = Look.Style("Note"), Margin = new Thickness(0, 2, 0, 2), Text = $"Missing: {p.Name}, for {p.WhatFor}. {p.Help}" });
        if (found.Count > 0) Needed.Children.Add(new TextBlock { Style = Look.Style("Note"), Margin = new Thickness(0, 2, 0, 2), Text = $"Found: {string.Join(", ", found.Select(p => p.Name))}." });
    }

    // ---------- files ----------

    /// <summary>Uses another folder for the results, and copies them there when it has none. The old ones stay where they are.</summary>
    /// <param name="ask">Head, text and the answer that goes on.</param>
    internal async Task MoveTo(AppModel model, MainWindow window, string folder, Func<string, string, string, bool> ask)
    {
        if (model.Recording) { Look.Tell(Where, "Wait until the video is finished."); return; }
        if (ResultsHome.Problem(model.Root, model.Home, folder) is string wrong) { Look.Tell(Where, wrong); return; }
        bool there = ResultsHome.HasResults(folder);
        if (!ask("Use this folder for your results?", $"{folder}\n\n{(there ? "It has results already. They are shown from now on, and nothing is copied." : "Your results, recordings and settings are copied there. The old ones stay where they are, and you can delete them yourself later.")}\n\nCS2 Benchmark starts again after that.", there ? "Use it" : "Copy and use it")) return;
        window.IsEnabled = false; Look.Tell(Where, "Copying ...");
        try { model.SaveSettings(); await Task.Run(() => { if (!there) ResultsHome.Copy(model.Root, folder); ResultsHome.Use(model.Home, folder); }); }
        catch (Exception e) when (Errors.OfFile(e) || e is InvalidOperationException) { Look.Tell(Where, $"Not everything could be copied, so your results stay where they are: {e.Message}"); return; }
        finally { window.IsEnabled = true; }
        model.Restart();
    }

    internal void Export(AppModel model, string file)
    {
        try { File.WriteAllText(file, SettingsFile.Export(model.Settings)); Look.Tell(FileNote, $"Saved: {file}"); } catch (Exception e) when (Errors.OfFile(e)) { Look.Tell(FileNote, $"This could not be saved: {e.Message}"); }
    }

    internal void Import(AppModel model, string file, Func<string, string, string, bool> ask)
    {
        AppSettings loaded; try { loaded = SettingsFile.Import(model.Settings, File.ReadAllText(file)); } catch (Exception e) when (Errors.OfFile(e)) { Look.Tell(FileNote, $"Nothing was changed: {e.Message}"); return; }
        if (model.Settings.Untouchable) { Look.Tell(FileNote, "Nothing was changed, because your settings could not be read when the app started. Start it again."); return; }
        if (model.Recording) { Look.Tell(FileNote, "Wait until the video is finished."); return; }
        if (!ask("Use the settings of this file?", "They replace yours. Your results do not change.\n\nCS2 Benchmark starts again after that.", "Use them")) return;
        try { loaded.Save(model.Root); } catch (Exception e) when (Errors.OfFile(e)) { Look.Tell(FileNote, $"Nothing was changed: {e.Message}"); return; }
        model.Restart();
    }

    async Task FindUpdate()
    {
        LookForUpdate.IsEnabled = false; Look.Tell(UpdateNote, "Asking GitHub ..."); GetUpdate.Visibility = Visibility.Collapsed; Version own = typeof(SettingsPage).Assembly.GetName().Version!;
        try { Release newest = await Task.Run(() => Updates.Newest()); Look.Tell(UpdateNote, newest.Compare(own)); GetUpdate.Visibility = newest.IsAbove(own) ? Visibility.Visible : Visibility.Collapsed; }
        catch (InvalidOperationException e) { Look.Tell(UpdateNote, $"{e.Message}."); }
        finally { LookForUpdate.IsEnabled = true; }
    }

    void UpdateLeetify(AppModel model) { LeetifySave.IsEnabled = LeetifyKey.Password.Trim().Length > 0; LeetifyRemove.IsEnabled = model.Settings.LeetifyKey.Length > 0; if (LeetifyKey.Password.Length == 0) SayLeetify(model.Settings.LeetifyKey.Length == 0 ? "" : Leetify.Show(model.Settings.LeetifyKey).Length > 0 ? "A key is saved." : "The saved key cannot be read, because it was saved by another Windows user or on another PC. Enter it again."); }

    void SayLeetify(string text) { LeetifyNote.Text = text; LeetifyNote.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

    /// <summary>Asks Leetify once, so a wrong key is noticed here and not later.</summary>
    async Task SaveLeetify(AppModel model)
    {
        string key = LeetifyKey.Password.Trim(); LeetifySave.IsEnabled = false; SayLeetify("Asking Leetify ...");
        try
        {
            string id = await Task.Run(() => model.Demos.OwnSteamId), says = "The key was saved. It will be tested when somebody is signed in to Steam on this PC.";
            if (id.Length > 0) { int n = (await model.Leetify.Matches(key, id, CancellationToken.None)).Count; says = $"The key works and was saved. Leetify knows {n} of your matches."; }
            model.Settings.LeetifyKey = Leetify.Hide(key); model.SaveSettings(); LeetifyKey.Clear(); UpdateLeetify(model); SayLeetify(says);
        }
        catch (InvalidOperationException e) { SayLeetify($"{e.Message}. The key was not saved."); LeetifySave.IsEnabled = true; }
    }
}
