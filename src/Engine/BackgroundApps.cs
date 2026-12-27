using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>Closes the chosen apps, hides what stays open, and later brings everything back. All of it takes a while, so it does not belong on the thread of the window.</summary>
public sealed class BackgroundApps
{
    readonly Installation at;
    public BackgroundApps(string root) : this(Installation.For(root)) { }
    internal BackgroundApps(Installation at) => this.at = at;

    /// <summary>Whether something has to be brought back.</summary>
    public bool HasSomethingToBringBack => File.Exists(at.AppState);

    static void WaitEnded(IReadOnlyList<Process> processes, double seconds)
    {
        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < seconds && processes.Any(p => !Programs.HasEnded(p));) Thread.Sleep(100);
    }

    // ---------- closing ----------

    /// <summary>
    /// Asks every app to close. One with a window is never ended by force, because it may be asking to save something. Returns the names of the
    /// closed apps and of those that stayed open.
    /// </summary>
    public (List<string> Closed, List<string> Open) Close(IEnumerable<RunningApp> chosen)
    {
        List<RunningApp> apps = chosen.Where(a => a.Keep == null).ToList();
        // The user may have opened or closed something since the list was made.
        foreach (RunningApp a in apps) { a.Processes = a.Alive.ToList(); a.HasWindow = a.Processes.Any(p => WindowTools.HasAppWindow(p.Id)); }
        apps.RemoveAll(a => a.Processes.Count == 0);

        // Written before anything is closed. An app that asks to save first may close later, so it stays in the file as well.
        AppState state = AppState.Read(at.AppState); state.Apps.AddRange(apps.Select(a => new ClosedApp(a.Title, a.Path, a.Starts, a.HasWindow))); state.Save(at.AppState);

        var asked = new HashSet<RunningApp>();
        foreach (RunningApp a in apps)
            foreach (Process p in a.Processes)
                if (!a.HasWindow) { if (WindowTools.AskToClose(p.Id) > 0) asked.Add(a); }
                else WindowTools.AskToClose(p.Id, onlyShown: true);
        WaitClosed(apps, asked);
        List<string> open = apps.Where(a => a.Alive.Any()).Select(a => a.Title).ToList();
        return (apps.Select(a => a.Title).Where(t => !open.Contains(t)).ToList(), open);
    }

    /// <summary>
    /// Ends an app without a window only after it was asked to close and then did nothing for 10 seconds: no writing, hardly any CPU time and
    /// nothing on the screen. After 30 seconds, what still runs stays open.
    /// </summary>
    static void WaitClosed(List<RunningApp> apps, HashSet<RunningApp> asked)
    {
        var last = new Dictionary<RunningApp, (string Written, double Cpu)>(); var quiet = new Dictionary<RunningApp, int>();
        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < 30;)
        {
            Thread.Sleep(1000);
            List<RunningApp> left = apps.Where(a => a.Alive.Any()).ToList(), hidden = left.Where(a => !a.HasWindow && asked.Contains(a)).ToList();
            if (left.Count == 0 || (hidden.Count == 0 && t.Elapsed.TotalSeconds >= 4)) return;
            foreach (RunningApp a in hidden)
            {
                List<Process> alive = a.Alive.ToList(); (string Written, double Cpu)? now = Work(alive);
                bool idle = now != null && last.TryGetValue(a, out var before) && before.Written == now.Value.Written && Math.Abs(now.Value.Cpu - before.Cpu) < 0.2;
                if (now != null) last[a] = now.Value; else last.Remove(a);
                quiet[a] = idle ? (quiet.TryGetValue(a, out int n) ? n : 0) + 1 : 0;
                if (quiet[a] >= 10) { foreach (Process p in alive) Programs.Kill(p); WaitEnded(alive, 3); }
            }
        }
    }

    /// <summary>What an app has written and calculated so far, or null when it shows something or cannot be looked at. Then it does not count as idle.</summary>
    static (string Written, double Cpu)? Work(IEnumerable<Process> processes)
    {
        string written = ""; double cpu = 0;
        try
        {
            foreach (Process p in processes)
            {
                p.Refresh(); cpu += p.TotalProcessorTime.TotalSeconds;
                if (WindowTools.ShowsAnything(p.Id) || !Native.GetProcessIoCounters(p.Handle, out Native.IoCounters io)) return null;
                written += $"{p.Id} {io.WrittenBytes} {io.Writes} {io.OtherBytes};";
            }
            return (written, cpu);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return null; } // it ended just now
    }

    // ---------- hiding ----------

    /// <summary>
    /// Minimizes every window, closes the apps whose windows could not be hidden, and moves the icons beside the clock behind the arrow.
    /// </summary>
    public (List<string> Forced, List<string> Icons) Hide()
    {
        List<ShownWindow> windows = Shown();
        AppState state = AppState.Read(at.AppState); state.Windows.AddRange(windows.Select(w => new HiddenWindow(w.Process, (long)w.Handle, WindowTools.IsMaximized(w.Handle)))); state.Save(at.AppState);
        foreach (ShownWindow w in windows) WindowTools.Minimize(w.Handle);
        Thread.Sleep(700);
        return (CloseLeftovers(), HideIcons());
    }

    /// <summary>Every window that can be seen, except this program's and the parts of the desktop. Folder windows belong to them too.</summary>
    static List<ShownWindow> Shown() => WindowTools.Visible().Where(w =>
    {
        try { using Process p = Process.GetProcessById(w.Process); return !p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase) || w.Class == "CabinetWClass"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; } // it has just ended
    }).ToList();

    /// <summary>Which of these apps still show a window and may be closed.</summary>
    internal static List<RunningApp> Leftovers(IEnumerable<RunningApp> apps, ISet<int> withWindow) => apps.Where(a => a.Keep == null && a.Processes.Any(p => withWindow.Contains(p.Id))).ToList();

    /// <summary>
    /// Closes the apps whose windows could not be hidden: it asks them first and ends them after 4 seconds, also when they ask to save something. What
    /// must stay open is never touched.
    /// </summary>
    List<string> CloseLeftovers()
    {
        var ids = new HashSet<int>(Shown().Select(w => w.Process)); if (ids.Count == 0) return new();
        List<RunningApp> left = Leftovers(AppFinder.Find(), ids); if (left.Count == 0) return new();
        AppState state = AppState.Read(at.AppState);
        state.Apps.AddRange(left.Where(a => !state.Apps.Any(k => SamePath(k.Path, a.Path))).Select(a => new ClosedApp(a.Title, a.Path, a.Starts, true)).ToList()); state.Save(at.AppState);
        foreach (RunningApp a in left) foreach (Process p in a.Processes) WindowTools.AskToClose(p.Id);
        List<Process> all = left.SelectMany(a => a.Processes).ToList(); WaitEnded(all, 4);
        foreach (Process p in all) try { Programs.Kill(p); } catch (Win32Exception) { } // it is named below when it still runs
        WaitEnded(all, 3);
        return left.Select(a => a.Alive.Any() ? $"{a.Title} (could not be closed)" : a.Title).ToList();
    }

    static bool SamePath(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Icons that Windows shows all the time move behind the arrow. Returns their names.</summary>
    internal List<string> HideIcons()
    {
        var names = new List<string>(); AppState state = AppState.Read(at.AppState);
        using RegistryKey? all = Registry.CurrentUser.OpenSubKey(at.TrayKey); if (all == null) return names;
        foreach (string id in all.GetSubKeyNames())
        {
            using RegistryKey? icon = all.OpenSubKey(id, true); if (icon?.GetValue("IsPromoted") is not int shown || shown != 1) continue;
            state.Icons.Add(id); state.Save(at.AppState);
            icon.SetValue("IsPromoted", 0, RegistryValueKind.DWord);
            string name = Path.GetFileNameWithoutExtension(icon.GetValue("ExecutablePath") as string ?? ""); if (name.Length > 0 && !names.Contains(name)) names.Add(name);
        }
        return names;
    }

    // ---------- bringing back ----------

    /// <summary>Brings back icons, windows and apps. Returns one line of text for each group that is back, and one for everything that the user has to do.</summary>
    public (List<string> Done, List<string> Problems) BringBack()
    {
        List<string> said = new(), problems = new(); if (!HasSomethingToBringBack) return (said, problems);
        using TestMark? mark = TestMark.Take(60); if (mark == null) { problems.Add("A test still runs. Your apps come back when you open this window again after it"); return (said, problems); }
        AppState state = AppState.Read(at.AppState); bool same = state.SameBoot; if (state.Damage != null) problems.Add(state.Damage);
        if (state.Icons.Count > 0)
        {
            int refused = 0;
            foreach (string id in state.Icons)
                try { using RegistryKey? icon = Registry.CurrentUser.OpenSubKey($@"{at.TrayKey}\{id}", true); icon?.SetValue("IsPromoted", 1, RegistryValueKind.DWord); }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { refused++; } // counted below; the windows and apps still have to come back
            state.Icons.Clear(); state.Save(at.AppState); if (refused == 0) said.Add("The icons beside the clock are visible again"); else problems.Add($"{refused} icons beside the clock could not be shown again. You find them behind the arrow");
        }
        // After a restart of the PC there are no old windows, and Windows has already started what belongs to it. Only the user knows whether the others are still wanted.
        List<HiddenWindow> windows = state.Windows.ToList(); state.Windows.Clear(); state.Save(at.AppState);
        if (same && windows.Count > 0) { foreach (HiddenWindow w in windows) WindowTools.Restore((IntPtr)w.Handle, w.Process, w.Maximized); said.Add("The minimized windows are back"); }

        List<string> failed = new(); var started = new List<ClosedApp>();
        if (same)
            foreach (ClosedApp a in state.Apps)
                try
                {
                    RunningApp? now = AppFinder.Find().FirstOrDefault(r => SamePath(r.Path, a.Path)); // looked up each time, because one app can start another
                    List<string> missing = Missing(a, now?.Starts, now?.HasWindow ?? false);
                    foreach (string arguments in missing) UserStart(a.Path, arguments, a.HadWindow);
                    if (missing.Count > 0) started.Add(a);
                }
                catch (Exception e) { failed.Add($"{a.Title} ({e.Message})"); } // the other apps still have to come back
        List<string> forgotten = same ? new() : NotRunning(state.Apps, 0);
        state.Apps.Clear(); state.Save(at.AppState);
        if (forgotten.Count > 0) said.Add($"The PC was restarted since these apps were closed, and they do not run now: {string.Join(", ", forgotten)}. Start them yourself if you still need them");
        List<string> absent = NotRunning(started, 10); List<string> back = started.Select(a => a.Title).Except(absent).ToList();
        if (back.Count > 0) said.Add($"Started again: {string.Join(", ", back)}");
        if (absent.Count > 0) problems.Add($"These were started, but do not run yet: {string.Join(", ", absent)}. Start them yourself if they do not open");
        if (failed.Count > 0) problems.Add($"Please start these yourself: {string.Join(", ", failed)}");
        return (said, problems);
    }

    /// <summary>Starting an app says nothing about whether it runs, because the desktop does it. So this waits some seconds until each one is there.</summary>
    static List<string> NotRunning(List<ClosedApp> apps, double seconds)
    {
        List<ClosedApp> left = apps.ToList(); var clock = Stopwatch.StartNew();
        while (left.Count > 0)
        {
            List<RunningApp> now = AppFinder.Find(); left.RemoveAll(a => now.Any(r => SamePath(r.Path, a.Path)));
            if (left.Count == 0 || clock.Elapsed.TotalSeconds > seconds) break;
            System.Threading.Thread.Sleep(500);
        }
        return left.Select(a => a.Title).ToList();
    }

    /// <summary>Which copies of a closed app have to be started. <paramref name="running"/> are the copies that run at this moment, or null.</summary>
    internal static List<string> Missing(ClosedApp app, IReadOnlyList<string>? running, bool hasWindow)
    {
        if (running == null) return app.Starts.ToList();
        // It never closed, but its window went away, for example to the icons beside the clock. Starting it again shows the window.
        if (app.HadWindow && !hasWindow) return app.Starts.Take(1).ToList();
        return app.Starts.Count > 1 ? app.Starts.Where(s => !running.Contains(s)).ToList() : new();
    }

    /// <summary>Starts an app through the desktop. Otherwise it would get the administrator rights of this program.</summary>
    static void UserStart(string path, string arguments, bool showWindow)
    {
        Match store = Regex.Match(path, @"\\WindowsApps\\([^\\_]+)_[^\\]*__([^\\_]+)\\", RegexOptions.IgnoreCase);
        if (store.Success) { StartStoreApp($"{store.Groups[1].Value}_{store.Groups[2].Value}!"); return; } // an app from the Store can only be started by its own name
        if (!File.Exists(path)) throw new FileNotFoundException($"{path} is gone");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
        const int Desktop = 8, Dispatch = 1, WithoutFocus = 4, MinimizedWithoutFocus = 7; int window = 0;
        dynamic? desktop = shell.Windows().FindWindowSW(0, 0, Desktop, ref window, Dispatch);
        if (desktop == null) { using (Process.Start("explorer.exe", $"\"{path}\"")) return; }
        desktop.Document.Application.ShellExecute(path, arguments, Path.GetDirectoryName(path), "open", showWindow ? WithoutFocus : MinimizedWithoutFocus);
    }

    static void StartStoreApp(string family)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string id = item.Path;
            if (id.StartsWith(family, StringComparison.OrdinalIgnoreCase)) { using (Process.Start("explorer.exe", $"shell:AppsFolder\\{id}")) return; }
        }
        throw new InvalidOperationException("it is not in the Start menu");
    }
}
