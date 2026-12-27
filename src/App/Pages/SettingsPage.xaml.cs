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
        LookForUpdate.Click += async delegate { await FindUpdate(); }; GetUpdate.Click += delegate { Links.Open(Release.Page, model); };
        Loaded += delegate { ResetColors.IsEnabled = model.Settings.Colors.Count > 0; }; ResetColors.Click += delegate { model.Settings.Colors.Clear(); model.SaveSettings(); ResetColors.IsEnabled = false; model.Reload(); };
        Installation at = Installation.For(model.Root); OwnTools now = model.Settings.Tools;
        Tool(model, OwnLatency, OwnLatencyNote, at.OwnLatency, now.Latency, (t, on) => t with { Latency = on }); Tool(model, OwnSensors, OwnSensorsNote, at.OwnSensors, now.Sensors, (t, on) => t with { Sensors = on });
        Tool(model, OwnFrames, OwnFramesNote, at.OwnFrames, now.Frames, (t, on) => t with { Frames = on }); Tool(model, OwnDemos, OwnDemosNote, at.OwnDemo, now.Demos, (t, on) => t with { Demos = on });
        ShowNeeded(model); Loaded += delegate { ShowNeeded(model); }; model.ToolsChanged += delegate { ShowNeeded(model); };
        UpdateLeetify(model); LeetifyKey.PasswordChanged += delegate { UpdateLeetify(model); }; LeetifyGet.Click += delegate { Links.Open(Leetify.KeyPage, model); }; LeetifySave.Click += async delegate { await SaveLeetify(model); };
        LeetifyRemove.Click += delegate { model.Settings.LeetifyKey = ""; model.SaveSettings(); LeetifyKey.Clear(); UpdateLeetify(model); SayLeetify("The key was removed. Leetify is not asked any more."); };
        ShowPro(model);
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
