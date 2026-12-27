using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>Logs every sensor of the PC while a test runs. Either HWiNFO64 does it or our own program, in the same format.</summary>
interface ISensorLog
{
    /// <summary>Runs a test while it logs into this file. It has ended when this comes back, whatever happened.</summary>
    T During<T>(string csv, Func<T> test);
}

/// <summary>Our own program for this. It has a command line, so there are no settings to change and to put back. When this program ends, its input ends too, and it stops by itself.</summary>
sealed class OwnSensors : ISensorLog
{
    const int Opening = 60000, Closing = 20000; // it needs up to 15 seconds to find all the hardware, and it only listens after that
    readonly Installation at; readonly Reporter report; readonly StopSignal stop;
    public OwnSensors(Installation at, Reporter report, StopSignal stop) { this.at = at; this.report = report; this.stop = stop; }

    public static IEnumerable<string> Problems(Installation at)
    {
        if (!File.Exists(at.OwnSensors)) yield return $"Not found: {at.OwnSensors}";
        if (!HasDriver(at)) yield return "Our own sensor log needs the driver PawnIO, which you get at https://pawnio.eu";
    }

    /// <summary>Its setup can write into the part of the registry for programs with 32 bits too.</summary>
    internal static bool HasDriver(Installation at) => new[] { RegistryView.Registry64, RegistryView.Registry32 }.Any(view =>
    {
        using RegistryKey all = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view); using RegistryKey? k = all.OpenSubKey(at.SensorDriver); return k != null;
    });

    public T During<T>(string csv, Func<T> test)
    {
        var start = new ProcessStartInfo(at.OwnSensors, $"--control --output \"{csv}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        using Process p = Process.Start(start) ?? throw new InvalidOperationException("cs2-sensors could not be started");
        Task<string> errors = p.StandardError.ReadToEndAsync(); T result;
        try
        {
            WaitForLog(p, errors); result = test();
            if (p.HasExited) throw new SpoiledRunException($"cs2-sensors ended during the test. {Said(errors)}".Trim().TrimEnd('.'));
        }
        finally { report.Safely("closing cs2-sensors", () => Close(p)); }
        if (Said(errors) is { Length: > 0 } warning) report.Problem($"cs2-sensors says: {warning}"); // for example that it cannot read a part of the PC
        return result;
    }

    void WaitForLog(Process p, Task<string> errors)
    {
        Task<string?> said = p.StandardOutput.ReadLineAsync(); var t = Stopwatch.StartNew();
        while (!said.Wait(200)) { stop.Check(); if (t.ElapsedMilliseconds > Opening) throw new TimeoutException("cs2-sensors did not start its log"); }
        if (said.Result != "logging") throw new InvalidOperationException(said.Result == null ? $"cs2-sensors ended by itself. {Said(errors)}".Trim() : $"cs2-sensors said: {said.Result}");
    }

    /// <summary>What it wrote as an error. All of it is known only when it has ended.</summary>
    static string Said(Task<string> errors) => errors.Wait(2000) ? errors.Result.Trim() : "";

    static void Close(Process p)
    {
        if (p.HasExited) return;
        try { p.StandardInput.WriteLine("stop"); p.StandardInput.Close(); } catch (IOException) { } // it is ending in this moment
        if (!p.WaitForExit(Closing)) { Programs.Kill(p); throw new TimeoutException(p.WaitForExit(5000) ? "it did not answer and was ended by force" : "it did not end"); }
        if (p.ExitCode != 0) throw new InvalidOperationException("it could not finish its log");
    }
}
