using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// CS2 can write its video settings while a test runs. They are copied before it and put back after it. The copy stays until then, so that they also
/// come back after a crash or a power cut.
/// </summary>
sealed class VideoSettings
{
    readonly Installation at;
    public VideoSettings(Installation at) => this.at = at;

    string Copy => Path.Combine(at.VideoBackup, "cs2_video.txt");
    string About => Path.Combine(at.VideoBackup, "about.json");
    static string Print(byte[] content) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", ""); }

    /// <summary>Copies the settings. A copy that an interrupted test left behind is never replaced.</summary>
    public void Keep()
    {
        if (Directory.Exists(at.VideoBackup)) throw new InvalidOperationException(Pending(at));
        string? file = at.VideoSettings(); if (file == null) return;
        string fresh = at.VideoBackup + ".new"; if (Directory.Exists(fresh)) SafeFile.Discard(fresh);
        byte[] content = File.ReadAllBytes(file); Directory.CreateDirectory(fresh); SafeFile.Write(Path.Combine(fresh, Path.GetFileName(Copy)), content);
        SafeFile.Write(Path.Combine(fresh, Path.GetFileName(About)), System.Text.Encoding.UTF8.GetBytes(new Json.Map { ["File"] = file, ["Print"] = Print(content) }.ToText()));
        SafeFile.MoveFolder(fresh, at.VideoBackup); // from here on the copy is complete
    }

    public static string Pending(Installation at) => $"Your CS2 video settings from an earlier test still have to be put back. Close this window and open it again. If that does not help, the copy is in {at.VideoBackup}";

    /// <summary>The copy, or null when a power cut has damaged it.</summary>
    (string File, byte[] Content)? Read()
    {
        try { byte[] content = File.ReadAllBytes(Copy); return Json.Parse(File.ReadAllText(About)) is Json.Map m && m.Text("File") is { Length: > 0 } file && m.Text("Print") == Print(content) ? (file, content) : null; }
        catch (Exception e) when (e is FormatException or FileNotFoundException) { return null; }
    }

    static bool IsSame(string file, byte[] content) => File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(content);

    /// <summary>Puts the settings back. Returns whether CS2 had changed them. While CS2 can still change them again, the copy stays, and the next start of the window looks after it.</summary>
    /// <param name="mayStillOpen">Steam was told to start CS2, and it has not opened yet.</param>
    public bool Restore(bool mayStillOpen = false)
    {
        if (!Directory.Exists(at.VideoBackup)) return false;
        (string file, byte[] content) = Read() ?? throw new InvalidDataException("the copy is damaged");
        bool changed = !IsSame(file, content); if (changed) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); SafeFile.Write(file, content); }
        if (mayStillOpen || Programs.IsRunning("cs2")) throw new InvalidOperationException("CS2 can still change them. Close it, then open this window again"); // it writes them when it closes
        SafeFile.Discard(at.VideoBackup);
        return changed;
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair()
    {
        if (!Directory.Exists(at.VideoBackup)) return null;
        if (Read() is not (string file, byte[] content))
        {
            string aside = $"{at.VideoBackup}-damaged-{DateTime.Now:yyyy-MM-dd_HHmmss}"; SafeFile.MoveFolder(at.VideoBackup, aside); // it must not keep new tests from starting
            return $"An earlier test was interrupted, and the copy of your CS2 video settings was damaged by it. Check your resolution in CS2. What is left of the copy is in {aside}";
        }
        if (Programs.IsRunning("cs2")) return "An earlier test was interrupted, and your own CS2 video settings still have to be put back. Close CS2, then open this window again"; // it writes them when it closes
        if (IsSame(file, content)) { SafeFile.Discard(at.VideoBackup); return null; }
        if (SafeFile.IsNewer(file, Copy)) { string aside = $"{at.VideoBackup}-{DateTime.Now:yyyy-MM-dd_HHmmss}"; SafeFile.MoveFolder(at.VideoBackup, aside); return $"An earlier test was interrupted. Your CS2 video settings were changed long after it, so they stay as they are. The ones from before it are in {aside}"; }
        string kept = Path.Combine(at.StateFolder, $"video-replaced-{DateTime.Now:yyyy-MM-dd_HHmmss}.txt"); bool any = File.Exists(file); if (any) SafeFile.Copy(file, kept); // the user may have changed them since then
        Restore();
        return "An earlier test was interrupted. Your CS2 video settings from before it were put back." + (any ? $" The ones they replaced are in {kept}" : "");
    }
}
