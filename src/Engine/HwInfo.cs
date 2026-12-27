using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Runs a test while HWiNFO64 logs every sensor. The free version has no command line for this, so its buttons are pressed. Reading 300 sensors
/// four times a second costs CPU time. That is why these runs never count.
/// </summary>
sealed class HwInfo : ISensorLog
{
    const int PollMs = 250;
    const int ModeList = 2746, StartButton = 1, LogButton = 1437, SaveButton = 1, FileName = 1001; // numbers of HWiNFO64's controls
    static readonly Encoding Ansi = Encoding.GetEncoding(1252);

    readonly Installation at; readonly Reporter report; readonly StopSignal? stop;
    public HwInfo(Installation at, Reporter report, StopSignal? stop = null) { this.at = at; this.report = report; this.stop = stop; }

    static bool IsOpen => Programs.IsRunning("HWiNFO64");

    public static IEnumerable<string> Problems(Installation at)
    {
        if (!File.Exists(at.HwInfo)) yield return $"Not found: {at.HwInfo}";
        else if (!File.Exists(at.HwInfoSettings)) yield return "HWiNFO64 has no settings yet. Start it once and close it";
    }

    // ---------- its settings ----------

    static void Reg(string arguments)
    {
        using Process p = Programs.StartHidden("reg.exe", arguments);
        if (!p.WaitForExit(30000)) { Programs.Kill(p); throw new TimeoutException($"Windows did not finish: reg {arguments}"); }
        if (p.ExitCode != 0) throw new InvalidOperationException($"Windows could not run: reg {arguments}");
    }

    bool HasKey(string below = "") { using RegistryKey? k = Registry.CurrentUser.OpenSubKey(at.HwInfoKey + below); return k != null; }

    /// <summary>The settings for the test: fast polling, no time limit for the log, and a window that is not on top.</summary>
    internal static string ForLogging(string text)
    {
        var fresh = new (string Name, int Value)[] { ("SensorInterval", PollMs), ("SensorLogMaxTime", 0), ("SensorsTopmost", 0), ("SensorsOnly", 1), ("OpenSystemSummary", 0), ("AutoUpdate", 0) };
        foreach (var f in fresh) text = Regex.Replace(text, $@"(?m)^{f.Name}=.*\r?\n?", "");
        string lines = string.Concat(fresh.Select(f => $"{f.Name}={f.Value}\r\n"));
        if (!Regex.IsMatch(text, @"(?m)^\[Settings\]")) text = "[Settings]\r\n" + text;
        return new Regex(@"(?m)^\[Settings\][ \t]*(\r?\n|$)").Replace(text, "[Settings]\r\n" + lines, 1);
    }

    /// <summary>HWiNFO64 only logs the sensors that are switched on. Without its sensor list it uses all of them.</summary>
    internal void UseLogSettings()
    {
        RestoreSettings();
        string fresh = at.HwInfoBackup + ".new";
        if (Directory.Exists(fresh)) SafeFile.Discard(fresh);
        Directory.CreateDirectory(fresh); SafeFile.Copy(at.HwInfoSettings, Path.Combine(fresh, "HWiNFO64.INI"));
        bool hasKey = HasKey();
        if (hasKey) { string saved = Path.Combine(fresh, "HWiNFO64.reg"); Reg($"export \"HKCU\\{at.HwInfoKey}\" \"{saved}\" /y"); SafeFile.Flush(saved); }
        SafeFile.MoveFolder(fresh, at.HwInfoBackup); // from here on the copy is complete
        SafeFile.Write(at.HwInfoSettings, Ansi.GetBytes(ForLogging(File.ReadAllText(at.HwInfoSettings, Ansi))));
        if (hasKey && HasKey(@"\Sensors")) Reg($"delete \"HKCU\\{at.HwInfoKey}\\Sensors\" /f");
    }

    /// <summary>Puts the user's own settings back. HWiNFO64 must be closed, because it can write its settings when it ends.</summary>
    internal void RestoreSettings()
    {
        if (!Directory.Exists(at.HwInfoBackup)) return;
        SafeFile.Copy(Path.Combine(at.HwInfoBackup, "HWiNFO64.INI"), at.HwInfoSettings);
        string saved = Path.Combine(at.HwInfoBackup, "HWiNFO64.reg");
        if (HasKey()) Reg($"delete \"HKCU\\{at.HwInfoKey}\" /f");
        if (File.Exists(saved)) Reg($"import \"{saved}\"");
        SafeFile.Discard(at.HwInfoBackup);
    }

    /// <summary>
    /// Repairs the settings if a crash or power cut ended an earlier test. The user may have changed HWiNFO64 since then, so the current settings
    /// are kept in a dated folder. Returns a message, or null when there was nothing to do.
    /// </summary>
    public string? Repair()
    {
        if (!Directory.Exists(at.HwInfoBackup)) return null;
        if (IsOpen) return "An earlier test was interrupted, and your own HWiNFO64 settings still have to be put back. Close HWiNFO64 first";
        string kept = Path.Combine(at.StateFolder, $"hwinfo-replaced-{DateTime.Now:yyyy-MM-dd_HHmmss}"); Directory.CreateDirectory(kept);
        if (File.Exists(at.HwInfoSettings)) SafeFile.Copy(at.HwInfoSettings, Path.Combine(kept, "HWiNFO64.INI"));
        if (HasKey()) Reg($"export \"HKCU\\{at.HwInfoKey}\" \"{Path.Combine(kept, "HWiNFO64.reg")}\" /y");
        RestoreSettings();
        return $"An earlier test was interrupted. Your HWiNFO64 settings from before it were put back. The ones they replaced are in {kept}";
    }

    // ---------- logging ----------

    void Wait(int milliseconds) { if (stop != null) stop.Wait(milliseconds); else System.Threading.Thread.Sleep(milliseconds); }

    IntPtr WaitForWindow(Process p, string name, int control, double seconds)
    {
        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < seconds; Wait(200))
        {
            if (p.HasExited) throw new InvalidOperationException("HWiNFO64 closed by itself");
            IntPtr w = WindowTools.With(p.Id, name, control); if (w != IntPtr.Zero) return w;
        }
        throw new InvalidOperationException("The HWiNFO64 window looks different than expected");
    }

    /// <summary>Starts the log. This happens before CS2 starts, because the save window takes the focus.</summary>
    IntPtr StartLog(Process p, string csv)
    {
        IntPtr w = WaitForWindow(p, "ComboBox", ModeList, 30); Wait(1000); WindowTools.Press(w, StartButton);
        w = WaitForWindow(p, "Button", LogButton, 90); Wait(4000); // let it find all sensors
        WindowTools.Press(w, LogButton);
        IntPtr save = WaitForWindow(p, "Edit", FileName, 15); Wait(500);
        WindowTools.Fill(save, FileName, csv); WindowTools.Press(save, SaveButton);
        for (int i = 0; i < 50 && !File.Exists(csv); i++) Wait(200);
        if (!File.Exists(csv)) throw new InvalidOperationException("HWiNFO64 did not start its log");
        WindowTools.Minimize(w);
        return w;
    }

    /// <summary>Runs a test while HWiNFO64 logs. Afterwards HWiNFO64 is closed and has its own settings again, whatever happened.</summary>
    public T During<T>(string csv, Func<T> test)
    {
        if (IsOpen) throw new InvalidOperationException("HWiNFO64 is already open. Close it first");
        if (File.Exists(csv)) File.Delete(csv); // left by a run that failed; HWiNFO64 would ask about it
        Process? p = null; IntPtr window = IntPtr.Zero;
        try
        {
            UseLogSettings();
            p = Process.Start(new ProcessStartInfo(at.HwInfo) { UseShellExecute = false }) ?? throw new InvalidOperationException("HWiNFO64 could not be started");
            window = StartLog(p, csv);
            T result = test();
            if (p.HasExited) throw new SpoiledRunException("HWiNFO64 was closed during the test");
            return result;
        }
        finally
        {
            if (p != null) { report.Safely("closing HWiNFO64", () => Close(p, window)); p.Dispose(); }
            report.Safely($"putting back your HWiNFO64 settings (copy: {at.HwInfoBackup})", () =>
            {
                if (IsOpen) throw new InvalidOperationException("HWiNFO64 is still open. Close it, then open the benchmark window, which puts them back");
                RestoreSettings();
            });
        }
    }

    static void Close(Process p, IntPtr window)
    {
        if (p.HasExited) return;
        if (window != IntPtr.Zero)
        {
            // If its window is already gone, the button cannot be pressed, but the program may still be closing.
            try { WindowTools.Press(window, LogButton); System.Threading.Thread.Sleep(2000); WindowTools.Close(window); }
            catch (InvalidOperationException) { }
            if (p.WaitForExit(15000)) return;
        }
        Programs.Kill(p);
        if (!p.WaitForExit(5000)) throw new InvalidOperationException("it did not end");
    }
}
