# Compares two sets of runs: the average of every number, the difference and the change in percent.
$script:Inv = [Globalization.CultureInfo]::InvariantCulture
# Column of the results file, name, unit, and whether a higher number is better.
$script:Stats = @(
  @('AvgFps', 'Average FPS', 'FPS', $true), @('P1Fps', '1st percentile FPS', 'FPS', $true), @('Low1', '1% low', 'FPS', $true), @('Low01', '0.1% low', 'FPS', $true)
  @('MedianMs', 'Median frame time', 'ms', $false), @('P99Ms', '99th percentile frame time', 'ms', $false), @('LongestMs', 'Longest frame', 'ms', $false), @('StartFrameMs', 'Start frame', 'ms', $false), @('Over5ms', 'Frames over 5 ms', '', $false)
  @('CpuBusyMs', 'CPU time per frame', 'ms', $false), @('GpuBusyMs', 'GPU time per frame', 'ms', $false), @('LatencyMs', 'Latency', 'ms', $false), @('LatencyP99Ms', '99th percentile latency', 'ms', $false)
)
$script:Conditions = [ordered]@{ Resolution = 'resolution'; Game = 'CS2 version'; Driver = 'graphics driver'; Map = 'map version'; Demo = 'demo'; StartTick = 'start of the demo part'; Seconds = 'length'; PresentMode = 'present mode' }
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
function Get-ScoreComparison([string]$File, [string]$Before, [string]$After) {
  $rows = @(Import-Csv -LiteralPath $File); $a = @($rows | Where-Object Label -eq $Before); $b = @($rows | Where-Object Label -eq $After)
  foreach ($s in $script:Stats) {
    $va = @($a | ForEach-Object { ConvertTo-Value $_.($s[0]) } | Where-Object { $null -ne $_ }); $vb = @($b | ForEach-Object { ConvertTo-Value $_.($s[0]) } | Where-Object { $null -ne $_ })
    if (-not $va.Count -or -not $vb.Count) { continue }
    $ma = $va | Measure-Object -Average -Minimum -Maximum; $mb = $vb | Measure-Object -Average -Minimum -Maximum
    $verdict = if ($ma.Average -eq $mb.Average) { 'Same' }
    elseif ($ma.Maximum -ge $mb.Minimum -and $mb.Maximum -ge $ma.Minimum) { 'Too close to call' }
    elseif (($mb.Average -gt $ma.Average) -eq $s[3]) { 'Better' } else { 'Worse' }
    if ($verdict -in 'Better', 'Worse' -and [math]::Min($va.Count, $vb.Count) -lt 2) { $verdict += ' (one run only)' }
    New-Comparison $s[1] $s[2] $ma.Average $mb.Average $verdict '' $true
  }
}
# What else was different between the two sets, because that can explain a change too.
function Get-ScoreNote([string]$File, [string]$Before, [string]$After) {
  $rows = @(Import-Csv -LiteralPath $File); $a = @($rows | Where-Object Label -eq $Before); $b = @($rows | Where-Object Label -eq $After)
  $different = foreach ($c in $script:Conditions.Keys) {
    if ($rows[0].PSObject.Properties.Name -notcontains $c) { continue }
    $x, $y = foreach ($set in $a, $b) { ($set.$c | ForEach-Object { if ($_) { $_ } else { 'not recorded' } } | Sort-Object -Unique) -join ', ' }
    if ($x -ne $y) { "$($script:Conditions[$c]) ($x, then $y)" }
  }
  "$($a.Count) and $($b.Count) runs, averaged." + $(if ($different) { " Also different: $($different -join '; ')." })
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
Export-ModuleMember -Function ConvertTo-Value, Get-Score*, Get-NewestScore, Get-SensorComparison, Get-DefaultPair, Get-Bar*, Format-Percent
