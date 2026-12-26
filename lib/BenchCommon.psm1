# Shared parts of the CS2 benchmarks: recording frames, statistics, graphs and LatencyMon.
$ErrorActionPreference = 'Stop'
$script:Inv = [Globalization.CultureInfo]::InvariantCulture
$script:PresentMon = 'C:\Program Files\CapFrameX\PresentMon\CX-PresentMon-2.6.1-x64.exe'
$script:LatencyMon = 'C:\Program Files\LatencyMon\LatMon.exe'
$script:Session = 'XosCs2Bench'

Add-Type -AssemblyName System.Drawing, System.Windows.Forms, System.Windows.Forms.DataVisualization
Import-Module "$PSScriptRoot\BenchTheme.psm1" -DisableNameChecking
if (-not ('BenchFrames' -as [type])) { Add-Type -Path "$PSScriptRoot\BenchNative.cs" -ReferencedAssemblies System.Drawing, System.Windows.Forms }

# Recordings use the PC's own millisecond counter. This turns such a time into a clock time.
function ConvertTo-ClockTime([double]$QpcMs) { [DateTime]::Now.AddMilliseconds($QpcMs - (Get-QpcMs)) }
function Get-QpcMs { [Diagnostics.Stopwatch]::GetTimestamp() * 1000.0 / [Diagnostics.Stopwatch]::Frequency }

# Runs one cleanup step. If it fails, it says so and lets the other steps run.
function Invoke-Safely([string]$What, [scriptblock]$Step) {
  try { & $Step } catch { Write-Host "  Problem while ${What}: $_" -ForegroundColor Yellow }
}
function Get-GameInfo {
  $inf = Get-Content 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\steam.inf' -Raw
  $gpu = Get-CimInstance Win32_VideoController | Where-Object Name -match 'NVIDIA|AMD|Radeon|Intel' | Select-Object -First 1
  [ordered]@{ Game = [regex]::Match($inf, 'PatchVersion=(\S+)').Groups[1].Value; Driver = $gpu.DriverVersion }
}

# Puts back CS Demo Manager's settings when an earlier test was interrupted. The settings written since then are kept
# in a dated folder, the same way HWiNFO64's are. Returns a message, or nothing.
function Repair-CsdmSetting {
  $cfg = "$env:USERPROFILE\.csdm\settings.json"; $backup = "$cfg.bench-backup"
  if (-not (Test-Path -LiteralPath $backup)) { return }
  $kept = Join-Path (Split-Path $cfg) "bench-replaced-$(Get-Date -Format 'yyyy-MM-dd_HHmmss')"; [void](New-Item -ItemType Directory $kept)
  if (Test-Path -LiteralPath $cfg) { Copy-Item -LiteralPath $cfg $kept }
  Move-Item -LiteralPath $backup $cfg -Force
  "An earlier test was interrupted. Your CS Demo Manager settings from before it were put back. The ones they replaced are in $kept"
}

# ---------- checks ----------
function Get-CommonProblem([string]$ResultsFile, [switch]$NeedLatencyMon) {
  $id = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
  if (-not $id.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { 'Run PowerShell as administrator' }
  if (-not (Test-Path $script:PresentMon)) { "Not found: $script:PresentMon (it comes with CapFrameX)" }
  if ($NeedLatencyMon -and -not (Test-Path $script:LatencyMon)) { "Not found: $script:LatencyMon" }
  if (Get-Process cs2 -ErrorAction SilentlyContinue) { 'CS2 is already running. Close it first' }
  if (Get-Process LatMon -ErrorAction SilentlyContinue) { 'LatencyMon is already open. Close it first' }
  if (Get-Process HWiNFO64 -ErrorAction SilentlyContinue) { 'HWiNFO64 is already open and would slow the test down. Close it first' }
  if (Test-Path $ResultsFile) {
    try { [IO.File]::Open($ResultsFile, 'Open', 'ReadWrite', 'None').Dispose() } catch { "$ResultsFile is open in another program. Close it first" }
  }
}

# Brings the game to the front if another window is there. CS2 sometimes starts behind other windows, and then it only
# runs at a few FPS. It first gets 4 seconds to come forward by itself, because pulling at it while it sets up its
# window can freeze it. $State belongs to one run and remembers the tries.
function Show-Game($Game, $State) {
  if ([BenchWindow]::ForegroundProcess() -eq $Game.Id) { $State.Behind = $null; return }
  $Game.Refresh(); if ($Game.HasExited -or $Game.MainWindowHandle -eq [IntPtr]::Zero) { return }
  if (-not $State.Behind) { $State.Behind = [Diagnostics.Stopwatch]::StartNew() }
  if ($State.Behind.Elapsed.TotalSeconds -lt 4) { return }
  $State.Behind.Restart(); $State.Tries++
  [void][BenchWindow]::BringToFront($Game.MainWindowHandle)
}
# Stops a run in which CS2 has frozen. Loading can block it for a few seconds, so it gets 30.
function Assert-GameAlive($Game, $State) {
  if ($State.Checked -and $State.Checked.Elapsed.TotalSeconds -lt 2) { return }
  $State.Checked = [Diagnostics.Stopwatch]::StartNew(); $Game.Refresh()
  if ($Game.HasExited -or $Game.Responding) { $State.Frozen = $null; return }
  if (-not $State.Frozen) { $State.Frozen = [Diagnostics.Stopwatch]::StartNew() }
  if ($State.Frozen.Elapsed.TotalSeconds -ge 30) { throw 'FROZEN: CS2 did not respond for 30 seconds' }
}
# Closes the windows of Steam once CS2 runs. Steam itself stays, because CS2 needs it, and so does its helper program: when
# that is ended, Steam starts it again every few seconds, which cost FPS in all of 3 test runs. $State belongs to one run.
function Close-SteamWindow($State, [string]$Mode) {
  if ($Mode -eq 'Keep' -or $State.SteamAsked) { return }
  $State.SteamAsked = $true; foreach ($h in @(Get-Process steamwebhelper -ErrorAction SilentlyContinue)) { [void][BenchWindow]::AskToClose($h.Id) }
}
# The benchmark window asks for a stop by creating this file. Stopping with an error lets every cleanup step run.
function Assert-NotStopped { if ($env:CS2BENCH_STOP -and (Test-Path -LiteralPath $env:CS2BENCH_STOP)) { throw $(if (Test-StoppedByInput) { 'STOPPED: input was detected' } else { 'STOPPED: you stopped the test' }) } }
# The window writes INPUT into the file when the mouse or keyboard was used. Then CS2 is ended at once.
function Test-StoppedByInput { [bool]($env:CS2BENCH_STOP -and (Test-Path -LiteralPath $env:CS2BENCH_STOP) -and "$(Get-Content -LiteralPath $env:CS2BENCH_STOP -Raw -ErrorAction SilentlyContinue)" -match '^INPUT') }
# Runs a test. If another window or a freeze spoiled it, it is repeated once.
function Invoke-WithRetry([scriptblock]$Test, [string[]]$Leftovers) {
  Assert-NotStopped
  # Only the output of the try that worked is returned.
  try { $result = & $Test; return $result }
  catch {
    if ("$_" -notmatch '^(FOCUS|FROZEN|HWINFO)') { throw }
    Assert-NotStopped
    Write-Host "  $_. Trying once more" -ForegroundColor Yellow; Start-Sleep 5; Assert-NotStopped
    foreach ($old in $Leftovers) { if (Test-Path $old) { Remove-Item -LiteralPath $old } }
    & $Test
  }
}

# ---------- recording ----------
function Start-FrameRecording([string]$Csv) {
  $a = "--process_name cs2.exe --output_file `"$Csv`" --session_name $script:Session --stop_existing_session --terminate_on_proc_exit --no_console_stats --track_pc_latency --qpc_time_ms"
  $p = Start-Process $script:PresentMon -ArgumentList $a -PassThru -WindowStyle Hidden
  $null = $p.Handle # keeps ExitCode readable
  if ($p.WaitForExit(1000)) { throw "PresentMon stopped right away with code $($p.ExitCode)" }
  $p
}
# PresentMon keeps most frames in memory and writes them when its session is stopped. That takes a while after a
# long run, so it gets two minutes. Closing it earlier would silently cut off the recording.
function Stop-FrameRecording($Process) {
  if ($Process.HasExited) { return }
  Start-Process $script:PresentMon -ArgumentList "--terminate_existing_session --session_name $script:Session" -WindowStyle Hidden -Wait
  if (-not $Process.WaitForExit(120000)) { $Process.Kill(); logman.exe stop $script:Session -ets | Out-Null; throw 'PresentMon did not finish writing the recording' }
}
function Test-FrameRecording([string]$Folder) {
  $a = "--output_file `"$Folder\presentmon.csv`" --session_name $script:Session --stop_existing_session --timed 3 --terminate_after_timed --no_console_stats"
  $p = Start-Process $script:PresentMon -ArgumentList $a -PassThru -WindowStyle Hidden
  $null = $p.Handle
  if (-not $p.WaitForExit(15000)) { $p.Kill(); throw 'PresentMon did not stop' }
  if ($p.ExitCode -ne 0) { throw "PresentMon failed with code $($p.ExitCode)" }
}

# Returns the complete lines that were added to a log file since the last call.
function New-LogReader([string]$File) {
  $at = if (Test-Path $File) { (Get-Item $File).Length } else { 0 }
  @{ File = $File; Position = [long]$at; Rest = ''; Lines = New-Object 'Collections.Generic.List[string]' }
}
function Read-NewLine($Reader) {
  if (-not (Test-Path $Reader.File)) { return }
  $s = [IO.File]::Open($Reader.File, 'Open', 'Read', 'ReadWrite,Delete')
  try {
    if ($s.Length -le $Reader.Position) { return }
    [void]$s.Seek($Reader.Position, 'Begin'); $b = New-Object byte[] ($s.Length - $Reader.Position); $n = $s.Read($b, 0, $b.Length); $Reader.Position += $n
  } finally { $s.Dispose() }
  $text = $Reader.Rest + [Text.Encoding]::UTF8.GetString($b, 0, $n); $cut = $text.LastIndexOf("`n") + 1
  $Reader.Rest = $text.Substring($cut); $lines = @($text.Substring(0, $cut) -split "`r?`n" | Where-Object { $_ })
  $Reader.Lines.AddRange([string[]]$lines); $lines
}

# ---------- the Dust2 map's log ----------
# Follows a run through CS2's console log. Returns 'match', 'flight' or 'end' when that step happens.
function Read-RunStep([string]$Line, $State) {
  # Losing focus opens the pause menu, which stays open and would change the results.
  if ($Line -match '-> CSGO_GAME_UI_STATE_PAUSEMENU') { throw 'FOCUS: another window took over and CS2 opened its pause menu' }
  if (-not $State.Match -and $Line -match 'VProfLite started') { $State.Match = $true; return 'match' }
  # The map runs this command in the same tick in which it starts the camera flight. It also runs it once while
  # loading, so only the one after the match has started counts.
  if ($State.Match -and -not $State.Flight -and $Line -match 'DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing') { $State.Flight = $true; return 'flight' }
  if ($State.Flight -and $Line -match 'VProfLite stopped') { return 'end' }
}
# The first picture buffer CS2 creates has the full size. Later ones can be half or a quarter of it.
function Get-RenderSize([string[]]$Lines) {
  foreach ($l in $Lines) { if ($l -match '\bRT (\d+x\d+) ') { return $Matches[1] } }
  'unknown'
}

# CS Demo Manager adds a plugin to CS2 for each playback and removes it when the game has closed.
function Test-DemoPlugin([string]$Csgo) {
  (Test-Path "$Csgo\gameinfo.gi") -and [bool](Select-String -LiteralPath "$Csgo\gameinfo.gi" -SimpleMatch 'csgo/csdm' -Quiet)
}

# ---------- statistics ----------
# The demo ends on a fixed tick, so counting back from the last frame always gives the same part of it.
function Get-DemoFrame([BenchFrame[]]$All, [double]$Seconds, [double]$TailSkip) {
  $game = [BenchFrames]::Window($All, [double]::MinValue, [double]::MaxValue)
  if ($game.Count -eq 0) { throw 'No frames were recorded' }
  $end = $game[-1].Time - 1000 * $TailSkip; $begin = $end - 1000 * $Seconds
  if ($game[0].Time -gt $begin) { throw "The recording is shorter than $Seconds s plus $TailSkip s" }
  [BenchFrames]::Window($game, $begin, $end)
}
# The longest frame just before the moment the start was seen in the log, which is read with a small delay.
function Get-StartFrame([BenchFrame[]]$All, [double]$SeenAt) {
  $near = @([BenchFrames]::Window($All, $SeenAt - 700, $SeenAt + 100) | Sort-Object FrameTime -Descending)
  if ($near.Count -eq 0) { throw 'No frames were recorded at the start of the flight' }
  if ($near[0].FrameTime -lt 8) { Write-Host "  The usual long start frame is missing (longest: $([math]::Round($near[0].FrameTime, 1)) ms). The measured part can be up to 0.7 s off" -ForegroundColor Yellow }
  $near[0]
}
function Get-Percentile([double[]]$Sorted, [double]$P) {
  if ($Sorted.Count -eq 0) { return [double]::NaN }
  $at = ($Sorted.Count - 1) * $P; $low = [int][math]::Floor($at); $high = [math]::Min($low + 1, $Sorted.Count - 1)
  $Sorted[$low] + ($Sorted[$high] - $Sorted[$low]) * ($at - $low)
}
# Average FPS of the slowest share of frames. This is CapFrameX's "x% low average".
function Get-LowFps([double[]]$Sorted, [double]$Share) {
  $k = [int][math]::Max(1, [math]::Floor($Sorted.Count * $Share)); $sum = 0.0
  for ($i = $Sorted.Count - $k; $i -lt $Sorted.Count; $i++) { $sum += $Sorted[$i] }
  1000 * $k / $sum
}
# Stops with an error when the recording does not cover the whole measured part.
function Assert-Coverage([BenchFrame[]]$Frames, [double]$Seconds) {
  $covered = if ($Frames.Count) { ($Frames[-1].Time - $Frames[0].Time) / 1000 } else { 0 }
  if ($covered -lt $Seconds - 0.5) { throw "Only $([math]::Round($covered, 1)) of $Seconds s were recorded" }
}
function Measure-Frame([BenchFrame[]]$Frames) {
  if ($Frames.Count -lt 100) { throw "Only $($Frames.Count) frames were recorded in the measured part" }
  $n = $Frames.Count; $ft = New-Object double[] $n; $lat = New-Object 'Collections.Generic.List[double]'
  $sum = 0.0; $cpu = 0.0; $gpu = 0.0; $busy = 0; $gpuBound = 0; $over5 = 0; $over8 = 0; $modes = @{}
  for ($i = 0; $i -lt $n; $i++) {
    $f = $Frames[$i]; $ft[$i] = $f.FrameTime; $sum += $f.FrameTime; $modes[$f.Mode]++
    if ($f.FrameTime -gt 5) { $over5++ }; if ($f.FrameTime -gt 8) { $over8++ }
    if ($f.Latency -gt 0) { $lat.Add($f.Latency) }
    if (-not [double]::IsNaN($f.CpuBusy + $f.GpuBusy)) { $busy++; $cpu += $f.CpuBusy; $gpu += $f.GpuBusy; if ($f.GpuBusy -gt $f.CpuBusy) { $gpuBound++ } }
  }
  [array]::Sort($ft); $lat.Sort(); $latency = $lat.ToArray(); $median = Get-Percentile $ft 0.5
  $mean = $sum / $n; $square = 0.0; foreach ($x in $ft) { $square += ($x - $mean) * ($x - $mean) }
  $slow = 0; for ($i = $n - 1; $i -ge 0 -and $ft[$i] -gt 2.5 * $median; $i--) { $slow++ }
  $perFrame = { param($total, $digits) if ($busy) { [math]::Round($total / $busy, $digits) } else { '' } } # blank when not recorded
  $mode = $modes.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1
  [pscustomobject]@{
    Frames = $n; Seconds = [math]::Round($sum / 1000, 2)
    AvgFps = [math]::Round(1000 * $n / $sum, 1); P1Fps = [math]::Round(1000 / (Get-Percentile $ft 0.99), 1)
    Low1 = [math]::Round((Get-LowFps $ft 0.01), 1); Low01 = [math]::Round((Get-LowFps $ft 0.001), 1)
    MedianMs = [math]::Round($median, 3); P99Ms = [math]::Round((Get-Percentile $ft 0.99), 3); LongestMs = [math]::Round($ft[$n - 1], 2)
    Over5ms = $over5; Over8ms = $over8; SlowPercent = [math]::Round(100 * $slow / $n, 2); StdDevMs = [math]::Round([math]::Sqrt($square / $n), 3)
    CpuBusyMs = & $perFrame $cpu 3; GpuBusyMs = & $perFrame $gpu 3; GpuBoundPercent = & $perFrame (100 * $gpuBound) 1
    LatencyMs = [math]::Round((Get-Percentile $latency 0.5), 2); LatencyP99Ms = [math]::Round((Get-Percentile $latency 0.99), 2)
    PresentMode = $mode.Key; ModePercent = [math]::Round(100 * $mode.Value / $n, 1)
  }
}
# CS2 prints its own timing table (VProf) when a match ends.
function ConvertFrom-VProf([string[]]$Lines) {
  foreach ($l in $Lines) {
    if ($l -match '\[VProf\]\s+(\S.*?)\s+(\d+\.\d+)\s+(\d+\.\d+)\s+(\d+)\s+(\d+\.\d+)\s+(\d+\.\d+)\s+\d+\.\d+') {
      [pscustomobject]@{ Part = $Matches[1]; AvgMs = [double]::Parse($Matches[2], $script:Inv); P99Ms = [double]::Parse($Matches[3], $script:Inv); ActiveFrames = [int]$Matches[4]; ActiveAvgMs = [double]::Parse($Matches[5], $script:Inv) }
    }
  }
}
# Adds a row to a results file with numbers written the same way on every PC. New columns are added to old rows too.
function Add-ResultRow([string]$File, $Row) {
  $flat = [ordered]@{}
  foreach ($p in $Row.PSObject.Properties) { $flat[$p.Name] = if ($p.Value -is [double]) { $p.Value.ToString($script:Inv) } else { "$($p.Value)" } }
  $rows = @(if (Test-Path $File) { Import-Csv $File }) + [pscustomobject]$flat
  $columns = $rows | ForEach-Object { $_.PSObject.Properties.Name } | Select-Object -Unique
  $rows | Select-Object $columns | Export-Csv "$File.new" -NoTypeInformation -Encoding UTF8
  # The old file stays complete until the new one is. If it is open in another program, wait up to 5 minutes for it.
  for ($try = 1; ; $try++) {
    try { Move-Item -LiteralPath "$File.new" $File -Force -ErrorAction Stop; break }
    catch {
      if ($try -ge 300) { throw "$File stayed open in another program. The new row is in $File.new" }
      if ($try -eq 1) { Write-Host "  $File is open in another program. Close it to continue" -ForegroundColor Yellow }
      Start-Sleep 1
    }
  }
}

# ---------- graphs ----------
function New-Graph([string]$Title) {
  $ns = 'System.Windows.Forms.DataVisualization.Charting'; $font = New-Object Drawing.Font('Segoe UI', 20) # large, because the window shows the picture at a third of its size
  $c = New-Object "$ns.Chart"; $c.Width = 1600; $c.Height = 900; $c.BackColor = Get-ThemeColor 'Panel'
  $t = $c.Titles.Add($Title); $t.Font = New-Object Drawing.Font('Segoe UI', 28, [Drawing.FontStyle]::Bold); $t.Alignment = 'MiddleLeft'; $t.ForeColor = Get-ThemeColor 'Ink'
  $a = New-Object "$ns.ChartArea" 'main'; $a.BackColor = 'Transparent'
  foreach ($x in $a.AxisX, $a.AxisY) { $x.LabelStyle.Font = $font; $x.LabelAutoFitMaxFontSize = 20; $x.TitleFont = $font; $x.LabelStyle.ForeColor = Get-ThemeColor 'Muted'; $x.TitleForeColor = Get-ThemeColor 'Muted'; $x.LineColor = Get-ThemeColor 'Edge'; $x.MajorGrid.LineColor = Get-ThemeColor 'Line'; $x.MajorTickMark.Enabled = $false }
  $a.AxisX.MajorGrid.Enabled = $false; $a.AxisX.Interval = 1; $c.ChartAreas.Add($a)
  $c
}
function Save-ComparisonGraph([string]$ResultsFile, [string]$Picture) {
  $c = New-Graph 'CS2 benchmark: average of all runs per label (FPS)'; $font = New-Object Drawing.Font('Segoe UI', 20)
  $g = New-Object System.Windows.Forms.DataVisualization.Charting.Legend; $g.Docking = 'Top'; $g.Font = $font; $g.BackColor = 'Transparent'; $g.ForeColor = Get-ThemeColor 'Muted'; $c.Legends.Add($g)
  $groups = @(Import-Csv $ResultsFile | Group-Object Label)
  foreach ($m in @(@('AvgFps', 'Average', 'Light'), @('Low1', '1% low', 'Fire'), @('Low01', '0.1% low', 'Dark'))) {
    $s = $c.Series.Add($m[1]); $s.ChartType = 'Column'; $s.Color = Get-ThemeColor $m[2]; $s.LabelForeColor = Get-ThemeColor 'Ink'; $s.IsValueShownAsLabel = $true; $s.LabelFormat = '0'; $s.Font = $font; $s['MaxPixelPointWidth'] = '240'
    foreach ($q in $groups) {
      $v = ($q.Group | ForEach-Object { $n = 0.0; if ([double]::TryParse($_.($m[0]), [Globalization.NumberStyles]::Float, $script:Inv, ([ref]$n)) -and -not [double]::IsNaN($n) -and -not [double]::IsInfinity($n)) { $n } } | Measure-Object -Average).Average
      [void]$s.Points.AddXY("$($q.Name) ($($q.Count) runs)", $(if ($null -eq $v) { [DBNull]::Value } else { [double]$v })) # no number, no bar
    }
  }
  $c.SaveImage($Picture, 'Png'); $c.Dispose()
}
function Save-FrameTimeGraph([BenchFrame[]]$Frames, [string]$Title, [string]$Picture) {
  $c = New-Graph "$Title, cut off at 15 ms"; $a = $c.ChartAreas[0]; $top = 15; $start = $Frames[0].Time
  $a.AxisX.Title = 'Seconds'; $a.AxisX.Interval = 10; $a.AxisX.LabelStyle.Format = '0'; $a.AxisX.Minimum = 0; $a.AxisY.Minimum = 0; $a.AxisY.Maximum = $top
  $s = $c.Series.Add('frames'); $s.ChartType = 'FastLine'; $s.Color = Get-ThemeColor 'Fire'
  foreach ($f in $Frames) { [void]$s.Points.AddXY(($f.Time - $start) / 1000, [math]::Min($f.FrameTime, $top)) }
  $c.SaveImage($Picture, 'Png'); $c.Dispose()
}

# ---------- LatencyMon (it has no command line, so its buttons are clicked) ----------
function Open-LatencyMon {
  $p = Start-Process $script:LatencyMon -PassThru; $bar = $null
  for ($i = 0; $i -lt 15 -and -not $bar; $i++) {
    Start-Sleep 1; $w = [BenchWindow]::TopLevel([uint32]$p.Id, 'TMainForm')
    if ($w -eq [IntPtr]::Zero) { continue }
    try { $bar = [BenchWindow]::Children($w, 'TToolBar') | Where-Object { [BenchWindow]::ToolbarButtons($_) -eq 16 } | Select-Object -First 1 }
    catch { $bar = $null } # still loading and not answering yet, so try again
  }
  if (-not $bar) { if (-not $p.HasExited) { Stop-Process -Id $p.Id }; throw 'The LatencyMon window looks different than expected' }
  Start-Sleep 2 # let it finish loading before the first click
  [pscustomobject]@{ Process = $p; Window = $w; Bar = $bar; Tabs = [BenchWindow]::Children($w, 'TPageControl')[0] }
}
function Start-LatencyMonTest($L) { [BenchWindow]::Click($L.Bar, 20, 15) }
function Stop-LatencyMonTest($L) { [BenchWindow]::Click($L.Bar, 52, 15) }
function Save-LatencyMonResult($L, [string]$Prefix) {
  foreach ($tab in @(@('1-main', 28), @('2-stats', 95), @('3-processes', 170), @('4-drivers', 245), @('5-cpus', 315))) {
    [BenchWindow]::Click($L.Tabs, $tab[1], 12); Start-Sleep -Milliseconds 700
    [BenchWindow]::SavePicture($L.Window, "$Prefix-$($tab[0]).png")
    if ($tab[0] -ne '2-stats') { continue }
    foreach ($memo in [BenchWindow]::Children($L.Window, 'TMemo')) { $t = [BenchWindow]::Text($memo); if ($t.Length -gt 200) { [IO.File]::WriteAllText("$Prefix-report.txt", $t) } }
  }
}
# LatencyMon writes how long it measured into its report. Warns when that is much less than planned.
function Test-LatencyMonTime([string]$Report, [double]$Seconds) {
  $t = if (Test-Path $Report) { [regex]::Match([IO.File]::ReadAllText($Report), 'analyzing your system for\s+(\d+):(\d+):(\d+)') }
  $measured = if ($t -and $t.Success) { [int]$t.Groups[1].Value * 3600 + [int]$t.Groups[2].Value * 60 + [int]$t.Groups[3].Value } else { 0 }
  if ($measured -ge 0.8 * $Seconds) { return $true }
  Write-Host "  LatencyMon only measured $measured of $Seconds s, so do not use its results" -ForegroundColor Yellow
  $false
}
function Close-LatencyMon($L) {
  if ($L.Process.HasExited) { return }
  [void]$L.Process.CloseMainWindow()
  if (-not $L.Process.WaitForExit(8000)) { Stop-Process -Id $L.Process.Id }
}

Export-ModuleMember -Function *-*
