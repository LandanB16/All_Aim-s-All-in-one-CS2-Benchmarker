# Closing Windows background apps safely: verdict on the untested change

Read-only review. Nothing was run, so every statement about the code is from reading it. "The code" = `BenchApps.psm1` lines 67-108 and `BenchNative.cs` lines 121-133, with the patch applied. The tool runs elevated and has no `Set-StrictMode`.

**Overall:** clearly safer than the old version (which killed after 4 s), and nothing found that stops it running. Not ready as is. Four things to fix, in order:
1. WM_CLOSE goes to helper windows too. In WinForms and Electron tray apps this can remove the tray icon while the app keeps running.
2. "No bytes written + little CPU" does not prove that no save is running. A write stuck on a slow disk looks idle.
3. In PowerShell a failed counter or CPU read becomes 0 / `$null`, not an exception, so "cannot be looked at" can count as idle.
4. `Start-Sleep` runs on the window's own thread for up to 20+ s, so the window shows "Not responding".

| Design choice | Verdict | Minimal correction |
|---|---|---|
| WM_CLOSE posted, not sent | Right | none |
| To ALL top-level windows | Risky (follows an old Microsoft recipe, but breaks tray helpers) | Only unowned windows with a title, minus known helpers |
| Apps with a visible window never killed | Right | none |
| WriteTransferCount unchanged = not saving | Risky (one-way evidence only) | Keep as a veto on killing; fail closed; add the other counters |
| CPU < 0.2 s per poll | Acceptable as a second veto | Treat an unreadable value as busy |
| 5 s quiet, 20 s total | Defensible, at the short end | 10 s quiet, 30 s total; or do not kill at all |
| IsWindowVisible + non-empty rectangle | Right as a veto, incomplete as a detector | Do not add a cloaked filter |
| Process.Kill at the end | Risky by nature | Only after the checks above, ideally after an end-session request |
| P/Invoke signatures, types, PID handling | Right | none needed |
| Waiting on the UI thread | Wrong | Pump the dispatcher or move to a worker |

## Is WM_CLOSE to every top-level window safe and correct? What do taskkill, CloseMainWindow and the Restart Manager do?

### Takeaway
It is the classic documented recipe and most likely what the old `taskkill` line already did, so it is not a regression. It is still risky: hidden tray-helper windows in WinForms and Electron pass WM_CLOSE to default handling, which destroys them. Narrow the target windows.

### Cited Findings
- Microsoft's old KB 178893 says: post WM_CLOSE to all top-level windows owned by the process, wait on the process handle, use TerminateProcess on timeout. Its sample has no visibility or owner filter. It also says to allow time for the user to answer dialogs — [KB 178893, third-party archive copy](https://ftp.zx.net.nz/pub/archive/ftp.microsoft.com/MISC/KB/en-us/178/893.HTM)
- taskkill documentation describes only `/f` as forceful; it does not say what happens without it — [Microsoft Learn](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/taskkill). ReactOS's re-implementation posts WM_CLOSE to every top-level window of the PID, without a visible/owner filter — [ReactOS source](https://raw.githubusercontent.com/reactos/reactos/master/base/applications/cmdutils/taskkill/taskkill.c)
- `CloseMainWindow` asks only the main window, like the user closing it. It returns false if there is no main window or it is disabled, for example by a modal dialog — [Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.closemainwindow?view=netframework-4.8.1)
- Restart Manager: sends WM_QUERYENDSESSION with ENDSESSION_CLOSEAPP; if nobody returns FALSE, WM_ENDSESSION; then WM_CLOSE to GUI apps still running. A FALSE cancels it unless forced — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/rstmgr/guidelines-for-applications)
- Raymond Chen: WM_CLOSE gets complicated with more than one window (which order?), many programs do not exit on it, and messengers typically treat it as "hide" — [Old New Thing, 2008](https://devblogs.microsoft.com/oldnewthing/20080421-00/?p=22663)
- WM_CLOSE left to DefWindowProc calls DestroyWindow — [Microsoft Learn](https://learn.microsoft.com/windows/win32/winmsg/wm-close)
- WinForms `NotifyIcon` uses its own window without a parent. Unhandled messages go to default handling, and WM_DESTROY removes the tray icon — [WinForms source](https://raw.githubusercontent.com/dotnet/winforms/main/src/System.Windows.Forms/System/Windows/Forms/NotifyIcon.cs)
- Electron's tray host is a hidden, parentless, untitled WS_POPUP window. It does not handle WM_CLOSE, so DefWindowProc does — [Electron source](https://raw.githubusercontent.com/electron/electron/main/shell/browser/ui/win/notify_icon_host.cc)
- Qt is the opposite: its hidden tray window (title `QTrayIconMessageWindow`) handles WM_CLOSE by requesting application termination — [Qt source](https://raw.githubusercontent.com/qt/qtbase/dev/src/plugins/platforms/windows/qwindowssystemtrayicon.cpp)
- EnumWindows returns top-level windows only, plus a few system-owned WS_CHILD ones — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumwindows)

### Inferences
- Concrete harm: a WinForms or Electron app that hides on close loses its tray window but keeps running. If it is then not killed (still busy at 20 s), the user has a running app with no working tray icon. The log says only "Still open".
- Message-only (HWND_MESSAGE) windows are not reached, because EnumWindows does not list them. Broadcast helpers that are real top-level windows (such as .NET's `.NET-BroadcastEventWindow`) are.
- IME helper windows are normally owned windows, so an owner filter skips them. Closing them is probably harmless when the app exits anyway.
- An owned dialog should not get WM_CLOSE: that can equal pressing Cancel. The code posts only once, before any prompt exists. Keep that; never re-post in the loop.
- Suggested replacement (C# 5; untested). It keeps the Qt tray window, because that has a title and no owner:

```csharp
[DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
/// Asks a program to close, also when its windows are hidden. Helper windows are left out: closing them removes the tray icon but not the program.
public static void AskToClose(int pid)
{
    const uint WM_CLOSE = 0x10, GW_OWNER = 4;
    EnumWindows((h, l) =>
    {
        uint p; GetWindowThreadProcessId(h, out p);
        if (p == pid && GetWindow(h, GW_OWNER) == IntPtr.Zero && GetWindowTextLength(h) > 0 && !ClassOf(h).StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal))
            PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        return true;
    }, IntPtr.Zero);
}
```
- Cost of the filter: an app whose only windows are untitled gets no request. Such an app should then be left open, not killed. Return the number of posted messages and never kill an app that got 0.

### Gaps
- What Microsoft's own taskkill.exe filters on is not documented; ReactOS is only a proxy.
- No source found on WM_CLOSE to IME windows. The .NET broadcast window's handling was not confirmed (source page unavailable).

## Is WM_QUERYENDSESSION / WM_ENDSESSION or RmShutdown a better way?

### Takeaway
The end-session messages are the better request in principle, because they tell the app to save without asking and exit. App support is uneven, so use them as an optional second step before killing. RmShutdown is not a safe drop-in here.

### Cited Findings
- With ENDSESSION_CLOSEAPP and wParam TRUE the app must shut down and should save data automatically without prompting — [WM_ENDSESSION](https://learn.microsoft.com/en-us/windows/win32/shutdown/wm-endsession)
- The app need not call DestroyWindow or PostQuitMessage when the session ends — [same page](https://learn.microsoft.com/en-us/windows/win32/shutdown/wm-endsession)
- Electron exposes `query-session-end` / `session-end`, with a `close-app` reason — [Electron docs](https://www.electronjs.org/docs/latest/api/structures/window-session-end-event)
- Since v42.9.0, v43.4.0 and v44 beta 1 (August 2026), Electron notifies every window on WM_ENDSESSION and then exits immediately, unless the app already began quitting — [Electron PR 52604](https://releases.electronjs.org/pr/52604)
- WinForms: both messages set CloseReason to WindowsShutDown and run the closing logic; on WM_ENDSESSION with wParam TRUE the form is closed — [WinForms source](https://raw.githubusercontent.com/dotnet/winforms/main/src/System.Windows.Forms/System/Windows/Forms/Form.cs)
- RmShutdown can take processes directly (RM_UNIQUE_PROCESS) — [RmRegisterResources](https://learn.microsoft.com/en-us/windows/win32/api/restartmanager/nf-restartmanager-rmregisterresources)
- With RmForceShutdown, an unresponsive app is ended within 30 s — [RmShutdown](https://learn.microsoft.com/en-us/windows/win32/api/restartmanager/nf-restartmanager-rmshutdown)
- Apps classed RmUnknownApp can only be shut down by a forced shutdown — [RM_APP_TYPE](https://learn.microsoft.com/en-us/windows/win32/api/restartmanager/ne-restartmanager-rm_app_type)

### Inferences
- RmShutdown drawbacks here: one FALSE cancels the whole session (so one session per app); it blocks the calling thread; hidden-window apps may be classed as unknown; and forcing brings back the blind kill.
- Doing it by hand: send WM_QUERYENDSESSION (0x11, lParam 1) to the app's top-level windows with the existing `SendTimeout`. If any returns 0 or times out, send WM_ENDSESSION with wParam 0 and leave the app open. If all agree, send WM_ENDSESSION (0x16, wParam 1, lParam 1) and wait.
- Main benefit: an app that has processed WM_ENDSESSION has been told it may end, so a later kill is much easier to justify. This is new behaviour that needs real testing with several apps, so it is not part of the minimal fix.

### Gaps
- No documentation found on how the Restart Manager classes apps with only hidden windows, or how long an unforced RmShutdown waits.

## How do Electron, Qt and WinForms tray apps react to WM_CLOSE?

### Takeaway
It depends on the app, and hiding is common. Expect many healthy, idle tray apps to ignore WM_CLOSE and be killed about 6 s later. The kill is the normal path, not a rare fallback.

### Cited Findings
- Electron: the window's `close` event fires, and `event.preventDefault()` cancels it — [Electron docs](https://www.electronjs.org/docs/latest/api/browser-window)
- Electron's tray tutorial keeps the app alive after its windows close by listening for `window-all-closed` — [Electron docs](https://electronjs.org/docs/latest/tutorial/tray)
- Qt: a widget can `ignore()` the close event; an accepted one hides the widget and destroys it only with WA_DeleteOnClose — [Qt docs](https://doc.qt.io/qt-6/qcloseevent.html). The hidden Qt tray window requests termination on WM_CLOSE — [Qt source](https://raw.githubusercontent.com/qt/qtbase/dev/src/plugins/platforms/windows/qwindowssystemtrayicon.cpp)
- WinForms: a WM_CLOSE posted directly, with no reason set yet, gets CloseReason `TaskManagerClosing` — [WinForms source](https://raw.githubusercontent.com/dotnet/winforms/main/src/System.Windows.Forms/System/Windows/Forms/Form.cs). The X button gives `UserClosing` — [CloseReason](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.closereason?view=netframework-4.8.1)

### Inferences
- WinForms apps that hide only on `UserClosing` will really exit on a posted WM_CLOSE. Apps that hide on every reason will not.
- The Qt behaviour comes from the current development branch; older Qt versions may lack it.

### Gaps
- No statistics on how many tray apps hide versus exit.

## What does WriteTransferCount count? Can it miss a save, or never settle?

### Takeaway
A rising count proves activity. A flat count does not prove that nothing is being saved. Use it only as a reason not to kill.

### Cited Findings
- WriteTransferCount is documented only as "the number of bytes written" — [IO_COUNTERS](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-io_counters)
- The matching performance counter covers all I/O the process generates: file, network and device. "Other" covers control operations — [Win32_PerfRawData_PerfProc_Process](https://learn.microsoft.com/en-us/previous-versions/aa394323(v=vs.85))
- In ReactOS, transfer bytes are added in `IopCompleteRequest`, when the I/O completes, not when it starts — [ReactOS irp.c](https://raw.githubusercontent.com/reactos/reactos/master/ntoskrnl/io/iomgr/irp.c). Flushes and device control count as "other" — [ReactOS iofunc.c](https://raw.githubusercontent.com/reactos/reactos/master/ntoskrnl/io/iomgr/iofunc.c)

### Inferences
ReactOS is a re-implementation, so these are likely for Windows, not proven.
- **Missed: a stalled write.** One large write to a sleeping disk, USB stick or network share adds no bytes until it finishes, and waiting uses no CPU. After 5 such seconds the code would kill mid-save. This is the most serious gap.
- **Missed: a flush.** It counts as "other", not as written bytes.
- **Missed: memory-mapped files.** Changing mapped pages is not a write call by the process; the system writes them later. Already modified pages of a mapped file should survive a kill, but a half-finished update stays half-finished.
- **Missed: network saves.** Socket sends mostly go through device control, so an upload may show only in OtherTransferCount.
- **Missed: work by another process,** such as a service or a child started after the app list was made.
- **Counted: normal cached writes** (WriteFile), when the call completes, even if the disk write comes later. Data already in the system cache survives a process kill, though not a power cut.
- **Counted: pipe writes.** Chromium-based apps use pipes between their processes, so a chatty idle Electron app may never have 5 quiet seconds. It then stays open: safe, but the app is not closed.
- Fix: compare WriteTransferCount, OtherTransferCount and WriteOperationCount together. This narrows the gap but does not remove the stalled-write case. Only not killing does.

### Gaps
- No Microsoft source found that says when the counter is updated, or how mapped files and sockets are counted.

## When is TerminateProcess risky, and how long do Windows and Microsoft guidance wait?

### Takeaway
Killing is risky whenever data exists only in memory or a multi-step save is under way. Windows uses 5 s for "not responding" and for windowless apps at shutdown; the Restart Manager uses 30 s. The code's 5 s quiet is defensible but short for a convenience feature.

### Cited Findings
- TerminateProcess stops all threads, requests cancellation of pending I/O and is asynchronous — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-terminateprocess)
- Killing can lose edited data and should be used only when necessary — [Process.CloseMainWindow remarks](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.closemainwindow?view=netframework-4.8.1)
- At shutdown, apps without a visible window are ended automatically if they do not answer within 5 s or refuse — [Shutdown changes](https://learn.microsoft.com/en-us/windows/win32/shutdown/shutdown-changes-for-windows-vista)
- A window counts as not responding after 5 s without fetching messages — [IsHungAppWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-ishungappwindow)
- HungAppTimeout defaults to 5000 ms on Windows 10 — [Ten Forums, secondary](https://www.tenforums.com/tutorials/97842-change-hungapptimeout-value-windows-10-a.html)
- WaitToKillAppTimeout was 20000 ms in old Windows versions — [TechNet](https://technet.microsoft.com/en-us/library/cc976045.aspx) (seen in search results only). A Japanese test article says Windows 10 no longer reads that name — [@IT](https://atmarkit.itmedia.co.jp/ait/spv/2203/09/news011.html) (search results only)
- Restart Manager, forced: 30 s for apps, 20 s for services — [RmShutdown](https://learn.microsoft.com/en-us/windows/win32/api/restartmanager/nf-restartmanager-rmshutdown)

### Inferences
- The shutdown rule applies after the app got WM_QUERYENDSESSION / WM_ENDSESSION. Here it got only WM_CLOSE, which many apps read as "hide", so the 5 s figure does not transfer directly.
- Actual timing: one baseline poll plus 5 quiet polls, so the earliest kill is about 6 s after the request.
- Safest minimal policy: do not kill; report "Still open". If killing stays, use 10 quiet polls and 30 s total, and have the dialog tell the user that ignored apps are ended (the changed text already does).

### Gaps
- No Microsoft guidance found for a third-party tool closing other apps outside installs and shutdown.

## Does IsWindowVisible plus a non-empty rectangle detect a "Save changes?" prompt?

### Takeaway
Yes for an ordinary dialog in one of the app's known processes. Its false positives all lead to "leave it open", which is the safe direction. Do not add a cloaked or off-screen filter.

### Cited Findings
- IsWindowVisible only reports the WS_VISIBLE style; it can be true for a fully covered window — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswindowvisible)
- Windows on other virtual desktops, hidden shell parts and some UWP apps are cloaked: IsWindowVisible is true but the user cannot see them. DWMWA_CLOAKED tells them apart — [Old New Thing, 2020](https://devblogs.microsoft.com/oldnewthing/20200302-00/?p=103507)

### Inferences
- A prompt on another virtual desktop is cloaked. Filtering cloaked windows would hide it and allow the kill, so the current check is better for this purpose.
- Off-screen and minimized windows also count as showing, which is again safe.
- An app with a permanently visible helper or overlay window is never killed; it is just reported as open.
- Missed: a prompt in a process started after the list was made, a question shown as a Windows notification, and an app waiting for an answer in a hidden window.
- `Test-AppWindow` needs a window title, so an app with a visible but untitled window is treated as hidden. `ShowsWindow` still protects it from the kill.

### Gaps
- None that change the verdict.

## Bugs in the diff itself

### Takeaway
No compile error, wrong signature or PID bug found. Two real defects: failed readings count as idle, and the UI thread is blocked.

### Cited Findings
- PowerShell turns most exceptions from .NET property getters into `$null` instead of raising them — [PowerShell source, WrapGetMemberInTry](https://raw.githubusercontent.com/PowerShell/PowerShell/master/src/System.Management.Automation/engine/runtime/Binding/Binders.cs) (PowerShell 7 source; 5.1 very likely the same)
- A window that does not fetch messages for 5 s is treated as not responding — [IsHungAppWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-ishungappwindow)

### Inferences
**Defects**
- **Fails open (line 83).** If `TotalProcessorTime` cannot be read, the result is `$null`, which adds 0. If a PID is missing from `$writes`, that also adds 0. Two such polls look "unchanged", so the `catch` comment "cannot be looked at" does not hold. Fix (untested):

```powershell
$time = $p.TotalProcessorTime
if ($null -eq $time -or -not $writes.ContainsKey($p.Id)) { throw 'not readable' }
$written += $writes[$p.Id]; $cpu += $time.TotalSeconds
```
- **UI freeze (line 75).** `Close-RunningApp` is called from the window's click handling, so it blocks for up to 20 s, plus up to 3 s per killed app. Smallest fix: disable the window, and replace `Start-Sleep 1` with ten 100 ms sleeps, each followed by `[Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)`. This lets other handlers run during the wait, so the Close handler must be blocked too. A background runspace is cleaner but larger.
- **CIM failure aborts everything (line 78).** With `ErrorActionPreference = 'Stop'`, a WMI error leaves `Close-RunningApp` before it returns its result. Wrap the query in try/catch and treat that poll as "not idle".

**Minor**
- After a failed `Kill()` (access denied) the quiet count stays at 5 or more, so it retries each second and waits 3 s each time. Set `$quiet[$k] = 0` after the attempt.
- Child processes started after the list was made are neither watched nor closed.

**Checked and fine**
- `p == pid` compares uint with int: C# widens both to long. `WriteTransferCount` (uint64) added to a double loses precision only above 2^53 bytes.
- `PostMessage`, `EnumWindows`, `GetWindowRect`, `IsWindowVisible` and the `Rect` struct are declared correctly for 32 and 64 bit. The callback stays alive during the call. `out` variables in the lambdas are assigned before use.
- PID reuse: `Get-RunningApp` opens `$p.Handle` first, which keeps the PID reserved. The gap is a process whose handle could not be opened; that error is swallowed. Killing it would most likely fail too.
- Loop logic: `$null + 1` starts the count at 1, the first poll is only a baseline, and a process ending changes the sums and resets the count. With only windowed apps it returns after about 4 s, as before.
- `$last` and `$quiet` are keyed by path. Apps without a path are already excluded as "protected".

### Gaps
- Not run, so timing, the ghosted window and the behaviour of real apps are unconfirmed. Suggested test set: one WinForms NotifyIcon app, one Electron app that hides on close, one Qt tray app, and a test program that blocks in a slow write.
