using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

public sealed record ClosedApp(string Title, string Path, IReadOnlyList<string> Starts, bool HadWindow);
public sealed record HiddenWindow(int Process, long Handle, bool Maximized);

/// <summary>
/// What has to be brought back. It is a file, so it still works if the window or the PC stopped without doing it. The PowerShell version uses
/// the same file.
/// </summary>
sealed class AppState
{
    public DateTime Boot { get; private init; } = Programs.BootTime();
    public List<ClosedApp> Apps { get; } = new();
    public List<string> Icons { get; } = new();
    public List<HiddenWindow> Windows { get; } = new();
    /// <summary>Says that the file was damaged, or null.</summary>
    public string? Damage { get; private init; }

    /// <summary>After a restart of the PC there are no old windows. Windows calculates this time again each time, so it can differ a little.</summary>
    public bool SameBoot => Math.Abs((Boot - Programs.BootTime()).TotalSeconds) < 60;

    /// <summary>A damaged file must not stop the benchmark. It is put aside.</summary>
    public static AppState Read(string file)
    {
        if (!File.Exists(file)) return new AppState();
        try { return Parse(File.ReadAllText(file)); }
        catch (FormatException)
        {
            string aside = file + ".damaged"; if (File.Exists(aside)) File.Delete(aside);
            File.Move(file, aside);
            return new AppState { Damage = $"The list of what was closed and hidden was damaged, so not everything could be brought back. Start your apps yourself, and look for hidden icons behind the arrow beside the clock. The damaged list is {aside}" };
        }
    }

    static AppState Parse(string text)
    {
        if (Json.Parse(text) is not Json.Map m || !DateTime.TryParse(m.Text("Boot"), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime boot)) throw new FormatException("The file has no start time in it");
        var s = new AppState { Boot = boot };
        foreach (Json.Map a in m.Items("Apps").Maps) if (a.Text("Path") is { Length: > 0 } path) s.Apps.Add(new ClosedApp(a.Text("Title") ?? path, path, a.Items("Starts").Texts.ToList(), a.Flag("HadWindow") ?? false));
        s.Icons.AddRange(m.Items("Icons").Texts);
        foreach (Json.Map w in m.Items("Windows").Maps) if (w.Number("Id") is double id && w.Number("Window") is double handle) s.Windows.Add(new HiddenWindow((int)id, (long)handle, w.Flag("Maximized") ?? false));
        return s;
    }

    /// <summary>Written beside the old file first, so a crash never leaves half a file. When nothing is left to do, the file is deleted.</summary>
    public void Save(string file)
    {
        if (Apps.Count == 0 && Icons.Count == 0 && Windows.Count == 0) { if (File.Exists(file)) File.Delete(file); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".new", new Json.Map
        {
            ["Boot"] = Boot.ToString("s", CultureInfo.InvariantCulture),
            ["Apps"] = new Json.List(Apps.Select(a => (object?)new Json.Map { ["Title"] = a.Title, ["Path"] = a.Path, ["Starts"] = new Json.List(a.Starts), ["HadWindow"] = a.HadWindow })),
            ["Icons"] = new Json.List(Icons),
            ["Windows"] = new Json.List(Windows.Select(w => (object?)new Json.Map { ["Id"] = w.Process, ["Window"] = w.Handle, ["Maximized"] = w.Maximized }))
        }.ToText());
        ResultFile.Replace(file + ".new", file);
    }
}
