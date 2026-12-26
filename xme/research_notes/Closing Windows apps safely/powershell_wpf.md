# Windows PowerShell 5.1 and WPF behaviors behind the untested fixes

Method: the diff and the full files were read, and nothing was run. Windows PowerShell 5.1's own source is not public. PowerShell claims therefore cite the first open-source tag (v6.0.0-alpha.9, 2016, same code base and same period as 5.1) or v6.0.0. WPF and chart claims cite the open-sourced .NET code, which descends from .NET Framework 4.x. Claims about this project's code come from reading it and are listed under Inferences.

**Overall:** no change is wrong. Four small corrections are worth making: A (orphaned process), B (stale HWiNFO table), C (one damaged `Column` value drops the whole list), D (missing average drawn as a 0 FPS bar).

| Change | Verdict |
|---|---|
| `Invoke-WithRetry` returns `$result` | Right |
| `ConvertTo-Value` with TryParse | Right |
| TryParse in the graph | Right, add an infinity check |
| `[double]$v` in AddXY | Safe but misleading: draws a real 0 bar (D) |
| `Invoke-Safely` around the graph | Right |
| `Invoke-Part` | Right, also for errors inside SelectionChanged |
| `Start-NextStep` catch | Right for a failed start, small risk of an orphan (A) |
| `Update-HwList` extra check | Right |
| `Show-HwTest` with damaged files | Risky, incomplete (B, C) |
| Restore window before loading | Right |
| Export `ConvertTo-Value` | Right, no clash |

## 1. `try { $result = & $Test; return $result } catch {...}`

### Takeaway
Right. When the first try throws, its partial output is discarded. One object stays one object. The variable does not leak into the caller's block.

### Cited Findings
- For a plain assignment the compiler uses "AssignmentWithoutResultPreservation", with the comment "We should not preserve the partial output if exception is thrown when evaluating right-hand-side expression" — [Compiler.cs, v6.0.0-alpha.9, L2953](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/System.Management.Automation/engine/parser/Compiler.cs#L2953)
- In that mode a catch for RuntimeException clears the collected results and rethrows, so the later flush to the outer pipe has nothing to write — [Compiler.cs, v6.0.0-alpha.9, L1867](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/System.Management.Automation/engine/parser/Compiler.cs#L1867)
- By contrast, a bare `$(1; throw 2)` or `(bar)` does keep partial output — [Compiler.cs, v6.0.0](https://github.com/PowerShell/PowerShell/blob/v6.0.0/src/System.Management.Automation/engine/parser/Compiler.cs#L5265)

### Inferences
- The old `try { & $Test }` really had the bug. `Invoke-WithHwInfo` outputs the run's object from `& $Test` and only then throws `HWINFO: ...`, so the caller got two objects after a retry.
- Both callers' blocks emit exactly one `[pscustomobject]`. Its array properties (`Frames`, `VProf`) are not unrolled. Several objects still arrive as an array, and no output still yields nothing.
- The only shape that changes is a block that deliberately emits one unenumerated array (`, $all`), because `return $result` enumerates it again. No current caller does this.
- `$result` lives in the module function's scope and the block runs in the caller's session state, so neither sees the other's variables. The block still runs in a child scope, exactly as before.
- Output is now collected instead of streamed. Write-Host progress is unaffected.
- The second try (`& $Test` in the catch) is not captured. If it also fails, the callers' own `$r = ...` discards the partial output.

### Gaps
- 5.1's exact binary was not inspected. The alpha.9 tag is the closest public source.

## 2. `[double]::TryParse(text, Float, culture, [ref]$n)`

### Takeaway
Right. .NET Framework has only one four-argument overload. `$null`, empty and damaged text return False. Returning an explicit `$null` is what the callers need.

### Cited Findings
- .NET Framework has only `TryParse(String, out Double)` and `TryParse(String, NumberStyles, IFormatProvider, out Double)` as public overloads. A null string sets the result to 0 and returns false — [reference source, double.cs, L265](https://github.com/microsoft/referencesource/blob/main/mscorlib/system/double.cs#L265)
- The conversion fails for null or empty text and the result is then 0 — [Double.TryParse](https://learn.microsoft.com/en-us/dotnet/api/system.double.tryparse?view=netframework-4.8.1)
- "NaN", "Infinity" and "-Infinity" are accepted whatever the NumberStyles are, so the extra checks are needed — [reference source, double.cs, L274](https://github.com/microsoft/referencesource/blob/main/mscorlib/system/double.cs#L274)
- Too-large numbers: the Learn page contradicts itself. One passage says the call fails on .NET Framework, another says it throws OverflowException — [Double.TryParse](https://learn.microsoft.com/en-us/dotnet/api/system.double.tryparse?view=netframework-4.8.1). The reference source returns false — [double.cs, L279](https://github.com/microsoft/referencesource/blob/main/mscorlib/system/double.cs#L279)

### Inferences
- `$n = 0.0` creates the variable before `[ref]$n` points at it, and `$n` is read after the call in the same block, so it holds the new value. ForEach-Object runs its block in the current scope, so this also works in the graph code. `$n` is reset for every row, so no old value is reused.
- `Float` no longer allows thousands separators. The old `Parse(text, culture)` read `12,5` as 125; now it is rejected. The project writes all numbers with the invariant culture and no separators, so good files read the same.
- `$null` vs nothing: all pipeline callers in BenchCompare filter with `Where-Object { $null -ne $_ }`. The others use the value in a hashtable or in parentheses, where `$null` gives an empty cell. Keep `else { $null }`.
- `Run` changes from int to double. It is still shown as `1`.
- The graph rejects NaN but not infinity. Minimal fix: add `-and -not [double]::IsInfinity($n)`. Own scripts should never write infinity, so priority is low.

### Gaps
- No 5.1 source was found that states the `[ref]` behavior for this exact pattern. It is standard, widely used PowerShell.

## 3. Measure-Object on empty input, and `[double]$null` for AddXY

### Takeaway
No error under `Stop`: Average is `$null` and `[double]$null` is 0. The chart then shows a real bar with the label "0". An empty point is more honest (correction D).

### Cited Findings
- With no input and no `-Property`, Measure-Object still outputs a result object. The "property not found" error is only written when `-Property` was given — [Measure-Object.cs, v6.0.0-alpha.9, L745](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/Microsoft.PowerShell.Commands.Utility/commands/utility/Measure-Object.cs#L745)
- Average is only calculated when the count is above 0, otherwise it stays null — [Measure-Object.cs, v6.0.0, L795](https://github.com/PowerShell/PowerShell/blob/v6.0.0/src/Microsoft.PowerShell.Commands.Utility/commands/utility/Measure-Object.cs#L795)
- AddXY has the overloads `(Double, Double)` and `(Object, params Object[])` — [AddXY](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.datavisualization.charting.datapointcollection.addxy?view=netframework-4.8.1)
- A null Y array throws ArgumentNullException. A single Y value that is null or DBNull becomes 0.0 with `IsEmpty = true` — [DataPoint.cs, L2088](https://github.com/dotnet/winforms-datavisualization/blob/main/src/System.Windows.Forms.DataVisualization/DataManager/DataPoint.cs#L2088)
- The column chart skips points with IsEmpty when drawing — [ColumnChart.cs, L467](https://github.com/dotnet/winforms-datavisualization/blob/main/src/System.Windows.Forms.DataVisualization/ChartTypes/ColumnChart.cs#L467)

### Inferences
- The label text `name (3 runs)` cannot become a double, so PowerShell picks the Object overload.
- The cast is a real improvement over passing `$null`, which may arrive as a null array and throw.
- **Correction D:** `[void]$s.Points.AddXY("$($q.Name) ($($q.Count) runs)", $(if ($null -eq $v) { [DBNull]::Value } else { [double]$v }))`. Do not skip the point, because the three series must keep the same number of points to line up.
- `Invoke-Safely` around the graph is right. `$results` and `$PSScriptRoot` resolve in the calling script because the block belongs to it. Its message starts with `Problem while`, which `Update-Progress` looks for, so the window will report it. The script now goes on to the LatencyMon run instead of ending with exit code 1.
- If drawing fails, the previous PNG stays and the window shows the old graph. The message covers this.

### Gaps
- How the chart draws an infinite value was not checked.

## 4. `& $Step` helpers and exceptions in SelectionChanged

### Takeaway
Right. SelectionChanged is raised synchronously inside the `SelectedIndex` setter. An exception in the handler travels out through the setter and is caught by `Invoke-Part`.

### Cited Findings
- Setting SelectedIndex calls OnSelectedIndexChanged, then SelectJustThisItem, whose `finally` calls End() — [Selector.cs, L329](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L329)
- End() first finishes and cleans up the selection change, then raises the event directly. No dispatcher queue and no catch lie in between — [Selector.cs, L2281](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L2281)
- PowerShell runs a script block used as an event handler with "WriteToCurrentErrorPipe" — [scriptblock.cs, v6.0.0-alpha.9, L770](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/System.Management.Automation/engine/lang/scriptblock.cs#L770). For that mode it changes no error handling ("no need to do anything") — [CompiledScriptBlock.cs, v6.0.0, L928](https://github.com/PowerShell/PowerShell/blob/v6.0.0/src/System.Management.Automation/engine/runtime/CompiledScriptBlock.cs#L928)
- Inside a `try` (or a script with a `trap`) PowerShell sets a context-wide flag that makes statement errors propagate — [Compiler.cs, v6.0.0, L2616](https://github.com/PowerShell/PowerShell/blob/v6.0.0/src/System.Management.Automation/engine/parser/Compiler.cs#L2616), [MiscOps.cs, v6.0.0, L1824](https://github.com/PowerShell/PowerShell/blob/v6.0.0/src/System.Management.Automation/engine/runtime/Operations/MiscOps.cs#L1824)
- `powershell.exe -File` runs the script dot-sourced in the new session — [about_PowerShell_exe 5.1](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_powershell_exe?view=powershell-5.1)

### Inferences
- The control is not left half-changed. The new index is already set when the handler throws, so choosing the same entry again raises no event. The user must choose another entry first.
- `Dispatcher.UnhandledException` does not take these errors, because `Invoke-Part` catches them earlier. It still handles errors when the user clicks.
- BenchCompare.psm1 does not set `$ErrorActionPreference`. Through `-File` it inherits the window script's `Stop`, because that variable is then global. The launcher and the elevated restart both use `-File`, so this works. Adding `$ErrorActionPreference = 'Stop'` to BenchCompare.psm1, as in the other modules checked, would remove the dependency (optional).
- Changes to `$ui`, `$hw`, `$cmp` and `$run` are changes to shared objects, so the child scope of `& $Step` does not matter. No `Invoke-Part` block assigns a plain variable that is needed later. `$ui.Label.Text = ...` is correctly outside.
- The log text will read `Exception setting "SelectedIndex": "..."`. Optional: use `$($_.Exception.GetBaseException().Message)` in `Invoke-Part`.

### Gaps
- The exact wording of the wrapped message in 5.1 was not verified.

## 5. Recovering from a failed Start-Process in `Start-NextStep`

### Takeaway
Right for a failed start. Correction A covers the rare case that the process started and only the next line failed.

### Cited Findings
- In the redirect path the process is created suspended, then looked up with GetProcessById, then resumed. Win32 start errors become an InvalidStartProcess error — [Process.cs, v6.0.0-alpha.9, L2473-2507](https://github.com/PowerShell/PowerShell/blob/v6.0.0-alpha.9/src/Microsoft.PowerShell.Commands.Management/commands/management/Process.cs#L2473)

### Inferences
- Fall-through: none. The recursive call is the last statement of the catch, and nothing follows the try/catch.
- Recursion: `Index` rises on every call, and the function ends in `Complete-Bench` when the index passes the last step. A plan has at most 4 steps, so depth is no issue.
- Stale state: `Process` is null, `Files`, `Started` and `Unit` are replaced by the next step, and `Update-Progress` returns at once while `Process` is null.
- `$run.Failed` holds the test name, so the HWiNFO64 run of the same test is skipped. That matches how a failed run is treated today.
- An error in the nested `Start-NextStep` or `Complete-Bench` is not caught by the outer catch. It goes to the dispatcher handler, as before.
- If `.Handle` throws, `$run.Process` is already set. The catch then forgets a live benchmark and starts the next one beside it. **Correction A**, first statement of the catch: `if ($run.Process) { try { $run.Process.Kill() } catch { } }`
- If every step fails at once, `Start-Bench` minimizes the window and `Complete-Bench` restores it. The final text lists the failed titles.

### Gaps
- No report was found of `.Handle` failing right after a start in 5.1. The risk is theoretical.

## 6. ComboBox after ItemsSource is replaced

### Takeaway
Right. An equal string stays selected and no SelectionChanged is raised, so the extra `Show-HwTest` call is needed. The comparison is correct for `''`, `$null` and lists.

### Cited Findings
- On Reset, Selector calls `LocateSelectedItems(deselectMissingItems: true)`, which looks for the previously selected items in the new list and deselects only the missing ones — [Selector.cs, L1191](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L1191), [L1957](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L1957)
- WPF's item comparison helper uses `Object.Equals`, so equal strings match by value — [ItemsControl.cs, L3517](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/ItemsControl.cs#L3517)
- The event is only raised "if there were actually any changes applied" — [Selector.cs, L2304](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L2304)
- SelectedIndex is re-checked against the new item count first. If the old index is now too high, it is reset — [Selector.cs, L346](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/Selector.cs#L346)

### Inferences
- Case table for `Update-HwList` (`Folder` is set to `''` first):

| Situation | Event raised | `Folder -ne SelectedItem` | Result |
|---|---|---|---|
| Same test stays chosen, also at a new position | No | `'' -ne 'x'` is True | Loaded once by the new line |
| Another test chosen | Yes | Equal, False | Loaded once by the event |
| Old test gone | Yes, with null, then again | Equal, False | Loaded correctly |
| List empty, nothing chosen before | No | `'' -ne $null` is True | One harmless call, table cleared |
| List empty, something chosen before | Yes, with null | `$null -ne $null` is False | Cleared by the event |

- `-ne` only filters when its left side is a collection. `$hw.Folder` is always a string or null, and `SelectedItem` is one entry, so arrays do not occur.
- **Correction B:** `Show-HwTest` sets `Folder` and clears `Rows` before importing. If the import throws, `Update-HwFilter` is skipped and the table keeps the previous test's rows. Clicking a row then draws from the new folder's log. Fix: call `Update-HwFilter` once right after `$hw.Folder = $ui.HwTest.SelectedItem`, and keep the call at the end.
- **Correction C:** `Column = [int]$_.Column` still throws on damaged text, which drops all rows, and an empty value becomes column 0, which plots the wrong sensor. Fix: insert `Where-Object { $_.Column -match '^\d+$' } |` between `Import-Csv` and `ForEach-Object`.

### Gaps
- The .NET Framework 4.8 version of Selector.cs could not be fetched. The cited code is the open-source successor.

## 7. Restoring the minimized window before loading

### Takeaway
Right, and better than before: a load error can no longer leave the window minimized. No ordering problem was found.

### Cited Findings
- Changing WindowState raises StateChanged. The old size and position come back from RestoreBounds — [Window.WindowState](https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.windowstate?view=netframework-4.8.1)

### Inferences
- StateChanged only calls `Show-Eclipse`, which uses the progress bar value. `Set-Progress` has set that before, so it draws the final state.
- Plots redraw from their SizeChanged handlers and again when the lists load. At worst the old data shows for a moment.
- `$run.Steps[-1]` and the label are read before the label is replaced, so the order inside `Complete-Bench` is correct.
- A window the user had maximized during the test is set to Normal. The old code did this too.

### Gaps
- Whether the restored window visibly flickers can only be seen by running it.

## 8. Module exports

### Takeaway
Right. `ConvertTo-Value` becomes visible to the window script and no name clashes.

### Cited Findings
- `-File` runs the script in the session's own scope — [about_PowerShell_exe 5.1](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_powershell_exe?view=powershell-5.1)

### Inferences
- The window script imports BenchCompare before it uses the function. No other project file defines `ConvertTo-Value`; the similar names are `ConvertTo-ClockTime` and `ConvertTo-LogSetting`.
- The function keeps running in its module, so `$script:Inv` resolves to BenchCompare's own variable.
- No use of the removed `ConvertTo-Number` is left in the window script, the tests or the modules read.
- `ConvertTo` is an approved verb. No 5.1 built-in command named `ConvertTo-Value` is known.

### Gaps
- Third-party modules installed on the PC were not checked. An already imported function would win over autoloading anyway.
