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
/// graphics, the keys, the crosshair and the commands of a video. So the whole folder is copied before a recording and put back after it.
/// </summary>
sealed class RecordingSettings
{
    readonly Installation at; public RecordingSettings(Installation at) => this.at = at;
    string Backup => at.RecordingBackup;
    string About => Path.Combine(Backup, "about.json");

    static SortedDictionary<string, byte[]>? Files(string folder)
    {
        if (!Directory.Exists(folder)) return null; var all = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) all[f.Substring(folder.Length).TrimStart('\\', '/')] = File.ReadAllBytes(f); return all;
    }

    static string Print(SortedDictionary<string, byte[]>? files)
    {
        if (files == null || files.Count == 0) return "none"; using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", files.Select(f => $"{f.Key.ToLowerInvariant()}:{BitConverter.ToString(sha.ComputeHash(f.Value))}"))))).Replace("-", "");
    }

    static void Save(SortedDictionary<string, byte[]> files, string folder) { Directory.CreateDirectory(folder); foreach (var f in files) SafeFile.WriteNew(Path.Combine(folder, f.Key), f.Value); }

    public string Pending => $"The settings of CS Demo Manager's CS2 from an earlier recording still have to be put back. Close this window and open it again. If that does not help, the copy is in {Backup}";
    public bool IsPending => Directory.Exists(Backup);

    /// <summary>Copies the folder. A copy that an interrupted recording left behind is never replaced.</summary>
    public void Keep(string folder)
    {
        if (IsPending) throw new InvalidOperationException(Pending);
        string fresh = Backup + ".new"; if (Directory.Exists(fresh)) SafeFile.Discard(fresh); SortedDictionary<string, byte[]>? files = Files(folder);
        Directory.CreateDirectory(fresh); if (files != null) Save(files, Path.Combine(fresh, "files"));
        SafeFile.Write(Path.Combine(fresh, Path.GetFileName(About)), Encoding.UTF8.GetBytes(new Json.Map { ["Folder"] = folder, ["Print"] = Print(files), ["None"] = files == null }.ToText()));
        Directory.Move(fresh, Backup); // from here on the copy is complete
    }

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
        if (now != null) foreach (string added in now.Keys.Where(f => files?.ContainsKey(f) != true)) SafeFile.Delete(Path.Combine(folder, added));
        if (files != null) foreach (var f in files.Where(f => now == null || !now.TryGetValue(f.Key, out byte[]? is1) || !is1.SequenceEqual(f.Value))) SafeFile.WriteNew(Path.Combine(folder, f.Key), f.Value);
        SafeFile.Discard(Backup);
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair()
    {
        if (!IsPending) return null; string time = $"{DateTime.Now:yyyy-MM-dd_HHmmss}";
        if (Read() is not (string folder, var files))
        {
            string aside = $"{Backup}-damaged-{time}"; Directory.Move(Backup, aside); // it must not keep new recordings from starting
            return $"An earlier recording was interrupted, and the copy of the settings of CS Demo Manager's CS2 was damaged by it. What is left of the copy is in {aside}";
        }
        SortedDictionary<string, byte[]>? now = Files(folder); if (Print(now) == Print(files)) { SafeFile.Discard(Backup); return null; }
        if (Programs.IsRunning("cs2")) return "An earlier recording was interrupted, and the settings of CS Demo Manager's CS2 still have to be put back. Close CS2, then open this window again";
        string kept = Path.Combine(at.StateFolder, $"recording-replaced-{time}"); if (now?.Count > 0) Save(now, kept); // the user may have changed them since then
        Restore();
        return "An earlier recording was interrupted. The settings of CS Demo Manager's CS2 from before it were put back." + (now?.Count > 0 ? $" The ones they replaced are in {kept}" : "");
    }
}
