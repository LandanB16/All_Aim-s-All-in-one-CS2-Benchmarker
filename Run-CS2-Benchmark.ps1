<#
CS2 demo benchmark. Plays the same part of the same demo several times through CS Demo Manager,
records every frame with the PresentMon that ships with CapFrameX, then plays it once more with LatencyMon.
For FPS numbers without a demo viewer, use Run-Dust2-Benchmark.ps1 instead.

  -DryRun             check everything without starting CS2
  -Label "name"       name for this set of runs, e.g. "baseline" or "vbs-off"
  -UseGameResolution  play at your own CS2 resolution, fullscreen. CS Demo Manager's playback size is
                      changed for the test and put back afterwards. Without it: its own setting is used.
  -CheckOnly         only check whether the test could start (used by the window)
  -HwInfoOnly         no scored runs, only one playback in which HWiNFO64 logs every sensor each 250 ms. It never
                      counts. The label may already exist, so this can be added to an earlier test
  -Runs 3  -Seconds 60  -Demo <file.dem>  -SkipLatencyMon
  -SteamHelper Tray   what happens to Steam's windows once CS2 runs: Tray (closed) or Keep
  -StartTick 20000    start here. Without it: in the middle of a round in which both teams have a full buy
  -FocusPlayer <id>   Steam ID of the player to watch. Without it: you, or somebody else if you are not in the demo
                      Without -Demo: the newest demo on the desktop or in the downloads
  -AnalyzeOnly <csv>  only calculate the statistics of an existing recording

Steam must be running. CS2 is started by CS Demo Manager with -insecure, so restart CS2 before playing online.
Leave the mouse and keyboard alone during the test: CS2 slows down when another window takes over.
#>
[CmdletBinding()]
param(
  [string]$Label = (Get-Date -Format 'yyyy-MM-dd_HHmm'),
  [string]$Demo,
  [ValidateRange(1, 10)][int]$Runs = 3,
  [ValidateRange(20, 600)][int]$Seconds = 60,
  [ValidateRange(0, 1000000)][int]$StartTick = 0,
  [string]$FocusPlayer,
  [ValidateSet('Keep', 'Tray')][string]$SteamHelper = 'Tray',
  [switch]$UseGameResolution,
  [switch]$SkipLatencyMon,
  [switch]$HwInfoOnly,
  [switch]$CheckOnly,
  [switch]$DryRun,
  [string]$AnalyzeOnly
)
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot\lib\BenchCommon.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\lib\BenchHwInfo.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\lib\BenchDemo.psm1" -Force -DisableNameChecking
if ($HwInfoOnly) { $SkipLatencyMon = $true }; if (-not $Demo) { $Demo = Get-DefaultDemo }

$TickRate = 64; $WarmUp = 10; $TailSkip = 3; $LoadLimit = 240; $LoadTime = 15   # seconds, except the tick rate
$csdm = "$env:LOCALAPPDATA\Programs\cs-demo-manager\csdm.cmd"
$csdmCfg = "$env:USERPROFILE\.csdm\settings.json"
$csgo = 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo'
$out = Join-Path $PSScriptRoot ($Label -replace '[^\w\-]', '_')
$results = Join-Path $PSScriptRoot 'results.csv'

function Get-SettingNumber([string]$Text, [string]$Name) { [regex]::Match($Text, "`"setting\.$Name`"\s+`"(\d+)`"").Groups[1].Value }

if ($AnalyzeOnly) {
  $column = if ((Get-Content -LiteralPath $AnalyzeOnly -TotalCount 1) -match 'CPUStartQPCTimeInMs') { 'CPUStartQPCTimeInMs' } else { 'TimeInMs' }
  Measure-Frame (Get-DemoFrame ([BenchFrames]::Read($AnalyzeOnly, $column)) $Seconds $TailSkip) | Format-List; return
}

# ---------- checks ----------
if (-not $CheckOnly) { Repair-HwInfoSetting | Write-Host }
$problems = @(Get-CommonProblem $results -NeedLatencyMon:(-not $SkipLatencyMon)) + @(if ($HwInfoOnly) { Get-HwInfoProblem })
if (-not $Demo) { $problems += 'No demo was found on the desktop or in the downloads. Choose one with -Demo' }
foreach ($f in @($csdm, $csdmCfg, $Demo | Where-Object { $_ })) { if (-not (Test-Path -LiteralPath $f)) { $problems += "Not found: $f" } }
if (-not (Get-Process steam -ErrorAction SilentlyContinue)) {
  if ($DryRun) { Write-Host 'Note: Steam is not running. Start it before the real test.' -ForegroundColor Yellow } else { $problems += 'Steam is not running' }
}
if (Test-Path "$csdmCfg.bench-backup") { $problems += "An earlier test was interrupted. Your original CS Demo Manager settings are in $csdmCfg.bench-backup. Copy them over settings.json, or delete the backup if settings.json is fine" }
if (-not $DryRun -and (Test-Path $(if ($HwInfoOnly) { "$out\hwinfo.csv" } else { $out }))) { $problems += "The label '$Label' was already used. Choose another -Label" }
$video = Get-ChildItem 'C:\Program Files (x86)\Steam\userdata\*\730\local\cfg\cs2_video.txt' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$cfgText = $null; $cfgNew = $null
if ($UseGameResolution -and -not $video) { $problems += 'cs2_video.txt was not found' }
elseif ($UseGameResolution -and (Test-Path $csdmCfg)) {
  $text = Get-Content -LiteralPath $video.FullName -Raw; $w = Get-SettingNumber $text 'defaultres'; $h = Get-SettingNumber $text 'defaultresheight'
  $cfgText = [IO.File]::ReadAllText($csdmCfg)
  $playback = [regex]'("playback":\s*\{\s*"width":\s*)\d+(,\s*"height":\s*)\d+(,\s*"displayMode":\s*)"[^"]*"'
  if ($w -and $h -and $playback.Matches($cfgText).Count -eq 1) {
    $cfgNew = $playback.Replace($cfgText, { param($m) $m.Groups[1].Value + $w + $m.Groups[2].Value + $h + $m.Groups[3].Value + '"fullscreen"' })
    [void]($cfgNew | ConvertFrom-Json) # still valid JSON?
    Write-Host "Playback: ${w}x$h fullscreen (temporary)"
  } else { $problems += 'Could not read the resolution or the CS Demo Manager playback settings' }
}
if ($problems) { $problems | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }; exit 1 }
if ($CheckOnly) { return }

$pick = $null; $pov = if ($FocusPlayer) { if ($FocusPlayer -eq (Get-OwnSteamId)) { 'own' } else { 'chosen' } } else { '' }
if (-not $StartTick) {
  $pick = Select-DemoRound (Read-Demo $Demo) $(if ($FocusPlayer) { $FocusPlayer } else { Get-OwnSteamId }) $Seconds $WarmUp $TailSkip
  $StartTick = $pick.StartTick; Get-DemoRoundText $pick $Seconds | Write-Host
  if (-not $FocusPlayer) { $FocusPlayer = $pick.Player; $pov = if ($pick.Own) { 'own' } else { 'other' } }
}
$quitTick = $StartTick + ($WarmUp + $Seconds + $TailSkip) * $TickRate
$watchArgs = "watch `"$Demo`" --tick $StartTick --exec `"${quitTick}:quit`""
if ($FocusPlayer) { $watchArgs += " --focus-player $FocusPlayer" }

if ($DryRun) {
  $tmp = Join-Path $env:TEMP ('cs2bench_' + [guid]::NewGuid().ToString('N')); [void](New-Item -ItemType Directory $tmp)
  Write-Host "Would run $(if ($HwInfoOnly) { 1 } else { $Runs })x: csdm $watchArgs"
  Test-FrameRecording $tmp; Write-Host 'PresentMon works'
  if (-not $SkipLatencyMon) {
    $lat = Open-LatencyMon
    try { Start-LatencyMonTest $lat; Start-Sleep 5; Stop-LatencyMonTest $lat; Start-Sleep 1; Save-LatencyMonResult $lat "$tmp\latencymon" } finally { Close-LatencyMon $lat }
    Write-Host "LatencyMon works: $(@(Get-ChildItem "$tmp\latencymon*").Count) files"
  }
  if ($HwInfoOnly) { $hw = Test-HwInfoLog $tmp; Write-Host "HWiNFO64 works: $($hw.Sensors) values, one line every $($hw.IntervalMs) ms" }
  Write-Host "Dry run finished. CS2 was not started. Test files: $tmp"; return
}

if ($FocusPlayer) { Add-DemoToManager $csdm $Demo }

# ---------- one playback ----------
# With LatencyMon, $Expected is how long CS2 ran in the previous playback. That tells when the measured part starts and ends.
function Invoke-Playback([string]$Name, $Lat, [double]$Expected) {
  $csv = Join-Path $out "$Name.csv"; $limit = $LoadLimit + $WarmUp + $Seconds + $TailSkip
  $measuring = $false; $measured = $false; $focusAt = $null; $game = $null; $gameAt = 0; $recorder = $null; $player = $null; $done = $false; $watch = @{ Tries = 0 }
  $clock = [Diagnostics.Stopwatch]::StartNew()
  try {
    $recorder = Start-FrameRecording $csv
    $player = Start-Process $csdm -ArgumentList $watchArgs -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\$Name.log" -RedirectStandardError "$out\$Name.err.log"
    $null = $player.Handle
    while (-not $player.HasExited) {
      Start-Sleep -Milliseconds 200; Assert-NotStopped; $e = $clock.Elapsed.TotalSeconds
      if (-not $game) { $game = Get-Process cs2 -ErrorAction SilentlyContinue | Select-Object -First 1; $gameAt = $e }
      elseif (-not $game.HasExited) {
        Assert-GameAlive $game $watch; if ($game.MainWindowHandle -ne [IntPtr]::Zero) { Close-SteamWindow $watch $SteamHelper }
        if ([BenchWindow]::ForegroundProcess() -eq $game.Id) { if ($null -eq $focusAt) { $focusAt = $e } }
        elseif ($null -eq $focusAt -or $e - $gameAt -lt $LoadTime) { $focusAt = $null; Show-Game $game $watch } # no harm while loading
        else {
          # When CS2 quits, its window is gone a moment before the program ends. That is not a lost focus.
          Start-Sleep -Milliseconds 500; $game.Refresh()
          if (-not $game.HasExited -and $game.MainWindowHandle -ne [IntPtr]::Zero -and [BenchWindow]::ForegroundProcess() -ne $game.Id) { throw 'FOCUS: another window took over during the test' }
        }
      }
      $played = if ($game) { $e - $gameAt } else { 0 }
      if ($Lat -and -not $measuring -and $played -ge $Expected - $Seconds - $TailSkip) { Start-LatencyMonTest $Lat; $measuring = $true }
      if ($measuring -and -not $measured -and $played -ge $Expected - $TailSkip) { Stop-LatencyMonTest $Lat; $measured = $true }
      if ($e -gt $limit) { throw "CS2 did not quit by itself within $limit s, so it was closed. CS Demo Manager's plugin may need an update for the current CS2 version." }
    }
    $ended = Get-QpcMs; $total = $clock.Elapsed.TotalSeconds
    if ($measuring -and -not $measured) { Stop-LatencyMonTest $Lat }
    # csdm.cmd returns 0 even when it fails, so look for its success message
    $player.WaitForExit(); $log = (Get-Content "$out\$Name.log", "$out\$Name.err.log" -ErrorAction SilentlyContinue) -join ' '
    if ($log -notmatch 'Counter-Strike closed') { throw "CS Demo Manager did not finish the playback: $log" }
    if ($null -eq $focusAt -or $focusAt -gt $total - $Seconds - $TailSkip) { throw 'FOCUS: CS2 was not in front during the whole measured part' }
    $done = $true
  } finally {
    if (-not $done) {
      if ($measuring -and -not $measured) { Invoke-Safely 'stopping LatencyMon' { Stop-LatencyMonTest $Lat } }
      # No CS2 or demo playback ran before the test, so these are ours to close.
      Invoke-Safely 'closing CS2' { Get-Process cs2 -ErrorAction SilentlyContinue | Stop-Process -Force }
      # CS Demo Manager's background program removes its plugin once the game has closed, so never kill the whole
      # process tree. Normally the command ends by itself now. If not, only the command itself is stopped.
      if ($player) {
        Invoke-Safely 'stopping CS Demo Manager' {
          for ($t = 0; $t -lt 30 -and -not $player.WaitForExit(1000); $t++) { Get-Process cs2 -ErrorAction SilentlyContinue | Stop-Process -Force }
          if (-not $player.HasExited) { Get-CimInstance Win32_Process -Filter "ParentProcessId=$($player.Id)" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force } }
          for ($t = 0; $t -lt 15 -and (Test-DemoPlugin $csgo); $t++) { Start-Sleep 1 }
          if (Test-DemoPlugin $csgo) { throw 'its plugin is still installed in CS2. Play any demo in CS Demo Manager and close CS2 normally, which removes it' }
        }
      }
    }
    if ($recorder) { Invoke-Safely 'stopping the recording' { Stop-FrameRecording $recorder } }
  }
  if ($watch.Tries) { Write-Host '  CS2 started behind another window and was brought to the front' }
  [pscustomobject]@{ Csv = $csv; Played = $total - $gameAt; Ended = $ended }
}

# The measured part is counted back from the end, so a recording that stopped early would score another part.
function Read-Recording($Playback) {
  $all = [BenchFrames]::Read($Playback.Csv, 'CPUStartQPCTimeInMs')
  if ($all.Count -and $Playback.Ended - $all[-1].Time -gt 10000) { throw 'The recording stopped before CS2 did' }
  , $all
}

# ---------- test ----------
[void](New-Item -ItemType Directory $out -Force); $videoCopy = "$out\$(if ($HwInfoOnly) { 'hwinfo-' })cs2_video-backup.txt"
$videoBytes = if ($video) { [IO.File]::ReadAllBytes($video.FullName) }; $lat = $null; $rows = @(); $extraFailed = $false; $lengths = @(); $info = Get-GameInfo
if ($video) { Copy-Item -LiteralPath $video.FullName $videoCopy }
try {
  if ($cfgNew) { Copy-Item -LiteralPath $csdmCfg "$csdmCfg.bench-backup"; [IO.File]::WriteAllText($csdmCfg, $cfgNew) }
  if ($HwInfoOnly) {
    Write-Host 'HWiNFO64 run (not scored) ...'
    $r = Invoke-WithRetry { Invoke-WithHwInfo "$out\hwinfo-full.csv" { Invoke-Playback 'hwinfo-run' $null 0 } } "$out\hwinfo-full.csv", "$out\hwinfo-run.csv"
    $frames = Get-DemoFrame (Read-Recording $r) $Seconds $TailSkip
    $hw = Save-HwInfoResult "$out\hwinfo" (ConvertTo-ClockTime $frames[0].Time) (ConvertTo-ClockTime $frames[-1].Time)
    Write-HwInfoSummary $hw; Write-Host "  $((Measure-Frame $frames).AvgFps) FPS average while HWiNFO64 was running`nSaved in $out"; return
  }
  $played = 0
  for ($i = 1; $i -le $Runs; $i++) {
    Write-Host "Run $i of $Runs ..."; $r = Invoke-WithRetry { Invoke-Playback "run$i" $null 0 } "$out\run$i.csv"; $played = $r.Played
    $all = Read-Recording $r; $frames = Get-DemoFrame $all $Seconds $TailSkip; $s = Measure-Frame $frames; $lengths += ($all[-1].Time - $all[0].Time) / 1000
    $row = [pscustomobject]@{ Label = $Label; Run = $i; Date = (Get-Date -Format s); Demo = [IO.Path]::GetFileName($Demo); StartTick = $StartTick; Seconds = $Seconds; OwnResolution = [bool]$UseGameResolution; Resolution = $(if ($UseGameResolution) { "${w}x$h" } else { '' })
      Round = $(if ($pick) { $pick.Round } else { '' }); Pov = $pov; SteamWindows = $(if ($SteamHelper -eq 'Keep') { 'open' } else { 'closed' }); Game = $info.Game; Driver = $info.Driver }
    foreach ($p in $s.PSObject.Properties) { if ($p.Name -ne 'Seconds') { $row | Add-Member $p.Name $p.Value } } # Seconds is the planned length
    Add-ResultRow $results $row; $rows += $row
    Save-FrameTimeGraph $frames "Frame time, run $i (ms)" "$out\frametime_run$i.png"
    Write-Host "  $($s.AvgFps) FPS average, $($s.Low1) 1% low, $($s.Low01) 0.1% low, longest frame $($s.LongestMs) ms"
    Start-Sleep 5
  }
  $spread = $lengths | Measure-Object -Minimum -Maximum
  if ($spread.Maximum - $spread.Minimum -gt 15) { Write-Host "  The runs differ by $([math]::Round($spread.Maximum - $spread.Minimum)) s in length. If CS2 was closed early, that run scored another part of the demo" -ForegroundColor Yellow }
  Invoke-Safely 'drawing the comparison graph' { Save-ComparisonGraph $results (Join-Path $PSScriptRoot 'comparison.png') }
  if (-not $SkipLatencyMon) {
    Write-Host 'LatencyMon run ...'
    try {
      $lat = Open-LatencyMon
      [void](Invoke-WithRetry { Invoke-Playback 'latencymon' $lat $played } "$out\latencymon.csv"); Start-Sleep 1; Save-LatencyMonResult $lat "$out\latencymon"
      [void](Test-LatencyMonTime "$out\latencymon-report.txt" $Seconds)
    } catch {
      # The scored runs are already saved, so only this part failed. Exit code 2 tells the window.
      if ("$_" -match '^STOPPED') { throw }; $extraFailed = $true; Write-Host "  This run failed: $_" -ForegroundColor Yellow
    }
  }
} finally {
  if ($lat) { Invoke-Safely 'closing LatencyMon' { Close-LatencyMon $lat } }
  if ($cfgNew) {
    Invoke-Safely "putting back the CS Demo Manager settings (copy: $csdmCfg.bench-backup)" {
      [IO.File]::WriteAllText($csdmCfg, $cfgText)
      if ([IO.File]::ReadAllText($csdmCfg) -cne $cfgText) { throw 'the file is different from the copy' }
      Remove-Item -LiteralPath "$csdmCfg.bench-backup"
    }
  }
  if ($videoBytes) {
    Invoke-Safely "putting back your video settings (copy: $videoCopy)" {
      if (-not (Test-Path $video.FullName) -or [Convert]::ToBase64String([IO.File]::ReadAllBytes($video.FullName)) -ne [Convert]::ToBase64String($videoBytes)) {
        [IO.File]::WriteAllBytes($video.FullName, $videoBytes); Write-Host 'CS2 had changed your video settings file. It was put back.'
      }
    }
  }
}
$rows | Format-Table Run, AvgFps, Low1, Low01, LongestMs, Over5ms, LatencyMs -AutoSize
Write-Host "Saved in $out. All runs: $results. Comparison graph: comparison.png"
if ($extraFailed) { exit 2 }
