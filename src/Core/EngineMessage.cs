using System;

namespace Cs2Benchmark.Core;

public enum MessageKind
{
    /// <summary>A line for the log.</summary>
    Text,
    /// <summary>The next start of the game begins.</summary>
    Unit,
    /// <summary>A scored run is finished.</summary>
    Scored,
    /// <summary>A cleanup step failed. The user has to know about it at the end.</summary>
    Problem,
    /// <summary>The test ended with this error.</summary>
    Error
}

/// <summary>A line that the engine writes for the window.</summary>
public readonly record struct EngineMessage(MessageKind Kind, string Text)
{
    public string ToLine() => $"{Kind}|{Text.Replace("\r", "").Replace('\n', '\v')}";

    /// <summary>Everything that is not a message is shown as it is.</summary>
    public static EngineMessage Parse(string line)
    {
        int cut = line.IndexOf('|');
        return cut > 0 && char.IsLetter(line[0]) && Enum.TryParse(line.Substring(0, cut), out MessageKind kind) && Enum.IsDefined(typeof(MessageKind), kind)
            ? new EngineMessage(kind, line.Substring(cut + 1).Replace('\v', '\n')) : new EngineMessage(MessageKind.Text, line);
    }
}

/// <summary>How the engine ended.</summary>
public enum EngineExit { Done = 0, Failed = 1, ExtraRunFailed = 2, Stopped = 3 }
