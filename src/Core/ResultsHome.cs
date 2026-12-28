using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>
/// Where the results are. That is the folder of the app, or another one that the user has chosen. The choice is a small file in the folder of the app. The copies of
/// the settings of CS2 always stay with the app, so they can be put back also when a drive with the results is gone.
/// </summary>
public static class ResultsHome
{
    public static string File(string home) => Path.Combine(home, "bin", "results-folder.txt");

    /// <summary>The folder with the results. When the chosen one is gone, it is that of the app, and <paramref name="problem"/> says so.</summary>
    public static string Of(string home, out string? problem)
    {
        problem = null; string file = File(home);
        try
        {
            if (!System.IO.File.Exists(file)) return home; string chosen = System.IO.File.ReadAllText(file).Trim(); if (chosen.Length == 0) return home;
            if (Directory.Exists(chosen)) return chosen; problem = $"The folder with your results was not found: {chosen}. Until it is there again, new results are saved in {home}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { problem = $"The folder with your results could not be read: {e.Message}"; }
        return home;
    }

    /// <summary>Uses another folder from the next start on. The folder of the app itself needs no file.</summary>
    public static void Use(string home, string folder)
    {
        if (Same(home, folder)) { System.IO.File.Delete(File(home)); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(File(home))!); System.IO.File.WriteAllText(File(home) + ".new", Path.GetFullPath(folder)); ResultFile.Replace(File(home) + ".new", File(home));
    }

    static string Full(string folder) => Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static bool Same(string a, string b) => Full(a).Equals(Full(b), StringComparison.OrdinalIgnoreCase);
    static bool IsIn(string inner, string outer) => (Full(inner) + Path.DirectorySeparatorChar).StartsWith(Full(outer) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    static readonly string[] Tables = { "results.csv", "dust2_results.csv", AppSettings.FileName };
    public static bool HasResults(string folder) => Tables.Take(2).Any(t => System.IO.File.Exists(Path.Combine(folder, t)));

    /// <summary>Why a folder cannot be used, or null.</summary>
    public static string? Problem(string now, string home, string folder)
    {
        if (Same(now, folder)) return "Your results are already in this folder.";
        if (!Same(home, folder) && (IsIn(folder, Path.Combine(home, "bin")) || SetFolders(now).Any(s => IsIn(folder, s)))) return "This folder belongs to the app or to one of your sets. Choose another one.";
        string test = Path.Combine(folder, "cs2-benchmark-test.tmp"); try { System.IO.File.WriteAllText(test, ""); System.IO.File.Delete(test); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Nothing can be saved in this folder: {e.Message}"; }
    }

    /// <summary>The folders with recordings. The folder of the app has others too.</summary>
    static IEnumerable<string> SetFolders(string root) => Directory.GetDirectories(root).Where(d => Path.GetFileName(d) is not ("bin" or "lib" or ".git") && new[] { "run*.csv", "*hwinfo*.csv", "*latencymon-report.txt", "note.txt", "pc.json" }.Any(p => Directory.EnumerateFiles(d, p).Any()));

    /// <summary>
    /// Copies the results and the settings to a folder without results. The old ones stay. Nothing there is replaced, and the tables come last, so a copy that was
    /// interrupted is not taken for a whole one.
    /// </summary>
    /// <returns>How many files were copied.</returns>
    public static int Copy(string from, string to)
    {
        if (HasResults(to)) throw new InvalidOperationException("There are results in this folder already"); int n = 0;
        void One(string file, string target) { string part = target + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(target)!); System.IO.File.Copy(file, part, true); if (System.IO.File.Exists(target)) System.IO.File.Delete(part); else System.IO.File.Move(part, target); n++; }
        foreach (string folder in SetFolders(from).ToList()) foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) One(file, Path.Combine(to, file.Substring(Full(from).Length + 1)));
        foreach (string table in Tables.Reverse()) if (System.IO.File.Exists(Path.Combine(from, table))) One(Path.Combine(from, table), Path.Combine(to, table));
        return n;
    }
}

/// <summary>Settings in a file of their own, to take them to another PC.</summary>
public static class SettingsFile
{
    /// <summary>What only fits to this PC and its user: the window, keys that Windows has encrypted for this user, the demo and player of the last test, a change that is being measured, the players of the last videos, and how fast it makes videos.</summary>
    static bool Stays(string key) => key.EndsWith("Key", StringComparison.Ordinal) || key is "WindowWidth" or "WindowHeight" or "Maximized" or "Testing" or "Paces" or "Turns" or "Looks";

    public static string Export(AppSettings s)
    {
        var all = (Json.Map)Json.Parse(s.ToText())!; foreach (string key in all.Keys.Where(Stays).ToList()) all.Remove(key);
        if (all.Child("Recording") is Json.Map r) r.Remove("Folder"); return all.ToText();
    }

    /// <summary>The settings of now with those of the file. What is not in it, or does not make sense, stays as it is.</summary>
    public static AppSettings Import(AppSettings now, string text)
    {
        if (Json.Parse(text) is not Json.Map file || !file.Has("AnimatedSky") || !file.Has("Graphs")) throw new FormatException("this file has no settings of CS2 Benchmark");
        var all = (Json.Map)Json.Parse(now.ToText())!; string? folder = all.Child("Recording")?.Text("Folder");
        foreach (string key in file.Keys.Where(k => !Stays(k) && file[k] != null).ToList()) all[key] = file[key];
        if (all.Child("Recording") is Json.Map r) { r.Remove("Folder"); if (folder != null) r["Folder"] = folder; }
        return AppSettings.Parse(all.ToText());
    }
}
