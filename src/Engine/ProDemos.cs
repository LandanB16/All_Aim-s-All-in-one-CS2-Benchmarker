using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The demos of professional matches on this PC. The app never downloads one by itself: HLTV and FACEIT have the demos, but do not let programs fetch them. The user
/// downloads one on their pages. It is found in the downloads then, unpacked, and put where CS2 can play it.
/// </summary>
public sealed class ProDemos
{
    static readonly string[] Packed = { ".rar", ".zip", ".7z" }, Pressed = { ".dem.zst", ".dem.gz" }; const long Largest = 8L << 30; // no demo comes near it
    readonly Installation at;

    public ProDemos(string root) : this(Installation.For(root)) { }
    internal ProDemos(Installation at) => this.at = at;

    public string Folder => at.ProDemos;
    /// <summary>The file that had this name before, or null.</summary>
    internal Func<string, string?>? NowCalled { get; set; }

    /// <summary>All pro demos, the newest match first.</summary>
    public List<FileInfo> Files()
    {
        try { var d = new DirectoryInfo(Folder); return d.Exists ? d.GetFiles("*.dem").Where(f => f.Length > 0).OrderByDescending(f => Regex.IsMatch(f.Name, @"^\d{4}-\d\d-\d\d-") ? f.Name.Substring(0, 10) : f.LastWriteTime.ToString("yyyy-MM-dd", Numbers.Invariant), StringComparer.Ordinal).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); } // it is made with the first demo
    }

    // ---------- the downloads ----------

    /// <summary>The user can have moved the downloads to another drive. Windows keeps their place under this number.</summary>
    public string DownloadFolder => Downloads().FirstOrDefault(Directory.Exists) ?? Path.Combine(at.StateFolder, "downloads");
    IEnumerable<string> Downloads()
    {
        if (at.Downloads.Length > 0) return new[] { at.Downloads };
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"); string moved = k?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string ?? "";
        return DemoManager.UserFolders().Append(moved).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Finished downloads since then that can be a demo, the newest first. A browser gives a file its real name only when it is complete.</summary>
    public List<FileInfo> Fresh(DateTime since)
    {
        var found = new List<FileInfo>();
        foreach (string folder in Downloads())
            try { var d = new DirectoryInfo(folder); if (d.Exists) found.AddRange(d.GetFiles().Where(f => f.Length > 0 && IsDemo(f.Name) && (f.CreationTimeUtc >= since || f.LastWriteTimeUtc >= since) && !File.Exists(f.FullName + ".part") && Closed(f.FullName))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { } // it is looked at again soon
        return found.OrderByDescending(f => f.CreationTimeUtc).ToList();
    }

    static bool IsPacked(string name) => Packed.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
    static bool IsPressed(string name) => Pressed.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    /// <summary>A demo, or a package that can have some in it.</summary>
    public static bool IsDemo(string name) => IsPacked(name) || IsPressed(name) || Path.GetExtension(name).Equals(".dem", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nobody writes to it any more.</summary>
    static bool Closed(string file) { try { using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }

    // ---------- taking a demo in ----------

    /// <summary>
    /// Unpacks a download, or copies a demo, into the folder of the pro demos. The download itself stays where it is. Takes a while. An
    /// <see cref="InvalidOperationException"/> says in plain words what is wrong.
    /// </summary>
    /// <param name="match">The match that it belongs to, or null when that is not known.</param>
    public List<string> Import(string file, ProMatch? match, CancellationToken stop) => ImportAs(file, demo => ProFiles.Name(demo, match), stop);

    /// <param name="name">The new name of a demo, from its name in the download.</param>
    public List<string> ImportAs(string file, Func<string, string> name, CancellationToken stop) => ImportTo(Folder, file, name, stop);

    /// <summary>Whether this file has to be unpacked before CS2 can play it.</summary>
    public static bool NeedsUnpacking(string file) => IsPacked(file) || IsPressed(file);

    /// <summary>Unpacks any demo that is no pro match into the folder beside them, under its own name. The packed file stays where it is.</summary>
    public List<string> Unpack(string file, CancellationToken stop) => ImportTo(Path.GetDirectoryName(Folder)!, file, n => n, stop);

    List<string> ImportTo(string folder, string file, Func<string, string> name, CancellationToken stop)
    {
        if (!File.Exists(file)) throw new InvalidOperationException($"{Path.GetFileName(file)} is not there any more"); if (!IsDemo(file)) throw new InvalidOperationException("Choose a .dem file, or the .rar, .zip, .7z, .zst or .gz file that you downloaded");
        string own = Path.Combine(folder, ".unpack-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(own); var made = new List<string>();
            if (IsPacked(file)) Unpack(file, own, stop); else Copy(file, Path.Combine(own, IsPressed(file) ? Path.GetFileNameWithoutExtension(file) : Path.GetFileName(file)), stop);
            // a link in a package could point anywhere, so only real files count
            FileInfo[] demos = new DirectoryInfo(own).GetFiles("*.dem", SearchOption.AllDirectories).Where(f => f.Length > 0 && (f.Attributes & FileAttributes.ReparsePoint) == 0).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (demos.Length == 0) throw new InvalidOperationException($"There is no demo in {Path.GetFileName(file)}");
            foreach (FileInfo d in demos) { stop.ThrowIfCancellationRequested(); made.Add(Keep(d, Path.Combine(folder, name(d.Name)))); }
            return made;
        }
        catch (Exception e) when (e is ZstdSharp.ZstdException or InvalidDataException or EndOfStreamException) { throw new InvalidOperationException($"{Path.GetFileName(file)} is damaged. Download it again"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException($"{Path.GetFileName(file)} could not be put into {folder}: {e.Message}"); }
        finally { try { if (Directory.Exists(own)) Directory.Delete(own, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // a virus scanner can still look at it. The name says what it is
    }

    /// <summary>The same demo is not kept twice, and another one never replaces it.</summary>
    string Keep(FileInfo demo, string to)
    {
        if (NowCalled?.Invoke(Path.GetFileName(to)) is string now && File.Exists(now) && new FileInfo(now).Length == demo.Length) return now; // it was here before, and has lost the word "unverified" since then
        string name = to; for (int i = 2; File.Exists(name); i++) { if (new FileInfo(name).Length == demo.Length) return name; name = Path.Combine(Path.GetDirectoryName(to)!, $"{Path.GetFileNameWithoutExtension(to)}-{i}.dem"); }
        demo.MoveTo(name); return name;
    }

    /// <summary>A demo that is pressed together alone, without a package around it, is unpacked on the way.</summary>
    static void Copy(string from, string to, CancellationToken stop)
    {
        using var file = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read); using Stream r = from.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) ? new ZstdSharp.DecompressionStream(file) : from.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(file, CompressionMode.Decompress) : file;
        using (var w = new FileStream(to, FileMode.CreateNew))
        {
            var part = new byte[1 << 20]; long all = 0;
            for (int n; (n = r.Read(part, 0, part.Length)) > 0;) { stop.ThrowIfCancellationRequested(); if ((all += n) > Largest) throw new InvalidDataException("It is too large"); w.Write(part, 0, n); }
        }
        File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from)); // it can say when the match was, as the time in a package does
    }

    /// <summary>Windows 10 and 11 have a program for that. It also reads .rar files, which HLTV uses. Some of them need 7-Zip.</summary>
    void Unpack(string file, string to, CancellationToken stop)
    {
        string problem = "Windows has no program for it";
        foreach ((string program, string arguments) in new[] { (at.Tar, $"-x -f \"{file}\" -C \"{to}\" --include \"*.dem\""), (at.SevenZip, $"x -y -r -o\"{to}\" -- \"{file}\" *.dem") })
        {
            if (!File.Exists(program)) continue; (int code, string said) = Run(program, arguments, stop); if (code == 0) return;
            if (program == at.Tar && said.IndexOf("Not found in archive", StringComparison.OrdinalIgnoreCase) >= 0) return; // no demo in it, which is said later
            problem = said.Split('\n').Select(l => Regex.Replace(l.Trim(), @"^tar(\.exe)?:\s*", "")).FirstOrDefault(l => l.Length > 0) ?? $"error {code}";
        }
        throw new InvalidOperationException($"{Path.GetFileName(file)} could not be unpacked: {problem.TrimEnd('.')}. {(File.Exists(at.SevenZip) ? "Download it again" : "Download it again, or install 7-Zip from 7-zip.org")}");
    }

    static (int Code, string Said) Run(string program, string arguments, CancellationToken stop)
    {
        using var p = new Process { StartInfo = new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true } }; var said = new List<string>(); void Hear(string? line) { if (line != null) lock (said) said.Add(line); }
        p.ErrorDataReceived += (_, e) => Hear(e.Data); p.OutputDataReceived += delegate { }; p.Start(); p.BeginErrorReadLine(); p.BeginOutputReadLine();
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // it is already done
        while (!p.WaitForExit(100)) if (stop.IsCancellationRequested) { try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } p.WaitForExit(5000); throw new OperationCanceledException(stop); }
        p.WaitForExit(); /* until all of its text is there */ lock (said) return (p.ExitCode, string.Join("\n", said));
    }
}
