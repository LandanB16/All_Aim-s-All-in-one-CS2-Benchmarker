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
    readonly Installation at; readonly string backup, of, what; readonly Func<string?> find;

    /// <summary>The own settings of the user in Steam.</summary>
    public VideoSettings(Installation at) : this(at, at.VideoBackup, "CS2 video settings", "test", at.VideoSettings) { }
    VideoSettings(Installation at, string backup, string what, string of, Func<string?> find) { this.at = at; this.backup = backup; this.what = what; this.of = of; this.find = find; }

    /// <summary>The ones that CS2 uses when CS Demo Manager starts it. They are in another folder, and there may be none.</summary>
    public static VideoSettings OfDemoManager(Installation at) => new(at, at.RecordingBackup, "video settings of CS Demo Manager", "recording", () => at.RecordingSettings);

    string Copy => Path.Combine(backup, "cs2_video.txt");
    string About => Path.Combine(backup, "about.json");
    static string Print(byte[] content) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", ""); }

    /// <summary>Copies the settings. A copy that an interrupted test left behind is never replaced.</summary>
    public void Keep()
    {
        if (Directory.Exists(backup)) throw new InvalidOperationException(Pending);
        string? file = find(); if (file == null) return;
        string fresh = backup + ".new"; if (Directory.Exists(fresh)) SafeFile.Discard(fresh);
        bool none = !File.Exists(file); byte[] content = none ? Array.Empty<byte>() : File.ReadAllBytes(file); Directory.CreateDirectory(fresh); SafeFile.Write(Path.Combine(fresh, Path.GetFileName(Copy)), content);
        SafeFile.Write(Path.Combine(fresh, Path.GetFileName(About)), System.Text.Encoding.UTF8.GetBytes(new Json.Map { ["File"] = file, ["Print"] = Print(content), ["None"] = none }.ToText()));
        Directory.Move(fresh, backup); // from here on the copy is complete
    }

    public string Pending => $"Your {what} from an earlier {of} still have to be put back. Close this window and open it again. If that does not help, the copy is in {backup}";
    public bool IsPending => Directory.Exists(backup);

    /// <summary>The copy, or null when a power cut has damaged it. Its content is null when there was no file.</summary>
    (string File, byte[]? Content)? Read()
    {
        try { byte[] content = File.ReadAllBytes(Copy); return Json.Parse(File.ReadAllText(About)) is Json.Map m && m.Text("File") is { Length: > 0 } file && m.Text("Print") == Print(content) ? (file, m.Flag("None") == true ? null : content) : null; }
        catch (Exception e) when (e is FormatException or FileNotFoundException) { return null; }
    }

    static bool IsSame(string file, byte[]? content) => content == null ? !File.Exists(file) : File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(content);

    /// <summary>Puts the settings back. Returns whether CS2 had changed them.</summary>
    public bool Restore()
    {
        if (!Directory.Exists(backup)) return false;
        (string file, byte[]? content) = Read() ?? throw new InvalidDataException("the copy is damaged");
        bool changed = !IsSame(file, content); if (changed) { if (content == null) File.Delete(file); else { Directory.CreateDirectory(Path.GetDirectoryName(file)!); SafeFile.Write(file, content); } }
        SafeFile.Discard(backup);
        return changed;
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair()
    {
        if (!Directory.Exists(backup)) return null;
        if (Read() is not (string file, var content))
        {
            string aside = $"{backup}-damaged-{DateTime.Now:yyyy-MM-dd_HHmmss}"; Directory.Move(backup, aside); // it must not keep new tests from starting
            return $"An earlier {of} was interrupted, and the copy of your {what} was damaged by it. Check your resolution in CS2. What is left of the copy is in {aside}";
        }
        if (IsSame(file, content)) { SafeFile.Discard(backup); return null; }
        if (Programs.IsRunning("cs2")) return $"An earlier {of} was interrupted, and your own {what} still have to be put back. Close CS2, then open this window again";
        string kept = Path.Combine(at.StateFolder, $"video-replaced-{DateTime.Now:yyyy-MM-dd_HHmmss}.txt"); bool any = File.Exists(file) && content != null; if (any) SafeFile.Copy(file, kept); // the user may have changed them since then
        Restore();
        return $"An earlier {of} was interrupted. Your {what} from before it were put back." + (any ? $" The ones they replaced are in {kept}" : "");
    }
}
