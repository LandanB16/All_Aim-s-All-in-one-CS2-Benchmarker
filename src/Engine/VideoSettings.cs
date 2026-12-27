using System;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Engine;

/// <summary>
/// CS2 can write its video settings while a test runs. They are copied before it and put back after it. The copy stays until then, so that they also
/// come back after a crash or a power cut.
/// </summary>
sealed class VideoSettings
{
    const string Name = "cs2_video.txt", PathName = "path.txt";
    readonly Installation at;
    public VideoSettings(Installation at) => this.at = at;

    string Copy => Path.Combine(at.VideoBackup, Name);

    /// <summary>Copies the settings. A copy that an interrupted test left behind is put back first and never replaced.</summary>
    public void Keep()
    {
        if (Directory.Exists(at.VideoBackup)) throw new InvalidOperationException("Your CS2 video settings from an earlier test still have to be put back. Close this window and open it again");
        string? file = at.VideoSettings(); if (file == null) return;
        string fresh = at.VideoBackup + ".new"; if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        Directory.CreateDirectory(fresh); File.Copy(file, Path.Combine(fresh, Name)); File.WriteAllText(Path.Combine(fresh, PathName), file);
        Directory.Move(fresh, at.VideoBackup); // from here on the copy is complete
    }

    /// <summary>Puts the settings back. Returns whether CS2 had changed them.</summary>
    public bool Restore()
    {
        if (!Directory.Exists(at.VideoBackup)) return false;
        string file = File.ReadAllText(Path.Combine(at.VideoBackup, PathName)); byte[] original = File.ReadAllBytes(Copy);
        bool changed = !File.Exists(file) || !File.ReadAllBytes(file).SequenceEqual(original);
        if (changed) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(file, original); }
        Finished.Delete(at.VideoBackup);
        return changed;
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair()
    {
        if (!Directory.Exists(at.VideoBackup)) return null;
        if (Programs.IsRunning("cs2")) return "An earlier test was interrupted, and your own CS2 video settings still have to be put back. Close CS2, then open this window again";
        string file = File.ReadAllText(Path.Combine(at.VideoBackup, PathName)), kept = Path.Combine(at.StateFolder, $"video-replaced-{DateTime.Now:yyyy-MM-dd_HHmmss}.txt");
        if (File.Exists(file)) File.Copy(file, kept, true); // the user may have changed them since then
        if (Restore()) return $"An earlier test was interrupted. Your CS2 video settings from before it were put back. The ones they replaced are in {kept}";
        File.Delete(kept); return null;
    }
}

static class Finished
{
    /// <summary>
    /// Deletes a copy that is not needed any more. It gets another name first: if deleting stops halfway, the rest is never taken for a complete copy.
    /// </summary>
    public static void Delete(string folder)
    {
        string old = folder + ".old"; if (Directory.Exists(old)) Directory.Delete(old, true);
        Directory.Move(folder, old); Directory.Delete(old, true);
    }
}
