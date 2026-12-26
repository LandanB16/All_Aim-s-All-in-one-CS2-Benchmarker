# Runs a test while HWiNFO64 logs every sensor. The free version has no command line for this, so its buttons are pressed.
# Reading 300 sensors four times a second costs CPU time. That is why these runs never count.
$ErrorActionPreference = 'Stop'
$script:Exe = 'C:\Program Files\HWiNFO64\HWiNFO64.EXE'
$script:Ini = 'C:\Program Files\HWiNFO64\HWiNFO64.INI'
$script:Key = 'HKCU\SOFTWARE\HWiNFO64'
$script:Backup = "$PSScriptRoot\hwinfo-backup"
$script:PollMs = 250
$script:Id = @{ Mode = 2746; Start = 1; Log = 1437; Save = 1; FileName = 1001 } # numbers of HWiNFO64's controls

if (-not ('HwLog' -as [type])) { Add-Type -Path "$PSScriptRoot\BenchHwInfo.cs" }

function Get-HwInfoProblem {
  if (-not (Test-Path $script:Exe)) { "Not found: $script:Exe"; return }
  if (-not (Test-Path $script:Ini)) { 'HWiNFO64 has no settings yet. Start it once and close it' }
}

# ---------- settings ----------
function Invoke-Reg([string]$Arguments) {
  cmd.exe /c "reg.exe $Arguments >nul 2>&1"
  if ($LASTEXITCODE -ne 0) { throw "Windows could not run: reg $Arguments" }
}
function Test-SettingKey([string]$Below) { Test-Path "Registry::$($script:Key -replace '^HKCU', 'HKEY_CURRENT_USER')$Below" }
# Returns the text of HWiNFO64's settings file for the test: fast polling, no log time limit, window not on top.
function ConvertTo-LogSetting([string]$Text) {
  $new = [ordered]@{ SensorInterval = $script:PollMs; SensorLogMaxTime = 0; SensorsTopmost = 0; SensorsOnly = 1; OpenSystemSummary = 0; AutoUpdate = 0 }
  foreach ($k in $new.Keys) { $Text = $Text -replace "(?m)^$k=.*\r?\n?", '' }
  $lines = ($new.Keys | ForEach-Object { "$_=$($new[$_])" }) -join "`r`n"
  if ($Text -notmatch '(?m)^\[Settings\]') { $Text = "[Settings]`r`n$Text" }
  ([regex]'(?m)^\[Settings\][ \t]*(\r?\n|$)').Replace($Text, "[Settings]`r`n$lines`r`n", 1)
}
# HWiNFO64 only logs the sensors that are switched on. Without its sensor list it uses all of them.
function Set-HwInfoLogSetting {
  [void](Restore-HwInfoSetting)
  $new = "$script:Backup.new"; if (Test-Path $new) { Remove-Item -LiteralPath $new -Recurse }
  [void](New-Item -ItemType Directory $new); Copy-Item -LiteralPath $script:Ini "$new\HWiNFO64.INI"
  $hasKey = Test-SettingKey
  if ($hasKey) { Invoke-Reg "export $script:Key `"$new\HWiNFO64.reg`" /y" }
  Rename-Item $new $script:Backup # from here on the copy is complete
  $ansi = [Text.Encoding]::GetEncoding(1252)
  [IO.File]::WriteAllText($script:Ini, (ConvertTo-LogSetting ([IO.File]::ReadAllText($script:Ini, $ansi))), $ansi)
  if ($hasKey -and (Test-SettingKey '\Sensors')) { Invoke-Reg "delete $script:Key\Sensors /f" }
}
# Puts the user's own HWiNFO64 settings back. HWiNFO64 must be closed, because it can write its settings when it ends.
function Restore-HwInfoSetting {
  if (-not (Test-Path $script:Backup)) { return $false }
  Copy-Item -LiteralPath "$script:Backup\HWiNFO64.INI" $script:Ini -Force
  if (Test-SettingKey) { Invoke-Reg "delete $script:Key /f" }
  if (Test-Path "$script:Backup\HWiNFO64.reg") { Invoke-Reg "import `"$script:Backup\HWiNFO64.reg`"" }
  Remove-Item -LiteralPath $script:Backup -Recurse
  $true
}

# For the start of a script or the window: repairs the settings if a crash or power cut ended an earlier test. The user may
# have changed HWiNFO64 since then, so the current settings are kept in a dated folder. Returns a message, or nothing.
function Repair-HwInfoSetting {
  if (-not (Test-Path $script:Backup)) { return }
  if (Get-Process HWiNFO64 -ErrorAction SilentlyContinue) { return 'An earlier test was interrupted, and your own HWiNFO64 settings still have to be put back. Close HWiNFO64 first' }
  $kept = "$(Split-Path $script:Backup)\hwinfo-replaced-$(Get-Date -Format 'yyyy-MM-dd_HHmmss')"; [void](New-Item -ItemType Directory $kept)
  if (Test-Path $script:Ini) { Copy-Item -LiteralPath $script:Ini $kept }
  if (Test-SettingKey) { Invoke-Reg "export $script:Key `"$kept\HWiNFO64.reg`" /y" }
  [void](Restore-HwInfoSetting)
  "An earlier test was interrupted. Your HWiNFO64 settings from before it were put back. The ones they replaced are in $kept"
}

# ---------- logging ----------
function Wait-HwWindow($Process, [string]$Class, [int]$Control, [int]$Seconds) {
  $t = [Diagnostics.Stopwatch]::StartNew()
  while ($t.Elapsed.TotalSeconds -lt $Seconds) {
    Assert-NotStopped; if ($Process.HasExited) { throw 'HWiNFO64 closed by itself' }
    $w = [HwWindow]::With([uint32]$Process.Id, $Class, $Control); if ($w -ne [IntPtr]::Zero) { return $w }
    Start-Sleep -Milliseconds 200
  }
  throw 'The HWiNFO64 window looks different than expected'
}
# Opens HWiNFO64 and starts its log. This happens before CS2 starts, because the save window takes the focus.
function Start-HwInfoLog($Process, [string]$Csv) {
  $w = Wait-HwWindow $Process 'ComboBox' $script:Id.Mode 30; Start-Sleep 1; [HwWindow]::Press($w, $script:Id.Start)
  $w = Wait-HwWindow $Process 'Button' $script:Id.Log 90; Start-Sleep 4 # let it find all sensors
  [HwWindow]::Press($w, $script:Id.Log)
  $d = Wait-HwWindow $Process 'Edit' $script:Id.FileName 15; Start-Sleep -Milliseconds 500
  [HwWindow]::Fill($d, $script:Id.FileName, $Csv); [HwWindow]::Press($d, $script:Id.Save)
  for ($i = 0; $i -lt 50 -and -not (Test-Path -LiteralPath $Csv); $i++) { Start-Sleep -Milliseconds 200 }
  if (-not (Test-Path -LiteralPath $Csv)) { throw 'HWiNFO64 did not start its log' }
  [HwWindow]::Minimize($w); $w
}
# Runs $Test while HWiNFO64 logs to $Csv. Afterwards HWiNFO64 is closed and has its own settings again.
function Invoke-WithHwInfo([string]$Csv, [scriptblock]$Test) {
  $p = $null; $w = [IntPtr]::Zero
  if (Get-Process HWiNFO64 -ErrorAction SilentlyContinue) { throw 'HWiNFO64 is already open. Close it first' }
  if (Test-Path -LiteralPath $Csv) { Remove-Item -LiteralPath $Csv } # left by a run that failed; HWiNFO64 would ask about it
  try {
    Set-HwInfoLogSetting
    $p = Start-Process $script:Exe -PassThru; $null = $p.Handle
    $w = Start-HwInfoLog $p $Csv
    & $Test
    if ($p.HasExited) { throw 'HWINFO: HWiNFO64 was closed during the test' }
  } finally {
    if ($p -and -not $p.HasExited) {
      # If its window is already gone, the button cannot be pressed, but the program may still be closing.
      if ($w -ne [IntPtr]::Zero) { try { [HwWindow]::Press($w, $script:Id.Log); Start-Sleep 2; [HwWindow]::Close($w) } catch { } }
      if ($w -eq [IntPtr]::Zero -or -not $p.WaitForExit(15000)) { Invoke-Safely 'closing HWiNFO64' { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; [void]$p.WaitForExit(5000) } } }
    }
    Invoke-Safely "putting back your HWiNFO64 settings (copy: $script:Backup)" {
      if (Get-Process HWiNFO64 -ErrorAction SilentlyContinue) { throw 'HWiNFO64 is still open. Close it, then open the benchmark window, which puts them back' }
      [void](Restore-HwInfoSetting)
    }
  }
}

# ---------- results ----------
# Cuts the log to the measured part and calculates the lowest, average and highest value of every sensor.
#   <prefix>-full.csv     everything HWiNFO64 logged, with the loading time
#   <prefix>.csv          only the measured part, in HWiNFO64's format
#   <prefix>-summary.csv  one line per sensor
function Save-HwInfoResult([string]$Prefix, [DateTime]$From, [DateTime]$To) {
  $n = [HwLog]::Cut("$Prefix-full.csv", "$Prefix.csv", $From, $To); $seconds = ($To - $From).TotalSeconds
  if ($n -lt 10) { Remove-Item -LiteralPath "$Prefix.csv"; throw "HWiNFO64 logged only $n lines in the measured part" }
  $log = [HwLog]::Read("$Prefix.csv"); $inv = [Globalization.CultureInfo]::InvariantCulture
  $covered = ($log.Times[-1] - $log.Times[0]).TotalSeconds
  if ($covered -lt 0.95 * $seconds) { Remove-Item -LiteralPath "$Prefix.csv"; throw "HWiNFO64 only logged $([math]::Round($covered)) of $([math]::Round($seconds)) s of the measured part" }
  $rows = for ($i = 0; $i -lt $log.Names.Count; $i++) {
    $s = $log.Stats($i); $null = $log.Names[$i] -match '^(.*?)\s*\[([^\[\]]*)\]$'; $name = $log.Names[$i]; $unit = ''
    if ($Matches -and $Matches[0] -eq $name) { $unit = $Matches[2]; $name = $Matches[1] }
    if ($unit -eq 'Yes/No') { $unit = '% of the time' }
    $v = foreach ($x in $s[0..2]) { if ([double]::IsNaN($x)) { '' } else { [math]::Round($x, 3).ToString($inv) } }
    [pscustomobject]@{ Device = $log.Devices[$i]; Sensor = $name; Unit = $unit; Min = $v[0]; Average = $v[1]; Max = $v[2]; Readings = [int]$s[3]; Column = $i }
  }
  $rows | Export-Csv "$Prefix-summary.csv" -NoTypeInformation -Encoding UTF8
  [pscustomobject]@{ Sensors = $log.Names.Count; Readings = $n; IntervalMs = [math]::Round($log.Interval()); Rows = $rows }
}
# The numbers most people look for first. All others are in the summary.
function Write-HwInfoSummary($Result) {
  Write-Host "  HWiNFO64 logged $($Result.Sensors) values, $($Result.Readings) times, one line every $($Result.IntervalMs) ms"
  foreach ($k in 'Core Clocks (avg)', 'Total CPU Usage', 'CPU (Tctl/Tdie)', 'CPU Package Power', 'GPU Clock', 'GPU Core Load', 'GPU Temperature', 'GPU Power') {
    $r = $Result.Rows | Where-Object Sensor -eq $k | Select-Object -First 1
    if ($r) { Write-Host ('  {0,-20} average {1,8} {2,-4} highest {3,8}' -f $k, $r.Average, $r.Unit, $r.Max) }
  }
}
# Used by -DryRun: logs for a few seconds without CS2.
function Test-HwInfoLog([string]$Folder) {
  $from = [DateTime]::Now
  Invoke-WithHwInfo "$Folder\hwinfo-full.csv" { Start-Sleep 6 }
  Save-HwInfoResult "$Folder\hwinfo" $from ([DateTime]::Now) 6>$null
}

Export-ModuleMember -Function *-*
