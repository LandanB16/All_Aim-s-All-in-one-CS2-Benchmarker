using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Cs2Benchmark.Core;

/// <summary>One presented frame. Times are in milliseconds, missing values are NaN.</summary>
public struct Frame
{
    public double Time, FrameTime, CpuBusy, GpuBusy, Latency;
    public string Chain, Mode;
}

/// <summary>Reads the recordings of PresentMon.</summary>
public static class FrameLog
{
    /// <summary>The PC's own millisecond counter. Older recordings have <see cref="RelativeTime"/> instead.</summary>
    public const string CounterTime = "CPUStartQPCTimeInMs";
    public const string RelativeTime = "TimeInMs";

    public static Frame[] Read(string path)
    {
        string header;
        using (var reader = new StreamReader(OpenShared(path))) header = reader.ReadLine() ?? "";
        return Read(path, Array.IndexOf(header.Split(','), CounterTime) >= 0 ? CounterTime : RelativeTime);
    }

    /// <summary>Reads every complete frame. <paramref name="timeColumn"/> is the column that places a frame in time.</summary>
    public static Frame[] Read(string path, string timeColumn)
    {
        using var stream = OpenShared(path);
        var lines = new LineReader(stream);
        if (!lines.Next()) throw new InvalidDataException("The recording is empty: " + path);

        string[] names = lines.Text().TrimStart('\uFEFF').Split(',');
        int Column(string name, bool required)
        {
            int i = Array.IndexOf(names, name);
            if (i < 0 && required) throw new InvalidDataException($"Column {name} is missing in {path}");
            return i;
        }
        int time = Column(timeColumn, true), frameTime = Column("MsBetweenPresents", true), chain = Column("SwapChainAddress", true), mode = Column("PresentMode", true);
        int cpu = Column("MsCPUBusy", false), gpu = Column("MsGPUBusy", false), latency = Column("MsPCLatency", false);

        var frames = new List<Frame>(1 << 17);
        var texts = new TextCache();
        while (lines.Next())
        {
            if (lines.Split() < names.Length) continue; // the last line can be cut off when the recording stops
            var f = new Frame
            {
                Time = lines.Number(time), FrameTime = lines.Number(frameTime),
                CpuBusy = lines.Number(cpu), GpuBusy = lines.Number(gpu), Latency = lines.Number(latency)
            };
            if (double.IsNaN(f.Time) || double.IsNaN(f.FrameTime)) continue;
            f.Chain = texts.Get(lines, chain);
            f.Mode = texts.Get(lines, mode);
            frames.Add(f);
        }
        return frames.ToArray();
    }

    /// <summary>The frames of the busiest swap chain between two times, in order.</summary>
    public static Frame[] Window(Frame[] frames, double from, double to)
    {
        var count = new Dictionary<string, int>();
        foreach (Frame f in frames)
            if (f.Time >= from && f.Time <= to) { count.TryGetValue(f.Chain, out int n); count[f.Chain] = n + 1; }

        string? main = null;
        foreach (var pair in count) if (main == null || pair.Value > count[main]) main = pair.Key;
        return Array.FindAll(frames, f => f.Chain == main && f.Time >= from && f.Time <= to);
    }

    static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);

    /// <summary>A recording has a hundred thousand lines, so they are read as bytes and nothing is copied that is not needed.</summary>
    sealed class LineReader
    {
        static readonly double[] Powers = MakePowers();
        readonly Stream stream;
        readonly List<int> starts = new();
        byte[] buffer = new byte[1 << 20];
        int filled, next, start, end;
        bool finished;

        public LineReader(Stream stream) => this.stream = stream;

        static double[] MakePowers()
        {
            var p = new double[23];
            p[0] = 1;
            for (int i = 1; i < p.Length; i++) p[i] = p[i - 1] * 10;
            return p;
        }

        public bool Next()
        {
            int search = next;
            while (true)
            {
                int at = Array.IndexOf(buffer, (byte)'\n', search, filled - search);
                if (at >= 0) { SetLine(next, at); next = at + 1; return true; }
                search = filled;
                if (finished)
                {
                    if (next >= filled) return false;
                    SetLine(next, filled); next = filled; return true;
                }
                search -= next;
                Fill();
            }
        }

        void SetLine(int from, int to)
        {
            start = from;
            end = to > from && buffer[to - 1] == '\r' ? to - 1 : to;
        }

        void Fill()
        {
            Array.Copy(buffer, next, buffer, 0, filled - next);
            filled -= next; next = 0;
            if (filled == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
            int n = stream.Read(buffer, filled, buffer.Length - filled);
            if (n == 0) finished = true; else filled += n;
        }

        public string Text() => Encoding.UTF8.GetString(buffer, start, end - start);

        /// <summary>Finds where each cell begins, and returns how many there are.</summary>
        public int Split()
        {
            starts.Clear(); starts.Add(start);
            for (int i = start; i < end; i++) if (buffer[i] == ',') starts.Add(i + 1);
            starts.Add(end + 1);
            return starts.Count - 1;
        }

        public (int From, int Length) Cell(int column) => (starts[column], starts[column + 1] - 1 - starts[column]);

        public byte[] Bytes => buffer;

        /// <summary>
        /// Digits with a decimal point, which is what PresentMon writes, are calculated directly. The result is exact, because both the digits
        /// and the power of ten fit into a double. Everything else goes the normal way.
        /// </summary>
        public double Number(int column)
        {
            if (column < 0) return double.NaN;
            (int from, int length) = Cell(column);
            long digits = 0; int count = 0, decimals = -1, i = from, to = from + length; bool any = false;
            bool negative = i < to && buffer[i] == '-'; if (negative) i++;
            for (; i < to; i++)
            {
                byte c = buffer[i];
                if (c >= '0' && c <= '9') { any = true; digits = digits * 10 + (c - '0'); if (digits != 0) count++; if (decimals >= 0) decimals++; if (count > 15) return Slow(from, length); }
                else if (c == '.' && decimals < 0) decimals = 0;
                else return Slow(from, length);
            }
            if (!any || decimals > 22) return Slow(from, length);
            double value = decimals > 0 ? digits / Powers[decimals] : digits;
            return negative ? -value : value;
        }

        double Slow(int from, int length) =>
            double.TryParse(Encoding.UTF8.GetString(buffer, from, length), System.Globalization.NumberStyles.Float, Numbers.Invariant, out double v) ? v : double.NaN;
    }

    /// <summary>The same few texts come back in every line, so each one is only made once.</summary>
    sealed class TextCache
    {
        readonly List<(byte[] Bytes, string Text)> known = new();

        public string Get(LineReader lines, int column)
        {
            (int from, int length) = lines.Cell(column);
            byte[] all = lines.Bytes;
            foreach (var k in known)
            {
                if (k.Bytes.Length != length) continue;
                int i = 0; while (i < length && k.Bytes[i] == all[from + i]) i++;
                if (i == length) return k.Text;
            }
            var bytes = new byte[length]; Array.Copy(all, from, bytes, 0, length);
            string text = Encoding.UTF8.GetString(bytes);
            known.Add((bytes, text));
            return text;
        }
    }
}
