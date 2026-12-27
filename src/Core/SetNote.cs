using System;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What the user wrote about a set, for example what was changed on the PC before it. It is a text file in the folder of the set.</summary>
public static class SetNote
{
    public const string FileName = "note.txt";
    public const int Longest = 200;

    static string File(string root, TestKind test, string label) => Path.Combine(BenchPlan.Folder(root, test, label), FileName);

    /// <summary>Empty when there is none, or when it cannot be opened at this moment.</summary>
    public static string Read(string root, TestKind test, string label)
    {
        string file = File(root, test, label);
        try { return System.IO.File.Exists(file) ? Clean(System.IO.File.ReadAllText(file)) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>An empty text removes the note.</summary>
    public static void Write(string root, TestKind test, string label, string text)
    {
        string file = File(root, test, label); text = Clean(text);
        if (text.Length == 0) { if (System.IO.File.Exists(file)) System.IO.File.Delete(file); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!); System.IO.File.WriteAllText(file + ".new", text); ResultFile.Replace(file + ".new", file);
    }

    static string Clean(string text) { string line = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); return line.Length > Longest ? line.Substring(0, Longest) : line; }

    /// <summary>Whether every word that is looked for is in the name or in the note of a set.</summary>
    public static bool Fits(string search, string label, string note) => search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(w => label.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 || note.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
}
