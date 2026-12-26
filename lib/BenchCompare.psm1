# Compares two sets of runs: the average of every number, the difference and the change in percent.
$script:Inv = [Globalization.CultureInfo]::InvariantCulture
# Column of the results file, name, unit, and whether a higher number is better.
$script:Stats = @(
  @('AvgFps', 'Average FPS', 'FPS', $true), @('P1Fps', '1st percentile FPS', 'FPS', $true), @('Low1', '1% low', 'FPS', $true), @('Low01', '0.1% low', 'FPS', $true)
  @('MedianMs', 'Median frame time', 'ms', $false), @('P99Ms', '99th percentile frame time', 'ms', $false), @('LongestMs', 'Longest frame', 'ms', $false), @('StartFrameMs', 'Start frame', 'ms', $false), @('Over5ms', 'Frames over 5 ms', '', $false), @('Over8ms', 'Frames over 8 ms', '', $false), @('SlowPercent', 'Slow frames (over 2.5x median)', '%', $false)
  @('CpuBusyMs', 'CPU time per frame', 'ms', $false), @('GpuBusyMs', 'GPU time per frame', 'ms', $false), @('LatencyMs', 'Latency', 'ms', $false), @('LatencyP99Ms', '99th percentile latency', 'ms', $false)
  @('GpuBoundPercent', 'Frames limited by the GPU', '%', $null), @('StdDevMs', 'Frame time variation (std. dev.)', 'ms', $false), @('PaceMs', '99th percentile minus median', 'ms', $false)
)
# What each view of the comparison shows. The others get their numbers from HWiNFO64 and LatencyMon.
$script:Views = [ordered]@{
  'Overview'             = 'AvgFps', 'P1Fps', 'Low1', 'Low01', 'MedianMs', 'P99Ms', 'LongestMs', 'StartFrameMs', 'Over5ms', 'CpuBusyMs', 'GpuBusyMs', 'LatencyMs', 'LatencyP99Ms'
  'Latency'              = 'LatencyMs', 'LatencyP99Ms', 'LongestMs', 'Over5ms', 'Over8ms', 'SlowPercent'
  'CPU and frame pacing' = 'CpuBusyMs', 'GpuBusyMs', 'GpuBoundPercent', 'StdDevMs', 'PaceMs'
}
function Get-CompareView { @($script:Views.Keys) + 'Core stretching', 'DPC and cores', 'All HWiNFO64 values' }
$script:Conditions = [ordered]@{ Resolution = 'resolution'; Game = 'CS2 version'; Driver = 'graphics driver'; Map = 'map version'; Demo = 'demo'; StartTick = 'start of the demo part'; Round = 'demo round'; Pov = 'point of view'; SteamWindows = 'Steam windows'; Seconds = 'length'; PresentMode = 'present mode' }
$script:MainSensors = 'Core Clocks (avg)', 'Total CPU Usage', 'Max CPU/Thread Usage', 'CPU (Tctl/Tdie)', 'CPU Package Power', 'GPU Clock', 'GPU Core Load', 'GPU Temperature', 'GPU Hot Spot Temperature', 'GPU Power', 'Physical Memory Used'

# Missing and damaged numbers are left out.
function ConvertTo-Value([string]$Text) { $n = 0.0; if ([double]::TryParse($Text, [Globalization.NumberStyles]::Float, $script:Inv, ([ref]$n)) -and -not [double]::IsNaN($n) -and -not [double]::IsInfinity($n)) { $n } else { $null } }
function New-Comparison([string]$Name, [string]$Unit, $Before, $After, [string]$Verdict, [string]$Device, [bool]$Main) {
  # A change from zero has no percentage.
  $percent = if ($null -eq $Before -or $null -eq $After) { $null } elseif ($Before -eq $After) { 0.0 } elseif ($Before -eq 0) { $null } else { ($After - $Before) / [math]::Abs($Before) * 100 }
  [pscustomobject]@{ Name = $Name; Unit = $Unit; Before = $Before; After = $After; Difference = $(if ($null -ne $Before -and $null -ne $After) { $After - $Before }); Percent = $percent; Verdict = $Verdict; Tone = $(if ($Verdict -like 'Better*') { 'Win' } elseif ($Verdict -like 'Worse*') { 'Loss' }); Device = $Device; Main = $Main }
}
function Get-ScoreLabel([string]$File) { if (Test-Path -LiteralPath $File) { @(Import-Csv -LiteralPath $File) | Group-Object Label | Sort-Object { ($_.Group.Date | Measure-Object -Maximum).Maximum } -Descending | ForEach-Object Name } }

# The averages of the newest set in these results files (name of the test = file).
function Get-NewestScore([Collections.IDictionary]$Files) {
  $newest = $null
  foreach ($test in $Files.Keys) {
    if (-not (Test-Path -LiteralPath $Files[$test])) { continue }
    $rows = @(Import-Csv -LiteralPath $Files[$test]); $last = $rows | Sort-Object Date | Select-Object -Last 1
    if ($last -and (-not $newest -or $last.Date -gt $newest.Date)) { $newest = @{ Test = $test; Label = $last.Label; Date = $last.Date; Rows = @($rows | Where-Object Label -eq $last.Label) } }
  }
  if (-not $newest) { return }
  $score = [ordered]@{ Test = $newest.Test; Label = $newest.Label; Runs = $newest.Rows.Count }
  foreach ($c in 'AvgFps', 'Low1', 'Low01', 'LatencyMs') { $score[$c] = ($newest.Rows | ForEach-Object { ConvertTo-Value $_.$c } | Where-Object { $null -ne $_ } | Measure-Object -Average).Average }
  [pscustomobject]$score
}

# Two runs of the same setup are never exactly equal. If the runs of both sets overlap, the difference may be chance.
function Get-ScoreComparison([string]$File, [string]$Before, [string]$After, [string]$View = 'Overview') {
  $rows = @(Import-Csv -LiteralPath $File); $a = @($rows | Where-Object Label -eq $Before); $b = @($rows | Where-Object Label -eq $After)
  # Worked out here, so it also exists for results from before the variation was saved
  foreach ($r in $a + $b) { $p = ConvertTo-Value $r.P99Ms; $m = ConvertTo-Value $r.MedianMs; $r | Add-Member PaceMs $(if ($null -ne $p -and $null -ne $m) { ($p - $m).ToString($script:Inv) } else { '' }) -Force }
  foreach ($c in $script:Views[$View]) {
    $s = $script:Stats | Where-Object { $_[0] -eq $c }
    $va = @($a | ForEach-Object { ConvertTo-Value $_.($s[0]) } | Where-Object { $null -ne $_ }); $vb = @($b | ForEach-Object { ConvertTo-Value $_.($s[0]) } | Where-Object { $null -ne $_ })
    if (-not $va.Count -or -not $vb.Count) { continue }
    $ma = $va | Measure-Object -Average -Minimum -Maximum; $mb = $vb | Measure-Object -Average -Minimum -Maximum
    $verdict = if ($ma.Average -eq $mb.Average) { 'Same' }
    elseif ($ma.Maximum -ge $mb.Minimum -and $mb.Maximum -ge $ma.Minimum) { 'Too close to call' }
    elseif ($null -eq $s[3]) { 'Changed' }
    elseif (($mb.Average -gt $ma.Average) -eq $s[3]) { 'Better' } else { 'Worse' }
    if ($verdict -in 'Better', 'Worse' -and [math]::Min($va.Count, $vb.Count) -lt 2) { $verdict += ' (one run only)' }
    New-Comparison $s[1] $s[2] $ma.Average $mb.Average $verdict '' $true
  }
}
# What else was different between the two sets, because that can explain a change too.
function Get-ScoreChange([string]$File, [string]$Before, [string]$After) {
  $rows = @(Import-Csv -LiteralPath $File); $a = @($rows | Where-Object Label -eq $Before); $b = @($rows | Where-Object Label -eq $After)
  foreach ($c in $script:Conditions.Keys) {
    if ($rows[0].PSObject.Properties.Name -notcontains $c) { continue }
    $x, $y = foreach ($set in $a, $b) { ($set.$c | ForEach-Object { if (-not $_) { 'not recorded' } elseif ($c -eq 'Seconds') { [math]::Round((ConvertTo-Value $_)) } else { $_ } } | Sort-Object -Unique) -join ', ' }
    if ($x -ne $y) { "$($script:Conditions[$c]) ($x, then $y)" }
  }
}
function Get-ScoreNote([string]$File, [string]$Before, [string]$After) {
  $rows = @(Import-Csv -LiteralPath $File); $different = @(Get-ScoreChange $File $Before $After)
  "$(@($rows | Where-Object Label -eq $Before).Count) and $(@($rows | Where-Object Label -eq $After).Count) runs, averaged." + $(if ($different) { " Also different: $($different -join '; ')." })
}
# HWiNFO64's averages. Some names appear twice for one device, so those are matched by their order.
function Get-SensorComparison([string]$BeforeFile, [string]$AfterFile) {
  $read = { param($f) $seen = @{}; $map = [ordered]@{}; foreach ($r in Import-Csv -LiteralPath $f) { $k = "$($r.Device)|$($r.Sensor)|$($r.Unit)"; $seen[$k]++; $map["$k|$($seen[$k])"] = $r }; $map }
  $a = & $read $BeforeFile; $b = & $read $AfterFile; $first = @{}
  foreach ($k in $a.Keys) {
    if (-not $b.Contains($k)) { continue }
    $r = $a[$k]; $main = $script:MainSensors -contains $r.Sensor -and -not $first[$r.Sensor]; if ($main) { $first[$r.Sensor] = $true }
    New-Comparison $r.Sensor $r.Unit (ConvertTo-Value $r.Average) (ConvertTo-Value $b[$k].Average) '' $r.Device $main
  }
}
# ---------- core stretching ----------
# A stretched core reports its full clock but does less work. The effective clock alone cannot show that, because it also
# falls while a core sleeps. So it is compared with the clock times the share of time the core was awake (C0). 100 % means
# that the core did everything its clock promises. $Log is a HWiNFO64 log.
function Get-CoreSpeed($Log) {
  $parts = @{}
  for ($i = 0; $i -lt $Log.Names.Count; $i++) {
    if ($Log.Names[$i] -notmatch '^((?:[PE]-core|Core) \d+)( T\d+)? (Clock|Effective Clock|C0 Residency)\b(?!s)') { continue }
    $core = $Matches[1]; $thread = "$($Matches[2])"; if (-not $parts[$core]) { $parts[$core] = @{ Clock = -1; Threads = @{} } }
    if ($Matches[3] -eq 'Clock') { if ($parts[$core].Clock -lt 0) { $parts[$core].Clock = $i } } else { if (-not $parts[$core].Threads[$thread]) { $parts[$core].Threads[$thread] = @{} }; $parts[$core].Threads[$thread][$Matches[3]] = $i }
  }
  foreach ($core in $parts.Keys | Sort-Object { [int]($_ -replace '\D') }, { $_ }) {
    $best = $parts[$core].Threads.Values | Where-Object { $_.ContainsKey('Effective Clock') -and $_.ContainsKey('C0 Residency') } | Sort-Object { $Log.Stats($_['C0 Residency'])[1] } -Descending | Select-Object -First 1
    if ($parts[$core].Clock -lt 0 -or -not $best) { continue }
    $c = $Log.Values[$parts[$core].Clock]; $e = $Log.Values[$best['Effective Clock']]; $w = $Log.Values[$best['C0 Residency']]; $all = New-Object 'Collections.Generic.List[double]'
    # Moments in which the core slept nearly all the time say little about its speed.
    for ($i = 0; $i -lt $c.Length; $i++) { if ($c[$i] -gt 0 -and $w[$i] -ge 20 -and -not [double]::IsNaN($e[$i])) { $all.Add(100 * $e[$i] / ($c[$i] * $w[$i] / 100)) } }
    if ($all.Count -lt 10) { continue }
    $all.Sort(); [pscustomobject]@{ Core = $core; Percent = $all[[int][math]::Floor($all.Count / 2)]; Clock = $Log.Stats($parts[$core].Clock)[1]; Effective = $Log.Stats($best['Effective Clock'])[1]; Awake = $Log.Stats($best['C0 Residency'])[1] }
  }
}
$script:Stretched = 97 # percent
function Get-StretchComparison($Before, $After) {
  $b = @{}; foreach ($x in $After) { $b[$x.Core] = $x }; $both = @($Before | Where-Object { $b[$_.Core] })
  foreach ($a in $both) {
    $d = $b[$a.Core].Percent - $a.Percent; $verdict = if ([math]::Abs($d) -lt 2) { 'Same' } elseif ($d -gt 0) { 'Better' } else { 'Worse' }
    New-Comparison "$($a.Core), clock really reached" '%' $a.Percent $b[$a.Core].Percent $verdict '' $true
  }
  foreach ($a in $both) { foreach ($k in ('Clock', 'reported clock', 'MHz'), ('Effective', 'effective clock', 'MHz'), ('Awake', 'time awake (C0)', '%')) { New-Comparison "$($a.Core), $($k[1])" $k[2] $a.($k[0]) $b[$a.Core].($k[0]) '' '' $false } }
}

# ---------- DPCs ----------
# Reads LatencyMon's report. It names only the worst driver, not all of them.
function Read-DpcReport([string]$File) {
  $t = [IO.File]::ReadAllText($File)
  $number = { param($p) $m = [regex]::Match($t, "(?m)^$p[^:\r\n]*?:?\s{2,}([\d.]+)\s*$"); if ($m.Success) { [double]::Parse($m.Groups[1].Value, $script:Inv) } }
  $driver = { param($p) $m = [regex]::Match($t, "(?m)^$p\s*:\s*(\S+\.\w+)"); if ($m.Success) { $m.Groups[1].Value } else { '' } }
  $time = [regex]::Match($t, 'analyzing your system for\s+(\d+):(\d+):(\d+)'); $seconds = if ($time.Success) { [int]$time.Groups[1].Value * 3600 + [int]$time.Groups[2].Value * 60 + [int]$time.Groups[3].Value } else { 0 }
  $cpus = @([regex]::Matches($t, '(?m)^CPU (\d+) DPC total execution time \(s\):\s*([\d.]+)') | ForEach-Object { [pscustomobject]@{ Cpu = [int]$_.Groups[1].Value; Seconds = [double]::Parse($_.Groups[2].Value, $script:Inv) } })
  $sum = ($cpus | Measure-Object Seconds -Sum).Sum; $top = $cpus | Sort-Object Seconds -Descending | Select-Object -First 1
  [pscustomobject]@{ Seconds = $seconds; Cpus = $cpus; TopCpu = $top.Cpu; TopShare = $(if ($sum) { 100 * $top.Seconds / $sum } else { 0 }); TopLoad = $(if ($seconds) { 100 * $top.Seconds / $seconds } else { 0 })
    LongestDpc = & $number 'Highest DPC routine execution time'; LongestDriver = & $driver 'Driver with highest DPC routine execution time'; TotalDpc = & $number 'Total time spent in DPCs'; TotalDriver = & $driver 'Driver with highest DPC total execution time'
    LongestIsr = & $number 'Highest ISR routine execution time'; IsrDriver = & $driver 'Driver with highest ISR routine execution time'; Process = & $number 'Highest measured interrupt to process latency'; Faults = & $number 'Total number of hard pagefaults' }
}
function Get-DpcComparison($Before, $After) {
  $us = "$([char]0xB5)s"
  foreach ($k in ('LongestDpc', 'Longest DPC', $us), ('TotalDpc', 'Time in DPCs, all cores', '%'), ('LongestIsr', 'Longest interrupt (ISR)', $us), ('Process', 'Longest wait of a program', $us)) { New-Comparison $k[1] $k[2] $Before.($k[0]) $After.($k[0]) '' '' $true }
  foreach ($c in $Before.Cpus) { $o = $After.Cpus | Where-Object Cpu -eq $c.Cpu; if ($o -and $Before.Seconds -and $After.Seconds) { New-Comparison "CPU $($c.Cpu), time in DPCs" '%' (100 * $c.Seconds / $Before.Seconds) (100 * $o.Seconds / $After.Seconds) '' '' $true } }
  New-Comparison 'Hard page faults' '' $Before.Faults $After.Faults '' '' $false
}

# ---------- suggestions ----------
$script:Devices = [ordered]@{ '^(dxgkrnl|nvlddmkm|amdkmdag|igdkmd\w*|dxgmms\d)\.sys$' = 'graphics card'; '^(ndis|tcpip|netio|rt\w*|e\d\w+|netwtw\w*|afd)\.sys$' = 'network adapter'; '^(usbxhci|ucx01000|usbhub3?|wdf01000|hidusb|hidclass)\.sys$' = 'USB controller'; '^(storport|stornvme|nvme\w*|iastor\w*)\.sys$' = 'drive'; '^(hdaudbus|portcls|hdaudio|rtkvhd64|usbaudio2?)\.sys$' = 'audio device' }
function Get-DriverDevice([string]$Driver) { foreach ($p in $script:Devices.Keys) { if ($Driver -match $p) { return $script:Devices[$p] } }; '' }
function New-Advice([string]$Problem, [string]$Todo) { [pscustomobject]@{ Problem = $Problem; Todo = $Todo } }
# For the score views. $Rows is what Get-ScoreComparison returned, $Changes what else was different. At most three.
function Get-ScoreAdvice($Rows, [string[]]$Changes) {
  $r = @{}; foreach ($x in $Rows) { $r[$x.Name] = $x }; $list = @(); if (-not $r.Count) { return }
  $bad = { param($n) $r[$n] -and $r[$n].Tone -eq 'Loss' }
  $say = { param($n) $x = $r[$n]; ("{0}: {1:0.##} to {2:0.##} {3}" -f $n, $x.Before, $x.After, $x.Unit).Trim() }
  if ($Changes -and @($Rows | Where-Object Tone)) { $list += New-Advice "More than your own change was different: $($Changes -join '; ')." 'Repeat the older set under the same conditions. Until then you cannot tell which change caused the difference.' }
  if (& $bad 'Latency') { $list += New-Advice "$(& $say 'Latency')." $(if ($r['GPU time per frame'] -and (& $bad 'GPU time per frame')) { 'The GPU needs longer per frame too. Lower the resolution or the graphics settings first.' } else { 'Check that NVIDIA Reflex is on and no overlay or frame limit was added, then look at CPU and frame pacing.' }) }
  elseif (& $bad '99th percentile latency') { $list += New-Advice "$(& $say '99th percentile latency'), while the usual latency is about the same." 'These are single delays. Look at DPC and cores, and close background apps before the next test.' }
  if ((& $bad 'CPU time per frame') -and (& $bad 'GPU time per frame')) { $list += New-Advice "CPU and GPU both need longer per frame ($(& $say 'CPU time per frame'))." 'Something slows down the whole PC. Compare clocks and temperatures under All HWiNFO64 values.' }
  elseif (& $bad 'CPU time per frame') { $list += New-Advice "$(& $say 'CPU time per frame')." 'Close background apps, then look at Core stretching to see whether the cores keep their speed.' }
  elseif (& $bad 'GPU time per frame') { $list += New-Advice "$(& $say 'GPU time per frame')." 'Compare GPU clock, power and temperature under All HWiNFO64 values.' }
  $spikes = @('Frames over 8 ms', 'Frames over 5 ms', 'Longest frame', 'Frame time variation (std. dev.)', '99th percentile minus median', '0.1% low' | Where-Object { & $bad $_ })
  if ($spikes) { $list += New-Advice "More stutter. $(& $say $spikes[0])." 'Look at the frame time graph under Results. Spikes at the same place in every run come from the game, others from background programs or drivers.' }
  if (-not $list) {
    $good = @($Rows | Where-Object Tone -eq 'Win'); $close = @($Rows | Where-Object Verdict -eq 'Too close to call')
    $list = if ($good) { New-Advice "Better in $($good.Count) of $($Rows.Count) values, worse in none. $(& $say $good[0].Name)." 'Keep this change.' } elseif ($close) { New-Advice 'No clear difference between the two sets.' 'Decide by something else, or repeat both with at least 3 runs.' }
  }
  $list | Select-Object -First 3
}
function Get-StretchAdvice($After) {
  if (-not $After) { return }; $low = @($After | Where-Object Percent -lt $script:Stretched | Sort-Object Percent)
  if (-not $low) { return New-Advice ('No clock stretching. The slowest core reaches {0:0.0} % of its reported clock.' -f ($After | Measure-Object Percent -Minimum).Minimum) 'Nothing. A low effective clock alone is normal, because cores sleep between frames.' }
  New-Advice ("$($low.Count) of $(@($After).Count) cores are stretching. {0} reaches only {1:0.0} % of its reported clock." -f $low[0].Core, $low[0].Percent) 'Make the undervolt (Curve Optimizer) of these cores smaller, and check CPU temperature and power limits. Then test again.'
}
# $Usage: how busy each core was in percent (number of the core = percent), if HWiNFO64 recorded it.
function Get-DpcAdvice($Before, $After, $Usage) {
  $list = @(); $device = Get-DriverDevice $After.TotalDriver
  if ($After.LongestDpc -ge 500) { $list += New-Advice ("A DPC of {0} took {1:0} $([char]0xB5)s, which can cause a stutter." -f $After.LongestDriver, $After.LongestDpc) "Update or roll back the driver of the $(if ($d = Get-DriverDevice $After.LongestDriver) { $d } else { 'device this driver belongs to' })." }
  if ($After.TopShare -ge 70 -and $After.TopLoad -ge 5) {
    $free = $After.Cpus | Where-Object { $_.Cpu -ne $After.TopCpu -and $_.Cpu -ne 0 } | Sort-Object { if ($Usage -and $Usage.ContainsKey($_.Cpu)) { $Usage[$_.Cpu] } else { 0 } }, Seconds | Select-Object -First 1
    $list += New-Advice ("CPU {0} does {1:0} % of all DPC work, {2:0.0} % of its time. Most comes from {3}{4}." -f $After.TopCpu, $After.TopShare, $After.TopLoad, $After.TotalDriver, $(if ($device) { " ($device)" })) $(
      if ($device -and $free) { "Try moving the interrupts of the $device to CPU $($free.Cpu)$(if ($Usage) { ', the least busy core' }), with its interrupt affinity. Test again and undo it if it is not better." } else { 'Find the device of this driver and try another core for its interrupts. Test again and undo it if it is not better.' })
  }
  if ($Before.TotalDpc -and $After.TotalDpc -ge 1.5 * $Before.TotalDpc -and $After.TotalDpc -ge 1) { $list += New-Advice ('Time in DPCs grew from {0:0.0} to {1:0.0} %.' -f $Before.TotalDpc, $After.TotalDpc) "Undo what changed between the two tests, first at the $(if ($device) { $device } else { "driver $($After.TotalDriver)" })." }
  if (-not $list) { $list = New-Advice ("DPC work is low and spread well. The longest took {0:0} $([char]0xB5)s." -f $After.LongestDpc) 'Leave the core affinity as it is.' }
  $list | Select-Object -First 3
}
# What to compare first: the newest set with "baseline", or with the one before it. $Names has the newest set first.
function Get-DefaultPair([string[]]$Names) {
  $others = @($Names | Where-Object { $_ -ne 'baseline' }); $base = @($Names | Where-Object { $_ -eq 'baseline' })
  if ($base -and $others) { $base[0]; $others[0] } elseif ($others.Count -gt 1) { $others[1]; $others[0] } elseif ($Names) { $Names[0]; $Names[0] }
}
# The percentage at which a bar has its full length. Small counts and results that may be chance do not decide it, because
# one frame more or less can be 100 % and would make all other bars invisible.
function Get-BarScale($Rows) {
  $use = @($Rows | Where-Object { $_.Unit -and $_.Verdict -ne 'Too close to call' }); if (-not $use) { $use = @($Rows) }
  $top = ($use | ForEach-Object { [math]::Abs([double]$_.Percent) } | Measure-Object -Maximum).Maximum
  [math]::Max(1.0, [math]::Min(100.0, [double]$top))
}
function Get-BarShare([double]$Percent, [double]$Scale) { [math]::Min(1.0, [math]::Abs($Percent) / $Scale) }
function Format-Percent([double]$Percent) {
  if ($Percent -gt 9999) { '> 9999 %' } elseif ([math]::Abs($Percent) -ge 1000) { $Percent.ToString("+0' %';-0' %'") } else { $Percent.ToString("+0.0' %';-0.0' %';0.0' %'") }
}
Export-ModuleMember -Function ConvertTo-Value, Get-Score*, Get-NewestScore, Get-SensorComparison, Get-CompareView, Get-CoreSpeed, Get-StretchComparison, Read-DpcReport, Get-Dpc*, Get-DriverDevice, Get-StretchAdvice, Get-DefaultPair, Get-Bar*, Format-Percent
