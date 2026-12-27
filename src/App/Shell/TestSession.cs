using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Shell;

/// <summary>How all tests of a plan ended.</summary>
sealed record SessionResult(bool Stopped, string? StoppedByInput, bool Moved, IReadOnlyList<string> Failed, IReadOnlyList<string> Problems);

/// <summary>
/// Runs the tests of a plan one after another, each in a process of its own. Meanwhile nothing in this process is active: it sleeps until the engine
/// writes a line or the user touches the mouse or keyboard.
/// </summary>
sealed class TestSession
{
    readonly IReadOnlyList<PlanStep> plan; readonly Dispatcher dispatcher; readonly string folder, stopName = "CS2Benchmark-" + Guid.NewGuid().ToString("N");
    readonly List<string> failed = new(), problems = new(); readonly HashSet<TestKind> failedTests = new(); readonly TaskCompletionSource<SessionResult> done = new();
    StopSignal? stop; RawInput? input; (int X, int Y) cursor; bool stopping, moved, told; string? byInput; int units;

    readonly int forgiven; int moves;
    /// <summary>How often the mouse was moved until now.</summary>
    public int Moves => moves;

    /// <param name="forgiven">How many movements do not end the tests.</param>
    public TestSession(IReadOnlyList<PlanStep> plan, Dispatcher dispatcher, int forgiven = 1)
    {
        this.forgiven = forgiven; this.plan = plan; this.dispatcher = dispatcher; folder = Path.Combine(Path.GetTempPath(), "cs2bench_" + Guid.NewGuid().ToString("N"));
    }

    /// <summary>A line for the log. The listener should only draw it when the window can be seen.</summary>
    public event Action<string>? Said;
    /// <summary>The text and the share of all tests that is done, between 0 and 1.</summary>
    public event Action<string, double>? Progressed;
    /// <summary>The mouse was moved once, and now is a moment between two runs to say so.</summary>
    public event Action? Warn;

    public bool IsStopping => stopping;

    public async Task<SessionResult> Run()
    {
        Directory.CreateDirectory(folder);
        using (stop = new StopSignal(stopName))
        using (input = new RawInput(forgiven))
        {
            cursor = WindowTools.CursorPosition(); input.Counted += c => dispatcher.BeginInvoke(new Action(() => Watch(c)));
            Efficiency.Quiet(true);
            try { for (int i = 0; i < plan.Count && !stopping; i++) await RunStep(i); }
            finally { Efficiency.Quiet(false); }
        }
        if (moved || byInput != null) WindowTools.MoveCursor(cursor.X, cursor.Y);
        try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only temporary files stay
        return new SessionResult(stopping, byInput, moved, failed, problems);
    }

    public void Stop() => Stop(false);

    void Stop(bool causedByInput)
    {
        if (stopping) return;
        stopping = true; stop?.Stop(causedByInput); Progressed?.Invoke("Stopping and putting your settings back ...", Share(0));
    }

    /// <summary>Looks at what the user did since the start. The first movement is only noted, everything beyond it stops all tests.</summary>
    void Watch(InputCounter c)
    {
        if (stopping) return;
        if (c.Exceeded)
        {
            byInput = c.Presses > 0 ? "a key, a click or the mouse wheel" : forgiven == 0 ? "a mouse movement" : forgiven == 1 ? "a second mouse movement" : $"more than {forgiven} mouse movements";
            Said?.Invoke($"Input detected: {byInput}. All tests are being stopped."); Stop(true);
        }
        else if (c.Moves > moves) { moves = c.Moves; moved = true; Said?.Invoke(InputCounter.Moved(moves, forgiven)); }
    }

    double Share(double inUnit) => (units + inUnit) / plan.Sum(s => s.Units);

    async Task RunStep(int index)
    {
        PlanStep step = plan[index]; int before = plan.Take(index).Sum(s => s.Units), begun = 0; string error = "";
        // Without good scored runs, a sensor run of the same test has nothing to explain.
        if (failedTests.Contains(step.Test)) { Said?.Invoke($"{step.Title} was skipped"); units = before + step.Units; return; }

        Said?.Invoke($"== {step.Title} =="); SayMoved();
        string request = Path.Combine(folder, $"{index}.json"); int code;
        try
        {
            File.WriteAllText(request, step.Request.ToText());
            code = await RunEngine(request, message => dispatcher.BeginInvoke(new Action(() =>
            {
                switch (message.Kind)
                {
                    case MessageKind.Unit: units = before + begun; begun++; Said?.Invoke(message.Text); if (!stopping) Progressed?.Invoke($"{step.Title}: {begun} of {step.Units}", Share(0)); break;
                    case MessageKind.Scored: Said?.Invoke(message.Text); SayMoved(); break;
                    case MessageKind.Problem: problems.Add(message.Text); Said?.Invoke(message.Text); break;
                    case MessageKind.Error: error = message.Text; break;
                    default: Said?.Invoke(message.Text); break;
                }
            })));
            await dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); // everything the engine said has arrived
        }
        catch (Exception e) { error = e.Message; code = (int)EngineExit.Failed; }

        units = before + step.Units;
        if (code == (int)EngineExit.ExtraRunFailed) failed.Add($"{step.Test}, {step.Request.Tools.LatencyProgram} run"); // its scored runs are fine
        else if (code != (int)EngineExit.Done && code != (int)EngineExit.Stopped)
        {
            Said?.Invoke(error.Length > 0 ? error : $"The test ended unexpectedly (code {code})");
            if (WasEndedFromOutside(code, error)) // it could not put anything back
            {
                problems.Add($"{step.Title} was ended by another program or by Windows."); List<string> lines;
                try { lines = await Task.Run(() => EngineChecks.CloseGameAndRepair(step.Request.Root)); } catch (Exception e) { lines = new() { $"Problem while putting back your settings: {e.Message}. Start this app again, it tries once more" }; }
                foreach (string line in lines) { problems.Add(line + "."); Said?.Invoke(line); }
            }
            if (!stopping) { failedTests.Add(step.Test); failed.Add(step.Title); }
        }
        Said?.Invoke("");
    }

    /// <summary>A test that fails always says why. The Task Manager ends a program with the same code, 1, but then there is no reason.</summary>
    internal static bool WasEndedFromOutside(int code, string error) => error.Length == 0 && code != (int)EngineExit.Done && code != (int)EngineExit.Stopped && code != (int)EngineExit.ExtraRunFailed || !Enum.IsDefined(typeof(EngineExit), code);

    void SayMoved() { if (moved && !told && !stopping) { told = true; Warn?.Invoke(); } }

    async Task<int> RunEngine(string request, Action<EngineMessage> heard)
    {
        var start = new ProcessStartInfo(typeof(TestSession).Assembly.Location, $"{EngineMain.Switch} \"{request}\" {stopName} {Process.GetCurrentProcess().Id}")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = new UTF8Encoding(false)
        };
        using var p = new Process { StartInfo = start, EnableRaisingEvents = true }; var ended = new TaskCompletionSource<bool>(); var read = new TaskCompletionSource<bool>();
        p.Exited += delegate { ended.TrySetResult(true); };
        p.OutputDataReceived += (_, e) => { if (e.Data == null) read.TrySetResult(true); else if (e.Data.Length > 0) heard(EngineMessage.Parse(e.Data)); };
        p.Start(); p.BeginOutputReadLine();
        await ended.Task; await Task.WhenAny(read.Task, Task.Delay(2000)); // a helper that still runs can hold the output open
        return p.ExitCode;
    }
}
