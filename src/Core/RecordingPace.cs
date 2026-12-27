using System;
using System.Collections.Generic;

namespace Cs2Benchmark.Core;

/// <summary>
/// How long a recording takes. Nothing says it while CS2 records, but the same PC needs about as long as last time for each second of video with the same recorder, size and FPS.
/// </summary>
public static class RecordingPace
{
    const double Start = 40; // seconds that CS2 takes to start, for each piece

    public static string KeyOf(VideoRequest r) => $"{r.Recorder} {r.Width}x{r.Height} {r.Fps}";

    /// <param name="took">Seconds from the button to the finished file.</param>
    /// <param name="video">Seconds of the video.</param>
    /// <returns>Seconds of work for one second of video. Null when the video is too short to say anything.</returns>
    public static double? Of(double took, double video, int pieces) => video >= 5 && took > 0 ? Math.Max(0.1, (took - Start * pieces) / video) : null;

    /// <summary>What is said while it runs. Empty when no such video was made before.</summary>
    public static string Left(double? pace, double video, int pieces, double running)
    {
        if (pace is not double p) return ""; double left = Start * pieces + p * video - running;
        return left < 0 ? " It takes longer than last time." : left < 60 ? " Less than a minute left, if it is as fast as last time." : $" About {Numbers.Show(Math.Ceiling(left / 60), "0")} min left, if it is as fast as last time.";
    }
}
