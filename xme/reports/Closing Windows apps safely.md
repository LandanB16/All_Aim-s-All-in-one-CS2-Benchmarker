# Stop force-closing apps before shipping

**Most of the fixes are right, but the app-closing one is not ready.** It is safer than the old version, which killed apps after 4 seconds, yet it can still cut off a save. It treats "no bytes written and little CPU use" as proof that nothing is being saved, and a write stuck on a slow disk looks exactly like that. The best correction is to never force-close: ask each app to close, wait, and report the ones still open. Two more closing defects need fixing either way: the close request also reaches helper windows, which can remove an app's tray icon while the app keeps running, and the wait freezes the benchmark window. In the PowerShell and WPF fixes nothing is wrong, but four small gaps are worth closing. All of this comes from reading the code and published sources. Nothing was run, and every correction below is an untested recommendation.

## Seven corrections, in order of importance

| # | Problem | Recommended correction |
|---|---|---|
| 1 | An app can be killed in the middle of a save | Remove the kill and report "Still open". Also change the dialog text, which now says ignored apps are ended |
| 2 | The close request goes to every top-level window, including tray helpers | Ask only windows that have a title and no owner, and skip .NET's broadcast helper window |
| 3 | The window freezes for up to 20 seconds, longer if apps are killed | Wait in 100 ms steps and let the window process its events between them. Disable the window and block closing it meanwhile |
| 4 | A failed HWiNFO load leaves the previous test's rows on screen | In `Show-HwTest`, call `Update-HwFilter` right after setting `$hw.Folder`, and keep the call at the end |
| 5 | One damaged `Column` value drops the whole sensor list, and an empty one selects column 0 | Add `Where-Object { $_.Column -match '^\d+$' }` between `Import-Csv` and `ForEach-Object` |
| 6 | A missing average is drawn as a real 0 FPS bar | Pass `[DBNull]::Value` to `AddXY` when the average is `$null` |
| 7 | If a benchmark starts but the next line fails, it keeps running beside the next one | Start the `Start-NextStep` catch with `if ($run.Process) { try { $run.Process.Kill() } catch { } }` |

Number 7 is a theoretical risk: no report of it happening was found.

## A quiet app is not always a finished app

Rising write activity proves an app is busy. Flat activity proves nothing. Microsoft documents the counter only as [the number of bytes written](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-io_counters). In ReactOS, an open-source re-implementation of Windows, bytes are added [when a write completes, not when it starts](https://raw.githubusercontent.com/reactos/reactos/master/ntoskrnl/io/iomgr/irp.c). If Windows does the same, which is likely but not confirmed, **one large write to a sleeping disk or network share shows no activity and uses no CPU**. The code could then kill the app about 6 seconds after asking it to close.

That kill would be common, not rare. Many tray apps treat a close request as "hide": Raymond Chen of Microsoft says this is [typical of messengers](https://devblogs.microsoft.com/oldnewthing/20080421-00/?p=22663), and Electron apps can [cancel the close](https://www.electronjs.org/docs/latest/api/browser-window). Microsoft warns that killing a process can [lose edited data](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.closemainwindow?view=netframework-4.8.1) and should be a last resort. Freeing some memory before a benchmark does not justify that.

**If the kill must stay**, these changes reduce the risk but do not remove it:

- Never kill an app that received no close request.
- Treat every failed reading as "busy". PowerShell turns most property errors [into `$null`](https://raw.githubusercontent.com/PowerShell/PowerShell/master/src/System.Management.Automation/engine/runtime/Binding/Binders.cs), which the code now counts as zero activity. That source is PowerShell 7; 5.1 very likely matches.
- Catch errors from the process query and count that check as "busy". Today such an error aborts the whole closing step.
- Watch `OtherTransferCount` and `WriteOperationCount` as well as bytes written.
- Require 10 quiet seconds out of 30, not 5 out of 20. Windows' own Restart Manager allows [30 seconds](https://learn.microsoft.com/en-us/windows/win32/api/restartmanager/nf-restartmanager-rmshutdown) before it forces an app to end.
- Reset the quiet count after a failed kill, so it does not retry every second.

## The close request is right, but its reach is too wide

Posting a close message to all of a program's top-level windows follows [an old Microsoft recipe](https://ftp.zx.net.nz/pub/archive/ftp.microsoft.com/MISC/KB/en-us/178/893.HTM). The trouble is hidden tray windows. Electron's [does not handle the message](https://raw.githubusercontent.com/electron/electron/main/shell/browser/ui/win/notify_icon_host.cc), so Windows [destroys that window](https://learn.microsoft.com/windows/win32/winmsg/wm-close). WinForms' tray window behaves the same way and [removes its icon](https://raw.githubusercontent.com/dotnet/winforms/main/src/System.Windows.Forms/System/Windows/Forms/NotifyIcon.cs). An app that only hides then keeps running with no icon to click.

The title-and-owner filter avoids this and still reaches Qt's titled tray window, which [asks the app to quit](https://raw.githubusercontent.com/qt/qtbase/dev/src/plugins/platforms/windows/qwindowssystemtrayicon.cpp). The cost is that some apps will get no request at all; leave those open.

Keep three parts as they are. Post the request only once, because repeating it could cancel a "Save changes?" prompt. Never kill an app with a visible window. Do not filter out "cloaked" windows, because a prompt on another virtual desktop [is one](https://devblogs.microsoft.com/oldnewthing/20200302-00/?p=103507).

The freeze is a separate defect. Windows treats a window as not responding after [5 seconds without processing messages](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-ishungappwindow), and this wait can last four times that.

## The PowerShell and WPF fixes rest on sound behavior

| Fix | Verdict | Why |
|---|---|---|
| Retry returns `$result` | Right | A failed first try [discards its partial output](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/System.Management.Automation/engine/parser/Compiler.cs#L2953), so callers no longer get two objects |
| Reading numbers with `TryParse` | Right | Empty or damaged text [returns false](https://github.com/microsoft/referencesource/blob/main/mscorlib/system/double.cs#L265). Optional: also reject infinity in the graph |
| Average of no data | Safe, misleading | It gives `$null`, which becomes 0. An empty point is [skipped when drawing](https://github.com/dotnet/winforms-datavisualization/blob/main/src/System.Windows.Forms.DataVisualization/ChartTypes/ColumnChart.cs#L467) (correction 6) |
| `Invoke-Part` around list changes | Right | WPF raises the selection event [directly](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L2281), so the error reaches the catch |
| Extra check in `Update-HwList` | Right | If the same test stays selected, WPF [raises no event](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L2304), so the explicit load is needed |

From reading the code, three more changes are also right: moving on after a failed start (apart from correction 7), restoring the window before loading results, and exporting `ConvertTo-Value`.

The source for PowerShell 5.1 is not public. These verdicts rely on early PowerShell 6 code from the same period and on the open-source successor to WPF, so they are strong but not absolute.

## Conclusion

Removing the kill also simplifies the code. The activity counters, CPU check and quiet timer exist only to justify it, so they can go too, along with the failed-reading problem. The price is that some tray apps stay open and the user must close them by hand.

Before release, test with four programs: a WinForms tray app, an Electron app that hides on close, a Qt tray app, and a small program stuck in a slow write. Check that no tray icon disappears while its app runs, that the benchmark window stays responsive, and that the slow write finishes.
