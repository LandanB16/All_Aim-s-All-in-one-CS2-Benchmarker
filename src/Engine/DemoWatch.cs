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

/// <summary>What a window beside the game can tell it.</summary>
public interface IWatched { void GoTo(int tick); void Pause(bool on); void Speed(double times); void View(); void Quit(); }

/// <summary>
/// Opens a demo in CS2 to watch it, with our own player and -insecure. CS2 gets a copy of the settings of the user in a folder of its own, so nothing that it saves
/// there stays. Only the copy says Fullscreen Windowed, so that the overlay can lie above the game. Nothing is measured, and no result is written.
/// </summary>
public sealed class DemoWatch : IWatched
{
    /// <summary>What <see cref="Problems"/> says when CS2 is open. <see cref="CloseGame"/> solves it when the user agrees.</summary>
    public const string GameIsOpen = "Close CS2 first";
    readonly Installation at; readonly string demo, player; readonly int start, last; readonly object gate = new(); Process? program; bool quit, there;
    /// <summary>CS2 plays the demo from this tick on. It comes after the start and after each jump, on another thread.</summary>
    public event Action<int>? Arrived;

    /// <param name="start">Where the demo begins to play, such as the start of the chosen round. Everything before it can still be reached.</param>
    public DemoWatch(string root, string demo, string player, int start, int last) : this(Installation.For(root), demo, player, start, last) { }
    internal DemoWatch(Installation at, string demo, string player, int start, int last) { this.at = at; this.demo = demo; this.player = player; this.start = Math.Max(1, start); this.last = last; }

    // each byte stays as it is, whatever is in the file
    static readonly Encoding Signs = Encoding.GetEncoding(28591);
    static string Text(string file) => Signs.GetString(SafeFile.Read(file));

    /// <summary>The monitor on which CS2 opens: the one that is chosen in its settings, or the main one. Its size is in real pixels, whatever the scale of Windows is, because the app knows the scale of each monitor.</summary>
    public ScreenInfo Screen
    {
        get
        {
            IReadOnlyList<ScreenInfo> all = GameWindow.Monitors();
            try { return all[at.VideoSettings() is string video ? DisplayMode.Of(Text(video)).MonitorOf(all.Count) : 0]; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return all[0]; } // starting CS2 says what is wrong
        }
    }

    /// <summary>The mode that CS2 has saved in its copy. The user can change it while the demo plays.</summary>
    public DisplayKind Saved
    {
        get
        {
            try { using var s = new StreamReader(new FileStream(Path.Combine(at.DemoSettings, "cfg", VideoFile), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Signs); return DisplayMode.Of(s.ReadToEnd()).Kind; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DisplayKind.Unknown; } // CS2 is writing it, or is gone
        }
    }
    const string VideoFile = "cs2_video.txt";

    /// <summary>Closes the CS2 that is open in the normal way, as with the X of its window, and waits for it. Returns whether it is closed. It is never ended by force: it can be in a match, or ask something.</summary>
    public bool CloseGame()
    {
        foreach (Process p in Process.GetProcessesByName("cs2")) using (p) WindowTools.AskToClose(p.Id, true);
        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < at.Times.CloseGame; Thread.Sleep(100)) if (!Programs.IsRunning("cs2")) return true;
        return !Programs.IsRunning("cs2");
    }

    public IEnumerable<string> Problems()
    {
        foreach (string f in new[] { at.OwnDemo, at.Game, demo }) if (!File.Exists(f)) yield return $"Not found: {f}";
        if (!Programs.IsRunning("steam")) yield return "Steam is not running";
        if (Programs.IsRunning("cs2")) yield return GameIsOpen;
        if (DemoManager.PathProblem(demo) is string where) yield return where;
        if (new DemoManager(at).PluginProblem is string plugin) yield return plugin;
        if (at.VideoSettings() == null) yield return "CS2 has no settings yet. Start it once";
        if (Directory.Exists(at.VideoBackup)) yield return VideoSettings.Pending(at);
        if (new RecordingSettings(at, true) is { IsPending: true } earlier) yield return earlier.Pending;
    }

    /// <summary>Plays the demo until CS2 is closed. It has to be called on a thread of its own.</summary>
    public void Run(Action<EngineMessage> heard)
    {
        using TestMark? mark = TestMark.Take(5); if (mark == null) throw new InvalidOperationException("A test still runs or is being ended");
        List<string> problems = Problems().ToList(); if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
        var report = new Reporter(heard); var video = new VideoSettings(at); var own = new RecordingSettings(at, true); bool profile = File.Exists(at.DemoProfile); string from = Path.GetDirectoryName(at.VideoSettings()!)!;
        try
        {
            double? user; using (var stop = new StopSignal("CS2Benchmark-watch-" + Guid.NewGuid().ToString("N"))) user = new DemoManager(at).Analyze(demo, new OwnTools { Demos = true }, stop).Child("players")?.Child(player)?.Number("userId");
            video.Keep(); DemoTest.DeleteSettings(at); ScreenArea screen = Screen.Whole;
            foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) SafeFile.WriteNew(Path.Combine(at.DemoSettings, "cfg", f.Substring(from.Length).TrimStart('\\', '/')), f == at.VideoSettings() ? Signs.GetBytes(DisplayMode.FullscreenWindowed(Text(f), screen.Width, screen.Height)) : SafeFile.Read(f));
            string errors = ""; using Process p = new() { StartInfo = new ProcessStartInfo(at.OwnDemo, $"watch --demo \"{demo}\" --from 1 --start {start} --to {last} --game \"{at.Game}\" --settings \"{at.DemoSettings}\"{(user is double n ? $" --player {Numbers.Write(n)}" : "")}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) errors += e.Data + " "; };
            lock (gate) { if (quit) return; p.Start(); program = p; } p.BeginErrorReadLine();
            while (p.StandardOutput.ReadLine() is string line)
            {
                if (line == "started") own.KeepOwn(report);
                else if (Regex.Match(line, @"^at (\d+)\z") is { Success: true } m) { there = true; Arrived?.Invoke(int.Parse(m.Groups[1].Value, Numbers.Invariant)); }
            }
            p.WaitForExit(); if (p.ExitCode != 0 && !quit) throw new InvalidOperationException(errors.Trim().Length > 0 ? errors.Trim() : "cs2-demo ended without saying why");
        }
        finally
        {
            lock (gate) program = null; for (int i = 0; i < 100 && Programs.IsRunning("cs2"); i++) Thread.Sleep(100); // it saves its settings when it closes
            report.Safely($"putting back your CS2 video settings (copy: {at.VideoBackup})", () => { video.Restore(); }); report.Safely($"putting back your own CS2 settings (copy: {at.OwnBackup})", own.Restore);
            report.Safely($"deleting the settings of the playback in {at.DemoSettings}", () => DemoTest.DeleteSettings(at)); if (!profile) report.Safely($"deleting {at.DemoProfile}", () => SafeFile.Delete(at.DemoProfile));
        }
    }

    void Tell(string command)
    {
        lock (gate) try { program?.StandardInput.WriteLine(command); program?.StandardInput.Flush(); } catch (Exception e) when (e is IOException or InvalidOperationException) { } // CS2 has just been closed
    }

    public void GoTo(int tick) => Tell($"goto {tick}");
    public void Pause(bool on) => Tell(on ? "pause" : "resume");
    public void Speed(double times) => Tell($"speed {Numbers.Write(times)}");
    /// <summary>CS2 shows somebody else after a death. This brings the player back.</summary>
    public void View() => Tell("view");
    public void Quit() { lock (gate) { quit = true; if (program == null) return; } Tell("quit"); if (!there) Programs.KillAll("cs2"); } // while it loads it does not listen, and no other one was open
}
