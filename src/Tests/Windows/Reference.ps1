# Calculates the same things with the PowerShell version, so that both versions can be compared. Each line of the output is a name and a value.
param([string]$Lib, [string]$Folder)
$ErrorActionPreference = 'Stop'
foreach ($m in 'BenchCommon', 'BenchHwInfo', 'BenchCompare', 'BenchDemo') { Import-Module "$Lib\$m.psm1" -Force -DisableNameChecking }
$inv = [Globalization.CultureInfo]::InvariantCulture
$lines = New-Object 'Collections.Generic.List[string]'
function Out-Value([string]$Name, $Value) { $script:lines.Add("$Name|$(if ($Value -is [double]) { $Value.ToString('R', $script:inv) } else { "$Value" })") }
foreach ($f in Get-ChildItem $Folder -Filter 'dust2-*.csv' | Sort-Object Name) {
  $all = [BenchFrames]::Read($f.FullName, 'CPUStartQPCTimeInMs'); $start = Get-StartFrame $all 5012200; $from = $start.Time + 500
  $frames = [BenchFrames]::Window($all, $from, $from + 110000); $s = Measure-Frame $frames
  Out-Value "$($f.BaseName) start" $start.FrameTime
  foreach ($p in $s.PSObject.Properties) { Out-Value "$($f.BaseName) $($p.Name)" $p.Value }
  $row = [ordered]@{ Label = $f.BaseName -replace '^dust2-|-\d$'; Run = $f.BaseName[-1]; Date = "2026-0$(if ($f.BaseName -like '*after*') { 2 } else { 1 })-0$($f.BaseName[-1])T10:00:00"; Resolution = '1280x720'; StartFrameMs = [math]::Round($start.FrameTime, 2) }
  foreach ($p in $s.PSObject.Properties) { $row[$p.Name] = $p.Value }; Add-ResultRow "$Folder\reference_results.csv" ([pscustomobject]$row)
  $d = Get-DemoFrame $all 60 3; $s = Measure-Frame $d; foreach ($p in $s.PSObject.Properties) { Out-Value "$($f.BaseName) demo $($p.Name)" $p.Value }
}
foreach ($file in 'reference_results.csv', 'real_results.csv') {
  $csv = "$Folder\$file"; $names = @(Get-ScoreLabel $csv); Out-Value "$file labels" ($names -join ','); $pair = Get-DefaultPair $names; Out-Value "$file pair" ($pair -join '>')
  foreach ($view in 'Overview', 'Latency', 'CPU and frame pacing') {
    $rows = @(Get-ScoreComparison $csv $pair[0] $pair[1] $view)
    foreach ($r in $rows) { Out-Value "$file $view $($r.Name) before" $r.Before; Out-Value "$file $view $($r.Name) after" $r.After; Out-Value "$file $view $($r.Name) percent" $r.Percent; Out-Value "$file $view $($r.Name) verdict" "$($r.Verdict) $($r.Tone)" }
    Out-Value "$file $view scale" (Get-BarScale $rows)
    foreach ($a in Get-ScoreAdvice $rows (Get-ScoreChange $csv $pair[0] $pair[1])) { Out-Value "$file $view advice" $a.Problem }
  }
  Out-Value "$file other changes" ((Get-ScoreChange $csv $pair[0] $pair[1]) -join '; ')
}
[void](Save-HwInfoResult "$Folder\ps-hw" ([DateTime]'2026-12-25 09:00:01') ([DateTime]'2026-12-25 09:00:11'))
foreach ($c in Get-CoreSpeed ([HwLog]::Read("$Folder\ps-hw.csv"))) { Out-Value "core $($c.Core)" $c.Percent; Out-Value "core $($c.Core) awake" $c.Awake }
foreach ($f in Get-ChildItem $Folder -Filter 'demo-*.json' | Sort-Object Name) {
  $game = [IO.File]::ReadAllText($f.FullName) | ConvertFrom-Json
  foreach ($id in '76561198000000001', '99') { $r = Select-DemoRound $game $id 60 10 3; Out-Value "$($f.BaseName) $id" "$($r.Round) $($r.FullBuy) $($r.Live) $($r.Alive) $($r.Over) $($r.Into) $($r.StartTick) $($r.Player) $($r.PlayerName) $($r.Own)"; foreach ($t in Get-DemoRoundText $r 60) { Out-Value "$($f.BaseName) $id" $t } }
}
[IO.File]::WriteAllLines("$Folder\reference.txt", $lines)
