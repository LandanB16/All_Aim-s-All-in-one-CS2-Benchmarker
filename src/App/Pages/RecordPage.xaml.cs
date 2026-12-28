using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>Makes a video of a demo with the settings of the user. Nothing is measured here and nothing is added to the results.</summary>
partial class RecordPage : UserControl
{
    static readonly int[] RoundSteps = { 0, 1, 2, 3, 4, 5, 6, 8, 10, 12 }; readonly List<int> rates = new() { 30, 60, 120, 240 }; readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) }; DateTime begun; string length = "", doing = ""; double video; double? pace; static readonly GridLength LogHeight = new(0.6, GridUnitType.Star);
    bool canRecord = true, pictured; // CS2 is done, and the video is put together
    readonly AppModel model; readonly MainWindow window; StopSignal? stop; bool filling, starting; int parts; string film = ""; VideoOptions options; IReadOnlyList<PlayerLook> looks = Array.Empty<PlayerLook>(); DemoMatch? looksOf; int piece = 1, pieces = 1; IReadOnlyList<(int From, int To)>? clipped; /* the marked parts that were recorded last */ IReadOnlyList<UtilityScore>? shown; Task recording = Task.CompletedTask; readonly string plays; string begin; // what was chosen when it was last saved

    public RecordPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; InitializeComponent(); RoundsCard.SizeChanged += (_, e) => Moon.Size = EmptyCard.SizeFor(e.NewSize); Help.AddTo(this); RoundLine.Prepare(Rounds); filling = true; Json.Map saved = model.Settings.Recording ?? new Json.Map(); options = DemoVideo.Options(model.Root, saved.Child("Options")); ShowRate((int)(saved.Number("Fps") ?? 60)); ShowPieces();
        (int Width, int Height)? own = DemoVideo.OwnSize(model.Root);
        Wide.Text = saved.Text("Width") is { Length: > 0 } wide ? wide : $"{own?.Width ?? 1920}"; High.Text = saved.Text("Height") is { Length: > 0 } high ? high : $"{own?.Height ?? 1080}";
        plays = own is { } size ? $"You play at {size.Width} x {size.Height}." : "";
        Sound.IsChecked = saved.Flag("Sound") ?? true; Voices.IsChecked = saved.Flag("Voices") ?? false; XRay.IsChecked = saved.Flag("XRay") ?? false; KillFeed.IsChecked = saved.Flag("OnlyKillFeed") ?? false; Commands.Text = saved.Text("Commands") ?? "";
        foreach (string s in new[] { "HLAE", "CS2 itself" }) Recorder.Items.Add(s); Recorder.SelectedIndex = saved.Text("Recorder") == nameof(VideoRecorder.Game) ? 1 : 0; clock.Tick += delegate { ShowTime(); };
        OwnNote.Text = DemoVideo.OwnSettingsNote(model.Root); Folder.Text = saved.Text("Folder") ?? DemoVideo.UsualFolder; 
        // autoexec.cfg already ran when CS2 started, but another file can have changed the settings since then
        string usual = DemoVideo.UsualConfig(model.Root), wanted = saved.Text("ConfigFile") ?? usual; Config.Text = wanted == "autoexec.cfg" ? usual : wanted; filling = false;

        Picker.Connect(model, true); Picker.File = EngineChecks.NewestDemo(); Picker.Changed += Update;
        foreach (TextBox b in new[] { Wide, High, Folder, Commands, Config }) b.TextChanged += delegate { Update(); }; Fps.SelectionChanged += delegate { Update(); }; Pieces.SelectionChanged += delegate { if (filling || Pieces.SelectedIndex < 0) return; options.Set(VideoOptions.RoundsPerPiece, $"{(Pieces.SelectedItem as ComboBoxItem)?.Tag ?? 0}"); Update(); }; BrowseConfig.Click += delegate { AskForConfig(); }; MoreOptions.Click += delegate { AskForOptions(); }; Recorder.SelectionChanged += delegate { Update(); };
        Rounds.SelectionChanged += delegate { if (!filling && Rounds.SelectedItem is RoundLine l) { Picker.ChooseRound(l.Number); if (Picker.Part.Round != l.Number) ShowRounds(); } }; // a round without this player cannot be chosen
        BrowseFolder.Click += delegate { try { if (FolderDialog.Ask(window, "Where should the videos be saved?", Folder.Text) is string chosen) Folder.Text = chosen; } catch (System.Runtime.InteropServices.COMException e) { ShowProblem($"Windows could not show its folder dialog: {e.Message}. Type the folder instead"); } };
        void Offer() => WatchRow.Visibility = model.Settings.Watching.Offered ? Visibility.Visible : Visibility.Collapsed; Offer(); Loaded += delegate { Offer(); };
        Start.Click += delegate { if (!canRecord) Links.Open(DemoPicker.ManagerPage, model); else if (!starting && !model.Recording) recording = Record(); }; window.Activated += delegate { if (canRecord != model.Demos.CanRecord) Update(); }; /* it was installed meanwhile */ Watch.Click += delegate { if (!starting && !model.Recording) recording = WatchDemo(); }; Stop.Click += delegate { AskToStop(); };
        Rounds.SizeChanged += delegate { if (Rounds.SelectedItem is object chosen) Rounds.ScrollIntoView(chosen); }; // it stays in view when the window gets smaller
        EmptyHelp.Click += delegate { Picker.Help(); }; Log.SizeChanged += delegate { Log.ScrollToEnd(); };
        Retry.Click += delegate { if (starting || model.Recording) return; var same = clipped; Recorder.SelectedIndex = 1 - Recorder.SelectedIndex; recording = Record(same); }; Marked.Click += delegate { if (!starting && !model.Recording && MarkedClips is { Count: > 0 } clips) recording = Record(clips); };
        ShowFile.Click += delegate { Open($"/select,\"{film}\""); }; Play.Click += delegate { Open($"\"{film}\""); }; Update(); begin = Choices.ToText();
    }

    /// <summary>The recording that runs, for the tests.</summary>
    internal Task Recording => recording;

    // ---------- settings ----------

    /// <summary>Another rate than the usual ones comes from the window with all options.</summary>
    void ShowRate(int rate)
    {
        bool before = filling; filling = true; if (rate is < 1 or > 1000) rate = 60; if (!rates.Contains(rate)) { rates.Add(rate); rates.Sort(); } Fps.Items.Clear(); foreach (int r in rates) Fps.Items.Add($"{r} FPS"); Fps.SelectedIndex = rates.IndexOf(rate); filling = before;
    }

    void ShowPieces()
    {
        bool before = filling; filling = true; int now = (int)options.Number(VideoOptions.RoundsPerPiece); Pieces.Items.Clear();
        foreach (int n in RoundSteps.Append(now).Distinct().OrderBy(n => n)) { var item = new ComboBoxItem { Content = n == 0 ? "Never" : n == 1 ? "1 round" : $"{n} rounds", Tag = n }; Pieces.Items.Add(item); if (n == now) Pieces.SelectedItem = item; } filling = before;
    }

    void AskForConfig()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a cfg file", Filter = "CS2 cfg file (*.cfg)|*.cfg|All files (*.*)|*.*" }; string? place = null; try { place = Path.IsPathRooted(Config.Text.Trim()) ? Path.GetDirectoryName(Config.Text.Trim()) : null; } catch (ArgumentException) { } // something that is no path
        if ((place != null && Directory.Exists(place) ? place : DemoVideo.ConfigFolder(model.Root)) is string folder) d.InitialDirectory = folder; if (d.ShowDialog(window) == true) Config.Text = DemoVideo.ConfigName(model.Root, d.FileName);
    }

    /// <summary>The players of this demo, as the user wants them to be shown.</summary>
    IReadOnlyList<PlayerLook> Looks { get { DemoMatch? m = Picker.Match; if (m == looksOf) return looks; looksOf = m; return looks = m == null ? Array.Empty<PlayerLook>() : m.Players.Select(p => new PlayerLook(p.Key, p.Value)).ToList(); } }

    void AskForOptions()
    {
        options = DemoVideo.Options(model.Root, options.ToJson()); // CS Demo Manager can have other settings by now
        var d = new RecordOptionsDialog(window, options, Chosen.Fps, Chosen.Recorder, Voices.IsChecked == true, Looks); if (d.ShowDialog() == true) Use(d); else Update();
    }

    internal void Use(RecordOptionsDialog d) { options = d.Options; if (d.Players.Count > 0) looks = d.Players; ShowRate(d.Rate); ShowPieces(); Update(); }

    VideoRequest Chosen
    {
        get
        {
            DemoMatch? m = Picker.Match; string player = Picker.Player; int.TryParse(Wide.Text, out int w); int.TryParse(High.Text, out int h); DemoPicker.PartItem part = Picker.Part;
            string what = part.Video switch { VideoPart.Kills => "kills", VideoPart.Lives => "rounds", VideoPart.Match => "match", _ => $"round {Picker.Chosen?.Round.Number}" };
            return new VideoRequest
            {
                Root = model.Root, DemoFile = Picker.File, Folder = Folder.Text.Trim(), Name = Regex.Replace($"{DemoMatch.MapName(m?.Map ?? "")} {what} {DateTime.Now:yyyy-MM-dd HHmmss}", @"[^\w\- ]", "").Trim(), Player = player, PlayerName = m?.NameOf(player) ?? "",
                Views = m == null ? new List<int>() : VideoRequest.ViewsOf(m, player), Parts = m == null ? new List<(int, int)>() : VideoRequest.PartsOf(m, part.Video, part.Round > 0 ? part.Round : Picker.Chosen?.Round.Number ?? 0, player, options), Width = w, Height = h, Fps = rates[Math.Max(0, Fps.SelectedIndex)], Options = options.Copy(), Players = Looks, RoundStarts = m == null ? new List<int>() : VideoRequest.RoundStartsOf(m, options),
                OnlyKillFeed = KillFeed.IsChecked == true, XRay = XRay.IsChecked == true, Sound = Sound.IsChecked == true, Voices = Voices.IsChecked == true, ConfigFile = Config.Text.Trim().Trim('"'), Commands = Commands.Text, Recorder = Recorder.SelectedIndex == 1 ? VideoRecorder.Game : VideoRecorder.Hlae
            };
        }
    }

    void Update()
    {
        if (filling || starting || model.Recording) return;
        Status.Text = "Watch or record a demo"; Hint.ToolTip = null; Play.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed; ShowDone("Show last video"); Start.Style = Look.Style("Primary"); LogRow.Height = new GridLength(0); // the rounds need the room for the next video
        ShowProblem(""); DemoMatch? m = Picker.Match; VideoRequest r = Chosen; double rate = m?.TickRate ?? 64, seconds = VideoRequest.Seconds(r.Parts, rate);
        RecorderNote.Text = r.Recorder == VideoRecorder.Hlae ? "A tool that CS Demo Manager downloads the first time. It writes the video at once, so it needs little space. After an update of CS2 it often needs one too: CS Demo Manager updates it on the video page of a match." : $"Works without another tool in the game, but writes every picture as a file first{(seconds > 0 ? $": {DemoVideo.SpaceText(r.RawBytes(rate))} on the drive of CS2 for {(r.Pieces().Count > 1 ? "each piece of" : "")} this video".Replace("  ", " ") : "")}. They are deleted afterwards.";
        PiecesRow.Visibility = r.Recorder == VideoRecorder.Game ? Visibility.Visible : Visibility.Collapsed; Config.ToolTip = r.ConfigFile.Length > 0 ? r.ConfigFile : null; int renamed = r.Players.Count(p => p.Changed); OptionsNote.Text = options.Summary + (renamed > 0 ? $" {renamed} {(renamed == 1 ? "player" : "players")} changed." : "");
        bool sized = r.Width > 0 && r.Height > 0; (int Width, int Height) final = r.FinalSize; string shape = sized && final != (r.Width, r.Height) ? $"The video will be 16:9, {final.Width} x {final.Height}. \"Shape of the picture\" in the recording options changes that." : "";
        SizeNote.Text = $"{plays} {shape}".Trim(); SizeNote.Visibility = SizeNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Estimate, m == null ? Picker.State switch { DemoState.Reading => "Reading the demo ...", DemoState.Broken => "This demo cannot be recorded.", DemoState.WrongPlace => EngineChecks.DemoPathHelp(Picker.File) + ".", DemoState.NotThere => "This file does not exist.", DemoState.NoManager => "CS Demo Manager is missing.", _ => "Choose a demo first." } : !model.Demos.CanRecord ? "A video needs CS Demo Manager, which was not found. You can already watch the demo and mark parts." : r.Player.Length == 0 ? "Choose whose view is recorded." : r.Parts.Count == 0 ? "This player has nothing to record here." : !sized ? "Enter the width and the height of the video." : $"CS2 opens and plays the demo. Do not use the PC until it closes. {(r.Parts.Count == 1 ? "" : $"{r.Parts.Count} parts, together ")}{Minutes(seconds)} min of video, about {DemoVideo.SpaceText(r.VideoBytes(rate))}.{(r.Pieces().Count > 1 ? $" CS2 starts {r.Pieces().Count} times, and the pieces are joined." : "")}");
        canRecord = m == null || model.Demos.CanRecord; Start.Content = canRecord ? "Record video" : "Get CS Demo Manager"; Start.IsEnabled = m != null && (!canRecord || r.Player.Length > 0 && r.Parts.Count > 0 && sized); Watch.IsEnabled = m != null && r.Player.Length > 0; int marked = MarkedClips.Count > 0 ? model.Settings.Marked.Of(Picker.File).Count : 0; Marked.Visibility = marked > 0 ? Visibility.Visible : Visibility.Collapsed; Marked.Content = marked == 1 ? "Record the marked part" : $"Record the {marked} marked parts"; Marked.IsEnabled = canRecord && r.Player.Length > 0 && sized; ShowRounds();
    }

    /// <summary>Such as 74:28. A whole match can be longer than an hour.</summary>
    internal static string Minutes(double seconds) { var t = TimeSpan.FromSeconds(Math.Round(seconds)); return $"{(int)t.TotalMinutes}:{t.Seconds:00}"; }

    void ShowRounds()
    {
        DemoMatch? m = Picker.Match; UtilityScore? chosen = Picker.Chosen; RoundsBox.Visibility = m != null ? Visibility.Visible : Visibility.Collapsed; Empty.Visibility = m == null ? Visibility.Visible : Visibility.Collapsed;
        (EmptyTitle.Text, EmptyText.Text, EmptyHelp.Content) = Picker.State switch
        {
            DemoState.Reading => ("Reading the demo", "This takes a few seconds.", ""), DemoState.Broken => ("The demo could not be read", Picker.Problem, "Suggest a demo"), DemoState.WrongPlace => (EngineChecks.DemoPathHelp(Picker.File), Picker.Problem, "Show in folder"), DemoState.NotThere => ("This file does not exist", "Choose another demo.", "Suggest a demo"),
            DemoState.NoManager => ("CS Demo Manager is missing", "This program reads and records demos. Install it in its default folder and open it once.", "Get CS Demo Manager"), _ => ("No demo yet", "Its rounds show here with their score.", "Suggest a demo")
        };
        EmptyHelp.Visibility = Picker.State == DemoState.Reading ? Visibility.Collapsed : Visibility.Visible;
        if (m == null) { Hint.Text = "Makes a video of your demo with your own CS2 settings. This is not a test and does not change your results."; return; }
        filling = true; if (Picker.Scores != shown) { shown = Picker.Scores; Tables.Refill(Rounds, shown.Select(s => new RoundLine(s, m.TickRate, Picker.Player.Length > 0)).ToList()); } // else the rows stay, and with them the place of the keyboard
        Rounds.SelectedItem = Rounds.Items.OfType<RoundLine>().FirstOrDefault(l => l.Number == chosen?.Round.Number); if (Rounds.SelectedItem != null) Rounds.ScrollIntoView(Rounds.SelectedItem); filling = false;
        bool own = Picker.Player == Picker.Owner.Player; RoundLine.SetView(Rounds, own); Strip.Show(chosen, m.TickRate, own); StripBox.Visibility = chosen != null ? Visibility.Visible : Visibility.Collapsed; StripHead.Text = $"Grenades over time in round {chosen?.Round.Number}, weighted by how much CS2 has to draw";
        Hint.Text = $"{DemoMatch.MapName(m.Map)}, {m.Rounds.Count} rounds. Score: mostly the grenades at once, partly what both teams bought. Choose a round, then press Record video.";
    }

    void ShowProblem(string text) { Problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Problem, text); }

    /// <summary>The way to the video that was made last. It stays when the settings are changed for the next one.</summary>
    void ShowDone(string text) { ShowFile.Content = text; ShowFile.ToolTip = film.Length > 0 ? film : null; Done.Visibility = film.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

    /// <summary>What the next start brings back.</summary>
    Json.Map Choices { get { VideoRequest r = Chosen; return new Json.Map { ["Width"] = Wide.Text.Trim(), ["Height"] = High.Text.Trim(), ["Fps"] = r.Fps, ["Sound"] = r.Sound, ["Voices"] = r.Voices, ["XRay"] = r.XRay, ["OnlyKillFeed"] = r.OnlyKillFeed, ["ConfigFile"] = r.ConfigFile, ["Commands"] = r.Commands, ["Folder"] = r.Folder, ["Recorder"] = r.Recorder.ToString(), ["Options"] = options.ToJson() }; } }

    void Keep() { model.Settings.Recording = Choices; begin = Choices.ToText(); model.SaveSettings(); }

    /// <summary>For the end of the window, which saves the settings then. Without a change the size is not kept, so that it still follows the one of CS2.</summary>
    public void KeepChoices() { if (Choices.ToText() != begin) model.Settings.Recording = Choices; }

    // ---------- watching ----------

    IWatched? watched; internal WatchWindow? Beside; internal Overlay? Above => follower?.Above; GameFollower? follower; internal Func<WatchWarning, bool> Warned = d => d.ShowDialog() == true; // the tests answer it themselves
    internal Func<bool>? CloseAgreed; /* the same */ bool leaving; // the window closes, so no video is begun

    /// <summary>What is marked in this demo and has no video yet.</summary>
    List<(int From, int To)> MarkedClips => Picker.Match is DemoMatch m ? new DemoClips(m, model.Settings.Marked.Of(Picker.File)).Parts() : new();

    /// <summary>Opens the demo in CS2 with a window beside it. The parts that were marked there are recorded when CS2 has closed.</summary>
    async Task WatchDemo()
    {
        using IDisposable quiet = model.Quiet(); await model.Checks.Done; if (starting || model.Recording) return;
        DemoMatch? m = Picker.Match; VideoRequest r = Chosen; if (m == null || r.Player.Length == 0) return;
        var game = new DemoWatch(model.Root, r.DemoFile, r.Player, (int)(Picker.Chosen?.Round.From ?? 1), m.LastTick > 0 ? m.LastTick : (int)m.Rounds.Max(x => x.To)); List<string> problems; starting = true; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = false;
        try { problems = await Task.Run(() => game.Problems().ToList()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems = new() { e.Message }; } finally { starting = false; Options.IsEnabled = true; Update(); }
        bool open = problems.Remove(DemoWatch.GameIsOpen); ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) return; // first what closing CS2 would not solve
        if (model.Settings.Watching.Warn) { var d = new WatchWarning(window, model.Settings.Watching); if (!Warned(d)) return; model.Settings.Watching = d.Choice; model.SaveSettings(); }
        if (open && !await CloseOpenGame(game)) return;

        string? problem = null; var left = new List<string>(); bool make; IReadOnlyList<(int From, int To)> clips; watched = game; SetRunning(true); clock.Stop(); Walk.Visibility = Visibility.Hidden; Bar.Visibility = Visibility.Hidden; Stop.Visibility = Visibility.Collapsed;
        Look.Tell(Status, "Your demo is open in CS2"); Hint.Text = "Mark what you want to record in the window beside the game. Ctrl+Alt+R starts and ends a part, Ctrl+Alt+P pauses."; Estimate.Text = "Restart CS2 before you play online."; LogRow.Height = new GridLength(0); WatchWindow beside = Beside = new WatchWindow(game, m, r.Player, options.Number(VideoOptions.Lead), model.Settings.Marked.Of(r.DemoFile)); beside.Marked += () => { model.Settings.Marked.Set(r.DemoFile, beside.Clips.All); model.SaveSettings(); }; beside.Show(); GameFollower following = follower = new GameFollower(model.Root, game, beside, model.Settings.Watching);
        try
        {
            game.Arrived += tick => Dispatcher.BeginInvoke(new Action(() => { beside.Arrive(tick); following.Arrived(); }));
            await Task.Factory.StartNew(() => game.Run(message => { if (message.Kind == MessageKind.Problem) lock (left) left.Add(message.Text); }), System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException or FormatException or Win32Exception or StoppedException or TimeoutException) { problem = e.Message; }
        finally { watched = null; make = beside.Wanted; beside.Finish(); clips = beside.Clips.Parts(); await following.End(); follower = null; Beside = null; SetRunning(false); }
        if (problem != null) left.Insert(0, $"The demo could not be watched: {problem.TrimEnd('.')}"); ShowProblem(string.Join("\n", left)); if (clips.Count == 0) return; if (problem == null && make && !leaving && canRecord) await Record(clips); else Look.Tell(Hint, "What you marked is kept. Record it with the button below the settings, or open the demo again to mark more.");
    }

    /// <summary>A demo needs a CS2 of its own without VAC. The user can be in a match, so nothing happens without a yes, and CS2 is never ended by force.</summary>
    async Task<bool> CloseOpenGame(DemoWatch game)
    {
        if (!(CloseAgreed?.Invoke() ?? QuestionDialog.Ask(window, "Close CS2 and open the demo?", "CS2 is open. A demo needs a CS2 without VAC, so it has to start again. If you are in a match, you leave it.", "Close CS2", "Cancel"))) return false;
        bool closed; starting = true; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = false; Look.Tell(Status, "Closing CS2");
        try { closed = await Task.Run(game.CloseGame); } finally { starting = false; Options.IsEnabled = true; Update(); }
        if (!closed) ShowProblem("CS2 did not close. Look at it, perhaps it asks you something. Close it yourself, then press Watch in CS2 again."); return closed;
    }

    // ---------- recording ----------

    /// <param name="clips">The parts that were marked while the demo was watched, instead of the ones that are chosen here.</param>
    async Task Record(IReadOnlyList<(int From, int To)>? clips = null)
    {
        using IDisposable quiet = model.Quiet(); await model.Checks.Done; if (model.Recording || starting) return;
        VideoRequest r = Chosen; clipped = clips; if (clips != null) r = r with { Parts = clips, Name = Regex.Replace($"{DemoMatch.MapName(Picker.Match?.Map ?? "")} clips {DateTime.Now:yyyy-MM-dd HHmmss}", @"[^\w\- ]", "").Trim() }; List<string> problems = new(); starting = true; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = false;
        try { if (!Path.IsPathRooted(r.Folder)) problems.Add("Choose a folder for the video"); problems.AddRange(await Task.Run(() => DemoVideo.Problems(r))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { problems.Add(e.Message); }
        finally { starting = false; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = true; }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) { Start.Focus(); return; } // it was disabled while everything was checked

        Keep(); Log.Clear(); string made = ""; begun = DateTime.UtcNow; double seconds = VideoRequest.Seconds(r.Parts, Picker.Match?.TickRate ?? 64); parts = r.Parts.Count; piece = 1; pieces = r.Pieces().Count; length = Minutes(seconds); video = seconds; string kind = RecordingPace.KeyOf(r); pace = model.Settings.Paces.TryGetValue(kind, out double known) ? known : null; SetRunning(true); string? problem = null; bool stopped = false, again = false; int left = 0; // what could not be put back or deleted
        using (stop = new StopSignal("CS2Benchmark-video-" + Guid.NewGuid().ToString("N")))
        {
            StopSignal signal = stop; void Heard(EngineMessage m) => Dispatcher.BeginInvoke(new Action(() => { if (m.Kind == MessageKind.Problem) left++; Say(m.Text); }));
            try { made = await Task.Run(() => DemoVideo.Record(r, signal, Heard)); }
            catch (StoppedException) { stopped = true; }
            catch (VideoFailedException e) { problem = e.Message; again = true; }
            catch (Exception e) { problem = e.Message; }
        }
        double took = (DateTime.UtcNow - begun).TotalSeconds; await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); stop = null; SetRunning(false); LogRow.Height = LogHeight; if (problem != null) Say(problem); // what was said last is in the log by now
        double real = made.Length > 0 ? FilmFile.Seconds(made) ?? seconds : seconds; bool cut = real < 0.9 * seconds - 1; // CS2 was closed too early, and CS Demo Manager did not see it
        if (made.Length > 0 && !cut && clips != null) { model.Settings.Marked.Set(r.DemoFile, Array.Empty<DemoClip>()); model.SaveSettings(); Marked.Visibility = Visibility.Collapsed; } // they have their video now
        if (made.Length > 0 && !cut && RecordingPace.Of(took, seconds, pieces) is double now) { model.Settings.Paces[kind] = now; model.SaveSettings(); }
        Hint.ToolTip = made.Length > 0 ? made : null; Wrong.Visibility = problem != null ? Visibility.Visible : Visibility.Collapsed; if (made.Length > 0) { film = made; Play.Content = Directory.Exists(made) ? "Open" : "Play"; Play.Visibility = Visibility.Visible; ShowDone("Show in folder"); Start.ClearValue(StyleProperty); } // Play is the next step
        Retry.Content = r.Recorder == VideoRecorder.Hlae ? "Try with CS2 itself" : "Try with HLAE"; Retry.Visibility = again ? Visibility.Visible : Visibility.Collapsed;
        Look.Tell(Hint, (stopped ? left == 0 ? "CS2 was closed and your settings were put back." : "CS2 was closed." : problem != null ? problem.TrimEnd('.') + "." : $"{(cut ? $"Only {Minutes(real)} of {length} min were recorded. Did CS2 close too early? " : "")}{Path.GetFileName(made)}, {Minutes(real)} min, {FileSize(made)}, in {Path.GetDirectoryName(made)}") + (left == 0 ? "" : " Not everything could be put back or deleted. The log says what."));
        Look.Tell(Status, stopped ? "Stopped" : problem != null ? "The video could not be made" : cut ? "Your video is not complete" : "Your video is ready"); if (made.Length > 0) Play.Focus(); else Start.Focus();
        if (!stopped) { Taskbar.Call(window); if (!IsVisible) model.Say(problem != null ? $"The video could not be made: {problem.TrimEnd('.')}." : cut ? $"The video is not complete, only {Minutes(real)} of {length} min were recorded: {made}" : $"Saved: {made}"); } // the user may be in another program or on another page by now
    }

    void SetRunning(bool on)
    {
        model.Recording = on; window.Night.Testing = on; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = Rounds.IsEnabled = !on; Stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Bar.Visibility = on ? Visibility.Visible : Visibility.Hidden; Bar.Value = 0; Bar.IsIndeterminate = on; clock.IsEnabled = on; if (on) Done.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed;
        if (!on) { Walk.Visibility = Visibility.Hidden; Update(); return; } Stop.IsEnabled = true; Look.Tell(Status, "Getting ready"); Hint.ToolTip = null; doing = "CS Demo Manager looks at the demo. CS2 starts after that."; ShowTime(); Estimate.Text = "CS2 plays the demo and closes by itself. Do not use the PC until then."; LogRow.Height = LogHeight; pictured = false;
    }

    /// <summary>Each second the time and the bar go on, because CS Demo Manager can say nothing for many minutes. While CS2 records, nothing says how much is done, so a part of the bar walks from one end to the other and back.</summary>
    void ShowTime()
    {
        double seconds = (DateTime.UtcNow - begun).TotalSeconds; Hint.Text = $"{doing} Running for {Minutes(seconds)}.{RecordingPace.Left(pace, video, pieces, seconds)}";
        const int Steps = 16; int step = (int)Math.Round(seconds) % (2 * Steps); Walk.Margin = new Thickness(Math.Max(0, Bar.ActualWidth - Walk.Width) * (step <= Steps ? step : 2 * Steps - step) / Steps, 0, 0, 0);
        Walk.Visibility = clock.IsEnabled && Bar.IsIndeterminate ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>What happens now, by what CS Demo Manager says. Null for a line that changes nothing.</summary>
    internal static (string Title, string Text)? Step(string line, int parts, string length)
    {
        bool Is(string start) => line.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        return Is("Installing HLAE") ? ("Downloading HLAE", "CS Demo Manager needs this tool once.") : Is("Installing FFmpeg") ? ("Downloading FFmpeg", "CS Demo Manager needs this tool once.") : Is("Waiting for the video") ? ("Starting CS2", "CS2 starts in a moment.") :
            Is("Recording") ? ("Recording", $"Step 1 of 2: CS2 records {(parts == 1 ? "" : $"{parts} parts, together ")}{length} min.") : Is("Moving files") || Is("Converting") ? ("Making the video file", "Step 2 of 2: the video is put together.") : Is("Concatenating") ? ("Making the video file", "Step 2 of 2: the parts are joined.") : null;
    }

    static string FileSize(string file) { try { return DemoVideo.SpaceText(Directory.Exists(file) ? new DirectoryInfo(file).GetFiles("*", SearchOption.AllDirectories).Sum(f => (double)f.Length) : new FileInfo(file).Length); } catch (IOException) { return "size unknown"; } }

    /// <summary>Adds a line to the log. The title says what happens now.</summary>
    void Say(string text)
    {
        Log.AppendText((Log.Text.Length > 0 ? "\r\n" : "") + text.Replace("\n", "\r\n")); Log.ScrollToEnd(); if (stop == null) return;
        Match next = Regex.Match(text, @"^Piece (\d+) of (\d+)\z"); if (next.Success) { piece = int.Parse(next.Groups[1].Value); pieces = int.Parse(next.Groups[2].Value); Bar.Value = (piece - 1.0) / pieces; Bar.IsIndeterminate = piece == 1; Look.Tell(Status, $"Starting CS2 for piece {piece} of {pieces}"); doing = "CS2 starts again for the next rounds."; ShowTime(); return; }
        if (Step(text, parts, length) is var (title, what)) {
            if (pieces > 1) { title += $" ({piece} of {pieces})"; if (what.StartsWith("Step 2") && !text.StartsWith("Concatenating the pieces", StringComparison.OrdinalIgnoreCase) && piece < pieces) what = "The video of this piece is made. CS2 starts again after it."; }
            Look.Tell(Status, title); doing = what; ShowTime(); if (what.StartsWith("Step 2")) { pictured = true; Look.Tell(Estimate, "CS2 is done. You can use the PC again, but do not start CS2 before the video is ready."); } }
        // "Converting sequence #2 (2/5)..." is said when the second one begins, so one of five is done
        Match m = Regex.Match(text, @"^Converting .*\((\d+)/(\d+)\)"); if (m.Success && double.Parse(m.Groups[2].Value) is > 0 and double all) { Bar.Value = (piece - 1 + (double.Parse(m.Groups[1].Value) - 1) / all) / pieces; Bar.IsIndeterminate = all * pieces == 1; ShowTime(); }
    }

    void AskToStop() { if (stop != null && QuestionDialog.Ask(window, "A video is being recorded", pictured ? "Stop it? There is no video then." : "Stop it? CS2 closes, and there is no video.", "Stop", "Keep recording") && stop != null) { Stop.IsEnabled = false; Look.Tell(Status, "Stopping"); doing = pictured ? "The files of this recording are deleted." : "CS2 closes and your settings are put back."; ShowTime(); stop?.Stop(false); } }

    /// <summary>The window may only close when no video is being recorded. It closes by itself when the user stops it.</summary>
    public bool MayClose()
    {
        if (recording.IsCompleted) return true;
        if (watched != null) { leaving = true; watched.Quit(); Dispatcher.BeginInvoke(new Action(async () => { await recording; window.Close(); }), DispatcherPriority.Background); return false; }
        Dispatcher.BeginInvoke(new Action(async () => { AskToStop(); if (Stop.IsEnabled) return; await recording; window.Close(); }), DispatcherPriority.Background); return false; // a window that is just closing cannot ask
    }

    void Open(string arguments) { try { using (Process.Start("explorer.exe", arguments)) { } } catch (Win32Exception e) { model.Say($"The video could not be opened: {e.Message}"); } }
}
