using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>CS Demo Manager or one of its tools could not make the video. With the other recorder it may work.</summary>
public sealed class VideoFailedException : InvalidOperationException { public VideoFailedException(string message) : base(message) { } }

/// <summary>
/// Records a video of a demo with CS Demo Manager, which plays it in CS2 with -insecure. This has nothing to do with the tests: nothing is measured, and no
/// result is written.
/// </summary>
public static class DemoVideo
{
    /// <summary>Where the videos go when the user has chosen nothing else.</summary>
    public static string UsualFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "CS2");
    static readonly string[] Films = { ".mp4", ".mkv", ".avi", ".mov" };

    /// <summary>The cfg files of CS2 that the user can choose, autoexec.cfg first.</summary>
    public static List<string> ConfigFiles(string root) => ConfigFiles(Installation.For(root));

    internal static List<string> ConfigFiles(Installation at)
    {
        try
        {
            string folder = Path.Combine(at.DemoCsgo, "cfg"); if (!Directory.Exists(folder)) return new();
            return Directory.GetFiles(folder, "*.cfg").Select(Path.GetFileName).Where(n => Regex.IsMatch(n, @"^[\w\-.]+\z")) // CS2 cannot run a file with other signs in its name from here
                .OrderByDescending(n => n.Equals("autoexec.cfg", StringComparison.OrdinalIgnoreCase)).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()!;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); } // then there is nothing to choose
    }

    /// <summary>The resolution that the user plays with, or null.</summary>
    public static (int Width, int Height)? OwnSize(string root)
    {
        try
        {
            string? file = Installation.For(root).VideoSettings(); if (file == null) return null; string text = File.ReadAllText(file);
            return int.TryParse(Regex.Match(text, BenchTest.WidthPattern).Groups[1].Value, out int w) && int.TryParse(Regex.Match(text, BenchTest.HeightPattern).Groups[1].Value, out int h) ? (w, h) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static List<string> Problems(VideoRequest r) => Problems(Installation.For(r.Root), r).ToList();

    static IEnumerable<string> Problems(Installation at, VideoRequest r)
    {
        foreach (string f in new[] { at.DemoManager, r.DemoFile }) if (!File.Exists(f)) yield return $"Not found: {f}";
        if (!Directory.Exists(at.DemoCsgo)) yield return $"CS2 was not found in {at.DemoCsgo}";
        if (Path.GetPathRoot(r.Folder) is { Length: > 0 } drive && !Directory.Exists(drive)) yield return $"{drive} is not there. Choose another folder for the video";
        if (!Programs.IsRunning("steam")) yield return "Steam is not running";
        if (DemoManager.PathProblem(r.DemoFile) is string where) yield return where;
        if (r.Parts.Count == 0) yield return "There is nothing to record in this demo with these settings";
        if (r.Width is < 800 or > 7680 || r.Height is < 600 or > 4320) yield return "The video must have at least 800 x 600 and at most 7680 x 4320 pixels";
        else if (r.Width % 2 + r.Height % 2 > 0) yield return "The width and the height of a video must be even numbers";
        else if (Space(at, r) is string space) yield return space;
        if (r.Fps is < 1 or > 1000) yield return "The video must have 1 to 1000 frames per second";
        if (r.ConfigFile.Length > 0 && !File.Exists(Path.Combine(at.DemoCsgo, "cfg", r.ConfigFile))) yield return $"{r.ConfigFile} is not in the cfg folder of CS2 any more";
        if (Programs.IsRunning("cs2")) yield return "Close CS2 first";
        if (Directory.Exists(at.VideoBackup)) yield return VideoSettings.Pending(at);
        foreach (bool own in new[] { false, true }) if (new RecordingSettings(at, own) is { IsPending: true } earlier) yield return earlier.Pending;
        // CS Demo Manager empties both folders when CS2 itself records, and the one of its plugin after every recording, whatever is in them
        List<string> raw = Filled(at).Where(f => r.Recorder == VideoRecorder.Game || f == RawFolders(at)[0]).ToList(); if (raw.Count > 0) yield return $"There are files in {string.Join(" and ", raw)}. CS Demo Manager deletes everything there. Move them to another place{(raw.Contains(RawFolders(at)[0]) ? "" : ", or record with HLAE")}";
    }

    /// <summary>Where CS2 writes its pictures and the sound.</summary>
    static string[] RawFolders(Installation at) => new[] { Path.Combine(at.DemoCsgo, "csdm", "movie"), Path.Combine(at.DemoCsgo, "movie") };
    static List<string> Filled(Installation at) => RawFolders(at).Where(f => Directory.Exists(f) && Directory.EnumerateFileSystemEntries(f).Any()).ToList();

    /// <summary>How much space CS2 needs when it writes every picture itself, such as "17 GB".</summary>
    public static string SpaceText(double bytes) => bytes < 1e9 ? $"{Numbers.Show(Math.Max(1, bytes / 1e6), "0")} MB" : $"{Numbers.Show(bytes / 1e9, bytes < 1e10 ? "0.0" : "#,0")} GB";

    /// <summary>Why the video does not fit on the disk, or null.</summary>
    static string? Space(Installation at, VideoRequest r)
    {
        const double Rate = 64; // of every demo of CS2
        static string? Of(string folder, double needed, string what)
        {
            string? drive = null; double free;
            try { drive = Path.GetPathRoot(folder); free = new DriveInfo(drive!).AvailableFreeSpace; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; } // a folder in the network does not tell
            return free >= needed ? null : $"{what} {SpaceText(needed)} on {drive}, and only {SpaceText(free)} are free there";
        }
        if (r.Recorder == VideoRecorder.Game && Of(at.DemoCsgo, 1.05 * r.RawBytes(Rate), "CS2 writes every picture as a file for a while. That needs") is string raw) return raw + ". Record with HLAE, or choose a shorter part or a smaller video";
        // the film of each part is there a second time when it gets its sound, and once more when the parts are joined
        double needed = r.VideoBytes(Rate) * (r.Parts.Count > 1 ? 3 : 2); return Of(NearFolder(r), needed, "The recording needs about") ?? Of(r.Folder, r.VideoBytes(Rate), "The video needs about");
    }

    /// <summary>Records the video and returns its file. Everything that happens is said meanwhile.</summary>
    public static string Record(VideoRequest request, StopSignal stop, Action<EngineMessage> heard) => Record(Installation.For(request.Root), request, stop, new Reporter(heard));

    internal static string Record(Installation at, VideoRequest r, StopSignal stop, Reporter report)
    {
        using TestMark? mark = TestMark.Take(5); if (mark == null) throw new InvalidOperationException("A test still runs or is being ended");
        if (Repair(at) is string earlier) { if (File.Exists(at.RecordingState)) throw new InvalidOperationException(earlier); report.Say(earlier); }
        List<string> problems = Problems(at, r).ToList(); if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
        var game = new VideoSettings(at); var recording = new RecordingSettings(at); var own = new RecordingSettings(at, true); bool filmStays = false, first = true; string temp = Path.Combine(Path.GetTempPath(), "cs2bench_video_" + Guid.NewGuid().ToString("N")), work = "";
        void PutBack()
        {
            // it is done twice: when CS2 has closed, and at the end. Only what did not work until then is a problem
            void Step(string what, Action step) { if (!first) report.Safely(what, step); else try { step(); } catch (Exception) { } }
            Step($"putting back your CS2 video settings (copy: {at.VideoBackup})", () => { game.Restore(); });
            Step($"putting back the settings of CS Demo Manager's CS2 (copy: {at.RecordingBackup})", recording.Restore);
            Step($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore); first = false;
        }
        Directory.CreateDirectory(r.Folder); Directory.CreateDirectory(temp); const uint Stays = 0x80000000, Awake = 1;
        try
        {
            Native.SetThreadExecutionState(Stays | Awake); // nobody touches the PC meanwhile, and putting a long video together takes longer than Windows waits before it sleeps
            report.Say("Adding the demo to CS Demo Manager ..."); new DemoManager(at).AddDemo(r.DemoFile, stop); CheckQueue(at, temp, stop);
            Json.Map? manager = ManagerSettings(at); string settings = SettingsFolder(at, r, manager);
            game.Keep(); recording.Keep(settings); r = r with { OwnSettings = UseOwnSettings(at, r, settings, report), FileSettings = VideoRequest.FileSettingsOf(manager) };
            work = WorkFolder(r); var state = new Json.Map { ["Work"] = work, ["Folder"] = r.Folder, ["Name"] = r.Name, ["Parts"] = r.Parts.Count, ["Pictures"] = r.Recorder == VideoRecorder.Game }; SafeFile.WriteNew(at.RecordingState, Encoding.UTF8.GetBytes(state.ToText()));
            Directory.CreateDirectory(work); string config = Path.Combine(temp, "video.json"); File.WriteAllText(config, r.ToConfig(work), new UTF8Encoding(false));
            Run(at, r, config, temp, work, state, stop, report, () => own.KeepOwn(report), PutBack);
            string made = Film(work, r.Name) ?? throw new VideoFailedException($"CS Demo Manager said that it made the video, but there is no file. {OtherWay(r)}"), film;
            try { film = Take(made, r.Folder, r.Name, at.Times.FilmHeld); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { filmStays = true; throw new IOException($"The video is finished, but it could not be moved to {r.Folder}: {e.Message.TrimEnd('.')}. It is still here: {made}"); }
            report.Say($"Saved as {film}"); return film;
        }
        finally
        {
            Native.SetThreadExecutionState(Stays); first = false; PutBack(); // if it was not done when CS2 closed
            if (work.Length > 0 && !filmStays) report.Safely($"deleting the unfinished files in {work}", () => { if (!Directory.Exists(Path.GetPathRoot(work))) throw new DirectoryNotFoundException("this drive is not there any more"); Delete(work, 10); SafeFile.Delete(at.RecordingState); });
            try { Delete(temp, 1); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only temporary files stay
        }
    }

    static void Delete(string folder, int seconds)
    {
        for (int i = 0; ; i++)
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 5 * seconds) { Thread.Sleep(200); } // the last program that wrote there is just ending
    }

    // ---------- the settings ----------

    static Json.Map? ManagerSettings(Installation at)
    {
        try { return File.Exists(at.DemoManagerSettings) ? Json.Parse(File.ReadAllText(at.DemoManagerSettings)) as Json.Map : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return null; } // then its standard values are used
    }

    /// <summary>Who records with HLAE can choose another folder for the settings of CS2 in CS Demo Manager.</summary>
    static string SettingsFolder(Installation at, VideoRequest r, Json.Map? manager) =>
        r.Recorder == VideoRecorder.Hlae && manager?.Child("video")?.Child("hlae") is Json.Map h && h.Flag("configFolderEnabled") == true && h.Text("configFolderPath") is { Length: > 0 } own ? Path.Combine(own, "cfg") : at.RecordingFolder;

    /// <summary>
    /// CS Demo Manager gives CS2 a settings folder of its own, so CS2 would show a standard crosshair and choose the graphics itself. This puts the graphics settings
    /// of the user there, and returns the rest as console commands.
    /// </summary>
    /// <param name="folder">Where CS2 looks for its settings during the recording.</param>
    static List<string> UseOwnSettings(Installation at, VideoRequest r, string folder, Reporter report)
    {
        if (at.VideoSettings() is not string video) { report.Say("Your own CS2 settings were not found, so CS2 uses its standard ones"); return new(); }
        SafeFile.WriteNew(Path.Combine(folder, "cs2_video.txt"), Encoding.UTF8.GetBytes(GameSettings.ForWindow(File.ReadAllText(video), r.Width, r.Height)));
        List<string> own = OwnCommands(video);
        report.Say(own.Count > 0 ? $"Using your graphics settings and {own.Count} of your settings for crosshair, viewmodel, HUD and sound" : "Using your graphics settings. The ones for crosshair, viewmodel and HUD were not found"); return own;
    }

    /// <param name="video">The file with the graphics settings of the user. The others are beside it.</param>
    static List<string> OwnCommands(string video) => GameSettings.Commands(new[] { "cs2_machine_convars.vcfg", "cs2_user_convars_0_slot0.vcfg" }.Select(n => Path.Combine(Path.GetDirectoryName(video)!, n)).Where(File.Exists).Select(File.ReadAllText));

    /// <summary>What a video shows of the settings of the user, for the page.</summary>
    public static string OwnSettingsNote(string root) => OwnSettingsNote(Installation.For(root));

    internal static string OwnSettingsNote(Installation at)
    {
        bool graphics = false, rest = false; try { if (at.VideoSettings() is string video) { graphics = true; rest = OwnCommands(video).Count > 0; } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // then they cannot be used either
        return (graphics && rest ? "Your graphics, crosshair, viewmodel and HUD are always used." : graphics ? "Your graphics settings are always used. Your crosshair, viewmodel and HUD were not found, so CS2 shows its standard ones." : "Your own CS2 settings were not found, so CS2 uses its standard ones.") + " A cfg file and commands can change them for this video.";
    }

    // ---------- the files ----------

    /// <summary>
    /// A folder that only this recording uses, so that no other film can be taken for the new one. The tools have trouble with some signs in a path. Then it is
    /// not beside the video, but in a folder of Windows whose path is always plain.
    /// </summary>
    static string WorkFolder(VideoRequest r)
    {
        string folder = Path.Combine(NearFolder(r), $"{r.Name} (recording)"); return Directory.Exists(folder) ? $"{folder} {Guid.NewGuid().ToString("N").Substring(0, 6)}" : folder;
    }

    static string NearFolder(VideoRequest r) => r.Folder.All(c => c is >= ' ' and < (char)127 and not '\'' and not '%') ? r.Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CS2 Benchmark");

    /// <summary>The finished film, or null. CS Demo Manager puts it into a folder with a random name, and a single part gets a name of its own.</summary>
    static string? Film(string work, string name) => Directory.GetFiles(work, "*", SearchOption.AllDirectories).Where(f => Films.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase) && !Path.GetFileName(Path.GetDirectoryName(f)!).EndsWith("-sequence", StringComparison.OrdinalIgnoreCase)) // these hold the raw pictures of a part
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f) == name).ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    /// <summary>Moves the finished film to its place, under a name that is free.</summary>
    static string Take(string film, string folder, string name, double seconds)
    {
        string end = Path.GetExtension(film).ToLowerInvariant(), to = Path.Combine(folder, name + end); for (int i = 2; File.Exists(to); i++) to = Path.Combine(folder, $"{name} ({i}){end}");
        for (var held = Stopwatch.StartNew(); ;)
            try { Directory.CreateDirectory(folder); File.Move(film, to); return to; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && held.Elapsed.TotalSeconds < seconds) { Thread.Sleep(200); }
    }

    /// <summary>Says so when the recording of a window that is gone still goes on, or null.</summary>
    internal static string? StillRuns(Installation at)
    {
        if (!File.Exists(at.RecordingState)) return null; Json.Map? m = null; try { m = Json.Parse(File.ReadAllText(at.RecordingState)) as Json.Map; } catch (FormatException) { }
        return m != null && (Programs.IsRunning("cs2") || IsRunning(m)) ? "An earlier recording is not over yet. Wait until CS2 is closed and the video is made, then open this window again" : null;
    }

    /// <summary>
    /// For the start of the window: a recording can end with the PC, or its video could not be moved. A finished film is kept and the rest deleted. Returns a message,
    /// or null when there was nothing to do.
    /// </summary>
    internal static string? Repair(Installation at)
    {
        if (!File.Exists(at.RecordingState)) return null; Json.Map? m = null; try { m = Json.Parse(File.ReadAllText(at.RecordingState)) as Json.Map; } catch (FormatException) { }
        if (m?.Text("Work") is not { Length: > 0 } work || m.Text("Folder") is not { Length: > 0 } folder || m.Text("Name") is not { Length: > 0 } name) { SafeFile.Delete(at.RecordingState); return "An earlier recording was interrupted. What is left of it could not be found"; }
        DateTime last = File.GetLastWriteTimeUtc(at.RecordingState).AddMinutes(1); // it was touched each second as long as the recording ran
        if (StillRuns(at) is string busy) return busy;
        var said = new List<string>(); if (!Directory.Exists(work) && !Directory.Exists(Path.GetPathRoot(work))) said.Add($"Its files are in {work}, and this drive is not there now");
        if (Directory.Exists(work))
        {
            string? film = Film(work, name); if (film != null && m.Number("Parts") > 1 && Path.GetFileNameWithoutExtension(film) != name) film = null; // the parts are not joined yet
            if (film != null && m.Number("Parts") > 1 && Directory.GetFiles(Path.GetDirectoryName(film)!, "sequence-*").Length > 0) film = null; // they are only deleted when the film is complete
            if (film == null) said.Add(Directory.Exists(folder) && Directory.GetFiles(folder, name + ".*").FirstOrDefault(f => Films.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) is string ready ? $"Its video was already finished: {ready}" : "Its unfinished files were deleted");
            else
            {
                string now, why = ""; try { now = Take(film, folder, name, at.Times.FilmHeld); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { now = Take(film, UsualFolder, name, 1); why = $", because it could not be moved to {folder}"; } // a drive that was taken out must not keep the next video from being made
                said.Add($"Its video is now here: {now}{why}. Look whether it is complete");
            }
            Delete(work, 2);
        }
        // these folders were empty when the recording began. What is newer than the recording was made by the user
        if (m.Flag("Pictures") == true) foreach (string raw in Filled(at))
        {
            foreach (string made in Directory.GetFileSystemEntries(raw).Where(e => File.GetCreationTimeUtc(e) <= last)) if (Directory.Exists(made)) Delete(made, 2); else SafeFile.Delete(made);
            bool more = Directory.EnumerateFileSystemEntries(raw).Any(); if (!more) Delete(raw, 2); said.Add(more ? $"There are newer files in {raw}, so nothing of them was deleted" : $"The single pictures in {raw} were deleted");
        }
        if (!new DemoManager(at).RemovePlugin()) said.Add(PluginStays);
        SafeFile.Delete(at.RecordingState); return said.Count == 0 ? null : $"An earlier recording was interrupted. {string.Join(". ", said)}";
    }

    const string PluginStays = "The plugin of CS Demo Manager is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it";

    /// <summary>The command of an interrupted recording can go on without this window.</summary>
    static bool IsRunning(Json.Map state)
    {
        if (state.Number("Process") is not double id || state.Text("Started") is not { Length: > 0 } started) return false;
        try { using Process p = Process.GetProcessById((int)id); return !p.HasExited && Started(p) == started; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; } // it is over
    }
    static string Started(Process p) => p.StartTime.ToUniversalTime().Ticks.ToString(Numbers.Invariant); // another program can get the same number later

    // ---------- the program ----------

    /// <summary>CS Demo Manager records one video after another. One that is still in its queue would come first, with everything that belongs to it.</summary>
    static void CheckQueue(Installation at, string temp, StopSignal stop)
    {
        string output = Path.Combine(temp, "queue.txt"); using Process p = Programs.StartHidden(at.DemoManager, "video list --json", output, Path.Combine(temp, "queue-errors.txt"));
        for (var t = Stopwatch.StartNew(); !p.WaitForExit(200);) if (stop.IsStopped || t.Elapsed.TotalSeconds > 60) { Programs.KillChildren(p); Programs.Kill(p); stop.Check(); return; }
        int waiting; try { waiting = (Json.Parse(DemoManager.ReadText(output)) as Json.Map)?.Items("videos").Count ?? 0; } catch (FormatException) { return; } // an older version does not know this
        if (waiting > 0) throw new InvalidOperationException($"CS Demo Manager has {(waiting == 1 ? "another video" : $"{waiting} other videos")} in its queue and would record {(waiting == 1 ? "it" : "them")} first. Remove {(waiting == 1 ? "it" : "them")} there, or wait until {(waiting == 1 ? "it is" : "they are")} done");
    }

    /// <param name="gameStarted">CS2 is there, and has written nothing yet.</param>
    /// <param name="gameClosed">CS2 has done its part and is closed.</param>
    static void Run(Installation at, VideoRequest r, string config, string temp, string work, Json.Map state, StopSignal stop, Reporter report, Action gameStarted, Action gameClosed)
    {
        string output = Path.Combine(temp, "out.txt"), errors = Path.Combine(temp, "err.txt"); var lines = new Lines(output, errors); bool ended = false, failed = false, started = false, closed = false; string[] raw = RawFolders(at);
        void Tell(string line)
        {
            if (!closed && Regex.IsMatch(line, "^(Moving files|Converting|Concatenating)", RegexOptions.IgnoreCase) && !Programs.IsRunning("cs2")) { closed = true; gameClosed(); }
            if (line.IndexOf("Video generated in", StringComparison.OrdinalIgnoreCase) < 0) report.Say(line); // it names the folder that only this recording uses, and the video does not stay there
        }
        using Process p = Programs.StartHidden(at.DemoManager, $"video --config-file \"{config}\"", output, errors); var quiet = Stopwatch.StartNew(); var look = Stopwatch.StartNew(); long before = -1;
        try
        {
            try { state["Process"] = p.Id; state["Started"] = Started(p); SafeFile.Write(at.RecordingState, Encoding.UTF8.GetBytes(state.ToText())); } catch (InvalidOperationException) { } // it was over at once
            while (!p.WaitForExit(0))
            {
                stop.Wait(400); if (!started && Programs.IsRunning("cs2")) { started = true; gameStarted(); } foreach (string line in lines.New()) { Tell(line); quiet.Restart(); }
                if (look.Elapsed.TotalSeconds < 1) continue; bool slept = look.Elapsed.TotalSeconds > 30; look.Restart(); if (slept) quiet.Restart(); /* the time that the PC was asleep does not count */ Touch(at.RecordingState); long now = Written(work, raw); if (now != before) { before = now; quiet.Restart(); }
                bool loads = lines.Last.StartsWith("Installing", StringComparison.OrdinalIgnoreCase); /* nothing is said during a download */ if (loads && quiet.Elapsed.TotalSeconds > 6 * at.Times.VideoStuck) throw new InvalidOperationException($"CS Demo Manager could not download a tool within {Numbers.Show(6 * at.Times.VideoStuck / 60, "0.#")} minutes. Look whether the internet works, or install the tool in the settings of CS Demo Manager");
                if (!loads && quiet.Elapsed.TotalSeconds > at.Times.VideoStuck) throw new VideoFailedException($"Nothing happened for {Numbers.Show(at.Times.VideoStuck / 60, "0.#")} minutes, so CS2 was closed. {(r.Recorder == VideoRecorder.Game ? "After an update of CS2, CS Demo Manager often needs one too. " : "")}{OtherWay(r)}");
            }
            ended = true; foreach (string line in lines.New()) Tell(line);
            if ((lines.Failure ?? (p.ExitCode != 0 ? lines.Last : null)) is string why)
            {
                failed = true; if (why.StartsWith("Raw files not found", StringComparison.OrdinalIgnoreCase)) throw !Directory.Exists(work) ? new DirectoryNotFoundException($"The folder of the recording is not there any more: {work}") : new VideoFailedException($"CS2 closed before everything was recorded. If you did not close it yourself, this can help: {OtherWay(r)}");
                string said = $"CS Demo Manager says: {(why.Length > 0 ? why.TrimEnd('.') : "it did not say why")}";
                throw why.IndexOf("Steam", StringComparison.OrdinalIgnoreCase) >= 0 ? new InvalidOperationException(said) : new VideoFailedException($"{said}. {OtherWay(r)}"); // without Steam, no recorder works
            }
        }
        finally
        {
            if (!ended || failed && !closed) report.Safely("stopping the recording", () => Abort(p, closed)); // after an error of HLAE, CS Demo Manager leaves CS2 open
            report.Safely("removing the plugin of CS Demo Manager from CS2", () => { var manager = new DemoManager(at); for (int i = 0; i < 15 && !ended && manager.PluginIsInstalled(); i++) Thread.Sleep(1000); if (!manager.RemovePlugin(at.Times.PluginHeld)) throw new InvalidOperationException(PluginStays); });
            // CS Demo Manager deletes these itself, a few seconds after a stop. They can be huge, so nobody should have to find them by chance
            if (r.Recorder == VideoRecorder.Game) { for (int i = 0; i < 75 && !ended && Filled(at).Count > 0; i++) Thread.Sleep(200); foreach (string left in Filled(at)) report.Problem($"The single pictures of the video are still in {left}. You can delete this folder"); }
        }
    }

    static string OtherWay(VideoRequest r) => r.Recorder == VideoRecorder.Hlae ? "After an update of CS2, HLAE often needs one too. CS Demo Manager updates it on the video page of a match. You can also try to record with CS2 itself" : "You can also try to record with HLAE";

    /// <summary>A number that changes as long as something is written.</summary>
    static long Written(string work, string[] raw)
    {
        long sum = 0;
        try
        {
            // Windows only tells the size of a file that is still open when it is opened too
            foreach (string f in Directory.GetFiles(work, "*", SearchOption.AllDirectories)) try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); sum += s.Length + 1; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { sum++; }
            foreach (string folder in raw.Where(Directory.Exists)) foreach (string f in Directory.GetDirectories(folder).Append(folder)) sum ^= Directory.GetLastWriteTimeUtc(f).Ticks; // there are thousands of pictures, and each new one changes the time of its folder
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it was deleted in this moment, so something happens
        return sum;
    }

    /// <summary>No CS2 ran before, so this one is ours.</summary>
    /// <param name="closed">CS2 is closed already, and only the file is still made.</param>
    static void Abort(Process p, bool closed)
    {
        for (int i = 0; i < 20 && !closed && (!p.HasExited || Programs.IsRunning("cs2")); i++) { Programs.KillAll("cs2"); if (p.WaitForExit(500)) Thread.Sleep(200); }
        if (!p.HasExited) { Programs.KillChildren(p); Programs.Kill(p); p.WaitForExit(5000); }
    }

    static void Touch(string file) { try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // the next time then

    /// <summary>The new lines of two files that another program writes.</summary>
    sealed class Lines
    {
        readonly string[] files; readonly long[] read;
        public Lines(params string[] files) { this.files = files; read = new long[files.Length]; }
        const string Failed = "Error while generating the video"; bool failed;
        /// <summary>What was said last.</summary>
        public string Last { get; private set; } = "";
        /// <summary>Why there is no video. CS Demo Manager says that there was an error, then what it was, and then everything that FFmpeg said.</summary>
        public string? Failure { get; private set; }

        public List<string> New()
        {
            var all = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                if (!File.Exists(files[i])) continue;
                using var s = new FileStream(files[i], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (s.Length <= read[i]) continue;
                s.Position = read[i]; var bytes = new byte[s.Length - read[i]]; int n = s.Read(bytes, 0, bytes.Length); int cut = Array.LastIndexOf(bytes, (byte)'\n', n - 1) + 1; if (cut == 0) continue; // half a line can end in the middle of a sign
                read[i] += cut; all.AddRange(Encoding.UTF8.GetString(bytes, 0, cut).Split('\n', '\r').Select(l => Regex.Replace(l, @"\x1B\[[0-9;]*[A-Za-z]", "").Trim()).Where(l => l.Length > 0));
            }
            foreach (string line in all) { if (failed && Failure == "") Failure = line; if (line.IndexOf(Failed, StringComparison.OrdinalIgnoreCase) >= 0) { failed = true; Failure ??= ""; } }
            if (all.Count > 0) Last = all[^1]; return all;
        }
    }
}
