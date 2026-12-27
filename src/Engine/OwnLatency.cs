using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Measures DPCs, ISRs and hard page faults during the extra run. Either LatencyMon does it or our own program.</summary>
interface ILatencyMonitor : IDisposable
{
    /// <summary>Called before each try. What an earlier try measured does not count any more.</summary>
    void Prepare();
    void StartMeasuring();
    /// <summary>Starts it unless it already measures.</summary>
    void StartOnce();
    /// <summary>Does nothing when it is not measuring.</summary>
    void StopMeasuring();
    /// <summary>Writes "prefix-report.txt" and what else there is.</summary>
    void Save(string prefix);
    void Close();
}

/// <summary>Our own program for this. It takes one command per line and answers each one. When this program ends, its input ends too, and it stops its trace by itself.</summary>
sealed class OwnLatency : ILatencyMonitor
{
    const int Answer = 40000; // after a stop it reads all that is left of the trace, for which it has 30 seconds
    readonly Installation at; readonly string prefix; readonly StopSignal stop; Process? program; BlockingCollection<string> answers = new(); StringBuilder errors = new(); bool started, measuring;

    OwnLatency(Installation at, string prefix, StopSignal stop) { this.at = at; this.prefix = prefix; this.stop = stop; }

    /// <param name="prefix">Where its files go. It has to know that before it starts.</param>
    public static OwnLatency Open(Installation at, string prefix, StopSignal stop)
    {
        var own = new OwnLatency(at, prefix, stop);
        try { own.Launch(); return own; }
        catch { own.Close(); own.Dispose(); throw; } // not by force, which would leave its trace behind
    }

    static string Session(Installation at) => at.Session + "Latency";

    static ProcessStartInfo Command(Installation at, string arguments) => new(at.OwnLatency, $"{arguments} --session {Session(at)}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };

    void Launch()
    {
        started = measuring = false; BlockingCollection<string> said = answers = new(); StringBuilder wrong = errors = new();
        Process p = program = Process.Start(Command(at, $"--control --output \"{prefix}\"")) ?? throw new InvalidOperationException("The latency monitor could not be started");
        p.OutputDataReceived += (_, e) => { if (e.Data != null) said.Add(e.Data); else said.CompleteAdding(); }; p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (wrong) wrong.AppendLine(e.Data); };
        p.BeginOutputReadLine(); p.BeginErrorReadLine(); Expect("ready");
    }

    void Expect(string wanted)
    {
        var t = Stopwatch.StartNew(); string? said = null;
        while (!answers.TryTake(out said, 200))
        {
            stop.Check();
            if (answers.IsCompleted) { if (program!.WaitForExit(2000)) program.WaitForExit(); /* until its last words have arrived too */ string why; lock (errors) why = errors.ToString().Trim(); throw new InvalidOperationException($"The latency monitor ended by itself. {why}".Trim()); }
            if (t.ElapsedMilliseconds > Answer) throw new TimeoutException("The latency monitor does not answer");
        }
        if (said != wanted) throw new InvalidOperationException($"The latency monitor said: {said}");
    }

    void Tell(string command, string answer)
    {
        try { program!.StandardInput.WriteLine(command); } catch (IOException) { } // it has ended, and there is no answer. That error says why
        Expect(answer);
    }

    /// <summary>The program measures only once, so another try needs a new one. This is done before CS2 starts, because it takes a second.</summary>
    public void Prepare() { if (!started) return; Close(); Dispose(); Launch(); }

    public void StartMeasuring() { Tell("start", "started"); started = measuring = true; }
    public void StartOnce() { if (!started) StartMeasuring(); }
    public void StopMeasuring() { if (!measuring) return; measuring = false; if (!stop.IsStopped) Tell("stop", "stopped"); } // nothing is kept of a test that was stopped, and closing it is enough

    public void Save(string prefix)
    {
        if (prefix != this.prefix) throw new ArgumentException("The latency monitor writes only where it was told to at its start"); Tell("save", "saved");
        if (!File.Exists(prefix + "-report.txt")) throw new IOException("The latency monitor did not write its report");
    }

    public void Close()
    {
        if (program == null || program.HasExited) return;
        try { program.StandardInput.Close(); } catch (IOException) { } // it is ending in this moment
        if (program.WaitForExit(35000)) return;
        Programs.Kill(program); EndOld(at);
    }

    public void Dispose() { program?.Dispose(); program = null; }

    /// <summary>Ends a trace that stayed behind because the program was ended by force. It would cost FPS until Windows starts again. Null when there was none.</summary>
    public static string? EndOld(Installation at)
    {
        if (!File.Exists(at.OwnLatency)) return null;
        using Process p = Process.Start(Command(at, "--stop-session")) ?? throw new InvalidOperationException("cs2-latency could not be started");
        if (!p.WaitForExit(10000)) { Programs.Kill(p); throw new TimeoutException("cs2-latency does not answer"); }
        return p.StandardOutput.ReadToEnd().Contains("was ended") ? "An earlier test was interrupted. The trace of cs2-latency was still running and was ended" : null;
    }
}
