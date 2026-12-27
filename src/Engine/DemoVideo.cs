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
        if (r.Parts.Count == 0) yield return "There is nothing to record in this demo with these settings";
        if (r.Width is < 800 or > 7680 || r.Height is < 600 or > 4320) yield return "The video must have at least 800 x 600 and at most 7680 x 4320 pixels";
        if (r.Fps is < 1 or > 1000) yield return "The video must have 1 to 1000 frames per second";
        if (r.ConfigFile.Length > 0 && !File.Exists(Path.Combine(at.Csgo, "cfg", r.ConfigFile))) yield return $"{r.ConfigFile} is not in the cfg folder of CS2 any more";
        if (Programs.IsRunning("cs2")) yield return "Close CS2 first";
        if (Directory.Exists(at.VideoBackup)) yield return VideoSettings.Pending(at);
    }

    /// <summary>Records the video and returns its file. Everything that happens is said meanwhile.</summary>
    public static string Record(VideoRequest request, StopSignal stop, Action<EngineMessage> heard) => Record(Installation.For(request.Root), request, stop, new Reporter(heard));

    internal static string Record(Installation at, VideoRequest r, StopSignal stop, Reporter report)
    {
        using TestMark? mark = TestMark.Take(5); if (mark == null) throw new InvalidOperationException("A test still runs or is being ended");
        List<string> problems = Problems(at, r).ToList(); if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
        Directory.CreateDirectory(r.Folder); var manager = new DemoManager(at); var video = new VideoSettings(at); string temp = Path.Combine(Path.GetTempPath(), "cs2bench_video_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp); bool kept = false;
        try
        {
            report.Say("Adding the demo to CS Demo Manager ..."); manager.AddDemo(r.DemoFile, stop);
            video.Keep(); kept = true; // CS2 starts at the size of the video and may save it
            string config = Path.Combine(temp, "video.json"); File.WriteAllText(config, r.ToConfig(), new UTF8Encoding(false));
            DateTime begun = DateTime.UtcNow.AddSeconds(-2); string said = Run(at, config, temp, stop, report);
            string? film = Directory.GetFiles(r.Folder, "*", SearchOption.AllDirectories).Where(f => Films.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(f) >= begun)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            // the command says how it ended, but not every version of it returns a code for a failure
            return film ?? throw new InvalidOperationException($"CS Demo Manager made no video: {(said.Length > 0 ? said : "it did not say why")}");
        }
        finally
        {
            if (kept) report.Safely($"putting back your CS2 video settings (copy: {at.VideoBackup})", () => { video.Restore(); });
            try { Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only temporary files stay
        }
    }

    static string Run(Installation at, string config, string temp, StopSignal stop, Reporter report)
    {
        string output = Path.Combine(temp, "out.txt"), errors = Path.Combine(temp, "err.txt"); var lines = new Lines(output, errors); bool ended = false;
        using Process p = Programs.StartHidden(at.DemoManager, $"video --config-file \"{config}\"", output, errors);
        try
        {
            while (!p.WaitForExit(0)) { stop.Wait(400); foreach (string line in lines.New()) report.Say(line); }
            ended = true; foreach (string line in lines.New()) report.Say(line);
            return lines.Last;
        }
        finally { if (!ended) report.Safely("stopping the recording", () => Abort(at, p)); }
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
        /// <summary>What was said at the end, for an error.</summary>
        public string Last { get; private set; } = "";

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
            if (all.Count > 0) Last = string.Join(" ", (Last.Length > 600 ? new List<string>() : new List<string> { Last }).Concat(all)).Trim();
            return all;
        }
    }
}
