using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What the user wrote about a moment of a run. The second counts from the beginning of the measured part.</summary>
public sealed record MomentNote(int Run, double Second, string Text);

/// <summary>The notes about moments of the runs of a set. They are a file in the folder of the set, so they move with it and are gone with it.</summary>
public static class MomentNotes
{
    public const string FileName = "moments.json";
    public const int Longest = 200, Most = 500;
    /// <summary>Two notes that are closer than this are about the same frame.</summary>
    const double Same = 0.0005;

    /// <summary>Empty when there are none, or when the file cannot be read at this moment.</summary>
    public static List<MomentNote> Read(string folder)
    {
        string file = Path.Combine(folder, FileName); var all = new List<MomentNote>();
        try
        {
            if (!File.Exists(file) || Json.Parse(File.ReadAllText(file)) is not Json.Map m) return all;
            foreach (Json.Map n in m.Items("Notes").Maps)
                if (n.Number("Run") is double run && n.Number("Second") is double second && second >= 0 && Clean(n.Text("Text") ?? "") is { Length: > 0 } text && all.Count < Most) all.Add(new MomentNote((int)run, second, text));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { all.Clear(); }
        return all;
    }

    /// <summary>Without notes there is no file.</summary>
    public static void Write(string folder, IReadOnlyCollection<MomentNote> notes)
    {
        string file = Path.Combine(folder, FileName);
        if (notes.Count == 0) { if (File.Exists(file)) File.Delete(file); return; }
        var m = new Json.Map { ["Notes"] = new Json.List(notes.OrderBy(n => n.Run).ThenBy(n => n.Second).Select(n => (object?)new Json.Map { ["Run"] = (double)n.Run, ["Second"] = n.Second, ["Text"] = n.Text })) };
        Directory.CreateDirectory(folder); File.WriteAllText(file + ".new", m.ToText()); ResultFile.Replace(file + ".new", file);
    }

    /// <summary>The notes with this one written, replaced or, when its text is empty, taken away.</summary>
    public static List<MomentNote> With(IEnumerable<MomentNote> notes, int run, double second, string text)
    {
        List<MomentNote> all = notes.Where(n => n.Run != run || Math.Abs(n.Second - second) >= Same).ToList(); text = Clean(text);
        if (text.Length > 0 && all.Count < Most) all.Add(new MomentNote(run, second, text));
        return all;
    }

    /// <summary>The note about a moment of a run, or an empty text.</summary>
    public static string Of(IEnumerable<MomentNote> notes, int run, double second) => notes.FirstOrDefault(n => n.Run == run && Math.Abs(n.Second - second) < Same)?.Text ?? "";

    public static string Clean(string text) { string line = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); return line.Length > Longest ? line.Substring(0, Longest) : line; }
}
