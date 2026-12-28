using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>The name that the user wants for the file of a video. Signs such as {map} stand for something that is only known when it is recorded.</summary>
public static class VideoName
{
    public const int Longest = 100, LongestFile = 120;

    /// <summary>What the signs stand for in one video.</summary>
    public sealed record Facts
    {
        public string Map { get; init; } = "";
        public string Player { get; init; } = "";
        /// <summary>Such as "round 9" or "kills".</summary>
        public string What { get; init; } = "";
        public string Demo { get; init; } = "";
        public int Width { get; init; }
        public int Height { get; init; }
        public int Fps { get; init; }
        public DateTime Now { get; init; } = DateTime.Now;
    }

    /// <summary>What can be put into a name, and what it becomes.</summary>
    public static readonly IReadOnlyList<(string Sign, string About, Func<Facts, string> Text)> Parts = new (string, string, Func<Facts, string>)[]
    {
        ("{map}", "The map, such as Mirage", f => f.Map), ("{player}", "The player whose view is recorded", f => f.Player), ("{round}", "What is recorded: such as round 9, kills, rounds, match or clips", f => f.What), ("{date}", "The day of the recording, such as 2026-12-28", f => f.Now.ToString("yyyy-MM-dd", Numbers.Invariant)),
        ("{time}", "The time of the recording, such as 21-05-09", f => f.Now.ToString("HH-mm-ss", Numbers.Invariant)), ("{demo}", "The name of the demo file", f => f.Demo), ("{size}", "The size of the recording, such as 1920x1080", f => $"{f.Width}x{f.Height}"), ("{fps}", "Frames per second", f => $"{f.Fps}")
    };

    const string Refused = "<>:\"/\\|?*";
    static bool IsRefused(char c) => c < ' ' || Refused.IndexOf(c) >= 0;
    /// <summary>These belong to devices, whatever stands behind a dot.</summary>
    static bool IsDevice(string name) => Regex.IsMatch(name, @"^(?:con|prn|aux|nul|com\d|lpt\d)\s*(?:\.|\z)", RegexOptions.IgnoreCase);

    /// <summary>Why this name cannot be used, or null. An empty one is made by the app.</summary>
    public static string? Problem(string pattern)
    {
        pattern = pattern.Trim(); if (pattern.Length > Longest) return $"File name: use at most {Longest} signs";
        if (pattern.Any(IsRefused)) { string which = string.Join(" ", pattern.Where(c => c >= ' ' && IsRefused(c)).Distinct()); return which.Length > 0 ? $"File name: Windows does not allow {which}" : "File name: this sign is not possible"; }
        string rest = Regex.Replace(pattern, @"\{[^{}]*\}", m => Parts.Any(p => p.Sign.Equals(m.Value, StringComparison.OrdinalIgnoreCase)) ? "" : m.Value);
        if (Regex.Match(rest, @"\{[^{}]*\}") is { Success: true } unknown) return $"File name: {unknown.Value} is not known. There are {string.Join(" ", Parts.Select(p => p.Sign))}"; if (rest.IndexOfAny(new[] { '{', '}' }) >= 0) return "File name: { and } only stand around a word such as {map}";
        return pattern.EndsWith(".", StringComparison.Ordinal) ? "File name: it cannot end with a dot" : IsDevice(pattern) ? $"File name: Windows keeps {pattern} for itself" : null;
    }

    /// <summary>The name without the end for the kind of file. Empty when there is none, or when nothing of it is left. A player can be named with signs that no file can have, so these are left out.</summary>
    public static string Of(string pattern, Facts facts)
    {
        string name = pattern.Trim(); if (name.Length == 0) return ""; name = Regex.Replace(name, @"\{[^{}]*\}", m => Parts.FirstOrDefault(p => p.Sign.Equals(m.Value, StringComparison.OrdinalIgnoreCase)).Text?.Invoke(facts) ?? "");
        name = Regex.Replace(string.Concat(name.Where(c => !IsRefused(c))), @"\s+", " ").Trim(); if (name.Length > LongestFile) name = name.Substring(0, char.IsHighSurrogate(name[LongestFile - 1]) ? LongestFile - 1 : LongestFile); name = name.TrimEnd(' ', '.'); return IsDevice(name) ? "_" + name : name;
    }
}
