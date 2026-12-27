using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>Finds, starts and ends other programs.</summary>
public static class Programs
{
    public static bool IsRunning(string name)
    {
        Process[] all = Process.GetProcessesByName(name);
        foreach (Process p in all) p.Dispose();
        return all.Length > 0;
    }

    /// <summary>The first program with this name, or null. Its handle is kept, so its number cannot be given to another program.</summary>
    public static Process? Find(string name)
    {
        Process? found = null;
        foreach (Process p in Process.GetProcessesByName(name)) if (found == null && Hold(p)) found = p; else p.Dispose();
        return found;
    }

    /// <summary>Opens the handle of a program and keeps it. False when the program has just ended or belongs to Windows.</summary>
    public static bool Hold(Process p)
    {
        try { return p.Handle != IntPtr.Zero && !p.HasExited; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
    }

    /// <summary>Whether a program has ended. One that cannot be looked at counts as running.</summary>
    public static bool HasEnded(Process p)
    {
        try { return p.HasExited; }
        catch (Win32Exception) { return false; }
        catch (InvalidOperationException) { return true; }
    }

    /// <summary>Ends a program by force. Nothing happens when it has already ended.</summary>
    public static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(); }
        catch (InvalidOperationException) { } // it ended by itself in this moment
        catch (Win32Exception) when (HasEnded(p)) { } // the same, but Windows was not finished with it
    }

    public static void KillAll(string name)
    {
        foreach (Process p in Process.GetProcessesByName(name)) using (p) Kill(p);
    }

    /// <summary>Starts a program without a window of its own.</summary>
    public static Process StartHidden(string file, string arguments) =>
        Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true }) ?? throw new InvalidOperationException($"{file} could not be started");

    /// <summary>
    /// Starts a program and lets it write directly into two files. With .NET's own way this program would have to read everything meanwhile,
    /// and it would wait for every helper that the program leaves behind.
    /// </summary>
    public static Process StartHidden(string file, string arguments, string outputFile, string errorFile)
    {
        const int UseHandles = 0x100, UseShow = 1; const uint NoWindow = 0x08000000;
        IntPtr output = OpenForChild(outputFile, true), error = IntPtr.Zero, input = IntPtr.Zero;
        try
        {
            error = OpenForChild(errorFile, true); input = OpenForChild("NUL", false);
            var startup = new StartupInfo { Flags = UseHandles | UseShow, Show = 0, Input = input, Output = output, Error = error };
            startup.Size = Marshal.SizeOf(startup);
            var command = new StringBuilder($"\"{file}\" {arguments}");
            if (!CreateProcess(null, command, IntPtr.Zero, IntPtr.Zero, true, NoWindow, IntPtr.Zero, null, ref startup, out ProcessInformation started)) throw new Win32Exception(Marshal.GetLastWin32Error(), $"{file} could not be started: {new Win32Exception().Message}");
            CloseHandle(started.Thread);
            try { Process p = Process.GetProcessById(started.ProcessId); Hold(p); return p; } // while the first handle is open, the number cannot belong to another program
            catch (ArgumentException) { throw new InvalidOperationException($"{file} ended right after its start"); }
            finally { CloseHandle(started.Process); }
        }
        finally { foreach (IntPtr h in new[] { output, error, input }) if (h != IntPtr.Zero) CloseHandle(h); }
    }

    static IntPtr OpenForChild(string file, bool write)
    {
        const uint Read = 0x80000000, Write = 0x40000000, ShareAll = 7, CreateAlways = 2, OpenExisting = 3;
        var security = new SecurityAttributes { Inherit = true }; security.Size = Marshal.SizeOf(security);
        IntPtr h = CreateFile(file, write ? Write : Read, ShareAll, ref security, write ? CreateAlways : OpenExisting, 0, IntPtr.Zero);
        if (h == (IntPtr)(-1)) throw new IOException($"{file} could not be opened: {new Win32Exception().Message}");
        return h;
    }

    /// <summary>The number of the program that started each program.</summary>
    public static Dictionary<int, int> Parents()
    {
        var result = new Dictionary<int, int>(); IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == (IntPtr)(-1)) throw new Win32Exception();
        try
        {
            var entry = new ProcessEntry(); entry.Size = (uint)Marshal.SizeOf(entry);
            for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry)) result[(int)entry.Id] = (int)entry.Parent;
        }
        finally { CloseHandle(snapshot); }
        return result;
    }

    /// <summary>
    /// Ends the programs that a program has started. Windows uses the numbers of ended programs again, so one that is older than its parent belongs to
    /// somebody else.
    /// </summary>
    public static void KillChildren(Process parent)
    {
        DateTime started = parent.StartTime; int number = parent.Id;
        foreach (int id in Parents().Where(p => p.Value == number).Select(p => p.Key))
        {
            try { using Process p = Process.GetProcessById(id); if (p.StartTime >= started) Kill(p); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // it has ended since the list was made
        }
    }

    /// <summary>The command line of a program, or nothing when Windows does not tell.</summary>
    public static string CommandLine(Process p)
    {
        const int CommandLineInformation = 60;
        IntPtr handle;
        try { handle = p.Handle; } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return ""; }
        NtQueryInformationProcess(handle, CommandLineInformation, IntPtr.Zero, 0, out int needed);
        if (needed <= 0 || needed > 1 << 20) return "";
        IntPtr memory = Marshal.AllocHGlobal(needed);
        try
        {
            if (NtQueryInformationProcess(handle, CommandLineInformation, memory, needed, out _) != 0) return "";
            var text = Marshal.PtrToStructure<UnicodeText>(memory);
            return text.Buffer == IntPtr.Zero ? "" : Marshal.PtrToStringUni(text.Buffer, text.Length / 2) ?? "";
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    /// <summary>When Windows was started. The same time that Windows Management Instrumentation gives.</summary>
    public static DateTime BootTime()
    {
        var times = new long[6]; // the first one is the start of Windows
        if (NtQuerySystemInformation(3, times, 48, out _) == 0 && times[0] > 0) return DateTime.FromFileTime(times[0]);
        return DateTime.Now.AddMilliseconds(-(double)Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
    }
}
