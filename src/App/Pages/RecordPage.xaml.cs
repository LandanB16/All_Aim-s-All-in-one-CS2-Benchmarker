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
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) }; DateTime begun; string length = "", doing = ""; double video; double? pace; static readonly GridLength LogHeight = new(0.6, GridUnitType.Star);
    bool canRecord = true, pictured; // CS2 is done, and the video is put together
    readonly AppModel model; readonly MainWindow window; StopSignal? stop; bool filling, starting; int parts; string film = ""; VideoOptions options; IReadOnlyList<PlayerLook> looks = Array.Empty<PlayerLook>(); DemoMatch? looksOf; IReadOnlyList<(int From, int To)>? clipped; /* the marked parts that were recorded last */ string failed = ""; /* the demo whose video could not be made */ int retryWith; int piece = 1, pieces = 1; IReadOnlyList<UtilityScore>? shown; Task recording = Task.CompletedTask; readonly string plays; string begin; Json.Map? kept; // what was chosen when it was last saved, and how it was saved
    readonly DispatcherTimer saving = new() { Interval = TimeSpan.FromMilliseconds(700) };

    public RecordPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; InitializeComponent(); RoundsCard.SizeChanged += (_, e) => Moon.Size = EmptyCard.SizeFor(e.NewSize); Help.AddTo(this); RoundLine.Prepare(Rounds); Settings.Connect(model, window, new VideoBasics(Wide, High, Fps, Sound, Voices, XRay, KillFeed), model.Settings.Recording); options = Settings.Options;
        Rounds.IsVisibleChanged += delegate { if (Rounds.IsVisible) Dispatcher.BeginInvoke(new Action(() => { if (Rounds.SelectedItem is object chosen) Rounds.ScrollIntoView(chosen); }), DispatcherPriority.Loaded); };
        plays = DemoVideo.OwnSize(model.Root) is { } size ? $"You play at {size.Width} x {size.Height}." : "";
        clock.Tick += delegate { ShowTime(); }; Parts.Room.Watch(this, room => Top.Tag = room.Low ? "Low" : ""); View.SelectedIndex = 0; void ShowSetting(string? key) { View.SelectedIndex = 1; UpdateLayout(); Settings.Open(key); }

        Picker.Connect(model, true); if (model.Demo.Length == 0) Picker.File = EngineChecks.NewestDemo(); Picker.Changed += Update;
        Settings.Changed += delegate { options = Settings.Options; if (Picker.Match is DemoMatch m && m == looksOf) { looks = Settings.Players; if (model.Settings.Looks.Keep(Picker.File, looks)) SaveSoon(); } Hold(); Update(); }; saving.Tick += delegate { saving.Stop(); model.SaveSettings(); }; Change.Click += delegate { ShowSetting(null); }; ToSetting.Click += delegate { ShowSetting(Settings.Wrong?.Key); }; ToShape.Click += delegate { ShowSetting(VideoOptions.Shape); };
        Rounds.SelectionChanged += delegate { if (!filling && Rounds.SelectedItem is RoundLine l) { Picker.ChooseRound(l.Number); if (Picker.Part.Round != l.Number) ShowRounds(); } }; // a round without this player cannot be chosen
        void Offer() => WatchRow.Visibility = model.Settings.Watching.Offered ? Visibility.Visible : Visibility.Collapsed; Offer(); Loaded += delegate { Offer(); };
        Start.Click += delegate { if (!canRecord) Links.Open(DemoPicker.ManagerPage, model); else if (!starting && !model.Recording) recording = Record(); }; window.Activated += delegate { if (canRecord != model.Demos.CanRecord) Update(); }; /* it was installed meanwhile */ Watch.Click += delegate { if (!starting && !model.Recording) recording = WatchDemo(); }; Stop.Click += delegate { AskToStop(); };
        Rounds.SizeChanged += delegate { if (Rounds.SelectedItem is object chosen) Rounds.ScrollIntoView(chosen); }; // it stays in view when the window gets smaller
        EmptyHelp.Click += delegate { Picker.Help(); }; Log.SizeChanged += delegate { Log.ScrollToEnd(); };
        Retry.Click += delegate { if (starting || model.Recording) return; var same = clipped; Recorder.SelectedIndex = retryWith; recording = Record(same); }; Marked.Click += delegate { if (!starting && !model.Recording && MarkedClips is { Count: > 0 } clips) recording = Record(clips); };
        ShowFile.Click += delegate { Open($"/select,\"{film}\""); }; Play.Click += delegate { Open($"\"{film}\""); }; Update(); begin = Choices.ToText(); kept = model.Settings.Recording;
    }

    /// <summary>The recording that runs, for the tests.</summary>
    internal Task Recording => recording;

    // ---------- settings ----------

    // these are in the view with the video settings
    internal TextBox Folder => Settings.FolderBox; internal TextBox Commands => Settings.CommandsBox; internal TextBox Config => Settings.ConfigBox; internal ComboBox Recorder => Settings.RecorderBox; internal TextBlock RecorderNote => Settings.RecorderNote;

    /// <summary>The players of this demo, as the user wants them to be shown.</summary>
    IReadOnlyList<PlayerLook> Looks { get { DemoMatch? m = Picker.Match; if (m == looksOf) return looks; looksOf = m; return looks = m == null ? Array.Empty<PlayerLook>() : model.Settings.Looks.Of(Picker.File, m.Players); } }

    /// <summary>What is recorded, for the name of the file.</summary>
    string What => Picker.Part.Video switch { VideoPart.Kills => "kills", VideoPart.Deaths => "deaths", VideoPart.Lives => "rounds", VideoPart.Match => "match", _ => $"round {Picker.Chosen?.Round.Number}" };

    /// <summary>What the user wants the file to be called, or nothing.</summary>
    string Called(string what) => VideoName.Of(Settings.NamePattern, Facts(what));
    VideoName.Facts Facts(string what) => new() { Map = DemoMatch.MapName(Picker.Match?.Map ?? ""), Player = Picker.Match?.NameOf(Picker.Player) ?? "", What = what, Demo = Path.GetFileNameWithoutExtension(Picker.File), Width = int.TryParse(Wide.Text, out int w) ? w : 0, Height = int.TryParse(High.Text, out int h) ? h : 0, Fps = Settings.FrameRate };

    VideoRequest Chosen
    {
        get
        {
            DemoMatch? m = Picker.Match; string player = Picker.Player; int.TryParse(Wide.Text, out int w); int.TryParse(High.Text, out int h); DemoPicker.PartItem part = Picker.Part;
            string what = What;
            return new VideoRequest
            {
                Root = model.Root, DemoFile = Picker.File, Folder = Settings.SaveIn, Called = Called(what), Name = Regex.Replace($"{DemoMatch.MapName(m?.Map ?? "")} {what} {DateTime.Now:yyyy-MM-dd HHmmss}", @"[^\w\- ]", "").Trim(), Player = player, PlayerName = m?.NameOf(player) ?? "",
                Views = m == null ? new List<int>() : VideoRequest.ViewsOf(m, player), Parts = m == null ? new List<(int, int)>() : VideoRequest.PartsOf(m, part.Video, part.Round > 0 ? part.Round : Picker.Chosen?.Round.Number ?? 0, player, options, Picker.OnlyRounds), Others = m != null && Picker.SeesOther ? VideoRequest.OthersOf(m, part.Video, player, options, Picker.OnlyRounds) : new List<(int, string, string)>(), Width = w, Height = h, Fps = Settings.FrameRate, Options = options.Copy(), Players = Looks, RoundStarts = m == null ? new List<int>() : VideoRequest.RoundStartsOf(m, options),
                OnlyKillFeed = KillFeed.IsChecked == true, XRay = XRay.IsChecked == true, Sound = Sound.IsChecked == true, Voices = Voices.IsChecked == true, ConfigFile = Config.Text.Trim().Trim('"'), Commands = Commands.Text, Recorder = Settings.Maker
            };
        }
    }

    void Update()
    {
        if (filling || starting || model.Recording) return;
        if (failed != Picker.File) failed = ""; // why a video could not be made stays while the user corrects it
        if (failed.Length == 0) { Status.Text = "Watch or record a demo"; Hint.ToolTip = null; Play.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed; ShowDone("Show last video"); Start.Style = Look.Style("Primary"); LogRow.Height = new GridLength(0); } // the rounds need the room for the next video
        Settings.ShowPlayers(Looks); ShowProblem(Settings.Wrong?.Text ?? ""); DemoMatch? m = Picker.Match; VideoRequest r = Chosen; double rate = m?.TickRate ?? 64, seconds = VideoRequest.Seconds(r.Parts, rate);
        RecorderNote.Text = r.Recorder == VideoRecorder.Hlae ? "A tool that CS Demo Manager downloads the first time. It writes the video at once, so it needs little space. After an update of CS2 it often needs one too: CS Demo Manager updates it on the video page of a match." : $"Works without another tool in the game, but writes every picture as a file first{(seconds > 0 ? $": {DemoVideo.SpaceText(r.RawBytes(rate))} on the drive of CS2 for {(r.Pieces().Count > 1 ? "each piece of" : "")} this video".Replace("  ", " ") : "")}. They are deleted afterwards.";
        Config.ToolTip = r.ConfigFile.Length > 0 ? r.ConfigFile : null; OptionsNote.Text = Settings.Summary; Settings.ShowNext(Facts(What));
        bool sized = r.Width > 0 && r.Height > 0; (int Width, int Height) final = r.FinalSize; string shape = sized && final != (r.Width, r.Height) ? $"The video will be 16:9, {final.Width} x {final.Height}." : ""; ToShape.Visibility = shape.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        SizeNote.Text = $"{plays} {shape}".Trim(); SizeNote.Visibility = SizeNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Estimate, m == null ? Picker.State switch { DemoState.Reading => "Reading the demo ...", DemoState.Broken => "This demo cannot be recorded.", DemoState.WrongPlace => EngineChecks.DemoPathHelp(Picker.File) + ".", DemoState.NotThere => "This file does not exist.", DemoState.NoManager => "CS Demo Manager is missing.", _ => "Choose a demo first." } : !model.Demos.CanRecord ? "A video needs CS Demo Manager, which was not found. You can already watch the demo and mark parts." : r.Player.Length == 0 ? "Choose whose view is recorded." : Picker.OnlyProblem != null ? "Correct the rounds first." : r.Parts.Count == 0 ? Picker.OnlyRounds != null ? "This player has nothing to record in these rounds." : "This player has nothing to record here." : !sized ? "" : $"CS2 opens and plays the demo. Do not use the PC until it closes. {(r.Parts.Count == 1 ? "" : $"{r.Parts.Count} parts, together ")}{Minutes(seconds)} min of video, about {DemoVideo.SpaceText(r.VideoBytes(rate))}.{(r.Pieces().Count > 1 ? $" CS2 starts {r.Pieces().Count} times, and the pieces are joined." : "")}");
        canRecord = m == null || model.Demos.CanRecord; Start.Content = canRecord ? "Record video" : "Get CS Demo Manager"; Start.IsEnabled = m != null && (!canRecord || r.Player.Length > 0 && r.Parts.Count > 0 && sized); Watch.IsEnabled = m != null && r.Player.Length > 0 && sized; int marked = MarkedClips.Count > 0 ? model.Settings.Marked.Of(Picker.File).Count : 0; Marked.Visibility = marked > 0 ? Visibility.Visible : Visibility.Collapsed; Marked.Content = marked == 1 ? "Record the marked part" : $"Record the {marked} marked parts"; Marked.IsEnabled = canRecord && r.Player.Length > 0 && Settings.IsRight; ShowRounds();
    }

    /// <summary>Such as 74:28. A whole match can be longer than an hour.</summary>
    internal static string Minutes(double seconds) { var t = TimeSpan.FromSeconds(Math.Round(seconds)); return $"{(int)t.TotalMinutes}:{t.Seconds:00}"; }

    void ShowRounds()
    {
        DemoMatch? m = Picker.Match; UtilityScore? chosen = Picker.Chosen; RoundsBox.Visibility = m != null ? Visibility.Visible : Visibility.Collapsed; Empty.Visibility = m == null ? Visibility.Visible : Visibility.Collapsed;
        (EmptyTitle.Text, EmptyText.Text, EmptyHelp.Content) = Picker.State switch
        {
            DemoState.Reading => ("Reading the demo", "This takes a few seconds.", ""), DemoState.Broken => ("The demo could not be read", Picker.Problem, "Suggest a demo"), DemoState.WrongPlace => (EngineChecks.DemoPathHelp(Picker.File), Picker.Problem, "Show in folder"), DemoState.NotThere => ("This file does not exist", "Choose another demo.", "Suggest a demo"),
            DemoState.NoManager => ("CS Demo Manager is missing", "This program reads and records demos. Install it in its default folder and open it once.", "Get CS Demo Manager"), _ => ("No demo yet", "Its rounds show here with their rank.", "Suggest a demo")
        };
        EmptyHelp.Visibility = Picker.State == DemoState.Reading ? Visibility.Collapsed : Visibility.Visible;
        if (m == null) { if (failed.Length == 0) Hint.Text = "Makes a video of your demo with your own CS2 settings. This is not a test and does not change your results."; return; }
        filling = true; if (Picker.Scores != shown) { shown = Picker.Scores; Tables.Refill(Rounds, RoundLine.Of(shown, Picker.Rounds, m.TickRate, Picker.Player.Length > 0)); } // else the rows stay, and with them the place of the keyboard
        Rounds.SelectedItem = Rounds.Items.OfType<RoundLine>().FirstOrDefault(l => l.Number == chosen?.Round.Number); if (Rounds.SelectedItem != null) Rounds.ScrollIntoView(Rounds.SelectedItem); filling = false;
        bool own = Picker.Player == Picker.Owner.Player; RoundLine.SetView(Rounds, own); Strip.Show(chosen, m.TickRate, own); StripBox.Visibility = chosen != null ? Visibility.Visible : Visibility.Collapsed; StripHead.Text = $"Grenades over time in round {chosen?.Round.Number}, weighted by how much CS2 has to draw";
        if (failed.Length == 0) Hint.Text = $"{DemoMatch.MapName(m.Map)}, {m.Rounds.Count} rounds. {Picker.Rounds?.Headline} Choose a round, then press Record video.";
    }

    /// <summary>What keeps the video from being made. When it is a setting, there is a way to it.</summary>
    void ShowProblem(string text) { Problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; ToSetting.Visibility = Settings.Wrong is { } wrong && text == wrong.Text ? Visibility.Visible : Visibility.Collapsed; Look.Tell(Problem, text); }

    /// <summary>The way to the video that was made last. It stays when the settings are changed for the next one.</summary>
    void ShowDone(string text) { ShowFile.Content = text; ShowFile.ToolTip = film.Length > 0 ? film : null; Done.Visibility = film.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

    /// <summary>What the next start brings back.</summary>
    Json.Map Choices => Settings.Choices;

    void Keep() { kept = model.Settings.Recording = Choices; begin = Choices.ToText(); saving.Stop(); model.SaveSettings(); }

    /// <summary>Every change is in the settings of the app at once, so that an export or another folder for the results has it, and in the file a moment later. Without a change the size is not kept, so that it still follows the one of CS2.</summary>
    void Hold() { Json.Map? now = Choices.ToText() == begin ? kept : Choices; if (now?.ToText() == model.Settings.Recording?.ToText()) return; model.Settings.Recording = now; SaveSoon(); }
    void SaveSoon() { saving.Stop(); saving.Start(); }

    /// <summary>For the end of the window, which saves the settings then.</summary>
    public void KeepChoices() { Settings.Finish(); Hold(); saving.Stop(); }

    // ---------- watching ----------

    IWatched? watched; internal WatchWindow? Beside; internal Overlay? Above => follower?.Above; GameFollower? follower; internal Func<WatchWarning, bool> Warned = d => d.ShowDialog() == true; // the tests answer it themselves
    internal Func<bool>? CloseAgreed; /* the same */ bool leaving; // the window closes, so no video is begun

    /// <summary>What is marked in this demo and has no video yet.</summary>
    List<(int From, int To)> MarkedClips => Picker.Match is DemoMatch m ? new DemoClips(m, model.Settings.Marked.Of(Picker.File)).Parts() : new();

    /// <summary>Opens the demo in CS2 with a window beside it. The parts that were marked there are recorded when CS2 has closed.</summary>
    async Task WatchDemo()
    {
        Settings.Finish(); if (Settings.Wrong is { } wrong) { ShowProblem(wrong.Text); ToSetting.Focus(); return; } // the settings cannot be changed while CS2 is open, and what is marked there could not be recorded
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
            beside.After = options.Number(VideoOptions.AfterRound);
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
        Settings.Finish(); if (Settings.Wrong is { } wrong) { ShowProblem(wrong.Text); return; }
        VideoRequest r = Chosen; clipped = clips; if (clips != null) r = r with { Parts = clips, Others = Array.Empty<(int, string, string)>(), Name = Regex.Replace($"{DemoMatch.MapName(Picker.Match?.Map ?? "")} clips {DateTime.Now:yyyy-MM-dd HHmmss}", @"[^\w\- ]", "").Trim() }; List<string> problems = new(); starting = true; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = false;
        try { if (!Path.IsPathRooted(r.Folder)) problems.Add("Choose a folder for the video"); problems.AddRange(await Task.Run(() => DemoVideo.Problems(r))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { problems.Add(e.Message); }
        finally { starting = false; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = true; }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) { (Marked.IsVisible && clips != null ? Marked : Start).Focus(); return; } // it was disabled while everything was checked

        VideoRequest wanted = clips == null ? r : r with { Called = Called("clips") }; View.SelectedIndex = 0; // the progress and the log are there
        Keep(); Log.Clear(); string made = ""; begun = DateTime.UtcNow; double seconds = VideoRequest.Seconds(r.Parts, Picker.Match?.TickRate ?? 64); parts = r.Parts.Count; piece = 1; pieces = r.Pieces().Count; length = Minutes(seconds); video = seconds; string kind = RecordingPace.KeyOf(r); pace = model.Settings.Paces.TryGetValue(kind, out double known) ? known : null; SetRunning(true); string? problem = null; bool stopped = false, again = false; int left = 0; // what could not be put back or deleted
        using (stop = new StopSignal("CS2Benchmark-video-" + Guid.NewGuid().ToString("N")))
        {
            StopSignal signal = stop; void Heard(EngineMessage m) => Dispatcher.BeginInvoke(new Action(() => { if (m.Kind == MessageKind.Problem) left++; Say(m.Text); }));
            try { made = await Task.Run(() => DemoVideo.Record(wanted, signal, Heard)); }
            catch (StoppedException) { stopped = true; }
            catch (VideoFailedException e) { problem = e.Message; again = true; }
            catch (Exception e) { problem = e.Message; }
        }
        double took = (DateTime.UtcNow - begun).TotalSeconds; await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); stop = null; SetRunning(false); LogRow.Height = LogHeight; if (problem != null) Say(problem); // what was said last is in the log by now
        double real = made.Length > 0 ? FilmFile.Seconds(made) ?? seconds : seconds; bool cut = real < 0.9 * seconds - 1; // CS2 was closed too early, and CS Demo Manager did not see it
        if (made.Length > 0 && !cut && clips != null) { model.Settings.Marked.Set(r.DemoFile, Array.Empty<DemoClip>()); model.SaveSettings(); Marked.Visibility = Visibility.Collapsed; } // they have their video now
        if (made.Length > 0 && !cut && RecordingPace.Of(took, seconds, pieces) is double now) { model.Settings.Paces[kind] = now; model.SaveSettings(); }
        failed = problem != null ? r.DemoFile : ""; retryWith = r.Recorder == VideoRecorder.Hlae ? 1 : 0; Hint.ToolTip = made.Length > 0 ? made : null; Wrong.Visibility = problem != null ? Visibility.Visible : Visibility.Collapsed; if (made.Length > 0) { film = made; Play.Content = Directory.Exists(made) ? "Open" : "Play"; Play.Visibility = Visibility.Visible; ShowDone("Show in folder"); Start.ClearValue(StyleProperty); } // Play is the next step
        Retry.Content = r.Recorder == VideoRecorder.Hlae ? "Try with CS2 itself" : "Try with HLAE"; Retry.Visibility = again ? Visibility.Visible : Visibility.Collapsed;
        Look.Tell(Hint, (stopped ? left == 0 ? "CS2 was closed and your settings were put back." : "CS2 was closed." : problem != null ? problem.TrimEnd('.') + "." : $"{(cut ? $"Only {Minutes(real)} of {length} min were recorded. Did CS2 close too early? " : "")}{Path.GetFileName(made)}, {Minutes(real)} min, {FileSize(made)}, in {Path.GetDirectoryName(made)}") + (left == 0 ? "" : " Not everything could be put back or deleted. The log says what."));
        Look.Tell(Status, stopped ? "Stopped" : problem != null ? "The video could not be made" : cut ? "Your video is not complete" : "Your video is ready"); if (made.Length > 0) Play.Focus(); else Start.Focus();
        if (!stopped) { Taskbar.Call(window); if (!IsVisible) model.Say(problem != null ? $"The video could not be made: {problem.TrimEnd('.')}." : cut ? $"The video is not complete, only {Minutes(real)} of {length} min were recorded: {made}" : $"Saved: {made}"); } // the user may be in another program or on another page by now
    }

    void SetRunning(bool on)
    {
        if (on) failed = ""; model.Recording = on; window.Night.Testing = on; Options.IsEnabled = Start.IsEnabled = Watch.IsEnabled = Marked.IsEnabled = Rounds.IsEnabled = !on; Stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Bar.Visibility = on ? Visibility.Visible : Visibility.Hidden; Bar.Value = 0; Bar.IsIndeterminate = on; clock.IsEnabled = on; if (on) Done.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed;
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
