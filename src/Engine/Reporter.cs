using System;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Tells the window what happens, and runs the cleanup steps.</summary>
public sealed class Reporter
{
    readonly Action<EngineMessage> send;
    public Reporter(Action<EngineMessage> send) => this.send = send;

    public void Say(string text) => send(new EngineMessage(MessageKind.Text, text));
    public void Unit(string text) => send(new EngineMessage(MessageKind.Unit, text));
    public void Scored(string text) => send(new EngineMessage(MessageKind.Scored, text));
    public void Problem(string text) => send(new EngineMessage(MessageKind.Problem, text));
    public void Error(string text) => send(new EngineMessage(MessageKind.Error, text));

    /// <summary>Runs one cleanup step. If it fails, this says so and lets the other steps run.</summary>
    public void Safely(string what, Action step)
    {
        try { step(); }
        catch (Exception e) { Problem($"Problem while {what}: {e.Message}"); }
    }
}
