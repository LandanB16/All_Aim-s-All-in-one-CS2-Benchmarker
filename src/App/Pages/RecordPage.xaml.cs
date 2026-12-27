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
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>Makes a video of a demo with the settings of the user. Nothing is measured here and nothing is added to the results.</summary>
partial class RecordPage : UserControl
{
    const string NoConfig = "No cfg file"; static readonly int[] Rates = { 30, 60, 120, 240 }; readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) }; DateTime begun; string expected = "";
    readonly AppModel model; readonly MainWindow window; StopSignal? stop; bool filling, starting; string film = ""; Task recording = Task.CompletedTask;

    public RecordPage(AppModel model, MainWindow window)
    {
        this.model = model; this.window = window; InitializeComponent(); RoundLine.Prepare(Rounds); filling = true; foreach (int r in Rates) Fps.Items.Add($"{r} FPS");
        Json.Map saved = model.Settings.Recording ?? new Json.Map(); (int Width, int Height)? own = DemoVideo.OwnSize(model.Root);
        Wide.Text = saved.Text("Width") ?? $"{own?.Width ?? 1920}"; High.Text = saved.Text("Height") ?? $"{own?.Height ?? 1080}"; Fps.SelectedIndex = Math.Max(0, Array.IndexOf(Rates, (int)(saved.Number("Fps") ?? 60)));
        if (own is { } size) { SizeNote.Text = $"You play at {size.Width} x {size.Height}."; SizeNote.Visibility = Visibility.Visible; }
        Sound.IsChecked = saved.Flag("Sound") ?? true; Voices.IsChecked = saved.Flag("Voices") ?? false; XRay.IsChecked = saved.Flag("XRay") ?? false; KillFeed.IsChecked = saved.Flag("OnlyKillFeed") ?? false; Commands.Text = saved.Text("Commands") ?? "";
        foreach (string s in new[] { "HLAE", "CS2 itself" }) Recorder.Items.Add(s); Recorder.SelectedIndex = saved.Text("Recorder") == nameof(VideoRecorder.Game) ? 1 : 0; clock.Tick += delegate { ShowTime(); };
        OwnNote.Text = DemoVideo.OwnSettingsNote(model.Root); Folder.Text = saved.Text("Folder") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "CS2"); Config.Items.Add(NoConfig); foreach (string f in DemoVideo.ConfigFiles(model.Root)) Config.Items.Add(f);
        // autoexec.cfg already ran when CS2 started, but another file can have changed the settings since then
        string wanted = saved.Text("ConfigFile") ?? "autoexec.cfg"; Config.SelectedItem = Config.Items.Contains(wanted) ? wanted : NoConfig; filling = false;

        Picker.Connect(model, true); Picker.File = EngineChecks.NewestDemo(); Picker.Changed += Update;
        foreach (TextBox b in new[] { Wide, High, Folder, Commands }) b.TextChanged += delegate { Update(); }; Fps.SelectionChanged += delegate { Update(); }; Config.SelectionChanged += delegate { Update(); }; Recorder.SelectionChanged += delegate { Update(); };
        Rounds.SelectionChanged += delegate { if (!filling && Rounds.SelectedItem is RoundLine l) { Picker.ChooseRound(l.Number); if (Picker.Part.Round != l.Number) ShowRounds(); } }; // a round without this player cannot be chosen
        BrowseFolder.Click += delegate { try { if (FolderDialog.Ask(window, "Where should the videos be saved?", Folder.Text) is string chosen) Folder.Text = chosen; } catch (System.Runtime.InteropServices.COMException e) { ShowProblem($"Windows could not show its folder dialog: {e.Message}. Type the folder instead"); } };
        Start.Click += delegate { if (!starting && !model.Recording) recording = Record(); }; Stop.Click += delegate { AskToStop(); };
        ShowFile.Click += delegate { Open($"/select,\"{film}\""); }; Play.Click += delegate { Open($"\"{film}\""); }; Update();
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
                Parts = m == null ? new List<(int, int)>() : VideoRequest.PartsOf(m, part.Video, part.Round > 0 ? part.Round : Picker.Chosen?.Round.Number ?? 0, player), Width = w, Height = h, Fps = Rates[Math.Max(0, Fps.SelectedIndex)],
                OnlyKillFeed = KillFeed.IsChecked == true, XRay = XRay.IsChecked == true, Sound = Sound.IsChecked == true, Voices = Voices.IsChecked == true, ConfigFile = Config.SelectedItem is string c && c != NoConfig ? c : "", Commands = Commands.Text, Recorder = Recorder.SelectedIndex == 1 ? VideoRecorder.Game : VideoRecorder.Hlae
            };
        }
    }

    void Update()
    {
        if (filling || starting || model.Recording) return;
        Status.Text = "Record your demo"; Hint.ToolTip = null; Done.Visibility = Visibility.Collapsed;
        ShowProblem(""); DemoMatch? m = Picker.Match; VideoRequest r = Chosen; double rate = m?.TickRate ?? 64, seconds = VideoRequest.Seconds(r.Parts, rate);
        RecorderNote.Text = r.Recorder == VideoRecorder.Hlae ? "A tool that CS Demo Manager downloads the first time. It writes the video at once, so it needs little space. After an update of CS2 it can take some days until it works again." : $"Works without another tool in the game, but writes every picture as a file first{(seconds > 0 ? $": {DemoVideo.SpaceText(r.RawBytes(rate))} on the drive of CS2 for this video" : "")}. They are deleted afterwards.";
        Estimate.Text = m == null ? "Choose a demo first." : r.Player.Length == 0 ? "Choose whose view is recorded." : r.Parts.Count == 0 ? "This player has nothing to record here." : $"{(r.Parts.Count == 1 ? "" : $"{r.Parts.Count} parts, together ")}{Minutes(seconds)} min of video, about {DemoVideo.SpaceText(r.VideoBytes(rate))}. Recording takes longer than that.";
        Start.IsEnabled = m != null && r.Player.Length > 0 && r.Parts.Count > 0; ShowRounds();
    }

    /// <summary>Such as 74:28. A whole match can be longer than an hour.</summary>
    internal static string Minutes(double seconds) { var t = TimeSpan.FromSeconds(Math.Round(seconds)); return $"{(int)t.TotalMinutes}:{t.Seconds:00}"; }

    void ShowRounds()
    {
        DemoMatch? m = Picker.Match; UtilityScore? chosen = Picker.Chosen; RoundsBox.Visibility = m != null ? Visibility.Visible : Visibility.Collapsed; Empty.Visibility = m == null ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = Picker.IsReading ? "Reading the demo" : Picker.Problem.Length > 0 ? "The demo could not be read" : "No demo yet"; EmptyText.Text = Picker.IsReading ? "This takes a few seconds." : Picker.Problem.Length > 0 ? Picker.Problem : "Choose a demo at the left. Its rounds show here with their score.";
        if (m == null) { Hint.Text = "Makes a video of your demo with your own CS2 settings. It is no test and changes no results."; return; }
        filling = true; List<RoundLine> lines = Picker.Scores.Select(s => new RoundLine(s, m.TickRate, Picker.Player.Length > 0)).ToList();
        Tables.Refill(Rounds, lines); Rounds.SelectedItem = lines.FirstOrDefault(l => l.Number == chosen?.Round.Number); if (Rounds.SelectedItem != null) Rounds.ScrollIntoView(Rounds.SelectedItem); filling = false;
        bool own = Picker.Player == Picker.Owner.Player; RoundLine.SetView(Rounds, own); Strip.Show(chosen, m.TickRate, own); StripBox.Visibility = chosen != null ? Visibility.Visible : Visibility.Collapsed; StripHead.Text = $"Grenades over time in round {chosen?.Round.Number}, weighted by how much CS2 has to draw";
        Hint.Text = $"{DemoMatch.MapName(m.Map)}, {m.Rounds.Count} rounds. Click a round to record it.";
    }

    void ShowProblem(string text) { Problem.Text = text; Problem.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

    void Keep(VideoRequest r)
    {
        model.Settings.Recording = new Json.Map { ["Width"] = $"{r.Width}", ["Height"] = $"{r.Height}", ["Fps"] = r.Fps, ["Sound"] = r.Sound, ["Voices"] = r.Voices, ["XRay"] = r.XRay, ["OnlyKillFeed"] = r.OnlyKillFeed, ["ConfigFile"] = r.ConfigFile, ["Commands"] = r.Commands, ["Folder"] = r.Folder, ["Recorder"] = r.Recorder.ToString() };
        model.SaveSettings();
    }

    // ---------- recording ----------

    async Task Record()
    {
        if (model.Recording || starting) return;
        VideoRequest r = Chosen; List<string> problems = new(); starting = true; Options.IsEnabled = Start.IsEnabled = false;
        try { if (!Path.IsPathRooted(r.Folder)) problems.Add("Choose a folder for the video"); problems.AddRange(await Task.Run(() => DemoVideo.Problems(r))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { problems.Add(e.Message); }
        finally { starting = false; Options.IsEnabled = Start.IsEnabled = true; }
        ShowProblem(string.Join("\n", problems)); if (problems.Count > 0) return;

        Keep(r); Log.Clear(); film = ""; begun = DateTime.UtcNow; expected = $"The video will be {Minutes(VideoRequest.Seconds(r.Parts, Picker.Match?.TickRate ?? 64))} long."; SetRunning(true); string? problem = null; bool stopped = false; int left = 0; // what could not be put back or deleted
        using (stop = new StopSignal("CS2Benchmark-video-" + Guid.NewGuid().ToString("N")))
        {
            StopSignal signal = stop; void Heard(EngineMessage m) => Dispatcher.BeginInvoke(new Action(() => { if (m.Kind == MessageKind.Problem) left++; Say(m.Text); }));
            try { film = await Task.Run(() => DemoVideo.Record(r, signal, Heard)); }
            catch (StoppedException) { stopped = true; }
            catch (Exception e) { problem = e.Message; }
        }
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); stop = null; SetRunning(false); if (problem != null) Say(problem); // what was said last is in the log by now
        Status.Text = stopped ? "Stopped" : problem != null ? "The video could not be made" : "Your video is ready"; Hint.ToolTip = film.Length > 0 ? film : null;
        Hint.Text = (stopped ? left == 0 ? "CS2 was closed and your settings were put back." : "CS2 was closed." : problem != null ? problem + "." : Path.GetFileName(film)) + (left == 0 ? "" : " Not everything could be put back or deleted. The log says what."); Done.Visibility = film.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (film.Length > 0) Play.Focus(); else Start.Focus();
    }

    void SetRunning(bool on)
    {
        model.Recording = on; window.Night.Testing = on; Options.IsEnabled = Start.IsEnabled = Rounds.IsEnabled = !on; Stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Bar.Visibility = Visibility.Collapsed; Bar.Value = 0; clock.IsEnabled = on; if (on) Done.Visibility = Visibility.Collapsed;
        if (!on) { Update(); return; } ShowTime(); Stop.IsEnabled = true; Status.Text = "Getting ready"; Hint.ToolTip = null; Hint.Text = "CS2 plays the demo and closes by itself. Leave its window alone until then."; LogRow.Height = new GridLength(0.6, GridUnitType.Star);
    }

    /// <summary>CS Demo Manager says nothing while it records, which can take many minutes. The clock shows that it goes on.</summary>
    void ShowTime() => Estimate.Text = $"Running for {Minutes((DateTime.UtcNow - begun).TotalSeconds)} min. {expected}";

    /// <summary>What happens now, by what CS Demo Manager says. Null for a line that changes nothing.</summary>
    internal static string? Step(string line) => new[] { ("Installing HLAE", "Downloading HLAE"), ("Installing FFmpeg", "Downloading FFmpeg"), ("Waiting for the video", "Starting CS2"), ("Recording", "Recording"), ("Moving files", "Making the video file"), ("Converting", "Making the video file"), ("Concatenating", "Joining the parts") }
        .Where(s => line.StartsWith(s.Item1, StringComparison.OrdinalIgnoreCase)).Select(s => s.Item2).FirstOrDefault();

    /// <summary>Adds a line to the log. The title says what happens now.</summary>
    void Say(string text)
    {
        Log.AppendText((Log.Text.Length > 0 ? "\r\n" : "") + text.Replace("\n", "\r\n")); Log.ScrollToEnd(); if (stop == null) return;
        if (Step(text) is string step) { Status.Text = step; if (step is "Making the video file" or "Joining the parts") Hint.Text = "CS2 is done. You can use the PC again while the video is put together."; }
        // "Converting sequence #2 (2/5)..." is said when the second one begins, so one of five is done
        Match m = Regex.Match(text, @"^Converting .*\((\d+)/(\d+)\)"); if (m.Success && double.Parse(m.Groups[2].Value) is > 0 and double all) { Bar.Value = (double.Parse(m.Groups[1].Value) - 1) / all; Bar.Visibility = all > 1 ? Visibility.Visible : Visibility.Collapsed; }
    }

    void AskToStop() { if (stop != null && QuestionDialog.Ask(window, "A video is being recorded", "Stop it? CS2 closes, and there is no video.", "Stop", "Keep recording")) { Stop.IsEnabled = false; stop?.Stop(false); } }

    /// <summary>The window may only close when no video is being recorded. It closes by itself when the user stops it.</summary>
    public bool MayClose()
    {
        if (recording.IsCompleted) return true;
        Dispatcher.BeginInvoke(new Action(async () => { AskToStop(); if (Stop.IsEnabled) return; await recording; window.Close(); }), DispatcherPriority.Background); return false; // a window that is just closing cannot ask
    }

    void Open(string arguments) { try { using (Process.Start("explorer.exe", arguments)) { } } catch (Win32Exception e) { model.Say($"The video could not be opened: {e.Message}"); } }
}
