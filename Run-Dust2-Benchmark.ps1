<#
CS2 Dust2 benchmark. Starts the workshop map "CS2 FPS BENCHMARK DUST2" straight from Steam, with no demo viewer,
plugin or -insecure. Each run is a fresh game start. Leave the mouse and keyboard alone while it runs.

  -Label "name"      name for this set of runs, e.g. "baseline" or "vbs-off"
  -Runs 3            scored runs (about 2.5 minutes each)
  -Width 1280 -Height 720   the resolution the game must run at
  -SteamHelper Tray  what happens to Steam's windows once CS2 runs: Tray (closed) or Keep
  -SkipDetails       skip the last run, which is not scored and records LatencyMon and GPU sensors
  -CheckOnly         only check whether the test could start (used by the window)
  -HwInfoOnly        no scored runs, only one run in which HWiNFO64 logs every sensor each 250 ms. It never counts. The
                     label may already exist, so this can be added to an earlier test
  -TraceStart        also record a Windows CPU trace (start.etl) around the start of the last run
  -DryRun            check everything without starting CS2

How the measured part is chosen: when the camera flight starts, the map's script loads the whole flight at once, which
makes one long frame. That frame is reported separately (StartFrameMs). Measuring begins 0.5 s after it and lasts 110 s.
#>
[CmdletBinding()]
param(
  [string]$Label = (Get-Date -Format 'yyyy-MM-dd_HHmm'),
  [ValidateRange(1, 10)][int]$Runs = 3,
  [ValidateRange(640, 7680)][int]$Width = 1280,
  [ValidateRange(480, 4320)][int]$Height = 720,
  [ValidateSet('Keep', 'Tray')][string]$SteamHelper = 'Tray',
  [switch]$SkipDetails,
  [switch]$HwInfoOnly,
  [switch]$TraceStart,
  [switch]$CheckOnly,
  [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot\lib\BenchCommon.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\lib\BenchHwInfo.psm1" -Force -DisableNameChecking
if ($HwInfoOnly) { $SkipDetails = $true; $TraceStart = $false }

$MapId = '3240880604'; $MeasureSeconds = 110; $SkipAfterStart = 0.5
$LoadLimit = 120; $FinishLimit = 150   # seconds
$steamDir = 'C:\Program Files (x86)\Steam'
$csgo = "$steamDir\steamapps\common\Counter-Strike Global Offensive\game\csgo"
$mapDir = "$steamDir\steamapps\workshop\content\730\$MapId"
$consoleLog = "$csgo\console.log"
$out = Join-Path $PSScriptRoot ('dust2_' + ($Label -replace '[^\w\-]', '_'))
$results = Join-Path $PSScriptRoot 'dust2_results.csv'

function Get-FileValue([string]$File, [string]$Pattern) { if ((Get-Content -LiteralPath $File -Raw) -match $Pattern) { $Matches[1] } else { '' } }

# ---------- checks ----------
if (-not $CheckOnly) { Repair-HwInfoSetting | Write-Host }
$problems = @(Get-CommonProblem $results -NeedLatencyMon:(-not $SkipDetails)) + @(if ($HwInfoOnly) { Get-HwInfoProblem })
foreach ($f in "$steamDir\steam.exe", "$csgo\steam.inf") { if (-not (Test-Path $f)) { $problems += "Not found: $f" } }
if (Test-DemoPlugin $csgo) { $problems += 'The CS Demo Manager plugin is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it' }
if (-not (Test-Path "$mapDir\publish_data.txt")) { $problems += "The map is not installed. Subscribe to it: https://steamcommunity.com/sharedfiles/filedetails/?id=$MapId" }
if (-not $DryRun -and -not (Get-Process steam -ErrorAction SilentlyContinue)) { $problems += 'Steam is not running' }
if (-not $DryRun -and (Test-Path $(if ($HwInfoOnly) { "$out\hwinfo.csv" } else { $out }))) { $problems += "The label '$Label' was already used. Choose another -Label" }
$video = Get-ChildItem "$steamDir\userdata\*\730\local\cfg\cs2_video.txt" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $video) { $problems += 'cs2_video.txt was not found. Start CS2 once' }
if ($problems) { $problems | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }; exit 1 }
if ($CheckOnly) { return }

$launch = "-applaunch 730 -condebug"
$saved = (Get-FileValue $video.FullName '"setting\.defaultres"\s+"(\d+)"') + 'x' + (Get-FileValue $video.FullName '"setting\.defaultresheight"\s+"(\d+)"')
if ($saved -ne "${Width}x$Height") { $launch += " -fullscreen -w $Width -h $Height" }
$launch += " +map_workshop $MapId de_dust2"
$info = Get-GameInfo; $info.Map = Get-FileValue "$mapDir\publish_data.txt" '"publish_time"\s+"(\d+)"'
Write-Host "CS2 $($info.Game), your saved resolution is $saved, the test runs at ${Width}x$Height"

if ($DryRun) {
  $tmp = Join-Path $env:TEMP ('cs2bench_' + [guid]::NewGuid().ToString('N')); [void](New-Item -ItemType Directory $tmp)
  Test-FrameRecording $tmp; Write-Host 'PresentMon works'
  if (-not $SkipDetails) {
    $lat = Open-LatencyMon
    try { Start-LatencyMonTest $lat; Start-Sleep 5; Stop-LatencyMonTest $lat; Start-Sleep 1; Save-LatencyMonResult $lat "$tmp\latencymon" } finally { Close-LatencyMon $lat }
    Write-Host "LatencyMon works: $(@(Get-ChildItem "$tmp\latencymon*").Count) files"
  }
  if ($HwInfoOnly) { $h = Test-HwInfoLog $tmp; Write-Host "HWiNFO64 works: $($h.Sensors) values, one line every $($h.IntervalMs) ms" }
  Write-Host "Would run $(if ($HwInfoOnly) { 1 } else { $Runs })x: steam.exe $launch`nDry run finished. CS2 was not started. Test files: $tmp"; return
}

# ---------- one run ----------
function Invoke-Run([string]$Name, [switch]$Details) {
  Assert-NotStopped; $launched = $false
  $csv = Join-Path $out "$Name.csv"; $logExisted = Test-Path $consoleLog
  # CS2 writes its console log again from the start in every run. An old, longer log would make the reader skip the
  # start of this run, so the 'flight' step is never seen and the run ends with 'did not start'. CS2 recreates it.
  if ($logExisted) { Remove-Item -LiteralPath $consoleLog -ErrorAction SilentlyContinue }
  $log = New-LogReader $consoleLog
  $trace = $Details -and $TraceStart; $tracing = $false; $game = $null; $lat = $null; $latDone = $false; $start = 0.0; $finished = $false; $recorder = $null
  $sensorTime = [Diagnostics.Stopwatch]::StartNew(); $sensorLog = if ($Details -and -not $SkipDetails -and (Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue)) { "$out\$Name-gpu.csv" }
  try {
    $recorder = Start-FrameRecording $csv
    if ($Details -and -not $SkipDetails) { $lat = Open-LatencyMon }
    Assert-NotStopped; Start-Process "$steamDir\steam.exe" -ArgumentList $launch; $launched = $true
    $clock = [Diagnostics.Stopwatch]::StartNew(); $flight = $null; $steps = @{}; $watch = @{ Tries = 0 }
    while (-not $finished) {
      Start-Sleep -Milliseconds $(if ($flight -and -not $tracing) { 500 } else { 25 }); Assert-NotStopped
      if (-not $game) { $game = Get-Process cs2 -ErrorAction SilentlyContinue | Select-Object -First 1 }
      elseif ($game.HasExited) { throw 'CS2 closed before the benchmark finished' }
      else { Assert-GameAlive $game $watch; if (-not $flight) { Show-Game $game $watch }; if ($game.MainWindowHandle -ne [IntPtr]::Zero) { Close-SteamWindow $watch $SteamHelper } }
      foreach ($line in Read-NewLine $log) {
        switch (Read-RunStep $line $steps) {
          'match' {
            if ($trace) { wpr.exe -start CPU | Out-Null; $tracing = $LASTEXITCODE -eq 0; if (-not $tracing) { Write-Host '  The Windows CPU trace could not be started' -ForegroundColor Yellow } }
          }
          'flight' { $start = Get-QpcMs; $flight = [Diagnostics.Stopwatch]::StartNew(); if ($lat) { Start-LatencyMonTest $lat } }
          'end' { $finished = $true }
        }
      }
      if ($tracing -and $flight -and $flight.Elapsed.TotalSeconds -gt 3) {
        wpr.exe -stop "$out\start.etl" | Out-Null; $trace = $false
        if ($LASTEXITCODE -eq 0) { $tracing = $false } else { throw "Windows could not save the CPU trace (code $LASTEXITCODE)" }
      }
      if ($sensorLog -and $flight -and -not $tracing -and $sensorTime.ElapsedMilliseconds -ge 1000) {
        $sensorTime.Restart(); nvidia-smi.exe --query-gpu=timestamp,pstate,clocks.gr,clocks.mem,power.draw,temperature.gpu,utilization.gpu --format=csv,nounits | Select-Object -Skip ([int](Test-Path $sensorLog)) | Out-File $sensorLog -Append -Encoding utf8
      }
      if ($lat -and -not $latDone -and $flight -and $flight.Elapsed.TotalSeconds -gt $MeasureSeconds) { Stop-LatencyMonTest $lat; $latDone = $true }
      # CS2 pauses and slows to a few FPS when another window takes over, so such a run is worthless.
      if ($flight -and $flight.Elapsed.TotalSeconds -lt $MeasureSeconds -and [BenchWindow]::ForegroundProcess() -ne $game.Id) { throw 'FOCUS: another window took over during the test' }
      if (-not $flight -and $clock.Elapsed.TotalSeconds -gt $LoadLimit) { throw "The benchmark did not start within $LoadLimit s" }
      if ($flight -and $flight.Elapsed.TotalSeconds -gt $FinishLimit) { throw "The benchmark did not finish within $FinishLimit s" }
    }
    if ($watch.Tries) { Write-Host "  CS2 started behind another window and was brought to the front" }
    if ($lat) { Invoke-Safely 'saving the LatencyMon results' { Save-LatencyMonResult $lat "$out\$Name-latencymon"; [void](Test-LatencyMonTime "$out\$Name-latencymon-report.txt" $MeasureSeconds) } }
  } finally {
    if ($tracing) { Invoke-Safely 'stopping the CPU trace' { wpr.exe -cancel | Out-Null } }
    if ($lat) { Invoke-Safely 'closing LatencyMon' { Close-LatencyMon $lat } }
    # Steam was told to start CS2. If that has not happened yet, wait for it, or it would open after the test has ended.
    for ($t = 0; $launched -and -not $game -and $t -lt 60 -and -not (Get-Process cs2 -ErrorAction SilentlyContinue); $t++) { Start-Sleep -Milliseconds 500 }
    # No CS2 was running before this run, so any CS2 is ours to close.
    foreach ($g in @(Get-Process cs2 -ErrorAction SilentlyContinue)) {
      Invoke-Safely 'closing CS2' { if (-not (Test-StoppedByInput)) { [void]$g.CloseMainWindow() }; if ((Test-StoppedByInput) -or -not $g.WaitForExit(15000)) { Stop-Process -Id $g.Id -Force; [void]$g.WaitForExit(5000) } }
    }
    if ($recorder) { Invoke-Safely 'stopping the recording' { Stop-FrameRecording $recorder } }
    Invoke-Safely 'saving the console log' {
      [void](Read-NewLine $log); [IO.File]::WriteAllLines("$out\$Name-console.txt", $log.Lines)
      if (-not $logExisted -and (Test-Path $consoleLog)) { Remove-Item -LiteralPath $consoleLog }
    }
  }
  $size = Get-RenderSize $log.Lines
  if ($size -ne "${Width}x$Height") { throw "CS2 ran at $size instead of ${Width}x$Height" }

  $all = [BenchFrames]::Read($csv, 'CPUStartQPCTimeInMs')
  $startFrame = Get-StartFrame $all $start
  $from = $startFrame.Time + 1000 * $SkipAfterStart
  $frames = [BenchFrames]::Window($all, $from, $from + 1000 * $MeasureSeconds)
  Assert-Coverage $frames $MeasureSeconds
  $vprof = @(ConvertFrom-VProf $log.Lines)
  if ($vprof) { $vprof | Export-Csv "$out\$Name-vprof.csv" -NoTypeInformation -Encoding UTF8 }
  [pscustomobject]@{ Frames = $frames; Stats = (Measure-Frame $frames); StartFrame = $startFrame; VProf = $vprof }
}
function Invoke-RunWithRetry([string]$Name, [switch]$Details) {
  Invoke-WithRetry { Invoke-Run $Name -Details:$Details } "$out\$Name.csv", "$out\$Name-gpu.csv"
}

# ---------- test ----------
[void](New-Item -ItemType Directory $out -Force); $rows = @(); $extraFailed = $false
$videoCopy = "$out\$(if ($HwInfoOnly) { 'hwinfo-' })cs2_video-backup.txt"
Copy-Item -LiteralPath $video.FullName $videoCopy; $videoHash = (Get-FileHash $video.FullName).Hash
try {
  if ($HwInfoOnly) {
    Write-Host 'HWiNFO64 run (not scored) ...'
    $r = Invoke-WithRetry { Invoke-WithHwInfo "$out\hwinfo-full.csv" { Invoke-Run 'hwinfo-run' } } "$out\hwinfo-full.csv", "$out\hwinfo-run.csv"
    $h = Save-HwInfoResult "$out\hwinfo" (ConvertTo-ClockTime $r.Frames[0].Time) (ConvertTo-ClockTime $r.Frames[-1].Time)
    Write-HwInfoSummary $h; Write-Host "  $($r.Stats.AvgFps) FPS average while HWiNFO64 was running`nSaved in $out"; return
  }
  for ($i = 1; $i -le $Runs; $i++) {
    Write-Host "Run $i of $Runs ..."; $r = Invoke-RunWithRetry "run$i"; $s = $r.Stats
    $row = [ordered]@{ Label = $Label; Run = $i; Date = Get-Date -Format s; Resolution = "${Width}x$Height"; StartFrameMs = [math]::Round($r.StartFrame.FrameTime, 2) }
    foreach ($p in $s.PSObject.Properties) { $row[$p.Name] = $p.Value }; $row.SteamWindows = $(if ($SteamHelper -eq 'Keep') { 'open' } else { 'closed' }); foreach ($k in $info.Keys) { $row[$k] = $info[$k] }
    $row = [pscustomobject]$row; Add-ResultRow $results $row; $rows += $row
    Save-FrameTimeGraph $r.Frames "Dust2 frame time, run $i (ms)" "$out\run$i-frametime.png"
    Write-Host "  $($s.AvgFps) FPS average, $($s.Low1) 1% low, $($s.Low01) 0.1% low, longest frame $($s.LongestMs) ms, start frame $($row.StartFrameMs) ms"
    Start-Sleep 5
  }
  Invoke-Safely 'drawing the comparison graph' { Save-ComparisonGraph $results (Join-Path $PSScriptRoot 'dust2_comparison.png') }
  if (-not $SkipDetails -or $TraceStart) {
    Write-Host 'Detail run (not scored) ...'
    try {
      $d = Invoke-RunWithRetry 'details' -Details; Write-Host "  $($d.Stats.AvgFps) FPS average with the extra tools running"
    } catch {
      # The scored runs are already saved, so only this part failed. Exit code 2 tells the window.
      if ("$_" -match '^STOPPED') { throw }; $extraFailed = $true; Write-Host "  This run failed: $_" -ForegroundColor Yellow
    }
  }
} finally {
  Invoke-Safely "putting back your video settings (copy: $videoCopy)" {
    if (-not (Test-Path $video.FullName) -or (Get-FileHash $video.FullName).Hash -ne $videoHash) {
      Copy-Item -LiteralPath $videoCopy $video.FullName -Force; Write-Host 'CS2 had changed your video settings file. It was put back.'
    }
  }
}
$rows | Format-Table Run, AvgFps, Low1, Low01, LongestMs, Over5ms, CpuBusyMs, GpuBusyMs, LatencyMs, StartFrameMs -AutoSize
Write-Host "Saved in $out. All runs: $results. Comparison graph: dust2_comparison.png"
if ($extraFailed) { exit 2 }
