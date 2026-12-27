using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Pages;

/// <summary>How far the chosen demo is.</summary>
enum DemoState { None, NotThere, NoManager, Reading, Broken, Ready }

/// <summary>
/// Chooses a demo, through whose eyes it is seen, and which part of it is used. The demo is read in the background as soon as it is chosen, at low priority and
/// only while this can be seen.
/// </summary>
partial class DemoPicker : UserControl
{
    internal sealed record PlayerItem(string Id, string Text) { public override string ToString() => Text; }
    internal sealed record PartItem(string Text, DemoPart Test, VideoPart Video, int Round) { public override string ToString() => Text; }
    /// <summary>What a demo test measures. The same numbers as in the engine.</summary>
    const int Measured = 60, WarmUp = 10, Tail = 3;

    AppModel? model; bool forVideo, filling, paused; int wanted; CancellationTokenSource? reading; string shown = ""; readonly DispatcherTimer typed = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public DemoPicker()
    {
        InitializeComponent(); typed.Tick += delegate { typed.Stop(); Start(); };
        FileBox.TextChanged += delegate { ShowName(); typed.Stop(); if (File != shown) { Cancel(); Match = null; shown = ""; Fill(); typed.Start(); } else Describe(); };
        Views.SelectionChanged += delegate { if (!filling) FillParts(); }; Parts.SelectionChanged += delegate { if (!filling) Describe(); };
        Browse.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Filter = "CS2 demo (*.dem)|*.dem" }; if (d.ShowDialog(Window.GetWindow(this)) == true) FileBox.Text = d.FileName; };
        Suggest.Click += delegate { OpenSuggestions(); }; IsVisibleChanged += delegate { if (IsVisible) { ShowName(); Start(); } else Cancel(); }; FileBox.LostKeyboardFocus += delegate { ShowName(); };
    }

    public void Connect(AppModel model, bool forVideo)
    {
        this.model = model; this.forVideo = forVideo; PartHead.Text = forVideo ? "Record" : "Measure"; AutomationProperties.SetName(Parts, PartHead.Text); Fill();
    }

    /// <summary>The name of a demo is at the end of its path, so that is the part to show.</summary>
    void ShowName() { FileBox.ToolTip = FileBox.Text.Length > 0 ? FileBox.Text : null; if (!FileBox.IsKeyboardFocused) Dispatcher.BeginInvoke(new Action(() => FileBox.ScrollToHorizontalOffset(double.MaxValue)), DispatcherPriority.Loaded); }

    /// <summary>The demo, the view or the part is another one now, or the demo was read.</summary>
    public event Action? Changed;

    public string File { get => FileBox.Text.Trim(); set => FileBox.Text = value; }
    /// <summary>What was found in the demo, or null while it is not read.</summary>
    public DemoMatch? Match { get; private set; }
    public DemoOwner Owner { get; private set; } = DemoOwner.Nobody;
    /// <summary>Why the demo could not be read. Empty when nothing went wrong.</summary>
    public string Problem { get; private set; } = "";
    public DemoState State => Match != null ? DemoState.Ready : Problem.Length > 0 ? DemoState.Broken : reading != null ? DemoState.Reading : File.Length == 0 ? DemoState.None : !System.IO.File.Exists(File) ? DemoState.NotThere : model?.Demos.CanRead == false ? DemoState.NoManager : DemoState.Reading; // it is read in a moment
    public PartItem Part => (PartItem?)Parts.SelectedItem ?? Items(new List<UtilityScore>())[0];
    /// <summary>The Steam ID of the chosen player, else of the owner. Empty when nobody is known.</summary>
    public string Player => ((PlayerItem?)Views.SelectedItem)?.Id is { Length: > 0 } id ? id : Owner.Player;
    /// <summary>For a test: just what is shown here. When the demo was not read yet, the test looks for the owner and the round itself.</summary>
    public DemoChoice Choice => Match == null ? new() { Part = Part.Test } : new() { Part = Part.Test, Round = Chosen?.Round.Number ?? 0, Player = Player, Why = Player.Length > 0 && Player == Owner.Player ? Owner.Why : "", Decided = true };
    /// <summary>Done when nothing is read any more.</summary>
    public Task Done { get; private set; } = Task.CompletedTask;
    public List<UtilityScore> Scores { get; private set; } = new();
    /// <summary>The round that is used, or null when it is more than one or not known yet.</summary>
    public UtilityScore? Chosen => Match is DemoMatch m && Scores.Count > 0 && Part.Test == DemoPart.Utility && Part.Video == VideoPart.Round ? Part.Round == 0 ? UtilityScore.Best(Scores, m.TickRate, Measured, Tail) : Scores.First(s => s.Round.Number == Part.Round) : null;

    public void ChooseRound(int number) { if (Parts.Items.OfType<PartItem>().FirstOrDefault(p => p.Round == number && number > 0) is PartItem p) Parts.SelectedItem = p; }

    // ---------- reading ----------

    /// <summary>Nothing may be read beside a test.</summary>
    public void Pause() { paused = true; Cancel(); }
    public void Resume() { paused = false; Start(); }

    void Cancel() { reading?.Cancel(); reading = null; }

    void Start() { if (model != null && !paused && IsVisible && Match == null && reading == null) Done = Read(model); }

    async Task Read(AppModel model)
    {
        string file = File; if (file.Length == 0 || !System.IO.File.Exists(file) || !model.Demos.CanRead) { Problem = ""; Describe(); return; }
        using var stop = new CancellationTokenSource(); reading = stop; shown = file; Problem = ""; Describe();
        try
        {
            (DemoMatch match, DemoOwner owner) = await Task.Run(() => { DemoMatch m = model.Demos.Read(file, stop.Token); return (m, model.Demos.OwnerOf(m)); });
            if (stop.IsCancellationRequested) return;
            reading = null; Match = match; Owner = owner; Fill();
        }
        catch (OperationCanceledException) { } // another demo was chosen, or a test starts
        catch (Exception e) when (!stop.IsCancellationRequested) { reading = null; Problem = $"This demo could not be read: {e.Message}"; Describe(); }
        catch (Exception) { } // nobody waits for this demo any more
    }

    // ---------- the lists ----------

    void Fill()
    {
        if (model == null) return;
        filling = true; string before = ((PlayerItem?)Views.SelectedItem)?.Id ?? ""; Views.Items.Clear(); if (Match == null) Owner = DemoOwner.Nobody;
        Views.Items.Add(new PlayerItem("", Match == null ? "Me" : Owner.IsKnown ? $"{Match.NameOf(Owner.Player)} (you)" : forVideo ? "Choose a player" : "The player who lives longest"));
        if (Match != null) foreach (KeyValuePair<string, string> p in Match.Players.Where(p => p.Key != Owner.Player).OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase)) Views.Items.Add(new PlayerItem(p.Key, p.Value.Length > 0 ? p.Value : p.Key));
        Views.SelectedItem = Views.Items.OfType<PlayerItem>().FirstOrDefault(p => p.Id == before) ?? Views.Items[0]; Views.IsEnabled = Match != null; filling = false; FillParts();
    }

    List<PartItem> Items(List<UtilityScore> rated)
    {
        var items = new List<PartItem> { new("Hardest round", DemoPart.Utility, VideoPart.Round, 0) };
        if (forVideo) { items.Add(new("All kills of this player", DemoPart.Utility, VideoPart.Kills, 0)); items.Add(new("All rounds until this player dies", DemoPart.Utility, VideoPart.Lives, 0)); items.Add(new("The whole match", DemoPart.Utility, VideoPart.Match, 0)); }
        else items.Add(new("Full buy, as in older tests", DemoPart.FullBuy, VideoPart.Round, 0));
        items.AddRange(rated.Where(s => s.Plays).Select(s => new PartItem($"Round {s.Round.Number}, score {s.Score}", DemoPart.Utility, VideoPart.Round, s.Round.Number))); return items;
    }

    void FillParts()
    {
        bool ask = wanted > 0 && Match != null; filling = true; PartItem? before = (PartItem?)Parts.SelectedItem; Scores = Match == null ? new() : UtilityScore.Rate(Match, Player); Parts.Items.Clear(); foreach (PartItem p in Items(Scores)) Parts.Items.Add(p);
        Parts.SelectedItem = Parts.Items.OfType<PartItem>().FirstOrDefault(p => before != null && (p.Test, p.Video, p.Round) == (before.Test, before.Video, before.Round)) ?? Parts.Items[0]; if (ask) { ChooseRound(wanted); wanted = 0; } filling = false; Describe();
    }

    void Describe()
    {
        bool nobody = Match != null && !Owner.IsKnown && Player.Length == 0; ViewNote.Text = nobody ? "None of the players could be found as you." : ""; ViewNote.Visibility = nobody ? Visibility.Visible : Visibility.Collapsed;
        string why = Match != null && Owner.IsKnown && Player == Owner.Player ? $"This is you: {Owner.Why}" : ""; Views.ToolTip = why.Length > 0 ? why : null; AutomationProperties.SetHelpText(Views, why);
        DemoState state = State; string more = ""; PartNote.Text = state switch
        {
            DemoState.None => "Choose a demo.", DemoState.NotThere => "This file does not exist.", DemoState.NoManager => "CS Demo Manager is needed to read demos. It was not found.", DemoState.Reading => "Reading the demo ...", DemoState.Broken => Problem,
            _ => Part.Test == DemoPart.FullBuy ? "A long round in which both sides could buy everything. Choose it to compare with older results." : Chosen is UtilityScore s ? Sentence(s, out more) : ""
        };
        PartNote.Foreground = Look.Brush(state is DemoState.NotThere or DemoState.NoManager or DemoState.Broken ? "Alert" : "Muted"); PartNote.ToolTip = more.Length > 0 ? more : null; AutomationProperties.SetHelpText(PartNote, more);
        PartNote.Visibility = PartNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke();
    }

    /// <summary>What makes this round heavy. The score and the buys are only the reason for it, so they are in the hint.</summary>
    string Sentence(UtilityScore s, out string more)
    {
        DemoRound r = DemoRound.SelectUtility(Match!, Player, Owner.Player == Player && Player.Length > 0, s.Round.Number, Measured, WarmUp, Tail); string death = forVideo ? "" : r.DescribeDeath(Measured); more = $"{(forVideo ? "" : r.DescribeStart() + ". " + (death.Length > 0 ? "After a death CS2 shows another player. " : ""))}{r.DescribeScore()}."; return $"{r.DescribePeak(Match!.TickRate)}.{(death.Length > 0 ? $" {death}." : "")}";
    }

    public void OpenSuggestions()
    {
        if (model == null) return; var d = new DemosDialog(Window.GetWindow(this)!, model, forVideo); Cancel(); bool chosen = d.ShowDialog() == true;
        if (chosen && d.Chosen is string file) { wanted = d.ChosenRound; if (file == File) Match = null; else FileBox.Text = file; }
        typed.Stop(); if (Match != null) FindOwner(Match, model); else Start();
    }

    /// <summary>Who owns a demo can become clear when more demos were read.</summary>
    async void FindOwner(DemoMatch match, AppModel model)
    {
        DemoOwner now; try { now = await Task.Run(() => model.Demos.OwnerOf(match)); } catch (Exception e) when (Errors.OfFile(e)) { return; } // then it stays as it is shown
        if (Match == match && now != Owner) { Owner = now; Fill(); }
    }
}
