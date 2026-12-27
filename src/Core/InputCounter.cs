namespace Cs2Benchmark.Core;

/// <summary>
/// Counts what the user does during a test. A movement is over when the mouse was still for a second, and fewer than 5 counts are only the
/// sensor trembling. Nothing counts until the hands have left the mouse and keyboard for a second after the start, because the click on
/// Start itself must not end the test. Times are in milliseconds.
/// </summary>
public sealed class InputCounter
{
    public const int StillMs = 1000, Tremble = 5, LongestWaitMs = 10000;

    readonly object gate = new(); readonly long began;
    long last, lastMove = long.MinValue / 2, sum; bool counted, armed; int moves, presses;

    public InputCounter(long now) { began = now; last = now; }

    public int Moves { get { lock (gate) return moves; } }
    public int Presses { get { lock (gate) return presses; } }
    /// <summary>One movement is forgiven. The second one, or any key, click or turn of the wheel, ends the test.</summary>
    public bool Exceeded { get { lock (gate) return moves >= 2 || presses >= 1; } }

    bool Ready(long now)
    {
        if (!armed && (now - last >= StillMs || now - began >= LongestWaitMs)) armed = true;
        last = now; return armed;
    }

    /// <summary>Returns true when this was the beginning of a movement that counts.</summary>
    public bool Move(long now, int counts)
    {
        lock (gate)
        {
            if (!Ready(now)) return false;
            if (now - lastMove >= StillMs) { sum = 0; counted = false; }
            lastMove = now; sum += counts;
            if (counted || sum < Tremble) return false;
            counted = true; moves++; return true;
        }
    }

    /// <summary>Returns true when the key or click counts.</summary>
    public bool Press(long now)
    {
        lock (gate) { if (!Ready(now)) return false; presses++; return true; }
    }
}
