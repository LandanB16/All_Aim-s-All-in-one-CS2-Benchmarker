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
    const string NoConfig = "No cfg file"; static readonly int[] Rates = { 30, 60, 120, 240 }; readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) }; DateTime begun; string length = "", doing = ""; static readonly GridLength LogHeight = new(0.6, GridUnitType.Star);
    bool pictured; // CS2 is done, and the video is put together
    readonly AppModel model; readonly MainWindow window; StopSignal? stop; bool filling, starting; int parts; string film = ""; IReadOnlyList<UtilityScore>? shown; Task recording = Task.CompletedTask; string begin; // what was chosen when it was last saved

    public RecordPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; InitializeComponent(); RoundLine.Prepare(Rounds); filling = true; foreach (int r in Rates) Fps.Items.Add($"{r} FPS");
        Json.Map saved = model.Settings.Recording ?? new Json.Map(); (int Width, int Height)? own = DemoVideo.OwnSize(model.Root);
        Wide.Text = saved.Text("Width") is { Length: > 0 } wide ? wide : $"{own?.Width ?? 1920}"; High.Text = saved.Text("Height") is { Length: > 0 } high ? high : $"{own?.Height ?? 1080}"; Fps.SelectedIndex = Math.Max(0, Array.IndexOf(Rates, (int)(saved.Number("Fps") ?? 60)));
        if (own is { } size) { SizeNote.Text = $"You play at {size.Width} x {size.Height}."; SizeNote.Visibility = Visibility.Visible; }
        Sound.IsChecked = saved.Flag("Sound") ?? true; Voices.IsChecked = saved.Flag("Voices") ?? false; XRay.IsChecked = saved.Flag("XRay") ?? false; KillFeed.IsChecked = saved.Flag("OnlyKillFeed") ?? false; Commands.Text = saved.Text("Commands") ?? "";
        foreach (string s in new[] { "HLAE", "CS2 itself" }) Recorder.Items.Add(s); Recorder.SelectedIndex = saved.Text("Recorder") == nameof(VideoRecorder.Game) ? 1 : 0; clock.Tick += delegate { ShowTime(); };
        OwnNote.Text = DemoVideo.OwnSettingsNote(model.Root); Folder.Text = saved.Text("Folder") ?? DemoVideo.UsualFolder; Config.Items.Add(NoConfig); foreach (string f in DemoVideo.ConfigFiles(model.Root)) Config.Items.Add(f);
        // autoexec.cfg already ran when CS2 started, but another file can have changed the settings since then
        string wanted = saved.Text("ConfigFile") ?? "autoexec.cfg"; Config.SelectedItem = Config.Items.Contains(wanted) ? wanted : NoConfig; filling = false;

        Picker.Connect(model, true); Picker.File = EngineChecks.NewestDemo(); Picker.Changed += Update;
        foreach (TextBox b in new[] { Wide, High, Folder, Commands }) b.TextChanged += delegate { Update(); }; Fps.SelectionChanged += delegate { Update(); }; Config.SelectionChanged += delegate { Update(); }; Recorder.SelectionChanged += delegate { Update(); };
        Rounds.SelectionChanged += delegate { if (!filling && Rounds.SelectedItem is RoundLine l) { Picker.ChooseRound(l.Number); if (Picker.Part.Round != l.Number) ShowRounds(); } }; // a round without this player cannot be chosen
        BrowseFolder.Click += delegate { try { if (FolderDialog.Ask(window, "Where should the videos be saved?", Folder.Text) is string chosen) Folder.Text = chosen; } catch (System.Runtime.InteropServices.COMException e) { ShowProblem($"Windows could not show its folder dialog: {e.Message}. Type the folder instead"); } };
        Start.Click += delegate { if (!starting && !model.Recording) recording = Record(); }; Stop.Click += delegate { AskToStop(); };
        Rounds.SizeChanged += delegate { if (Rounds.SelectedItem is object chosen) Rounds.ScrollIntoView(chosen); }; // it stays in view when the window gets smaller
        EmptyHelp.Click += delegate { Picker.Help(); }; Log.SizeChanged += delegate { Log.ScrollToEnd(); };
        Retry.Click += delegate { if (starting || model.Recording) return; Recorder.SelectedIndex = 1 - Recorder.SelectedIndex; recording = Record(); };
        ShowFile.Click += delegate { Open($"/select,\"{film}\""); }; Play.Click += delegate { Open($"\"{film}\""); }; Update(); begin = Choices.ToText();
    }

    /// <summary>The recording that runs, for the tests.</summary>
    internal Task Recording => recording;

    // ---------- settings ----------

    VideoRequest Chosen
    {
        get
        {
            DemoMatch? m = Picker.Match; string player = Picker.Player; int.TryParse(Wide.Text, out int w); int.TryParse(High.Text, out int h); DemoPicker.PartItem part = Picker.Part;
            string what = part.Video switch { VideoPart.Kills => "kills", VideoPart.Lives => "rounds", VideoPart.Match => "match", _ => $"round {Picker.Chosen?.Round.Number}" };
            return new VideoRequest
            {
                Root = model.Root, DemoFile = Picker.File, Folder = Folder.Text.Trim(), Name = Regex.Replace($"{DemoMatch.MapName(m?.Map ?? "")} {what} {DateTime.Now:yyyy-MM-dd HHmmss}", @"[^\w\- ]", "").Trim(), Player = player, PlayerName = m?.NameOf(player) ?? "",
                Views = m == null ? new List<int>() : VideoRequest.ViewsOf(m, player), Parts = m == null ? new List<(int, int)>() : VideoRequest.PartsOf(m, part.Video, part.Round > 0 ? part.Round : Picker.Chosen?.Round.Number ?? 0, player), Width = w, Height = h, Fps = Rates[Math.Max(0, Fps.SelectedIndex)],
                OnlyKillFeed = KillFeed.IsChecked == true, XRay = XRay.IsChecked == true, Sound = Sound.IsChecked == true, Voices = Voices.IsChecked == true, ConfigFile = Config.SelectedItem is string c && c != NoConfig ? c : "", Commands = Commands.Text, Recorder = Recorder.SelectedIndex == 1 ? VideoRecorder.Game : VideoRecorder.Hlae
            };
        }
    }

    void Update()
    {
        if (filling || starting || model.Recording) return;
        Status.Text = "Record your demo"; Hint.ToolTip = null; Play.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed; ShowDone("Show last video"); Start.Style = Look.Style("Primary"); LogRow.Height = new GridLength(0); // the rounds need the room for the next video
        ShowProblem(""); DemoMatch? m = Picker.Match; VideoRequest r = Chosen; double rate = m?.TickRate ?? 64, seconds = VideoRequest.Seconds(r.Parts, rate);
        RecorderNote.Text = r.Recorder == VideoRecorder.Hlae ? "A tool that CS Demo Manager downloads the first time. It writes the video at once, so it needs little space. After an update of CS2 it often needs one too: CS Demo Manager updates it on the video page of a match." : $"Works without another tool in the game, but writes every picture as a file first{(seconds > 0 ? $": {DemoVideo.SpaceText(r.RawBytes(rate))} on the drive of CS2 for this video" : "")}. They are deleted afterwards.";
        bool sized = r.Width > 0 && r.Height > 0; Look.Tell(Estimate, m == null ? Picker.State switch { DemoState.Reading => "Reading the demo ...", DemoState.Broken => "This demo cannot be recorded.", DemoState.WrongPlace => EngineChecks.DemoPathHelp(Picker.File) + ".", DemoState.NotThere => "This file does not exist.", DemoState.NoManager => "CS Demo Manager is missing.", _ => "Choose a demo first." } : r.Player.Length == 0 ? "Choose whose view is recorded." : r.Parts.Count == 0 ? "This player has nothing to record here." : !sized ? "Enter the width and the height of the video." : $"CS2 opens and plays the demo. Do not use the PC until it closes. {(r.Parts.Count == 1 ? "" : $"{r.Parts.Count} parts, together ")}{Minutes(seconds)} min of video, about {DemoVideo.SpaceText(r.VideoBytes(rate))}.");
        Start.IsEnabled = m != null && r.Player.Length > 0 && r.Parts.Count > 0 && sized; ShowRounds();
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
    Json.Map Choices { get { VideoRequest r = Chosen; return new Json.Map { ["Width"] = Wide.Text.Trim(), ["Height"] = High.Text.Trim(), ["Fps"] = r.Fps, ["Sound"] = r.Sound, ["Voices"] = r.Voices, ["XRay"] = r.XRay, ["OnlyKillFeed"] = r.OnlyKillFeed, ["ConfigFile"] = r.ConfigFile, ["Commands"] = r.Commands, ["Folder"] = r.Folder, ["Recorder"] = r.Recorder.ToString() }; } }

    void Keep() { model.Settings.Recording = Choices; begin = Choices.ToText(); model.SaveSettings(); }

    /// <summary>For the end of the window, which saves the settings then. Without a change the size is not kept, so that it still follows the one of CS2.</summary>
    public void KeepChoices() { if (Choices.ToText() != begin) model.Settings.Recording = Choices; }

    // ---------- recording ----------

    async Task Record()
    {
        if (model.Recording || starting) return;
        VideoRequest r = Chosen; List<string> problems = new(); starting = true; Options.IsEnabled = Start.IsEnabled = false;
        try { if (!Path.IsPathRooted(r.Folder)) problems.Add("Choose a folder for the video"); problems.AddRange(await Task.Run(() => DemoVideo.Problems(r))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { problems.Add(e.Message); }
        finally { starting = false; Options.IsEnabled = Start.IsEnabled = true; }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) { Start.Focus(); return; } // it was disabled while everything was checked

        Keep(); Log.Clear(); string made = ""; begun = DateTime.UtcNow; double seconds = VideoRequest.Seconds(r.Parts, Picker.Match?.TickRate ?? 64); parts = r.Parts.Count; length = Minutes(seconds); SetRunning(true); string? problem = null; bool stopped = false, again = false; int left = 0; // what could not be put back or deleted
        using (stop = new StopSignal("CS2Benchmark-video-" + Guid.NewGuid().ToString("N")))
        {
            StopSignal signal = stop; void Heard(EngineMessage m) => Dispatcher.BeginInvoke(new Action(() => { if (m.Kind == MessageKind.Problem) left++; Say(m.Text); }));
            try { made = await Task.Run(() => DemoVideo.Record(r, signal, Heard)); }
            catch (StoppedException) { stopped = true; }
            catch (VideoFailedException e) { problem = e.Message; again = true; }
            catch (Exception e) { problem = e.Message; }
        }
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); stop = null; SetRunning(false); LogRow.Height = LogHeight; if (problem != null) Say(problem); // what was said last is in the log by now
        double real = made.Length > 0 ? FilmFile.Seconds(made) ?? seconds : seconds; bool cut = real < 0.9 * seconds - 1; // CS2 was closed too early, and CS Demo Manager did not see it
        Hint.ToolTip = made.Length > 0 ? made : null; Wrong.Visibility = problem != null ? Visibility.Visible : Visibility.Collapsed; if (made.Length > 0) { film = made; Play.Visibility = Visibility.Visible; ShowDone("Show in folder"); Start.ClearValue(StyleProperty); } // Play is the next step
        Retry.Content = r.Recorder == VideoRecorder.Hlae ? "Try with CS2 itself" : "Try with HLAE"; Retry.Visibility = again ? Visibility.Visible : Visibility.Collapsed;
        Look.Tell(Hint, (stopped ? left == 0 ? "CS2 was closed and your settings were put back." : "CS2 was closed." : problem != null ? problem.TrimEnd('.') + "." : $"{(cut ? $"Only {Minutes(real)} of {length} min were recorded. Did CS2 close too early? " : "")}{Path.GetFileName(made)}, {Minutes(real)} min, {FileSize(made)}, in {Path.GetDirectoryName(made)}") + (left == 0 ? "" : " Not everything could be put back or deleted. The log says what."));
        Look.Tell(Status, stopped ? "Stopped" : problem != null ? "The video could not be made" : cut ? "Your video is not complete" : "Your video is ready"); if (made.Length > 0) Play.Focus(); else Start.Focus();
        if (!stopped) { Taskbar.Call(window); if (!IsVisible) model.Say(problem != null ? $"The video could not be made: {problem.TrimEnd('.')}." : cut ? $"The video is not complete, only {Minutes(real)} of {length} min were recorded: {made}" : $"Saved: {made}"); } // the user may be in another program or on another page by now
    }

    void SetRunning(bool on)
    {
        model.Recording = on; window.Night.Testing = on; Options.IsEnabled = Start.IsEnabled = Rounds.IsEnabled = !on; Stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Bar.Visibility = on ? Visibility.Visible : Visibility.Hidden; Bar.Value = 0; Bar.IsIndeterminate = on; clock.IsEnabled = on; if (on) Done.Visibility = Retry.Visibility = Wrong.Visibility = Visibility.Collapsed;
        if (!on) { Walk.Visibility = Visibility.Hidden; Update(); return; } Stop.IsEnabled = true; Look.Tell(Status, "Getting ready"); Hint.ToolTip = null; doing = "CS Demo Manager looks at the demo. CS2 starts after that."; ShowTime(); Estimate.Text = "CS2 plays the demo and closes by itself. Do not use the PC until then."; LogRow.Height = LogHeight; pictured = false;
    }

    /// <summary>Each second the time and the bar go on, because CS Demo Manager can say nothing for many minutes. While CS2 records, nobody knows how much is left, so a part of the bar walks from one end to the other and back.</summary>
    void ShowTime()
    {
        double seconds = (DateTime.UtcNow - begun).TotalSeconds; Hint.Text = $"{doing} Running for {Minutes(seconds)}.";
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

    static string FileSize(string file) { try { return DemoVideo.SpaceText(new FileInfo(file).Length); } catch (IOException) { return "size unknown"; } }

    /// <summary>Adds a line to the log. The title says what happens now.</summary>
    void Say(string text)
    {
        Log.AppendText((Log.Text.Length > 0 ? "\r\n" : "") + text.Replace("\n", "\r\n")); Log.ScrollToEnd(); if (stop == null) return;
        if (Step(text, parts, length) is var (title, what)) { Look.Tell(Status, title); doing = what; ShowTime(); if (what.StartsWith("Step 2")) { pictured = true; Look.Tell(Estimate, "CS2 is done. You can use the PC again, but do not start CS2 before the video is ready."); } }
        // "Converting sequence #2 (2/5)..." is said when the second one begins, so one of five is done
        Match m = Regex.Match(text, @"^Converting .*\((\d+)/(\d+)\)"); if (m.Success && double.Parse(m.Groups[2].Value) is > 0 and double all) { Bar.Value = (double.Parse(m.Groups[1].Value) - 1) / all; Bar.IsIndeterminate = all == 1; ShowTime(); }
    }

    void AskToStop() { if (stop != null && QuestionDialog.Ask(window, "A video is being recorded", pictured ? "Stop it? There is no video then." : "Stop it? CS2 closes, and there is no video.", "Stop", "Keep recording") && stop != null) { Stop.IsEnabled = false; Look.Tell(Status, "Stopping"); doing = pictured ? "The files of this recording are deleted." : "CS2 closes and your settings are put back."; ShowTime(); stop?.Stop(false); } }

    /// <summary>The window may only close when no video is being recorded. It closes by itself when the user stops it.</summary>
    public bool MayClose()
    {
        if (recording.IsCompleted) return true;
        Dispatcher.BeginInvoke(new Action(async () => { AskToStop(); if (Stop.IsEnabled) return; await recording; window.Close(); }), DispatcherPriority.Background); return false; // a window that is just closing cannot ask
    }

    void Open(string arguments) { try { using (Process.Start("explorer.exe", arguments)) { } } catch (Win32Exception e) { model.Say($"The video could not be opened: {e.Message}"); } }
}
