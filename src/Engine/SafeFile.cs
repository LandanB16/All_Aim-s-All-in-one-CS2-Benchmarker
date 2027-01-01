using System;
using System.IO;
using System.Threading;

namespace Cs2Benchmark.Engine;

/// <summary>For the settings of other programs and their copies.</summary>
static class SafeFile
{
    /// <summary>
    /// Writes a file and waits until it is on the disk, so that a power cut right afterwards cannot leave it empty. A file that the user has made read-only is
    /// written too, and is read-only again afterwards.
    /// </summary>
    public static void Write(string file, byte[] content)
    {
        FileAttributes? before = File.Exists(file) ? File.GetAttributes(file) : null; bool locked = before?.HasFlag(FileAttributes.ReadOnly) == true;
        if (locked) File.SetAttributes(file, before!.Value & ~FileAttributes.ReadOnly);
        try
        {
            for (int i = 1; ; i++)
                try { using var s = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None); s.Write(content, 0, content.Length); s.Flush(true); return; }
                catch (IOException) when (i < 20) { Thread.Sleep(100); } // a virus scanner or a backup looks at a file only for a moment
        }
        finally { if (locked) File.SetAttributes(file, before!.Value); }
    }

    /// <summary>For a file that has no copy, such as one of the game: the new one is complete before it takes the place of the old one, so a power cut leaves one of the two.</summary>
    public static void Swap(string file, byte[] content)
    {
        string fresh = file + ".new"; Write(fresh, content); FileAttributes before = File.GetAttributes(file); bool locked = before.HasFlag(FileAttributes.ReadOnly); if (locked) File.SetAttributes(file, before & ~FileAttributes.ReadOnly);
        try { Again(() => File.Replace(fresh, file, null, true)); }
        finally { if (File.Exists(file)) { if (File.Exists(fresh)) Delete(fresh); if (locked) File.SetAttributes(file, before); } else if (File.Exists(fresh)) File.Move(fresh, file); } // Windows can stop halfway, and then the new one is the only one
    }

    /// <summary>Gives a folder another name. Windows refuses that while somebody looks at a file in it, such as a virus scanner at one that was just written.</summary>
    public static void MoveFolder(string from, string to) => Again(() => Directory.Move(from, to));

    public static void Move(string from, string to) => Again(() => File.Move(from, to));

    /// <summary>Reads a file that another program can be writing at this moment.</summary>
    public static byte[] Read(string file) { byte[] all = Array.Empty<byte>(); Again(() => all = File.ReadAllBytes(file)); return all; }

    /// <summary>
    /// Reads a file that a running program may have open, such as CS2 its own files. Returns null when that program shares it with nobody, or when the file is gone by now:
    /// such a file cannot be copied, and it is left alone.
    /// </summary>
    public static byte[]? ReadShared(string file)
    {
        for (int i = 1; ; i++)
            try { using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var all = new MemoryStream(); from.CopyTo(all); return all.ToArray(); }
            catch (IOException) when (i < 5) { Thread.Sleep(100); }
            catch (IOException) { return null; }
    }

    /// <summary>
    /// Whether somebody has changed a file long after its copy was made. No test and no recording takes six hours, so it was the user, and nobody wants the
    /// settings of last week back.
    /// </summary>
    public static bool IsNewer(string file, string copy) => File.Exists(file) && File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(copy).AddHours(6);

    static void Again(Action step) { for (int i = 1; ; i++) try { step(); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 20) { Thread.Sleep(100); } }

    /// <summary>The same for a file whose folder may not be there yet.</summary>
    public static void WriteNew(string file, byte[] content) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); Write(file, content); }

    /// <summary>Deletes a file, also a read-only one.</summary>
    public static void Delete(string file)
    {
        if (!File.Exists(file)) return; File.SetAttributes(file, FileAttributes.Normal);
        for (int i = 1; ; i++) try { File.Delete(file); return; } catch (IOException) when (i < 20) { Thread.Sleep(100); }
    }

    /// <summary>Waits until a file that another program has written is on the disk.</summary>
    public static void Flush(string file) { using var s = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read); s.Flush(true); }

    /// <summary>Copies only what is in a file and not that it is read-only. Otherwise the copy could not be deleted later.</summary>
    public static void Copy(string from, string to) => Write(to, File.ReadAllBytes(from));

    /// <summary>
    /// Deletes the folder with a copy that is not needed any more. It gets another name first: if deleting stops halfway, the rest is never taken for a
    /// complete copy. What cannot be deleted then only takes some space and is tried again the next time.
    /// </summary>
    public static void Discard(string folder)
    {
        MoveFolder(folder, $"{folder}.old-{Guid.NewGuid().ToString("N").Substring(0, 8)}");
        foreach (string old in Directory.GetDirectories(Path.GetDirectoryName(folder)!, Path.GetFileName(folder) + ".old*"))
            try { foreach (string f in Directory.GetFiles(old, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(old, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
