using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>How far the chosen demo is.</summary>
enum DemoState { None, NotThere, NoManager, Reading, Broken, WrongPlace, Ready }

/// <summary>
/// Chooses a demo, through whose eyes it is seen, and which part of it is used. The demo is read in the background as soon as it is chosen, at low priority and
/// only while this can be seen.
/// </summary>
partial class DemoPicker : UserControl
{
    internal sealed record PlayerItem(string Id, string Text) { public override string ToString() => Text; }
    internal sealed record PartItem(string Text, DemoPart Test, VideoPart Video, int Round) { public override string ToString() => Text; }
    /// <summary>What is chosen as soon as the demo was read. Without a player it is the owner.</summary>
    /// <param name="Measured">The round is one that was measured before. It shows as the hardest one when it still is.</param>
    sealed record Wish(string? Player, DemoPart Test, VideoPart Video, int Round, bool Measured = false);
    /// <summary>What a demo test measures. The same numbers as in the engine.</summary>
    const int Measured = 60, WarmUp = 10, Tail = 3;
    internal const string ManagerPage = "https://cs-demo-manager.com/";

    AppModel? model; bool forVideo, filling, paused; Wish? wish; CancellationTokenSource? reading; string shown = ""; DemoState told; (long, DateTime) version; Window? at; readonly DispatcherTimer typed = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public DemoPicker()
    {
        InitializeComponent(); Theme.Help.AddTo(this); typed.Tick += delegate { typed.Stop(); Start(); };
        FileBox.TextChanged += delegate { notOpened = ""; ShowName(); typed.Stop(); if (File != shown) { Cancel(); wish = null; Match = null; Problem = shown = ""; filling = true; Only.Text = ""; filling = false; /* they are of the other demo */ Fill(); typed.Start(); } else Describe(); };
        Views.SelectionChanged += delegate { if (!filling) FillParts(); };
        Parts.SelectionChanged += delegate { if (filling) return; if (Match == null && wish != null) wish = wish with { Test = Part.Test, Video = Part.Video, Round = Part.Round, Measured = false }; Describe(); }; // what is chosen while the demo is read is newer than the wish
        foreach (string s in new[] { "This player", "The enemy" }) SeenFrom.Items.Add(s); SeenFrom.SelectedIndex = 0; SeenFrom.SelectionChanged += delegate { Describe(); }; Only.TextChanged += delegate { OnlyHint.Visibility = Only.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!filling) Describe(); };
        Browse.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Filter = Filter }; if (d.ShowDialog(Window.GetWindow(this)) == true) _ = Open(d.FileName); };
        ShowPlace.Click += delegate { Help(); }; Suggest.Click += delegate { if (ManagerMissing) Help(); else OpenSuggestions(); }; IsVisibleChanged += delegate { ShowOrRest(); }; FileBox.GotKeyboardFocus += delegate { ShowName(); }; FileBox.LostKeyboardFocus += delegate { ShowName(); };
        Loaded += delegate { if (at != null) at.Activated -= LookAgain; at = Window.GetWindow(this); if (at != null) at.Activated += LookAgain; }; Unloaded += delegate { if (at != null) at.Activated -= LookAgain; at = null; };
    }

    public void Connect(AppModel model, bool forVideo)
    {
        this.model = model; this.forVideo = forVideo; PartHead.Text = forVideo ? "Record" : "Measure"; AutomationProperties.SetName(Parts, PartHead.Text); if (!forVideo) ((Panel)More.Parent).Children.Remove(More); /* a test always measures one round */ Fill();
        model.DemoMoved += (from, to) =>
        {
            if (!File.Equals(from, StringComparison.OrdinalIgnoreCase)) return; if (Match != null) shown = to; FileBox.Text = to; // it is the same demo, so what was read and chosen stays
        };
        model.DemoOpened += Adopt; Adopt();
        if (!forVideo) model.ToolsChanged += delegate { if (Match == null) ReadAgain(); }; // the other program can be there, or read what this one could not. What was read stays, because both find the same
    }

    internal const string Filter = "Demos and packed demos|*.dem;*.zst;*.gz;*.rar;*.zip;*.7z";

    /// <summary>Another page opened a demo. This one uses it too, but never while CS2 is playing the one before it.</summary>
    void Adopt() { if (model == null || model.Demo == adopted || forVideo && model.Recording) return; adopted = model.Demo; if (!File.Equals(adopted, StringComparison.OrdinalIgnoreCase)) FileBox.Text = adopted; }
    string adopted = "";
    void Announce(string file) { adopted = file; model?.OpenDemo(file); }

    /// <summary>Opens a demo that the user gave. A packed one is unpacked first, and of several demos in it the first one is taken.</summary>
    public async Task Open(string file)
    {
        if (model == null || unpacking) return; if (!ProDemos.NeedsUnpacking(file)) { if (file == File) ReadAgain(); else FileBox.Text = file; return; }
        using var stop = new CancellationTokenSource(); packed = stop; unpacking = true; Changed?.Invoke(); Look.Tell(PartNote, $"Unpacking {Path.GetFileName(file)} ..."); PartNote.Foreground = Look.Brush("Muted"); PartNote.Visibility = Visibility.Visible; Browse.IsEnabled = Suggest.IsEnabled = false; List<string> made = new(); string problem = "";
        try { AppModel m = model; made = await Task.Run(() => m.ProDemos.Unpack(file, stop.Token)); } catch (OperationCanceledException) { problem = "Unpacking was stopped by a test. Open the file again."; } catch (InvalidOperationException e) { problem = $"{e.Message}."; } finally { unpacking = false; packed = null; Browse.IsEnabled = Suggest.IsEnabled = true; }
        notOpened = problem; if (problem.Length > 0) { Describe(); return; }
        if (made[0] == File) ReadAgain(); else FileBox.Text = made[0]; if (made.Count > 1) model.Say($"There were {made.Count} demos in {Path.GetFileName(file)}. They are all in {Path.GetDirectoryName(made[0])}, and the first one is open.");
    }
    bool unpacking; CancellationTokenSource? packed;
    /// <summary>A demo that was given is being unpacked, so the one that is shown is not the one that is wanted.</summary>
    public bool Unpacking => unpacking;
    string notOpened = ""; // why the file that the user gave last could not be opened. It stays until another one is chosen, although the demo before it is still open

    /// <summary>The program that reads the demos.</summary>
    OwnTools Tools => forVideo ? model!.Demos.ReaderForVideos(model.Settings.Tools) : model!.Settings.Tools;
    /// <summary>The user has to install CS Demo Manager. Our own program comes with the app.</summary>
    bool ManagerMissing => State == DemoState.NoManager && !Tools.Demos;

    /// <summary>Shows only the name of the demo, or its whole path for who types in the box.</summary>
    void ShowName()
    {
        FileBox.ToolTip = FileBox.Text.Length > 0 ? FileBox.Text : null; string name = FileBox.IsKeyboardFocused ? "" : File.Substring(File.LastIndexOfAny(new[] { '\\', '/' }) + 1); FileName.Text = name;
        if (name.Length > 0) FileBox.Foreground = Brushes.Transparent; else FileBox.ClearValue(ForegroundProperty);
    }

    /// <summary>CS Demo Manager was installed, or the demo was copied or replaced, while another program was in front.</summary>
    void LookAgain(object? sender, EventArgs e) { if (reading == null && !paused && Needed && (Match == null && Problem.Length == 0 ? State != told : Version(File) != version)) ReadAgain(); }

    /// <summary>Everything that is chosen stays.</summary>
    bool Needed => IsVisible || wanted; bool wanted;
    /// <summary>The page is about this demo although the picker itself is folded away. Without it a demo is only read while somebody can see the picker.</summary>
    public bool Wanted { get => wanted; set { if (wanted == value) return; wanted = value; ShowOrRest(); } }
    void ShowOrRest() { Adopt(); if (Needed) { ShowName(); LookAgain(null, EventArgs.Empty); Start(); } else Cancel(); }
    void ReadAgain() { if (Match != null) wish ??= new Wish(((PlayerItem?)Views.SelectedItem)?.Id, Part.Test, Part.Video, Part.Round); Cancel(); Match = null; Problem = ""; shown = ""; Fill(); Start(); }

    /// <summary>Another file with the same name has another one.</summary>
    static (long, DateTime) Version(string file) { try { var f = new FileInfo(file); return f.Exists ? (f.Length, f.LastWriteTimeUtc) : default; } catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return default; } }

    /// <summary>What helps when there is no demo to show: another demo, the program that reads them, or the folder it has to leave.</summary>
    public void Help() { if (model == null) return; if (ManagerMissing) Links.Open(ManagerPage, model); else if (State == DemoState.WrongPlace) Links.ShowFile(File, model); else OpenSuggestions(); }

    /// <summary>Chooses what an earlier test measured.</summary>
    public void Restore(LastTest t) { FileBox.Text = t.File; last = t; if (System.IO.File.Exists(t.File)) Announce(t.File); wish = new Wish(t.Player, t.Part, VideoPart.Round, t.Round, true); if (Match != null) Fill(); else { typed.Stop(); Start(); } }

    /// <summary>Opens the demo of a set and waits until it was read.</summary>
    public async Task Load(string file) { if (!File.Equals(file, StringComparison.OrdinalIgnoreCase)) FileBox.Text = file; Announce(file); typed.Stop(); Start(); await Done; }

    /// <summary>Chooses a round of a demo that another page shows. It is seen through nobody chosen, as there, so that its rank is the same.</summary>
    public void Choose(string file, int round) { FileBox.Text = file; Announce(file); wish = new Wish("", DemoPart.Utility, VideoPart.Round, round); if (Match != null) Fill(); else { typed.Stop(); Start(); } }

    /// <summary>The demo, the view or the part is another one now, or the demo was read.</summary>
    public event Action? Changed;

    public string File { get => FileBox.Text.Trim().Trim('"').Trim(); set => FileBox.Text = value; }
    /// <summary>What was found in the demo, or null while it is not read.</summary>
    public DemoMatch? Match { get; private set; }
    public DemoOwner Owner { get; private set; } = DemoOwner.Nobody;
    /// <summary>Why the demo could not be read. Empty when nothing went wrong.</summary>
    public string Problem { get; private set; } = "";
    public DemoState State => Match != null ? DemoState.Ready : Problem.Length > 0 ? EngineChecks.DemoPathProblem(File) != null ? DemoState.WrongPlace : DemoState.Broken : reading != null ? DemoState.Reading : model?.Demos.CanRead(Tools) == false ? DemoState.NoManager : File.Length == 0 ? DemoState.None : !System.IO.File.Exists(File) ? DemoState.NotThere : DemoState.Reading; // it is read in a moment
    public PartItem Part => (PartItem?)Parts.SelectedItem ?? Items(new List<UtilityScore>())[0];
    /// <summary>The Steam ID of the chosen player, else of the owner. Empty when nobody is known.</summary>
    public string Player => ((PlayerItem?)Views.SelectedItem)?.Id is { Length: > 0 } id ? id : Owner.Player;
    /// <summary>For a test: just what is shown here. When the demo was not read yet, the test looks for the owner and the round itself.</summary>
    public DemoChoice Choice => Match == null ? new() { Part = Part.Test } : new() { Part = Part.Test, Round = Chosen?.Round.Number ?? 0, Start = Measures?.StartTick ?? 0, Player = Player, Why = Player.Length > 0 && Player == Owner.Player ? Owner.Why : "", Decided = true };
    /// <summary>Done when nothing is read any more.</summary>
    public Task Done { get; private set; } = Task.CompletedTask;
    public List<UtilityScore> Scores { get; private set; } = new();
    /// <summary>The rounds with their rank, measured or predicted. Null while the demo is not read.</summary>
    public RoundList? Rounds { get; private set; }
    /// <summary>What was measured with this player, or null.</summary>
    public RoundRanking? Ranking => Match == null ? null : RoundRanking.Choose(rankings, Match.Plays(Player) ? Player : "");
    IReadOnlyList<RoundRanking> rankings = Array.Empty<RoundRanking>(); RoundRecipe? now;
    /// <summary>The heaviest round: the first one of the measurement, or else the one that is predicted.</summary>
    UtilityScore Heaviest => Ranking?.Heaviest is RankedRound top && Scores.FirstOrDefault(s => s.Plays && s.Round.Number == top.Round) is UtilityScore measured ? measured : UtilityScore.Best(Scores, Match!.TickRate, Measured, Tail);
    /// <summary>The round that is used, or null when it is more than one or not known yet.</summary>
    public UtilityScore? Chosen => Match != null && Scores.Count > 0 && Part.Test == DemoPart.Utility && Part.Video == VideoPart.Round ? Part.Round == 0 ? Heaviest : Scores.First(s => s.Round.Number == Part.Round) : null;

    /// <summary>The part of the demo that a test measures, or null when it is not known here.</summary>
    public DemoRound? Measures => Chosen is UtilityScore s ? DemoRound.SelectUtility(Match!, Player, Owner.Player == Player && Player.Length > 0, s.Round.Number, Measured, WarmUp, Tail, Ranking, last is LastTest t && t.Round == s.Round.Number && t.Player == (Player.Length > 0 ? Player : t.Player) && File.Equals(t.File, StringComparison.OrdinalIgnoreCase) ? t.Start : 0) : null;
    /// <summary>The same part as in the last test is measured, as long as its round is chosen and its rounds were not measured again.</summary>
    LastTest? last;
    public void ForgetPart() => last = null;

    bool HasRounds => forVideo && Part.Video is VideoPart.Kills or VideoPart.Deaths or VideoPart.Lives;
    /// <summary>The rounds that a video is limited to, or null for all. None while <see cref="OnlyProblem"/> says what is wrong with them.</summary>
    public IReadOnlyCollection<int>? OnlyRounds => HasRounds && Match is DemoMatch m ? VideoRounds.Read(Only.Text, m.Rounds.Select(r => r.Number), out _) : null;
    public string? OnlyProblem { get { string? wrong = null; if (HasRounds && Match is DemoMatch m) VideoRounds.Read(Only.Text, m.Rounds.Select(r => r.Number), out wrong); return wrong; } }
    /// <summary>Kills are seen through the eyes of who dies, and deaths through those of who kills.</summary>
    public bool SeesOther => forVideo && Part.Video is VideoPart.Kills or VideoPart.Deaths && SeenFrom.SelectedIndex == 1;

    public void ChooseRound(int number) { if (Parts.Items.OfType<PartItem>().FirstOrDefault(p => p.Round == number && number > 0) is PartItem p) Parts.SelectedItem = p; }

    // ---------- reading ----------

    /// <summary>Nothing may be read beside a test.</summary>
    public void Pause() { paused = true; Cancel(); packed?.Cancel(); }
    public void Resume() { paused = false; Start(); if (Match != null && model != null) Done = ReadRankings(model, File); }

    /// <summary>The rounds were measured, or CS2 or a setting has changed.</summary>
    async Task ReadRankings(AppModel model, string file)
    {
        try { (IReadOnlyList<RoundRanking> all, RoundRecipe? pc) = await Task.Run(() => (RoundRanking.All(model.Root, file), EngineChecks.RecipeNow(model.Root))); if (Match == null || File != file) return; rankings = all; now = pc; FillParts(); }
        catch (Exception e) when (Errors.OfFile(e)) { } // it stays as it is shown
    }

    /// <summary>The last steps of reading, with their times. A test that waits too long says them.</summary>
    internal string Steps => string.Join(", ", steps); readonly Queue<string> steps = new(); readonly System.Diagnostics.Stopwatch age = System.Diagnostics.Stopwatch.StartNew();
    void Note(string step) { steps.Enqueue($"{age.ElapsedMilliseconds} {step}"); if (steps.Count > 20) steps.Dequeue(); }

    void Cancel() { if (reading != null) Note("cancel"); reading?.Cancel(); reading = null; }

    void Start() { if (model != null && !paused && Needed && Match == null && reading == null) Done = Read(model); }

    async Task Read(AppModel model)
    {
        string file = File; if (file.Length == 0 || !System.IO.File.Exists(file) || !model.Demos.CanRead(Tools)) { Note("nothing to read"); Problem = ""; Describe(); return; }
        Announce(file); using var stop = new CancellationTokenSource(); reading = stop; Note("read"); shown = file; OwnTools tools = Tools; version = Version(file); Problem = ""; Describe();
        try
        {
            if (EngineChecks.DemoPathProblem(file) is string where) throw new NotSupportedException(where);
            (DemoMatch match, DemoOwner owner, IReadOnlyList<RoundRanking> all, RoundRecipe? pc) = await Task.Run(() => { DemoMatch m = model.Demos.Read(file, tools, stop.Token); return (m, model.Demos.OwnerOf(m), RoundRanking.All(model.Root, file), EngineChecks.RecipeNow(model.Root)); });
            Note("done"); if (stop.IsCancellationRequested) return;
            reading = null; Match = match; Owner = owner; rankings = all; now = pc; Fill();
        }
        catch (OperationCanceledException) { } // another demo was chosen, or a test starts
        catch (Exception e) when (!stop.IsCancellationRequested) { Note(e.GetType().Name); reading = null; Problem = Why(e, tools); Describe(); }
        catch (Exception) { } // nobody waits for this demo any more
    }

    internal const string Details = " Details: ";
    /// <summary>What the user can do comes first, and what the analyzer said after it.</summary>
    internal static string Why(Exception e, OwnTools tools) => e is NotSupportedException ? $"{e.Message}." : e is InvalidDataException or FormatException ? $"This demo could not be read. Download it again, or update {tools.DemoSource}.{Details}{Regex.Replace(e.Message, "^The demo could not be analyzed: ", "")}" : e.Message.StartsWith("The demo could not", StringComparison.Ordinal) ? $"{e.Message}." : $"This demo could not be read: {e.Message}";

    // ---------- the lists ----------

    void Fill()
    {
        if (model == null) return;
        filling = true; string before = (Match != null ? wish?.Player : null) ?? ((PlayerItem?)Views.SelectedItem)?.Id ?? ""; Views.Items.Clear(); if (Match == null) Owner = DemoOwner.Nobody;
        Views.Items.Add(new PlayerItem("", Match == null ? "Me" : Owner.IsKnown ? $"{Match.NameOf(Owner.Player)} (you)" : forVideo ? "Choose a player" : "The player who lives longest"));
        if (Match != null) foreach (KeyValuePair<string, string> p in Match.Players.Where(p => p.Key != Owner.Player && Match.Plays(p.Key)).OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase)) Views.Items.Add(new PlayerItem(p.Key, p.Value.Length > 0 ? p.Value : p.Key));
        Views.SelectedItem = Views.Items.OfType<PlayerItem>().FirstOrDefault(p => p.Id == before) ?? Views.Items[0]; Views.IsEnabled = Match != null; filling = false; FillParts();
    }

    List<PartItem> Items(List<UtilityScore> rated)
    {
        var items = new List<PartItem> { new("Hardest round", DemoPart.Utility, VideoPart.Round, 0) };
        if (forVideo) { items.Add(new("All kills of this player", DemoPart.Utility, VideoPart.Kills, 0)); items.Add(new("All deaths of this player", DemoPart.Utility, VideoPart.Deaths, 0)); items.Add(new("All rounds until this player dies", DemoPart.Utility, VideoPart.Lives, 0)); items.Add(new("The whole match", DemoPart.Utility, VideoPart.Match, 0)); }
        else items.Add(new("Full buy, as in older tests", DemoPart.FullBuy, VideoPart.Round, 0));
        items.AddRange(rated.Where(s => s.Plays).Select(s => new PartItem($"Round {s.Round.Number}{(Rounds?.Of(s.Round.Number) is { Rank: int rank } f ? f.HeavyMs != null ? $", number {rank}, {f.Value}" : $", predicted number {rank}" : "")}", DemoPart.Utility, VideoPart.Round, s.Round.Number))); return items;
    }

    void FillParts()
    {
        filling = true; PartItem before = Part; Wish w = Match != null && wish != null ? wish : new Wish(null, before.Test, before.Video, before.Round); if (Match != null) wish = null; Scores = Match == null ? new() : UtilityScore.Rate(Match, Player); Rounds = Match == null ? null : RoundList.Of(Match, Player, Ranking, now); Parts.Items.Clear(); foreach (PartItem p in Items(Scores)) Parts.Items.Add(p);
        int round = w.Measured && Match != null && Scores.Any(s => s.Plays) && Heaviest.Round.Number == w.Round ? 0 : w.Round; Parts.SelectedItem = Parts.Items.OfType<PartItem>().FirstOrDefault(p => (p.Test, p.Video, p.Round) == (w.Test, w.Video, round)) ?? Parts.Items[0]; filling = false; Describe();
    }

    void Describe()
    {
        bool nobody = Match != null && !Owner.IsKnown && Player.Length == 0; ViewNote.Text = nobody ? "None of the players could be found as you." : ""; ViewNote.Visibility = nobody ? Visibility.Visible : Visibility.Collapsed;
        string why = Match != null && Owner.IsKnown && Player == Owner.Player ? $"This is you: {Owner.Why}" : ""; Views.ToolTip = why.Length > 0 ? why : null; AutomationProperties.SetHelpText(Views, why);
        DemoState state = told = State; string more = ""; bool missing = ManagerMissing; Suggest.Content = missing ? "Get CS Demo Manager" : "Suggest a demo"; Suggest.ToolTip = missing ? ManagerPage : "Compares the demos on this PC and names the one that should cost the most FPS";
        string note = state switch
        {
            DemoState.None => "", DemoState.NotThere => "This file does not exist.", DemoState.NoManager => $"{Tools.DemoProgram} is needed to read demos. It was not found. {(missing ? "Install it in its default folder and open it once." : "It comes with CS2 Benchmark, so download that again.")}", DemoState.Reading => "Reading the demo ...", DemoState.Broken or DemoState.WrongPlace => Problem,
            _ => Part.Test == DemoPart.FullBuy ? "A long round in which both sides could buy everything. Choose it to compare with older results." : Chosen is UtilityScore s ? Sentence(s, out more) : ""
        };
        if (notOpened.Length > 0) note = notOpened; PartNote.Foreground = Look.Brush(notOpened.Length > 0 || state is DemoState.NotThere or DemoState.NoManager or DemoState.Broken or DemoState.WrongPlace ? "Alert" : "Muted"); PartNote.ToolTip = more.Length > 0 ? more : null; AutomationProperties.SetHelpText(PartNote, more);
        More.Visibility = HasRounds ? Visibility.Visible : Visibility.Collapsed; SeenFrom.Visibility = SeenHead.Visibility = Part.Video is VideoPart.Kills or VideoPart.Deaths ? Visibility.Visible : Visibility.Collapsed; string? rounds = OnlyProblem; OnlyNote.Visibility = rounds != null ? Visibility.Visible : Visibility.Collapsed; Look.Tell(OnlyNote, rounds == null ? "" : rounds + ".");
        PartNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(PartNote, note); ShowPlace.Visibility = state == DemoState.WrongPlace && !forVideo ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke();
    }

    /// <summary>What makes this round heavy. How it is known and the buys are in the hint.</summary>
    string Sentence(UtilityScore s, out string more)
    {
        DemoRound r = Measures!; string death = forVideo ? "" : r.DescribeDeath(Measured); string why = Part.Round > 0 || r.Ranked != null ? "" : UtilityScore.WhyNotHighest(Scores, s, Match!.TickRate, Player == Owner.Player ? "" : Match.NameOf(Player));
        more = $"{(forVideo ? "" : r.DescribeStart() + ". " + (death.Length > 0 ? "After a death CS2 shows another player. " : ""))}{r.DescribeBuys()}.{(r.Ranked != null ? $" {Rounds?.Headline}" : "")}"; string state = r.Ranked == null ? "" : Rounds?.Basis switch { RoundBasis.Old => " This was measured before something changed.", RoundBasis.Unfinished => " The measurement was stopped, so other rounds can be heavier.", _ => "" }; return $"{(r.Ranked == null ? "Predicted: " : "")}{r.DescribeLoad(Match!.TickRate)}.{state}{(death.Length > 0 ? $" {death}." : "")}{(why.Length > 0 ? $" {why}." : "")}{(Player.Length == 0 && !forVideo ? $" Seen from the view of {r.PlayerName}." : "")}";
    }

    public void OpenSuggestions()
    {
        if (model == null) return; var d = new DemosDialog(Window.GetWindow(this)!, model, forVideo); Cancel(); bool chosen = d.ShowDialog() == true;
        if (chosen && (d.Chosen is string old ? model.ProRecords.Follow(old) ?? old : null) is string file)
        {
            string? player = file == File ? ((PlayerItem?)Views.SelectedItem)?.Id : null; VideoPart part = d.ChosenRound > 0 ? VideoPart.Round : Part.Video; if (file == File) ReadAgain(); else FileBox.Text = file;
            wish = new Wish(player, DemoPart.Utility, part, d.ChosenRound); // the demo is read later than this
        }
        typed.Stop(); if (Match != null) FindOwner(Match, model); else Start();
    }

    /// <summary>Who owns a demo can become clear when more demos were read.</summary>
    async void FindOwner(DemoMatch match, AppModel model)
    {
        DemoOwner now; try { now = await Task.Run(() => model.Demos.OwnerOf(match)); } catch (Exception e) when (Errors.OfFile(e)) { return; } // then it stays as it is shown
        if (Match == match && now != Owner) { Owner = now; Fill(); }
    }
}
