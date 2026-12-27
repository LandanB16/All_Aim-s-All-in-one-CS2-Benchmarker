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

/// <summary>
/// Records a video of a demo with CS Demo Manager, which plays it in CS2 with -insecure. This has nothing to do with the tests: nothing is measured, and no
/// result is written.
/// </summary>
public static class DemoVideo
{
    static readonly string[] Films = { ".mp4", ".mkv", ".avi", ".mov" };

    /// <summary>The cfg files of CS2 that the user can choose, autoexec.cfg first.</summary>
    public static List<string> ConfigFiles(string root) => ConfigFiles(Installation.For(root));

    internal static List<string> ConfigFiles(Installation at)
    {
        try
        {
            string folder = Path.Combine(at.Csgo, "cfg"); if (!Directory.Exists(folder)) return new();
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
        if (DemoManager.PathProblem(r.DemoFile) is string where) yield return where;
        if (r.Parts.Count == 0) yield return "There is nothing to record in this demo with these settings";
        if (r.Width is < 800 or > 7680 || r.Height is < 600 or > 4320) yield return "The video must have at least 800 x 600 and at most 7680 x 4320 pixels";
        else if (r.Width % 2 + r.Height % 2 > 0) yield return "The width and the height of a video must be even numbers";
        else if (Space(at, r) is string space) yield return space;
        if (r.Fps is < 1 or > 1000) yield return "The video must have 1 to 1000 frames per second";
        if (r.ConfigFile.Length > 0 && !File.Exists(Path.Combine(at.Csgo, "cfg", r.ConfigFile))) yield return $"{r.ConfigFile} is not in the cfg folder of CS2 any more";
        if (Programs.IsRunning("cs2")) yield return "Close CS2 first";
        foreach (VideoSettings v in new[] { new VideoSettings(at), VideoSettings.OfDemoManager(at) }) if (v.IsPending) yield return v.Pending;
    }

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
        if (r.Recorder == VideoRecorder.Game && Of(at.Csgo, 1.05 * r.RawBytes(Rate), "CS2 writes every picture as a file for a while. That needs") is string raw) return raw + ". Record with HLAE, or choose a shorter part or a smaller video";
        return Of(r.Folder, r.VideoBytes(Rate), "The video needs about");
    }

    /// <summary>Records the video and returns its file. Everything that happens is said meanwhile.</summary>
    public static string Record(VideoRequest request, StopSignal stop, Action<EngineMessage> heard) => Record(Installation.For(request.Root), request, stop, new Reporter(heard));

    internal static string Record(Installation at, VideoRequest r, StopSignal stop, Reporter report)
    {
        using TestMark? mark = TestMark.Take(5); if (mark == null) throw new InvalidOperationException("A test still runs or is being ended");
        List<string> problems = Problems(at, r).ToList(); if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
        VideoSettings game = new(at), recording = VideoSettings.OfDemoManager(at); string temp = Path.Combine(Path.GetTempPath(), "cs2bench_video_" + Guid.NewGuid().ToString("N")), work = "";
        Directory.CreateDirectory(r.Folder); Directory.CreateDirectory(temp);
        try
        {
            report.Say("Adding the demo to CS Demo Manager ..."); new DemoManager(at).AddDemo(r.DemoFile, stop);
            game.Keep(); recording.Keep(); r = r with { OwnSettings = UseOwnSettings(at, r, report), FileSettings = VideoRequest.FileSettingsOf(ManagerSettings(at)) };
            Directory.CreateDirectory(work = WorkFolder(r)); string config = Path.Combine(temp, "video.json"); File.WriteAllText(config, r.ToConfig(work), new UTF8Encoding(false));
            Run(at, r, config, temp, work, stop, report); string film = Take(work, r); report.Say($"Saved as {film}"); return film;
        }
        finally
        {
            report.Safely($"putting back your CS2 video settings (copy: {at.VideoBackup})", () => { game.Restore(); });
            report.Safely($"putting back the video settings of CS Demo Manager (copy: {at.RecordingBackup})", () => { recording.Restore(); });
            if (work.Length > 0) report.Safely($"deleting the unfinished files in {work}", () => Delete(work, 10));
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

    /// <summary>
    /// CS Demo Manager gives CS2 a settings folder of its own, so CS2 would show a standard crosshair and choose the graphics itself. This puts the graphics settings
    /// of the user there, and returns the rest as console commands.
    /// </summary>
    static List<string> UseOwnSettings(Installation at, VideoRequest r, Reporter report)
    {
        if (at.VideoSettings() is not string video) { report.Say("Your own CS2 settings were not found, so CS2 uses its standard ones"); return new(); }
        SafeFile.WriteNew(at.RecordingSettings, Encoding.UTF8.GetBytes(GameSettings.ForWindow(File.ReadAllText(video), r.Width, r.Height)));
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
        string near = r.Folder.All(c => c is >= ' ' and < (char)127 and not '\'' and not '%') ? r.Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CS2 Benchmark");
        string folder = Path.Combine(near, $"{r.Name} (recording)"); return Directory.Exists(folder) ? $"{folder} {Guid.NewGuid().ToString("N").Substring(0, 6)}" : folder;
    }

    /// <summary>Moves the finished film to its place. CS Demo Manager puts it into a folder with a random name, and a single part gets a name of its own.</summary>
    static string Take(string work, VideoRequest r)
    {
        string film = Directory.GetFiles(work, "*", SearchOption.AllDirectories).Where(f => Films.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase) && !Path.GetFileName(Path.GetDirectoryName(f)!).EndsWith("-sequence", StringComparison.OrdinalIgnoreCase)) // these hold the raw pictures of a part
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f) == r.Name).ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? throw new InvalidOperationException("CS Demo Manager said that it made the video, but there is no file");
        string end = Path.GetExtension(film).ToLowerInvariant(), to = Path.Combine(r.Folder, r.Name + end); for (int i = 2; File.Exists(to); i++) to = Path.Combine(r.Folder, $"{r.Name} ({i}){end}");
        File.Move(film, to); return to;
    }

    // ---------- the program ----------

    static void Run(Installation at, VideoRequest r, string config, string temp, string work, StopSignal stop, Reporter report)
    {
        string output = Path.Combine(temp, "out.txt"), errors = Path.Combine(temp, "err.txt"); var lines = new Lines(output, errors); bool ended = false; string[] raw = { Path.Combine(at.Csgo, "csdm", "movie"), Path.Combine(at.Csgo, "movie") };
        void Tell(string line) { if (line.IndexOf("Video generated in", StringComparison.OrdinalIgnoreCase) < 0) report.Say(line); } // it names the folder that only this recording uses, and the video does not stay there
        using Process p = Programs.StartHidden(at.DemoManager, $"video --config-file \"{config}\"", output, errors); var quiet = Stopwatch.StartNew(); var look = Stopwatch.StartNew(); long before = -1;
        try
        {
            while (!p.WaitForExit(0))
            {
                stop.Wait(400); foreach (string line in lines.New()) { Tell(line); quiet.Restart(); }
                if (look.Elapsed.TotalSeconds < 1) continue; look.Restart(); long now = Written(work, raw); if (now != before) { before = now; quiet.Restart(); }
                if (quiet.Elapsed.TotalSeconds > at.Times.VideoStuck) throw new TimeoutException($"Nothing happened for {Numbers.Show(at.Times.VideoStuck / 60, "0.#")} minutes, so CS2 was closed. After an update of CS2, CS Demo Manager often needs an update too. {OtherWay(r)}");
            }
            ended = true; foreach (string line in lines.New()) Tell(line);
            if ((lines.Failure ?? (p.ExitCode != 0 ? lines.Last : null)) is string why) throw new InvalidOperationException($"CS Demo Manager could not make the video: {(why.Length > 0 ? why.TrimEnd('.') : "it did not say why")}. {OtherWay(r)}");
        }
        finally
        {
            if (!ended) report.Safely("stopping the recording", () => Abort(at, p));
            // CS Demo Manager deletes these itself. They can be huge, so nobody should have to find them by chance
            if (r.Recorder == VideoRecorder.Game) foreach (string left in raw.Where(f => Directory.Exists(f) && Directory.GetFileSystemEntries(f).Length > 0)) report.Problem($"The single pictures of the video are still in {left}. You can delete this folder");
        }
    }

    static string OtherWay(VideoRequest r) => $"You can also try to record with {(r.Recorder == VideoRecorder.Hlae ? "CS2 itself" : "HLAE")}";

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

    /// <summary>No CS2 ran before, so this one is ours. CS Demo Manager removes its plugin when the game has closed, so it gets the time for that.</summary>
    static void Abort(Installation at, Process p)
    {
        for (int i = 0; i < 20 && !p.HasExited; i++) { Programs.KillAll("cs2"); p.WaitForExit(500); }
        if (!p.HasExited) { Programs.KillChildren(p); Programs.Kill(p); p.WaitForExit(5000); }
        var manager = new DemoManager(at); for (int i = 0; i < 15 && manager.PluginIsInstalled(); i++) Thread.Sleep(1000);
        if (manager.PluginIsInstalled()) throw new InvalidOperationException("the plugin of CS Demo Manager is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it");
    }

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
