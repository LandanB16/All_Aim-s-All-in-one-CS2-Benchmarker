using System;
using System.IO;
using System.Text;

namespace Cs2Benchmark.Engine;

/// <summary>Reads how long a finished video is, because CS Demo Manager also calls it done when CS2 was closed too early.</summary>
public static class FilmFile
{
    /// <summary>The length of an MP4 or MOV file in seconds, or null when it cannot be told.</summary>
    public static double? Seconds(string file)
    {
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (!Find(s, s.Length, "moov", out long end) || !Find(s, end, "mvhd", out _)) return null;
            bool wide = s.ReadByte() == 1; s.Seek(3 + (wide ? 16 : 8), SeekOrigin.Current); long scale = Number(s, 4), length = Number(s, wide ? 8 : 4); return scale > 0 && length > 0 ? (double)length / scale : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } // the video itself is there
    }

    /// <summary>Such a file is made of boxes, each with its size and its name. This goes to the inside of the next one with a name.</summary>
    static bool Find(Stream s, long end, string name, out long inside)
    {
        for (inside = 0; s.Position + 8 <= end;)
        {
            long start = s.Position, size = Number(s, 4); var sign = new byte[4]; if (s.Read(sign, 0, 4) < 4) return false; if (size == 1) size = Number(s, 8); else if (size == 0) size = end - start; // up to the end
            if (size < 8 || start + size > end) return false; if (Encoding.ASCII.GetString(sign) == name) { inside = start + size; return true; }
            s.Position = start + size;
        }
        return false;
    }

    static long Number(Stream s, int bytes) { long n = 0; for (int i = 0; i < bytes; i++) n = n << 8 | (s.ReadByte() is >= 0 and int b ? (long)b : throw new EndOfStreamException()); return n; }
}
