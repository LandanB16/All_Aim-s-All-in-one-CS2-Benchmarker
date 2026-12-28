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

/// <summary>The demos on this PC, and what was found in those that were already read. It can be used by several threads.</summary>
public sealed class DemoLibrary
{
    const int Version = 4, MostKept = 1000, Many = 200;
    sealed record Entry(long Size, long Changed, DemoMatch Match);

    readonly Installation at; readonly DemoManager manager; readonly object gate = new(); Dictionary<string, Entry>? kept; int unsaved;

    public DemoLibrary(string root) : this(Installation.For(root)) { }
    internal DemoLibrary(Installation at) { this.at = at; manager = new DemoManager(at); }

    string KeptFile => Path.Combine(at.StateFolder, "demos.json");

    /// <summary>Whether the program that reads demos is there: the analyzer of CS Demo Manager or our own one.</summary>
    public bool CanRead(OwnTools tools) => File.Exists(at.DemoReader(tools));
    /// <summary>Who reads a demo that is watched or recorded: the chosen program, else our own one, so that a demo can be watched without CS Demo Manager. Only a video needs that.</summary>
    public OwnTools ReaderForVideos(OwnTools chosen) => CanRead(chosen) ? chosen : new OwnTools { Demos = true } is var own && CanRead(own) ? own : new();
    /// <summary>Whether CS Demo Manager is there, without which no video can be made.</summary>
    public bool CanRecord => CanRead(new OwnTools());

    // ---------- the files ----------

    /// <summary>Desktop, downloads, C:\Demos, the demos of CS2 itself, and the folders that the user has set up in CS Demo Manager.</summary>
    IEnumerable<(string Path, bool Below)> Folders()
    {
        foreach (string f in DemoManager.UserFolders()) yield return (f, false); yield return (DemoManager.SafeFolder, false); yield return (at.ProDemos, false);
        yield return (at.Csgo, false); yield return (Path.Combine(at.Csgo, "replays"), false);
        Json.Map? settings = null;
        try { if (File.Exists(at.DemoManagerSettings)) settings = Json.Parse(File.ReadAllText(at.DemoManagerSettings)) as Json.Map; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { } // the other folders are enough for a suggestion
        if (settings != null) foreach (Json.Map f in settings.Items("folders").Maps) if (f.Text("path") is { Length: > 0 } path) yield return (path, f.Flag("includeSubFolders") == true);
    }

    /// <summary>All demos, the newest first.</summary>
    public List<FileInfo> Files()
    {
        var found = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        void Look(string folder, int deeper)
        {
            try
            {
                var d = new DirectoryInfo(folder); if (!d.Exists) return;
                foreach (FileInfo f in d.GetFiles("*.dem")) if (f.Length > 0) found[f.FullName] = f;
                if (deeper > 0) foreach (DirectoryInfo below in d.GetDirectories()) Look(below.FullName, deeper - 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { } // a folder that is gone or closed has nothing to suggest
        }
        foreach ((string path, bool below) in Folders()) Look(path, below ? 4 : 0);
        return found.Values.OrderByDescending(f => f.LastWriteTimeUtc).ToList();
    }

    /// <summary>The map in the head of a demo, without reading the rest of it. Empty when it is not there.</summary>
    public static string MapOf(string file)
    {
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var head = new byte[2048]; int n = s.Read(head, 0, head.Length);
            // the name follows its field number and its length
            for (int i = 0; i + 2 < n; i++)
                if (head[i] == 0x2A && head[i + 1] is > 3 and < 64 && i + 2 + head[i + 1] <= n && Encoding.ASCII.GetString(head, i + 2, head[i + 1]) is string name && Regex.IsMatch(name, @"^[a-z]+_[a-z0-9_]+\z")) return name;
            return "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } // reading the whole demo will say what is wrong
    }

    static string HeadOf(string file, int length) { using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var head = new byte[length]; int n = s.Read(head, 0, length); return Encoding.ASCII.GetString(head, 0, n); }

    // ---------- reading ----------

    Dictionary<string, Entry> Kept()
    {
        if (kept != null) return kept;
        var all = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(KeptFile) && Json.Parse(File.ReadAllText(KeptFile)) is Json.Map m && m.Number("Version") == Version)
                foreach (Json.Map d in m.Items("Demos").Maps)
                    if (d.Text("File") is { Length: > 0 } file && d.Child("Match") is Json.Map match && long.TryParse(d.Text("Changed"), out long changed)) all[file] = new Entry((long)(d.Number("Size") ?? 0), changed, DemoMatch.FromJson(match));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { all.Clear(); } // every demo can be read again
        return kept = all;
    }

    /// <summary>What was found in this demo before, or null when it was not read yet or is another file now.</summary>
    public DemoMatch? Known(string file)
    {
        var f = new FileInfo(file);
        lock (gate) return f.Exists && Kept().TryGetValue(f.FullName, out Entry? e) && e.Size == f.Length && e.Changed == f.LastWriteTimeUtc.Ticks ? e.Match : null;
    }

    /// <summary>Everything that was found so far in demos that can be the user's own. Who is in most of them is likely the user, so the demos of professional matches do not count.</summary>
    public IReadOnlyList<DemoMatch> All { get { lock (gate) return Kept().Where(p => !p.Key.StartsWith(at.ProDemos + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value.Match).ToList(); } }

    /// <summary>Reads a demo at low priority, or returns what is already known. Takes a few seconds, so never call it from the window's own thread.</summary>
    /// <param name="teams">The names of the teams are needed. An earlier version of the app did not keep them, so such a demo is read once more.</param>
    public DemoMatch Read(string file, OwnTools tools, CancellationToken stop, bool teams = false)
    {
        stop.ThrowIfCancellationRequested(); if (Known(file) is DemoMatch known && (known.TeamsKnown || !teams)) return known;
        var f = new FileInfo(file); if (!f.Exists) throw new FileNotFoundException($"Not found: {file}"); if (HeadOf(file, 8).StartsWith("HL2DEMO", StringComparison.Ordinal)) throw new NotSupportedException("This is a demo of CS:GO, which CS2 cannot play"); // the analyzer would read all of it first
        object own = reading.GetOrAdd(f.FullName, _ => new object()); // two parts of the app can want the same demo at the same time. The second one waits and finds it known
        while (!Monitor.TryEnter(own, 100)) stop.ThrowIfCancellationRequested();
        try { return Known(file) is DemoMatch now && (now.TeamsKnown || !teams) ? now : ReadNow(f, tools, stop); } finally { Monitor.Exit(own); }
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> reading = new(StringComparer.OrdinalIgnoreCase);

    DemoMatch ReadNow(FileInfo f, OwnTools tools, CancellationToken stop)
    {
        using var signal = new StopSignal("CS2Benchmark-demo-" + Guid.NewGuid().ToString("N")); DemoMatch match;
        using (stop.Register(() => signal.Stop(false)))
        {
            try { match = DemoMatch.From(manager.Analyze(f.FullName, tools, signal, ProcessPriorityClass.BelowNormal)); }
            catch (StoppedException) { throw new OperationCanceledException(stop); }
        }
        lock (gate) { Kept()[f.FullName] = new Entry(f.Length, f.LastWriteTimeUtc.Ticks, match); if (Kept().Count < Many || ++unsaved % 10 == 0) Save(); } // the file of very many demos is large, so it is not written after each one
        return match;
    }

    /// <summary>A demo has another name now. What was found in it stays known.</summary>
    public void Moved(string from, string to) { lock (gate) if (Kept().TryGetValue(from, out Entry? e)) { Kept().Remove(from); Kept()[to] = e; Save(); } }

    void Save()
    {
        Dictionary<string, Entry> all = Kept(); foreach (string gone in all.Keys.Where(k => !File.Exists(k)).ToList()) all.Remove(gone);
        foreach (string old in all.OrderByDescending(p => p.Value.Changed).Skip(MostKept).Select(p => p.Key).ToList()) all.Remove(old);
        var m = new Json.Map { ["Version"] = Version, ["Demos"] = new Json.List(all.Select(p => (object?)new Json.Map { ["File"] = p.Key, ["Size"] = p.Value.Size, ["Changed"] = p.Value.Changed.ToString(Numbers.Invariant), ["Match"] = p.Value.Match.ToJson() })) };
        try { Directory.CreateDirectory(at.StateFolder); SafeFile.Write(KeptFile, new UTF8Encoding(false).GetBytes(m.ToText())); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it is only faster with this file
    }

    // ---------- the owner ----------

    public DemoOwner OwnerOf(DemoMatch match) => DemoOwner.Find(match, manager.Accounts(), All);

    /// <summary>The Steam ID of the user, for Leetify. Empty if Steam does not say.</summary>
    public string OwnSteamId => manager.OwnSteamId();
}
