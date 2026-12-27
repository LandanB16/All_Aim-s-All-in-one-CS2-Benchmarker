using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Cs2Benchmark.Core;

/// <summary>A table with named columns, in the format of PowerShell's Import-Csv and Export-Csv.</summary>
public sealed class CsvTable
{
    /// <summary>One line. A column it does not have is empty.</summary>
    public sealed class Row : IReadOnlyDictionary<string, string>
    {
        readonly Dictionary<string, string> cells = new(StringComparer.OrdinalIgnoreCase);
        public string this[string column] { get => cells.TryGetValue(column, out string? v) ? v : ""; set => cells[column] = value; }
        public double? Number(string column) => Numbers.Read(this[column]);
        public IEnumerable<string> Keys => cells.Keys;
        public IEnumerable<string> Values => cells.Values;
        public int Count => cells.Count;
        public bool ContainsKey(string column) => cells.ContainsKey(column);
        public bool TryGetValue(string column, out string value) => cells.TryGetValue(column, out value!);
        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => cells.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public List<string> Columns { get; } = new();
    public List<Row> Rows { get; } = new();

    public bool HasColumn(string name) => Columns.Contains(name, StringComparer.OrdinalIgnoreCase);

    public Row Add(IEnumerable<KeyValuePair<string, string>> cells)
    {
        var row = new Row();
        foreach (var c in cells) { if (!HasColumn(c.Key)) Columns.Add(c.Key); row[c.Key] = c.Value; }
        Rows.Add(row);
        return row;
    }

    public static CsvTable Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>An empty table when the file does not exist.</summary>
    public static CsvTable ReadIfThere(string path) => File.Exists(path) ? Read(path) : new CsvTable();

    public static CsvTable Parse(string text)
    {
        var table = new CsvTable();
        List<string>? names = null;
        foreach (List<string> cells in Lines(text))
        {
            if (cells.Count == 1 && cells[0].Length == 0) continue; // an empty line
            if (names == null)
            {
                if (cells[0].StartsWith("#TYPE", StringComparison.Ordinal)) continue;
                names = cells; table.Columns.AddRange(cells.Where(c => c.Length > 0)); continue;
            }
            var row = new Row();
            for (int i = 0; i < names.Count && i < cells.Count; i++) if (names[i].Length > 0) row[names[i]] = cells[i];
            table.Rows.Add(row);
        }
        return table;
    }

    /// <summary>Splits text into lines and cells. A cell in quotes can hold commas, quotes and line breaks.</summary>
    static IEnumerable<List<string>> Lines(string text)
    {
        var cells = new List<string>(); var cell = new StringBuilder(); bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                cells.Add(cell.ToString()); cell.Clear();
                yield return cells; cells = new List<string>();
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || cells.Count > 0) { cells.Add(cell.ToString()); yield return cells; }
    }

    public string ToText()
    {
        var b = new StringBuilder();
        string Quote(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        b.Append(string.Join(",", Columns.Select(Quote))).Append("\r\n");
        foreach (Row r in Rows) b.Append(string.Join(",", Columns.Select(c => r.ContainsKey(c) ? Quote(r[c]) : ""))).Append("\r\n");
        return b.ToString();
    }

    /// <summary>Some of the rows for the clipboard. A spreadsheet puts text with tabs into its cells. Numbers get the decimal sign of Windows, or it would take 1.5 for a date.</summary>
    public string ToTabs(IEnumerable<Row> rows)
    {
        string sign = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        string Cell(Row r, string column) { string text = r[column]; return System.Text.RegularExpressions.Regex.IsMatch(text, @"^-?\d+\.\d+\z") && column is not "Driver" and not "Game" ? text.Replace(".", sign) : text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        return string.Concat(new[] { string.Join("\t", Columns) }.Concat(rows.Select(r => string.Join("\t", Columns.Select(c => Cell(r, c))))).Select(l => l + "\r\n"));
    }

    /// <summary>The file is on the drive when this returns. The results replace their old file right after it, and a PC that is being overclocked can crash in the next moment.</summary>
    public void Write(string path)
    {
        using var s = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var w = new StreamWriter(s, new UTF8Encoding(true)); w.Write(ToText()); w.Flush(); s.Flush(true);
    }
}
