using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>Something spoiled a run, for example another window. Such a run is repeated once.</summary>
public sealed class SpoiledRunException : Exception
{
    public SpoiledRunException(string message) : base(message) { }
}

public enum RunStep { None, Match, Flight, End }

/// <summary>Follows a run of the Dust2 map through CS2's console log.</summary>
public sealed class RunSteps
{
    bool match, flight;

    public RunStep Read(string line)
    {
        // Losing focus opens the pause menu, which stays open and would change the results.
        if (line.Contains("-> CSGO_GAME_UI_STATE_PAUSEMENU")) throw new SpoiledRunException("Another window took over and CS2 opened its pause menu");
        if (!match && line.Contains("VProfLite started")) { match = true; return RunStep.Match; }
        // The map runs this command in the same tick in which it starts the camera flight. It also runs it once while loading, so only
        // the one after the match has started counts.
        if (match && !flight && line.Contains("DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing")) { flight = true; return RunStep.Flight; }
        return flight && line.Contains("VProfLite stopped") ? RunStep.End : RunStep.None;
    }
}

/// <summary>Returns the complete lines that were added to a log file since the last time.</summary>
public sealed class LogReader
{
    readonly string file; readonly Decoder decoder = Encoding.UTF8.GetDecoder();
    long position; string rest = "";

    /// <summary>Everything that was read so far.</summary>
    public List<string> Lines { get; } = new();

    public LogReader(string file) { this.file = file; position = File.Exists(file) ? new FileInfo(file).Length : 0; }

    public IReadOnlyList<string> ReadNew()
    {
        if (!File.Exists(file)) return Array.Empty<string>();
        byte[] bytes; int n = 0;
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (s.Length <= position) return Array.Empty<string>();
            s.Seek(position, SeekOrigin.Begin); bytes = new byte[s.Length - position];
            for (int got; n < bytes.Length && (got = s.Read(bytes, n, bytes.Length - n)) > 0;) n += got;
        }
        position += n;
        var chars = new char[Encoding.UTF8.GetMaxCharCount(n)];
        string text = rest + new string(chars, 0, decoder.GetChars(bytes, 0, n, chars, 0));
        int cut = text.LastIndexOf('\n') + 1; rest = text.Substring(cut);
        List<string> lines = text.Substring(0, cut).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        Lines.AddRange(lines);
        return lines;
    }
}

/// <summary>A line of the timing table that CS2 prints when a match ends.</summary>
public sealed record VProfPart(string Part, double AvgMs, double P99Ms, int ActiveFrames, double ActiveAvgMs)
{
    static readonly Regex Line = new(@"\[VProf\]\s+(\S.*?)\s+(\d+\.\d+)\s+(\d+\.\d+)\s+(\d+)\s+(\d+\.\d+)\s+(\d+\.\d+)\s+\d+\.\d+", RegexOptions.CultureInvariant);

    public static List<VProfPart> Parse(IEnumerable<string> lines) => lines.Select(l => Line.Match(l)).Where(m => m.Success).Select(m =>
        new VProfPart(m.Groups[1].Value, Numbers.Parse(m.Groups[2].Value), Numbers.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value, Numbers.Invariant), Numbers.Parse(m.Groups[5].Value))).ToList();

    public static CsvTable ToTable(IEnumerable<VProfPart> parts)
    {
        var table = new CsvTable(); KeyValuePair<string, string> Cell(string name, string value) => new(name, value);
        foreach (VProfPart p in parts)
            table.Add(new[] { Cell("Part", p.Part), Cell("AvgMs", Numbers.Write(p.AvgMs)), Cell("P99Ms", Numbers.Write(p.P99Ms)), Cell("ActiveFrames", p.ActiveFrames.ToString(Numbers.Invariant)), Cell("ActiveAvgMs", Numbers.Write(p.ActiveAvgMs)) });
        return table;
    }
}

public static class ConsoleLog
{
    static readonly Regex Buffer = new(@"\bRT (\d+x\d+) ", RegexOptions.CultureInvariant);

    /// <summary>The first picture buffer CS2 creates has the full size. Later ones can be half or a quarter of it.</summary>
    public static string RenderSize(IEnumerable<string> lines) =>
        lines.Select(l => Buffer.Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "unknown";
}
