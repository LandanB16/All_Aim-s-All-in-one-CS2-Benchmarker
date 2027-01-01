using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The settings that CS2 uses when CS Demo Manager starts it. They are in a folder of their own, which may not exist yet, and CS2 saves all of them when it closes: the
/// graphics, the keys, the crosshair, the limit of the FPS and the commands of a video. So the whole folder is copied before a recording or a demo test and put back after it. The settings of the user
/// themselves are copied too, also for every test, because CS2 may also write to the ones that Steam keeps in its cloud. Nothing is deleted there, and only what was changed is written.
/// </summary>
sealed class RecordingSettings
{
    readonly Installation at; readonly bool own;
    /// <param name="own">The settings of the user, not those of CS Demo Manager's CS2.</param>
    public RecordingSettings(Installation at, bool own = false) { this.at = at; this.own = own; }
    string Backup => own ? at.OwnBackup : at.RecordingBackup;
    const string Earlier = "An earlier test or recording";
    string Name => own ? "your own CS2 settings" : "the settings of CS Demo Manager's CS2";
    string Start => own ? "Your own CS2 settings" : "The settings of CS Demo Manager's CS2";
    static readonly string[] OwnParts = { Path.Combine("local", "cfg"), "remote" };
    string About => Path.Combine(Backup, "about.json");

    /// <param name="held">
    /// Gets the files that CS2 shares with nobody while it runs, such as trustedlaunch.cfg. They are left out, because one file that cannot be read must not
    /// keep all the others from being copied. Without this list such a file is an error.
    /// </param>
    SortedDictionary<string, byte[]>? Files(string folder, List<string>? held = null)
    {
        if (!Directory.Exists(folder)) return null; var all = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in own ? OwnParts.Select(p => Path.Combine(folder, p)).Where(Directory.Exists) : new[] { folder })
            foreach (string f in Directory.GetFiles(part, "*", SearchOption.AllDirectories))
            {
                if (own && Path.GetFileName(f) == "cs2_video.txt") continue; // that one has a copy of its own
                string name = f.Substring(folder.Length).TrimStart('\\', '/'); if (held == null) all[name] = SafeFile.Read(f); else if (SafeFile.ReadShared(f) is byte[] read) all[name] = read; else held.Add(name);
            }
        return all;
    }

    /// <summary>What was there before and is different or gone now.</summary>
    static List<KeyValuePair<string, byte[]>> Changed(SortedDictionary<string, byte[]>? before, SortedDictionary<string, byte[]>? now) => before == null ? new() : before.Where(f => now == null || !now.TryGetValue(f.Key, out byte[]? is1) || !is1.SequenceEqual(f.Value)).ToList();

    static string Print(SortedDictionary<string, byte[]>? files)
    {
        if (files == null || files.Count == 0) return "none"; using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", files.Select(f => $"{f.Key.ToLowerInvariant()}:{BitConverter.ToString(sha.ComputeHash(f.Value))}"))))).Replace("-", "");
    }

    static void Save(SortedDictionary<string, byte[]> files, string folder) { Directory.CreateDirectory(folder); foreach (var f in files) SafeFile.WriteNew(Path.Combine(folder, f.Key), f.Value); }

    public string Pending => $"{Start} from {Earlier.ToLowerInvariant()} still have to be put back. Close this window and open it again. If that does not help, the copy is in {Backup}";
    public bool IsPending => Directory.Exists(Backup);

    /// <summary>Copies the folder. A copy that an interrupted recording left behind is never replaced.</summary>
    /// <param name="held">Gets the files that a running CS2 shares with nobody. They are not in the copy and stay as they are.</param>
    public void Keep(string folder, List<string>? held = null)
    {
        if (IsPending) throw new InvalidOperationException(Pending);
        string fresh = Backup + ".new"; if (Directory.Exists(fresh)) SafeFile.Discard(fresh); SortedDictionary<string, byte[]>? files = Files(folder, held);
        Directory.CreateDirectory(fresh); if (files != null) Save(files, Path.Combine(fresh, "files"));
        SafeFile.Write(Path.Combine(fresh, Path.GetFileName(About)), Encoding.UTF8.GetBytes(new Json.Map { ["Folder"] = folder, ["Print"] = Print(files), ["None"] = files == null }.ToText()));
        SafeFile.MoveFolder(fresh, Backup); // from here on the copy is complete
    }

    /// <summary>
    /// For the settings of the user: called when CS2 has just started. Steam has brought the settings from its cloud by then, perhaps newer ones from another PC, and
    /// CS2 only writes them later.
    /// </summary>
    public void KeepOwn(Reporter report) => report.Safely("copying your own CS2 settings", () =>
    {
        if (IsPending || at.VideoSettings() is not string video) return; var held = new List<string>(); Keep(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(video)!, "..", "..")), held);
        if (held.Count > 0) report.Say($"  CS2 has {string.Join(", ", held.Select(Path.GetFileName))} open for itself alone, so {(held.Count == 1 ? "it is" : "they are")} not in the copy of your own CS2 settings");
    });

    /// <summary>The copy, or null when a power cut has damaged it. Its files are null when there was no folder.</summary>
    (string Folder, SortedDictionary<string, byte[]>? Files)? Read()
    {
        try
        {
            if (Json.Parse(File.ReadAllText(About)) is not Json.Map m || m.Text("Folder") is not { Length: > 0 } folder) return null;
            SortedDictionary<string, byte[]>? files = m.Flag("None") == true ? null : Files(Path.Combine(Backup, "files")) ?? new(StringComparer.OrdinalIgnoreCase); return m.Text("Print") == Print(files) ? (folder, files) : null;
        }
        catch (Exception e) when (e is FormatException or FileNotFoundException) { return null; }
    }

    public void Restore()
    {
        if (!IsPending) return; (string folder, SortedDictionary<string, byte[]>? files) = Read() ?? throw new InvalidDataException("the copy is damaged"); SortedDictionary<string, byte[]>? now = Files(folder);
        if (now != null && !own) foreach (string added in now.Keys.Where(f => files?.ContainsKey(f) != true)) SafeFile.Delete(Path.Combine(folder, added));
        foreach (var f in Changed(files, now)) SafeFile.WriteNew(Path.Combine(folder, f.Key), f.Value);
        SafeFile.Discard(Backup);
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair()
    {
        if (!IsPending) return null; string time = $"{DateTime.Now:yyyy-MM-dd_HHmmss}";
        if (Read() is not (string folder, var files))
        {
            string aside = $"{Backup}-damaged-{time}"; SafeFile.MoveFolder(Backup, aside); // it must not keep new recordings from starting
            return $"{Earlier} was interrupted, and the copy of {Name} was damaged by it. What is left of the copy is in {aside}";
        }
        if (Programs.IsRunning("cs2")) return $"{Earlier} was interrupted, and {Name} still have to be put back. Close CS2, then open this window again"; // it writes them when it closes
        SortedDictionary<string, byte[]>? now = Files(folder); if (own ? Changed(files, now).Count == 0 : Print(now) == Print(files)) { SafeFile.Discard(Backup); return null; }
        IEnumerable<string> different = own ? Changed(files, now).Select(f => f.Key) : now?.Keys.Where(f => files == null || !files.TryGetValue(f, out byte[]? was) || !was.SequenceEqual(now[f])) ?? Array.Empty<string>();
        if (different.Any(f => SafeFile.IsNewer(Path.Combine(folder, f), About))) { string copy = $"{Backup}-{time}"; SafeFile.MoveFolder(Backup, copy); return $"{Earlier} was interrupted. {Start} were changed long after it, so they stay as they are. The ones from before it are in {copy}"; }
        string kept = Path.Combine(at.StateFolder, $"{(own ? "settings" : "recording")}-replaced-{time}"); if (now?.Count > 0) Save(now, kept); // the user may have changed them since then
        Restore();
        return $"{Earlier} was interrupted. {Start} from before it were put back." + (now?.Count > 0 ? $" The ones they replaced are in {kept}" : "");
    }
}
