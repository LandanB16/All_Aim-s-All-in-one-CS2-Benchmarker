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

    // ---------- the cfg file ----------

    static string ConfigFolder(Installation at) => Path.Combine(at.DemoCsgo, "cfg");
    /// <summary>Where CS2 has its cfg files. Null when CS2 was not found.</summary>
    public static string? ConfigFolder(string root) { string folder = ConfigFolder(Installation.For(root)); return Directory.Exists(folder) ? folder : null; }
    /// <summary>autoexec.cfg when the user has one, or nothing.</summary>
    public static string UsualConfig(string root) => File.Exists(Path.Combine(ConfigFolder(Installation.For(root)), "autoexec.cfg")) ? "autoexec.cfg" : "";

    /// <summary>A file in the cfg folder of CS2 is called by its name there, as in the console. Any other keeps its whole path.</summary>
    public static string ConfigName(string root, string path) => ConfigName(Installation.For(root), path);
    internal static string ConfigName(Installation at, string path) { string folder = ConfigFolder(at) + Path.DirectorySeparatorChar; return path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? path.Substring(folder.Length) : path; }

    static string ConfigPath(Installation at, string name) => Path.IsPathRooted(name) ? name : Path.Combine(ConfigFolder(at), name);

    /// <summary>The commands of a file that the console of CS2 cannot run: it only finds those in its own folder, with plain names. Null for these.</summary>
    static IReadOnlyList<string>? ConfigLines(Installation at, string name)
    {
        string path = ConfigPath(at, name); if (name.Length == 0 || Regex.IsMatch(ConfigName(at, path), @"^[\w\-./\\]+\.cfg\z", RegexOptions.IgnoreCase | RegexOptions.ECMAScript)) return null;
        return VideoRequest.CommandsIn(File.ReadAllText(path)).ToList();
    }

    /// <summary>Everything that can be set for a recording, beginning with the settings of CS Demo Manager.</summary>
    /// <param name="saved">What the user has changed here.</param>
    public static VideoOptions Options(string root, Json.Map? saved) => VideoOptions.From(saved, ManagerSettings(Installation.For(root)));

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
        if (VideoRequest.SizeProblem(r.Width, r.Height) is string size) yield return size;
        else if (Space(at, r) is string space) yield return space;
        if (r.Fps is < 1 or > 1000) yield return "The video must have 1 to 1000 frames per second";
        if (NotThere(at, "", r.ConfigFile) is string config) yield return config;
        if (r.Options.Problem is string unfit) yield return unfit;
        foreach (string key in new[] { VideoOptions.HlaeFile, VideoOptions.FfmpegFile, VideoOptions.HlaeFolder }) if (r.Options.IsChanged(key) && r.Options.Counts(key, r.Recorder) && NotThere(at, key, r.Options[key]) is string missing) yield return missing;
        if (r.Options.ManagerSettings() != null && !File.Exists(at.DemoManagerSettings)) yield return "CS Demo Manager has no settings yet. Open it once";
        if (File.Exists(at.DemoManagerBackup)) yield return $"The settings of CS Demo Manager from before an earlier test or recording still have to be put back. Close this window and open it again. The copy is in {at.DemoManagerBackup}";
        if (Programs.IsRunning("cs2")) yield return "Close CS2 first";
        if (Directory.Exists(at.VideoBackup)) yield return VideoSettings.Pending(at);
        foreach (bool own in new[] { false, true }) if (new RecordingSettings(at, own) is { IsPending: true } earlier) yield return earlier.Pending;
        // CS Demo Manager empties both folders when CS2 itself records, and the one of its plugin after every recording, whatever is in them
        List<string> raw = Filled(at).Where(f => r.Recorder == VideoRecorder.Game || f == RawFolders(at)[0]).ToList(); if (raw.Count > 0) yield return $"There are files in {string.Join(" and ", raw)}. CS Demo Manager deletes everything there. Move them to another place{(raw.Contains(RawFolders(at)[0]) ? "" : ", or record with HLAE")}";
    }

    /// <summary>What is said about a chosen file or folder that does not exist, or null.</summary>
    /// <param name="key">An option, or nothing for the cfg file.</param>
    static string? NotThere(Installation at, string key, string path)
    {
        if (path.Length == 0) return null; bool good = path.IndexOfAny(Path.GetInvalidPathChars()) < 0;
        return key switch
        {
            "" => good && File.Exists(ConfigPath(at, path)) ? null : path.IndexOf(':') >= 0 ? $"The cfg file was not found: {path}" : $"{path} is not in the cfg folder of CS2",
            VideoOptions.HlaeFolder => good && Directory.Exists(path) ? null : $"The settings folder for HLAE was not found: {path}", _ => good && File.Exists(path) ? null : $"{VideoOptions.Of(key).Name} was not found: {path}"
        };
    }

    /// <summary>The same while the user is writing. A folder in the network can take seconds to answer, so it is only looked for before the recording.</summary>
    public static string? Missing(string root, string key, string path)
    {
        try { if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.IndexOf(':') == 1 && new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Network) return null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return NotThere(Installation.For(root), key, path);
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
        if (r.Recorder == VideoRecorder.Game && Of(at.DemoCsgo, 1.05 * r.RawBytes(Rate), "CS2 writes every picture as a file for a while. That needs") is string raw) return raw + $". Record with HLAE, {(r.Pieces().Count > 1 && r.Options.Number(VideoOptions.RoundsPerPiece) <= 1 ? "" : "let CS2 restart after fewer rounds, ")}or choose a shorter part or a smaller video";
        // the film of each part is there a second time when it gets its sound, and once more when the parts are joined
        double needed = r.VideoBytes(Rate) * (r.Parts.Count > 1 || r.Pieces().Count > 1 ? 3 : 2); return Of(NearFolder(r), needed, "The recording needs about") ?? Of(r.Folder, r.VideoBytes(Rate), "The video needs about");
    }

    /// <summary>Records the video and returns its file. Everything that happens is said meanwhile.</summary>
    public static string Record(VideoRequest request, StopSignal stop, Action<EngineMessage> heard) => Record(Installation.For(request.Root), request, stop, new Reporter(heard));

    internal static string Record(Installation at, VideoRequest r, StopSignal stop, Reporter report)
    {
        using TestMark? mark = TestMark.Take(5); if (mark == null) throw new InvalidOperationException("A test still runs or is being ended");
        if (Repair(at) is string earlier) { if (File.Exists(at.RecordingState)) throw new InvalidOperationException(earlier); report.Say(earlier); }
        List<string> problems = Problems(at, r).ToList(); if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
        var game = new VideoSettings(at); var recording = new RecordingSettings(at); var own = new RecordingSettings(at, true); bool filmStays = false, first = true; string temp = Path.Combine(Path.GetTempPath(), "cs2bench_video_" + Guid.NewGuid().ToString("N")), work = "", place = "";
        IReadOnlyList<IReadOnlyList<(int From, int To)>> pieces = r.Pieces(); var tool = new DemoManager(at); bool told = false; string Done(string end) => Path.Combine(work, Result, end);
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
            report.Say("Adding the demo to CS Demo Manager ..."); tool.AddDemo(r.DemoFile, stop); CheckQueue(at, temp, stop);
            Json.Map? manager = ManagerSettings(at); VideoOptions options = r.Options.With(manager); if (options.ManagerSettings() is Json.Map changed) { told = true; tool.UseSettings(changed.ToText()); manager = changed; }
            string settings = SettingsFolder(at, r, manager); r = r with { ConfigLines = ConfigLines(at, r.ConfigFile) }; // before anything is changed
            game.Keep(); recording.Keep(settings); r = r with { OwnSettings = UseOwnSettings(at, r, settings, report), Options = options, FileSettings = options.FileSettings(r.Fps, r.Width, r.Height) }; if (r.FinalSize is var (wide, high) && (wide, high) != (r.Width, r.Height)) report.Say($"The video is made 16:9: {r.Width}x{r.Height} becomes {wide}x{high}");
            work = WorkFolder(r); var state = new Json.Map { ["Work"] = work, ["Folder"] = r.Folder, ["Name"] = r.Name, ["Called"] = NameOf(r), ["Parts"] = r.Parts.Count, ["Pieces"] = pieces.Count, ["Pictures"] = r.Recorder == VideoRecorder.Game }; SafeFile.WriteNew(at.RecordingState, Encoding.UTF8.GetBytes(state.ToText()));
            Directory.CreateDirectory(Done("")); var films = new List<string>(); int number = 1;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces.Count > 1) report.Say($"Piece {i + 1} of {pieces.Count}"); if (i > 0) { stop.Wait((int)(1000 * at.Times.BetweenRuns)); UseOwnSettings(at, r, settings, new Reporter(_ => { })); } // CS2 has saved other ones when it closed
                string here = Path.Combine(temp, $"{i}"), config = Path.Combine(here, "video.json"); place = pieces.Count == 1 ? work : Path.Combine(work, $"piece {i + 1}"); Directory.CreateDirectory(here); Directory.CreateDirectory(place);
                File.WriteAllText(config, r.ToConfig(place, pieces[i], number), new UTF8Encoding(false)); number += pieces[i].Count;
                Run(at, r, config, here, place, state, stop, report, () => own.KeepOwn(report), i == pieces.Count - 1 ? PutBack : () => { });
                Collect(r, place, Done(""), pieces.Count == 1 ? r.Name : $"{r.Name} {i + 1:00}", films); if (pieces.Count > 1) report.Safely($"deleting {place}", () => Delete(place, 10));
            }
            place = ""; if (films.Count > 1) report.Safely("joining the pieces, so they stay single videos", () => Join(at, options, films, Done(r.Name + Path.GetExtension(films[0])), temp, stop, report));
            stop.Check(); state["Done"] = true; SafeFile.Write(at.RecordingState, Encoding.UTF8.GetBytes(state.ToText())); string made = Whole(Done("")), film; // from here on it is never deleted
            try { film = Take(made, r.Folder, NameOf(r), at.Times.FilmHeld); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { filmStays = true; throw new IOException($"The video is finished, but it could not be moved to {r.Folder}: {e.Message.TrimEnd('.')}. It is still here: {made}"); }
            report.Say($"Saved as {film}"); return film;
        }
        catch (Exception e) when (!filmStays && e is not StoppedException)
        {
            if (Rescue(at, r, work, place) is not { Length: > 0 } saved) throw; string all = $"{e.Message.TrimEnd('.')}. {saved}"; if (e is VideoFailedException) throw new VideoFailedException(all); throw new InvalidOperationException(all, e);
        }
        finally
        {
            Native.SetThreadExecutionState(Stays); first = false; PutBack(); // if it was not done when CS2 closed
            if (told) report.Safely($"putting back the CS Demo Manager settings (copy: {at.DemoManagerBackup})", tool.RestoreSettings);
            if (work.Length > 0 && !filmStays) report.Safely($"deleting the unfinished files in {work}", () => { if (!Directory.Exists(Path.GetPathRoot(work))) throw new DirectoryNotFoundException("this drive is not there any more"); Delete(work, 10); SafeFile.Delete(at.RecordingState); });
            try { Delete(temp, 1); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only temporary files stay
        }
    }

    const string Result = "result";
    /// <summary>What the finished file is called. The tools never see the name that the user wants, because some of them have trouble with signs that Windows allows.</summary>
    static string NameOf(VideoRequest r) => r.Called.Length > 0 ? r.Called : r.Name;

    /// <summary>Moves what CS Demo Manager has made in one start of CS2 to the rest of the result.</summary>
    /// <param name="name">For the video of everything that was recorded in this start.</param>
    /// <param name="films">Gets this video, when there is one.</param>
    static void Collect(VideoRequest r, string place, string result, string name, List<string> films)
    {
        string output = r.Options[VideoOptions.Output]; VideoFailedException Nothing(string what) => new($"CS Demo Manager said that it made the video, but there is no {what}. {OtherWay(r)}");
        if (output != "images")
        {
            string film = Film(place, r.Name) ?? throw Nothing("file");
            if (r.Options.On(VideoOptions.Join) || r.Parts.Count == 1) { string to = Path.Combine(result, name + Path.GetExtension(film).ToLowerInvariant()); File.Move(film, to); films.Add(to); }
            else foreach (string f in Directory.GetFiles(Path.GetDirectoryName(film)!).Where(IsFilm)) File.Move(f, Path.Combine(result, Path.GetFileName(f)));
        }
        if (output == "video") return; List<string> pictures = Directory.GetDirectories(place, "*-sequence", SearchOption.AllDirectories).ToList(); if (pictures.Count == 0) throw Nothing("picture");
        foreach (string f in pictures) Directory.Move(f, Path.Combine(result, Path.GetFileName(f)));
    }

    /// <summary>Only a single video is delivered as a file.</summary>
    static string Whole(string result) { string[] all = Directory.GetFileSystemEntries(result); return all.Length == 1 && File.Exists(all[0]) ? all[0] : result.TrimEnd('\\', '/'); }

    /// <summary>Joins the videos of all pieces without packing them again, and deletes them. This is how CS Demo Manager joins the parts too.</summary>
    static void Join(Installation at, VideoOptions options, List<string> films, string to, string temp, StopSignal stop, Reporter report)
    {
        report.Say("Concatenating the pieces ..."); string ffmpeg = options[VideoOptions.FfmpegFile] is { Length: > 0 } own ? own : Path.Combine(Path.GetDirectoryName(at.DemoManagerSettings)!, "ffmpeg", "bin", "ffmpeg.exe"); if (!File.Exists(ffmpeg)) throw new FileNotFoundException($"FFmpeg was not found: {ffmpeg}");
        string list = Path.Combine(temp, "pieces.txt"), errors = Path.Combine(temp, "join-errors.txt"); File.WriteAllText(list, string.Join("\n", films.Select(f => $"file '{f.Replace("'", @"'\''")}'")), new UTF8Encoding(false));
        using Process p = Programs.StartHidden(ffmpeg, $"-nostdin -y -v error -f concat -safe 0 -i \"{list}\" -c copy \"{to}\"", Path.Combine(temp, "join.txt"), errors);
        try { while (!p.WaitForExit(0)) { stop.Wait(300); Touch(at.RecordingState); } } finally { if (!p.HasExited) { Programs.Kill(p); p.WaitForExit(5000); } }
        if (p.ExitCode != 0 || !File.Exists(to)) { if (File.Exists(to)) File.Delete(to); throw new InvalidOperationException($"FFmpeg says: {DemoManager.ReadText(errors).Trim()}"); }
        foreach (string f in films) File.Delete(f);
    }

    /// <summary>After an error, the finished pieces of a long recording are kept, and the raw files when the user wants them. Says where they are.</summary>
    static string Rescue(Installation at, VideoRequest r, string work, string place)
    {
        var said = new List<string>();
        try
        {
            string result = Path.Combine(work, Result); if (work.Length > 0 && Directory.Exists(result) && Directory.EnumerateFileSystemEntries(result).Any()) said.Add($"What was finished before it is here: {Take(Whole(result), r.Folder, $"{NameOf(r)} (not complete)", at.Times.FilmHeld)}");
            if (place.Length > 0 && r.Options.On(VideoOptions.KeepRaw)) foreach (string raw in Directory.Exists(place) ? Directory.GetDirectories(place, "*-sequence", SearchOption.AllDirectories).Take(1) : Array.Empty<string>()) said.Add($"The raw files are here: {Take(Path.GetDirectoryName(raw)!, r.Folder, $"{NameOf(r)} (raw files)", at.Times.FilmHeld)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the error itself counts more
        return string.Join(". ", said);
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

    static bool IsFilm(string file) => Films.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>The finished film, or null. CS Demo Manager puts it into a folder with a random name, and a single part gets a name of its own.</summary>
    static string? Film(string work, string name) => Directory.GetFiles(work, "*", SearchOption.AllDirectories).Where(f => IsFilm(f) && !Path.GetFileName(Path.GetDirectoryName(f)!).EndsWith("-sequence", StringComparison.OrdinalIgnoreCase)) // these hold the raw pictures of a part
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f) == name).ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    /// <summary>Moves the finished film, or a folder with several, to its place, under a name that is free.</summary>
    static string Take(string film, string folder, string name, double seconds)
    {
        bool several = Directory.Exists(film); string end = several ? "" : Path.GetExtension(film).ToLowerInvariant(), to = Path.Combine(folder, name + end); for (int i = 2; File.Exists(to) || Directory.Exists(to); i++) to = Path.Combine(folder, $"{name} ({i}){end}");
        for (var held = Stopwatch.StartNew(); ;)
            try { Directory.CreateDirectory(folder); if (several) MoveFolder(film, to); else File.Move(film, to); return to; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && held.Elapsed.TotalSeconds < seconds) { Thread.Sleep(200); }
    }

    /// <summary>Windows can only move a folder on the same drive.</summary>
    static void MoveFolder(string from, string to)
    {
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(from)), Path.GetPathRoot(Path.GetFullPath(to)), StringComparison.OrdinalIgnoreCase)) { Directory.Move(from, to); return; }
        foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string there = Path.Combine(to, f.Substring(from.Length).TrimStart('\\', '/')); Directory.CreateDirectory(Path.GetDirectoryName(there)!); File.Copy(f, there, true); }
        Delete(from, 5);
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
            string result = Path.Combine(work, Result); bool any = Directory.Exists(result) && Directory.EnumerateFileSystemEntries(result).Any(), done = any && m.Flag("Done") == true, some = any && !done && m.Number("Pieces") > 1;
            string called = m.Text("Called") is { Length: > 0 } wanted ? wanted : name; string? film = done || some ? Whole(result) : m.Number("Pieces") > 1 ? null : Film(work, name); if (some) called += " (not complete)"; if (!done && !some && film != null && m.Number("Parts") > 1 && Path.GetFileNameWithoutExtension(film) != name) film = null; // the parts are not joined yet
            if (!done && !some && film != null && m.Number("Parts") > 1 && Directory.GetFiles(Path.GetDirectoryName(film)!, "sequence-*").Length > 0) film = null; // they are only deleted when the film is complete
            if (film == null) said.Add(m.Flag("Done") == true ? $"Its video was already finished. It is in {folder}" : Directory.Exists(folder) && Directory.GetFiles(folder, name + ".*").FirstOrDefault(f => Films.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) is string ready ? $"Its video was already finished: {ready}" : "Its unfinished files were deleted");
            else
            {
                string now, why = ""; try { now = Take(film, folder, called, at.Times.FilmHeld); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { now = Take(film, UsualFolder, called, 1); why = $", because it could not be moved to {folder}"; } // a drive that was taken out must not keep the next video from being made
                said.Add($"Its video is now here: {now}{why}. {(some ? "Only its first rounds were recorded" : "Look whether it is complete")}");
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
