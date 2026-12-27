using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Cs2Benchmark.Core;

/// <summary>
/// A small reader and writer for JSON. .NET Framework has none that fits, and a package would bring six more files.
/// Values are null, bool, double, string, <see cref="List"/> and <see cref="Map"/>. A whole number that is too long for a double, such as a
/// Steam ID, is a long.
/// </summary>
public static class Json
{
    public sealed class List : List<object?>
    {
        public List() { }
        public List(IEnumerable<object?> items) : base(items) { }
        public IEnumerable<Map> Maps => this.OfType<Map>();
        public IEnumerable<string> Texts => this.OfType<string>();
    }

    /// <summary>Keeps the order in which its values were added. Reading a value that is missing or of another kind gives null.</summary>
    public sealed class Map
    {
        readonly Dictionary<string, object?> values = new(StringComparer.Ordinal);
        readonly List<string> order = new();

        public IReadOnlyList<string> Keys => order;
        public object? this[string key]
        {
            get => values.TryGetValue(key, out object? v) ? v : null;
            set { if (!values.ContainsKey(key)) order.Add(key); values[key] = value; }
        }
        public bool Has(string key) => values.ContainsKey(key);
        public void Remove(string key) { if (values.Remove(key)) order.Remove(key); }
        public string? Text(string key) => this[key] as string;
        public double? Number(string key) => this[key] switch { double d => d, long l => l, int i => i, _ => null };
        /// <summary>A number that is a name, such as a Steam ID. It can be written with or without quotes.</summary>
        public string Id(string key) => this[key] switch { string s => s, long l => l.ToString(CultureInfo.InvariantCulture), double d => d.ToString("0", CultureInfo.InvariantCulture), _ => "" };
        public bool? Flag(string key) => this[key] is bool b ? b : null;
        public Map? Child(string key) => this[key] as Map;
        /// <summary>A list. PowerShell writes a list with one entry as the entry itself, so that is read as a list too.</summary>
        public List Items(string key) => this[key] switch { List l => l, null => new List(), var one => new List { one } };
        public string ToText() => Write(this);
    }

    public static object? Parse(string text)
    {
        var r = new Reader(text);
        object? value = r.Value(0);
        r.End();
        return value;
    }

    // ---------- reading ----------

    sealed class Reader
    {
        const int Deepest = 100;
        readonly string s; int at;
        public Reader(string text) { s = text; if (s.Length > 0 && s[0] == '\uFEFF') at = 1; }

        FormatException Wrong(string what) => new($"This is not valid JSON: {what} at character {at + 1}");
        void Space() { while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\r' || s[at] == '\n')) at++; }
        public void End() { Space(); if (at < s.Length) throw Wrong($"unexpected '{s[at]}'"); }
        void Expect(char c) { if (at >= s.Length || s[at] != c) throw Wrong($"'{c}' is missing"); at++; }

        public object? Value(int depth)
        {
            if (depth > Deepest) throw Wrong("too many levels");
            Space();
            if (at >= s.Length) throw Wrong("the text ends too early");
            switch (s[at])
            {
                case '{': return Object(depth);
                case '[': return Array(depth);
                case '"': return Text();
                case 't': return Word("true", true);
                case 'f': return Word("false", false);
                case 'n': return Word("null", null);
                default: return Number();
            }
        }

        object? Word(string word, object? value)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) throw Wrong("an unknown word");
            at += word.Length; return value;
        }

        object Number()
        {
            int from = at;
            while (at < s.Length && (s[at] is >= '0' and <= '9' or '-' or '+' or '.' or 'e' or 'E')) at++;
            if (at - from > 15 && long.TryParse(s.Substring(from, at - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) return l;
            if (at == from || !double.TryParse(s.Substring(from, at - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) { at = from; throw Wrong("a value is missing"); }
            return d;
        }

        Map Object(int depth)
        {
            var map = new Map(); at++; Space();
            if (at < s.Length && s[at] == '}') { at++; return map; }
            while (true)
            {
                Space(); string key = Text(); Space(); Expect(':');
                map[key] = Value(depth + 1); Space();
                if (at < s.Length && s[at] == ',') { at++; continue; }
                Expect('}'); return map;
            }
        }

        List Array(int depth)
        {
            var list = new List(); at++; Space();
            if (at < s.Length && s[at] == ']') { at++; return list; }
            while (true)
            {
                list.Add(Value(depth + 1)); Space();
                if (at < s.Length && s[at] == ',') { at++; continue; }
                Expect(']'); return list;
            }
        }

        string Text()
        {
            Expect('"');
            var b = new StringBuilder();
            while (true)
            {
                if (at >= s.Length) throw Wrong("a text does not end");
                char c = s[at++];
                if (c == '"') return b.ToString();
                if (c != '\\') { b.Append(c); continue; }
                if (at >= s.Length) throw Wrong("a text does not end");
                switch (s[at++])
                {
                    case '"': b.Append('"'); break;
                    case '\\': b.Append('\\'); break;
                    case '/': b.Append('/'); break;
                    case 'b': b.Append('\b'); break;
                    case 'f': b.Append('\f'); break;
                    case 'n': b.Append('\n'); break;
                    case 'r': b.Append('\r'); break;
                    case 't': b.Append('\t'); break;
                    case 'u':
                        if (at + 4 > s.Length || !ushort.TryParse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort u)) throw Wrong("a character code is damaged");
                        b.Append((char)u); at += 4; break;
                    default: throw Wrong("an unknown character after \\");
                }
            }
        }
    }

    // ---------- writing ----------

    public static string Write(object? value) { var b = new StringBuilder(); Write(b, value, 0); return b.ToString(); }

    static void Write(StringBuilder b, object? value, int level)
    {
        string Indent(int l) => "\r\n" + new string(' ', 2 * l);
        switch (value)
        {
            case null: b.Append("null"); break;
            case bool x: b.Append(x ? "true" : "false"); break;
            case string x: WriteText(b, x); break;
            case long x: b.Append(x.ToString(CultureInfo.InvariantCulture)); break;
            case Map m:
                if (m.Keys.Count == 0) { b.Append("{}"); break; }
                b.Append('{');
                for (int i = 0; i < m.Keys.Count; i++) { if (i > 0) b.Append(','); b.Append(Indent(level + 1)); WriteText(b, m.Keys[i]); b.Append(": "); Write(b, m[m.Keys[i]], level + 1); }
                b.Append(Indent(level)).Append('}'); break;
            case List l:
                if (l.Count == 0) { b.Append("[]"); break; }
                b.Append('[');
                for (int i = 0; i < l.Count; i++) { if (i > 0) b.Append(','); b.Append(Indent(level + 1)); Write(b, l[i], level + 1); }
                b.Append(Indent(level)).Append(']'); break;
            case IConvertible x:
                double d = x.ToDouble(CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) throw new ArgumentException("JSON has no way to write this number");
                b.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
            default: throw new ArgumentException("JSON cannot hold a " + value.GetType().Name);
        }
    }

    static void WriteText(StringBuilder b, string text)
    {
        b.Append('"');
        foreach (char c in text)
            switch (c)
            {
                case '"': b.Append("\\\""); break;
                case '\\': b.Append("\\\\"); break;
                case '\n': b.Append("\\n"); break;
                case '\r': b.Append("\\r"); break;
                case '\t': b.Append("\\t"); break;
                default: if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else b.Append(c); break;
            }
        b.Append('"');
    }
}
