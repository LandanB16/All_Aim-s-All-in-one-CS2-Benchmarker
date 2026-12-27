using System.Collections.Generic;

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

    /// <summary>For <see cref="Forgiven"/>: only keys, clicks and the wheel end a test.</summary>
    public const int AnyMovement = -1;
    /// <summary>How many movements do not end the test.</summary>
    public int Forgiven { get; }
    /// <summary>What can be chosen in the settings.</summary>
    public static readonly IReadOnlyList<int> Choices = new[] { 0, 1, 3, AnyMovement };

    public InputCounter(long now, int forgiven = 1) { began = now; last = now; Forgiven = forgiven; }

    /// <summary>What the user has to know before a test, after "Take your hands off".</summary>
    public static string Rule(int forgiven) => forgiven switch
    {
        AnyMovement => "Mouse movements are only noted. Any key, click or turn of the wheel stops all tests.", 0 => "Any mouse movement, key, click or turn of the wheel stops all tests.",
        1 => "One small mouse movement is forgiven. The second one, or any key, click or turn of the wheel, stops all tests.", _ => $"{forgiven} small mouse movements are forgiven. One more, or any key, click or turn of the wheel, stops all tests."
    };

    /// <summary>What is said after a movement that was forgiven.</summary>
    public static string Moved(int moves, int forgiven)
    {
        string what = moves == 1 ? "The mouse was moved." : $"The mouse was moved {moves} times."; int left = forgiven - moves;
        return forgiven == AnyMovement ? $"{what} Any key or click ends the test." : left > 0 ? $"{what} {left} more {(left == 1 ? "is" : "are")} forgiven. Any key or click ends the test." : $"{what} One more movement, or any key or click, ends the test.";
    }

    public int Moves { get { lock (gate) return moves; } }
    public int Presses { get { lock (gate) return presses; } }
    /// <summary>At first one movement is forgiven. The second one, or any key, click or turn of the wheel, ends the test.</summary>
    public bool Exceeded { get { lock (gate) return presses >= 1 || Forgiven != AnyMovement && moves > Forgiven; } }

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
