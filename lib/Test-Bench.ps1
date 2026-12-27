# Checks the benchmark's calculations on made-up recordings with known answers. Does not start CS2.
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot\BenchCommon.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchHwInfo.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchPlan.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchCompare.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchApps.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchTheme.psm1" -Force -DisableNameChecking
Import-Module "$PSScriptRoot\BenchDemo.psm1" -Force -DisableNameChecking
$script:failed = 0
function Assert([string]$Name, $Actual, $Expected) {
  if ("$Actual" -eq "$Expected") { Write-Host "ok    $Name" } else { $script:failed++; Write-Host "FAIL  $Name : got $Actual, expected $Expected" -ForegroundColor Red }
}
$tmp = [IO.Path]::GetTempFileName()
try {
  # 1000 frames: 990 of 1 ms, 9 of 10 ms and one of 20 ms, plus a second swap chain, an NA line and a line cut off at the end
  $lines = New-Object 'Collections.Generic.List[string]'; $t = 0.0; $inv = [Globalization.CultureInfo]::InvariantCulture
  $lines.Add('SwapChainAddress,PresentMode,TimeInMs,MsBetweenPresents,MsCPUBusy,MsGPUBusy,MsPCLatency'); $lines.Add('A,Flip,NA,NA,NA,NA,NA')
  for ($i = 1; $i -le 1000; $i++) { $f = if ($i -eq 500) { 20 } elseif ($i % 100 -eq 0) { 10 } else { 1 }; $t += $f; $lines.Add([string]::Format($inv, 'A,Flip,{0},{1},{1},0.5,{2}', $t, $f, $(if ($i -gt 980) { 4 } else { 2 }))) }
  foreach ($x in 1..5) { $lines.Add("B,Other,$x,500,500,1,9") }
  $lines.Add('A,Flip,20'); [IO.File]::WriteAllLines($tmp, $lines)
  $all = [BenchFrames]::Read($tmp, 'TimeInMs'); $w = [BenchFrames]::Window($all, 0, 1e9); $s = Measure-Frame $w
  Assert 'reads complete lines only' $all.Count 1005
  Assert 'keeps the busiest swap chain' $w.Count 1000
  Assert 'average FPS' $s.AvgFps 909.1
  Assert '1% low' $s.Low1 90.9
  Assert '0.1% low' $s.Low01 50
  Assert 'longest frame' $s.LongestMs 20
  Assert 'frames over 5 ms' $s.Over5ms 10
  Assert 'slow share' $s.SlowPercent 1
  Assert 'CPU time per frame' $s.CpuBusyMs 1.1
  Assert 'P1 FPS' $s.P1Fps 917.4
  Assert 'variation of the frame time' $s.StdDevMs 1.039
  Assert 'median and 99th percentile frame time' "$($s.MedianMs) $($s.P99Ms)" '1 1.09'
  Assert 'frames over 8 ms' $s.Over8ms 10
  Assert 'GPU time per frame' $s.GpuBusyMs 0.5
  Assert 'share limited by the GPU' $s.GpuBoundPercent 0
  Assert '99th percentile latency' $s.LatencyP99Ms 4
  Assert 'median latency' $s.LatencyMs 2
  Assert 'display mode of the measured chain' $s.PresentMode 'Flip'
  Assert 'window limits are respected' ([BenchFrames]::Window($all, 1, 50)).Count 50
  $err = ''; try { Measure-Frame ([BenchFrames]::Window($all, 0, 10)) } catch { $err = "$_" }
  Assert 'refuses a tiny recording' ($err -match '^Only 10 frames') $true
  $err = ''; try { Assert-Coverage $w 110 } catch { $err = "$_" }
  Assert 'refuses a recording that was cut off' ($err -match '^Only 1.1 of 110 s') $true
  $err = 'none'; try { Assert-Coverage $w 1 } catch { $err = "$_" }
  Assert 'accepts a complete recording' $err 'none'
  $noBusy = [BenchFrame[]]@($w | ForEach-Object { $x = $_; $x.CpuBusy = [double]::NaN; $x })
  $blank = Measure-Frame $noBusy
  Assert 'missing CPU times stay blank' ($blank.PSObject.Properties['CpuBusyMs'] -and "$($blank.CpuBusyMs)" -eq '') $true
  $err = ''; try { [void][BenchFrames]::Read($tmp, 'Nope') } catch { $err = "$_" }
  Assert 'names a missing column' ($err -match 'Column Nope is missing') $true
  $v = @(ConvertFrom-VProf '[VProf]          FrameTotal   1.09   2.95   109244   1.09   2.95     3.38   4.34      119   3.38   4.34', '[VProf]   Server Simulation   0.07   1.22     7614   0.97   1.46     1.37   1.90      119   1.37   1.90', '[VProf] FPS: Avg=918.2, P1=338.7')
  Assert 'VProf rows' $v.Count 2
  Assert 'VProf name with a space' $v[1].Part 'Server Simulation'
  Assert 'VProf active average' $v[1].ActiveAvgMs 0.97

  # demo part: counted back from the end. 1100 ms were recorded, so 0.5 s minus a 0.1 s tail is 500 to 1000 ms
  $d = Get-DemoFrame $all 0.5 0.1
  Assert 'demo part is exactly the planned one' "$($d[0].Time) $($d[-1].Time) $($d.Count)" '500 1000 446'
  $err = ''; try { [void](Get-DemoFrame $all 60 3) } catch { $err = "$_" }
  Assert 'refuses a demo recording that is too short' ($err -match 'shorter than 60 s') $true
  # start frame: the 20 ms frame, not the 10 ms frame that also lies in the search window
  Assert 'finds the start frame' (Get-StartFrame $all 700).FrameTime 20
  Assert 'start frame search is limited to its window' (Get-StartFrame $all 300).FrameTime 10
  # the map's log, with lines copied from real runs
  $warm = '12/25 07:34:20 DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing'; $go = '12/25 07:34:23 [VProf] VProfLite started.'; $stop = '12/25 07:36:32 [VProf] VProfLite stopped.'
  $state = @{}; Assert 'run steps in order, loading line ignored' ((@($warm, $go, $warm, $warm, $stop) | ForEach-Object { Read-RunStep $_ $state }) -join ' ') 'match flight end'
  $err = ''; try { Read-RunStep '12/25 07:25:44 ChangeGameUIState: CSGO_GAME_UI_STATE_INGAME -> CSGO_GAME_UI_STATE_PAUSEMENU' @{} } catch { $err = "$_" }
  Assert 'pause menu spoils the run, also while loading' ($err -match '^FOCUS') $true
  Assert 'full size, not the half size buffer' (Get-RenderSize 'x', '[RenderPipelineCsgo] RT 2560x1440 RGBA8888  : 1 Bytes', '[RenderPipelineCsgo] RT 1280x720 R16F  : 1 Bytes') '2560x1440'
  # real recordings start with a byte order mark and use another time column
  [IO.File]::WriteAllLines($tmp, [string[]]('SwapChainAddress,PresentMode,CPUStartQPCTimeInMs,MsBetweenPresents', 'A,Flip,5.5,1'), (New-Object Text.UTF8Encoding $true))
  $bom = [BenchFrames]::Read($tmp, 'CPUStartQPCTimeInMs')
  Assert 'reads a file with a byte order mark' "$($bom.Count) $($bom[0].Time -eq 5.5)" '1 True'
  # log reader: only new and complete lines
  [IO.File]::WriteAllText($tmp, "old`r`n"); $reader = New-LogReader $tmp
  [IO.File]::AppendAllText($tmp, "one`r`ntw"); $first = @(Read-NewLine $reader) -join '|'
  [IO.File]::AppendAllText($tmp, "o`r`n"); $second = @(Read-NewLine $reader) -join '|'
  Assert 'log reader waits for complete lines' "$first $second" 'one two'
  # results file: a new column must not be lost
  Remove-Item -LiteralPath $tmp
  Add-ResultRow $tmp ([pscustomobject]@{ Label = 'a'; Fps = 1.5 }); Add-ResultRow $tmp ([pscustomobject]@{ Label = 'b'; Fps = 2.5; Extra = 'x' })
  $saved = @(Import-Csv $tmp)
  Assert 'results keep old rows and new columns' "$($saved.Count) $($saved[0].Fps) $($saved[1].Extra)" '2 1.5 x'
  # LatencyMon's own measuring time
  [IO.File]::WriteAllText($tmp, 'LatencyMon has been analyzing your system for  00:01:49  (hh:mm:ss) on all processors.')
  Assert 'LatencyMon time is long enough' (Test-LatencyMonTime $tmp 110) $true
  Assert 'LatencyMon time is too short (warning expected)' (Test-LatencyMonTime $tmp 200) $false
  Remove-Item -LiteralPath $tmp; Add-ResultRow $tmp ([pscustomobject]@{ Label = 'a'; Fps = 1.5 }); Add-ResultRow $tmp ([pscustomobject]@{ Label = 'b'; Fps = 2.5 })
  # a CS Demo Manager plugin that was left in CS2
  $fake = Join-Path $env:TEMP ('csgo_' + [guid]::NewGuid().ToString('N')); [void](New-Item -ItemType Directory $fake)
  try {
    Set-Content "$fake\gameinfo.gi" "Game csgo"; Assert 'clean CS2 has no demo plugin' (Test-DemoPlugin $fake) $false
    Set-Content "$fake\gameinfo.gi" "Game csgo/csdm"; Assert 'left demo plugin is found' (Test-DemoPlugin $fake) $true
  } finally { Remove-Item -LiteralPath $fake -Recurse }
  # a spoiled run is repeated once, other errors are not
  $n = @{ Tries = 0 }; $got = Invoke-WithRetry { $n.Tries++; if ($n.Tries -eq 1) { throw 'FROZEN: test (expected)' }; 'good' } $tmp
  Assert 'spoiled run is repeated and its file removed' "$got $($n.Tries) $(Test-Path $tmp)" 'good 2 False'
  $n.Tries = 0; $err = ''; try { Invoke-WithRetry { $n.Tries++; throw 'something else' } $tmp } catch { $err = "$_" }
  Assert 'other errors stop the test' "$err $($n.Tries)" 'something else 1'
  Add-ResultRow $tmp ([pscustomobject]@{ Label = 'a'; Fps = 1.5 }); Add-ResultRow $tmp ([pscustomobject]@{ Label = 'b'; Fps = 2.5 })
  # the window's Stop button: no test starts, and a spoiled one is not repeated
  $env:CS2BENCH_STOP = "$tmp.stop"; Assert 'no stop without the stop file' "$(Assert-NotStopped)" ''
  $n.Tries = 0; $err = ''; try { Invoke-WithRetry { $n.Tries++; [void](New-Item $env:CS2BENCH_STOP -ItemType File); throw 'FOCUS: lost' } $null } catch { $err = "$_" }
  Remove-Item "$tmp.stop"; $env:CS2BENCH_STOP = $null
  Assert 'stopping ends the test without a repeat' "$($err -match '^STOPPED') $($n.Tries)" 'True 1'
  $env:CS2BENCH_STOP = "$tmp.stop"; [IO.File]::WriteAllText($env:CS2BENCH_STOP, 'INPUT'); $err = ''; try { Assert-NotStopped } catch { $err = "$_" }
  $byInput = Test-StoppedByInput; [IO.File]::WriteAllText($env:CS2BENCH_STOP, ''); $byUser = Test-StoppedByInput; Remove-Item "$tmp.stop"; $env:CS2BENCH_STOP = $null
  Assert 'the reason of a stop' "$err $byInput $byUser $(Test-StoppedByInput)" 'STOPPED: input was detected True False False'
  # hands on the mouse and keyboard (time in ms, distance in counts)
  $c = New-Object InputCounter 0; $c.Move(200, 90); $c.Press(900); Assert 'input, the click on Start does not count' "$($c.Moves) $($c.Presses)" '0 0'
  $c.Move(2000, 2); $c.Move(2500, 2); Assert 'input, trembling does not count' $c.Moves 0
  $c.Move(4000, 9); $c.Move(4900, 9); $c.Move(5800, 9); Assert 'input, one long movement is forgiven' "$($c.Moves) $($c.Exceeded)" '1 False'
  $c.Move(6900, 9); Assert 'input, the second movement is too much' "$($c.Moves) $($c.Exceeded)" '2 True'
  $c = New-Object InputCounter 0; $c.Press(1500); Assert 'input, one key is too much' "$($c.Presses) $($c.Exceeded)" '1 True'
  $c = New-Object InputCounter 0; for ($i = 100; $i -le 10100; $i += 100) { $c.Move($i, 9) }; Assert 'input, hands that never rest are noticed after 10 s' $c.Moves 1
  [BenchInput]::Start(); $before = [BenchInput]::Counter; Start-Sleep -Milliseconds 1100; [void][BenchWindow]::BringToFront([IntPtr]1); Start-Sleep -Milliseconds 200; [BenchInput]::Stop()
  Assert 'input, a key tapped by this program does not count (hands off)' $before.Presses 0
  Assert 'recording time to clock time' ([math]::Abs(((ConvertTo-ClockTime ((Get-QpcMs) - 5000)) - [DateTime]::Now).TotalSeconds + 5) -lt 0.2) $true
  # HWiNFO64's settings for the test
  $ini = ConvertTo-LogSetting "[Settings]`r`nTheme=1`r`nSensorLogMaxTime=115`r`nSensorsTopmost=1`r`nMySensorInterval=5`r`n[LogfileSettings]`r`nCOMP_User=1`r`n"
  Assert 'HWiNFO64 settings are replaced, others kept' ($ini -replace "`r`n", '|') '[Settings]|SensorInterval=250|SensorLogMaxTime=0|SensorsTopmost=0|SensorsOnly=1|OpenSystemSummary=0|AutoUpdate=0|Theme=1|MySensorInterval=5|[LogfileSettings]|COMP_User=1|'
  # a HWiNFO64 log with a comma in a name, a Yes/No value, a missing value, and one line before and after the measured part
  $hw = "$tmp-hw"; $deg = [char]0xB0
  $text = ('Date,Time,"CPU, all [' + $deg + 'C]","Limit [Yes/No]","Errors []",'), '25.12.2026,9:0:0.900,99,Yes,7,'
  for ($i = 0; $i -lt 20; $i++) { $text += "25.12.2026,9:0:1.$(($i * 50).ToString("000")),$(40 + $i).5,$(if ($i -lt 5) { 'Yes' } else { 'No' }),$(if ($i -eq 3) { '' } else { $i })," }
  $text += '25.12.2026,9:0:3.000,99,Yes,7,', 'Date,Time,"CPU, all","Limit","Errors",', ',,CPU [#0]: Test,GPU,GPU,'
  [IO.File]::WriteAllLines("$hw-full.csv", $text, [Text.Encoding]::GetEncoding(1252)); $at = [DateTime]'2026-12-25 09:00:01'
  $h = Save-HwInfoResult $hw $at $at.AddSeconds(1); $c = Import-Csv "$hw-summary.csv"
  Remove-Item "$hw-full.csv", "$hw.csv", "$hw-summary.csv"
  Assert 'HWiNFO64 log is cut to the measured part' "$($h.Readings) $($h.Sensors) $($h.IntervalMs)" '20 3 50'
  Assert 'HWiNFO64 lowest, average, highest' "$($c[0].Device)|$($c[0].Sensor)|$($c[0].Unit)|$($c[0].Min)|$($c[0].Average)|$($c[0].Max)" "CPU [#0]: Test|CPU, all|$($deg)C|40.5|50|59.5"
  Assert 'HWiNFO64 Yes/No is a share of the time' "$($c[1].Unit) $($c[1].Average)" '% of the time 25'
  Assert 'HWiNFO64 missing value is skipped' "$($c[2].Readings) $($c[2].Average)" '19 9.842'
  # comparison of two sets
  $cmp = "$tmp-cmp.csv"
  [IO.File]::WriteAllLines($cmp, @('"Label","Date","Resolution","Game","AvgFps","Low1","LongestMs","Over5ms","LatencyMs"',
    '"old","2026-01-01T10:00:00","1280x720","1","100","50","10","0","2"', '"old","2026-01-01T10:05:00","1280x720","1","110","52","20","0","2"',
    '"new","2026-01-02T10:00:00","1280x720","2","125","51","5","3","2"', '"new","2026-01-02T10:05:00","1280x720","2","127","40","6","1","2"', '"one","2026-01-03T10:00:00","1280x720","2","90","50","30","0",""'))
  $c = @{}; Get-ScoreComparison $cmp 'old' 'new' | ForEach-Object { $c[$_.Name] = $_ }
  Assert 'compare, newest set first' ((Get-ScoreLabel $cmp) -join ' ') 'one new old'
  Assert 'compare, higher FPS is better' "$($c['Average FPS'].Before) $($c['Average FPS'].After) $($c['Average FPS'].Difference) $($c['Average FPS'].Percent) $($c['Average FPS'].Verdict)" '105 126 21 20 Better'
  Assert 'compare, shorter frame is better' "$([math]::Round($c['Longest frame'].Percent, 1)) $($c['Longest frame'].Verdict)" '-63.3 Better'
  Assert 'compare, overlapping runs' $c['1% low'].Verdict 'Too close to call'
  Assert 'compare, no percentage from zero' "[$($c['Frames over 5 ms'].Percent)] $($c['Frames over 5 ms'].Verdict)" '[] Worse'
  Assert 'compare, equal' "$($c['Latency'].Percent) $($c['Latency'].Verdict)" '0 Same'
  $one = @(Get-ScoreComparison $cmp 'old' 'one'); Assert 'compare, one run and a missing number' "$($one[0].Verdict) $($one.Name -contains 'Latency')" 'Worse (one run only) False'
  Assert 'compare, says what else changed' (Get-ScoreNote $cmp 'old' 'new') '2 and 2 runs, averaged. Also different: CS2 version (1, then 2).'
  Assert 'compare, color of the row' "$($c['Average FPS'].Tone)|$($c['Frames over 5 ms'].Tone)|$($c['1% low'].Tone)|$($c['Latency'].Tone)|$($one[0].Tone)" 'Win|Loss|||Loss'
  $new = Get-NewestScore ([ordered]@{ Dust2 = $cmp; Demo = "$cmp.missing" }); Assert 'newest result, with a missing number and a missing file' "$($new.Test) $($new.Label) $($new.Runs) $($new.AvgFps) $($new.Low1) [$($new.LatencyMs)]" 'Dust2 one 1 90 50 []'
  Assert 'no newest result without results' "$(Get-NewestScore ([ordered]@{ Demo = "$cmp.missing" }))" ''
  Assert 'compare, baseline is always before' "$((Get-DefaultPair 'baseline', 'b', 'a') -join '>') $((Get-DefaultPair 'b', 'a', 'Baseline') -join '>') $((Get-DefaultPair 'b', 'a') -join '>') $((Get-DefaultPair 'a') -join '>')" 'baseline>b Baseline>b a>b a>a'
  $bars = @([pscustomobject]@{ Percent = -8.0; Unit = 'FPS'; Verdict = 'Worse' }, [pscustomobject]@{ Percent = -100.0; Unit = ''; Verdict = 'Better' }, [pscustomobject]@{ Percent = -30.0; Unit = 'ms'; Verdict = 'Too close to call' })
  Assert 'compare, bar lengths' "$(Get-BarScale $bars) $(Get-BarShare -2 8) $(Get-BarShare -30 8) $(Get-BarScale $bars[1..2]) $(Get-BarScale @([pscustomobject]@{ Percent = 0.2; Unit = 'V'; Verdict = '' }))" '8 0.25 1 100 1'
  Assert 'compare, percent text' "$(Format-Percent 2.51)|$(Format-Percent -30.68)|$(Format-Percent 0)|$(Format-Percent 1234.5)|$(Format-Percent 74900)" '+2.5 %|-30.7 %|0.0 %|+1235 %|> 9999 %'
  # views and suggestions
  $view = @(Get-ScoreComparison $cmp 'old' 'new' 'Latency'); Assert 'compare, latency view' ($view.Name -join ', ') 'Latency, Longest frame, Frames over 5 ms'
  $tip = @(Get-ScoreAdvice $view @('driver (1, then 2)')); Assert 'suggestions, other changes come first' "$($tip.Count) $($tip[0].Problem) | $($tip[1].Problem)" '2 More than your own change was different: driver (1, then 2). | More stutter. Frames over 5 ms: 0 to 2.'
  $flat = @([pscustomobject]@{ Name = 'Latency'; Unit = 'ms'; Before = 2; After = 2.1; Verdict = 'Too close to call'; Tone = $null }); Assert 'suggestions, nothing from chance' @(Get-ScoreAdvice $flat @('x'))[0].Problem 'No clear difference between the two sets.'
  # core speed: core 0 sleeps half the time and is fine, core 1 is awake all the time and loses 10 %
  $core = "$tmp-core.csv"; $text = @('Date,Time,"Core 0 Clock [MHz]","Core 1 Clock [MHz]","Core Clocks (avg) [MHz]","Core 0 T0 Effective Clock [MHz]","Core 0 T1 Effective Clock [MHz]","Core 1 T0 Effective Clock [MHz]","Core 0 T0 C0 Residency [%]","Core 0 T1 C0 Residency [%]","Core 1 T0 C0 Residency [%]",')
  for ($i = 0; $i -lt 20; $i++) { $text += "25.12.2026,9:0:$i.000,5000,5000,5000,2500,50,4500,50,1,100," }; [IO.File]::WriteAllLines($core, $text)
  $speed = @(Get-CoreSpeed ([HwLog]::Read($core))); Remove-Item $core
  Assert 'core stretching, sleeping is not stretching' (($speed | ForEach-Object { "$($_.Core) $($_.Percent)" }) -join ', ') 'Core 0 100, Core 1 90'
  Assert 'core stretching, suggestion' "$((Get-StretchAdvice $speed).Problem) | $((Get-StretchAdvice $speed[0]).Problem -match '^No clock')" '1 of 2 cores are stretching. Core 1 reaches only 90.0 % of its reported clock. | True'
  $us = [char]0xB5
  [IO.File]::WriteAllText($cmp, "LatencyMon has been analyzing your system for  00:01:40  (hh:mm:ss) on all processors.`r`nHighest DPC routine execution time ($($us)s):              612.5`r`nDriver with highest DPC routine execution time:       nvlddmkm.sys - x`r`nDriver with highest DPC total execution time:         dxgkrnl.sys - x`r`nTotal time spent in DPCs (%)                          1.36`r`nCPU 0 DPC total execution time (s):                   0.1`r`nCPU 1 DPC total execution time (s):                   9.8`r`nCPU 2 DPC total execution time (s):                   0.1`r`nCPU 3 DPC total execution time (s):                   0.0`r`nTotal number of hard pagefaults                       37`r`n")
  $dpc = Read-DpcReport $cmp; Assert 'DPC report' "$($dpc.Seconds) $($dpc.LongestDpc) $($dpc.LongestDriver) $($dpc.TotalDpc) $($dpc.Faults) $($dpc.TopCpu) $($dpc.TopShare) $([math]::Round($dpc.TopLoad, 1))" '100 612.5 nvlddmkm.sys 1.36 37 1 98 9.8'
  $tip = @(Get-DpcAdvice $dpc $dpc @{ 0 = 1; 1 = 50; 2 = 20; 3 = 60 }); Assert 'DPC suggestions, not to CPU 0 and not to a busy core' "$($tip.Count) $($tip[1].Todo -match 'graphics card to CPU 2, the least busy core')" '2 True'
  Assert 'DPC driver to device' "$(Get-DriverDevice 'NDIS.sys')|$(Get-DriverDevice 'USBXHCI.SYS')|$(Get-DriverDevice 'other.sys')" 'network adapter|USB controller|'
  # demo rounds, 64 ticks a second: 1 pistol, 2 long but the own player dies early, 3 shorter but survived, 4 one-sided and longest
  $game = [pscustomobject]@{ tickrate = 64; players = [pscustomobject]@{ '11' = [pscustomobject]@{ name = 'me' }; '22' = [pscustomobject]@{ name = 'other' } }
    rounds = @(foreach ($q in (1, 'pistol', 'pistol', 100), (2, 'full', 'full', 110), (3, 'full', 'full', 90), (4, 'full', 'eco', 115)) { [pscustomobject]@{ number = $q[0]; freezeTimeEndTick = $q[0] * 10000; endTick = $q[0] * 10000 + 64 * $q[3]; teamAEconomyType = $q[1]; teamBEconomyType = $q[2]; teamAEquipmentValue = 100 * $q[0]; teamBEquipmentValue = 1 } })
    kills = @([pscustomobject]@{ roundNumber = 2; victimSteamId = 11; tick = 20000 + 64 * 50 }) }
  $me = Select-DemoRound $game '11' 60 10 3; Assert 'demo, a round the own player survives comes first' "$($me.Round) $($me.Own) $($me.Alive) $($me.Into) $($me.StartTick)" "3 True 60 27 $(30000 + 64 * 17)"
  $no = Select-DemoRound $game '99' 60 10 3; Assert 'demo, without the own player the longest round' "$($no.Round) $($no.Own) $($no.PlayerName) $($no.Into)" '2 False other 47'
  $game.rounds = @($game.rounds[0], $game.rounds[3]); $game.rounds[1].endTick = 40000 + 64 * 50; $no = Select-DemoRound $game '' 60 10 3
  Assert 'demo, no full buy and a round that is too short' "$($no.Round) $($no.FullBuy) $($no.Into) $($no.Over)" '4 False 15 28'
  $head = '"Device","Sensor","Unit","Min","Average","Max","Readings","Column"'
  [IO.File]::WriteAllLines($cmp, @($head, '"GPU","GPU Power","W","1","100","9","5","0"', '"GPU","Out","W","1","10","9","5","1"', '"GPU","Out","W","1","20","9","5","2"', '"GPU","Gone","W","1","20","9","5","3"'))
  [IO.File]::WriteAllLines("$cmp.2", @($head, '"GPU","Out","W","1","11","9","5","0"', '"GPU","GPU Power","W","1","90","9","5","1"', '"GPU","Out","W","1","10","9","5","2"'))
  Assert 'compare HWiNFO64 values' ((Get-SensorComparison $cmp "$cmp.2" | ForEach-Object { "$($_.Name) $($_.Percent) $($_.Main)" }) -join ', ') 'GPU Power -10 True, Out 10 False, Out -50 False'
  Remove-Item $cmp, "$cmp.2"
  # background apps: what must never be on the list of apps to close
  $pf = 'C:\Program Files'
  foreach ($k in ('explorer', "$env:windir\explorer.exe", 'Windows'), ('dwm', "$($env:windir.ToUpper())\System32\dwm.exe", 'Windows'), ('csrss', '', 'protected'), ('steamwebhelper', "$pf (x86)\Steam\bin\steamwebhelper.exe", 'Steam'), ('MSIAfterburner', "$pf (x86)\MSI Afterburner\MSIAfterburner.exe", 'GPU overclock tool'), ('RTSSHooksLoader64', "$pf (x86)\RivaTuner Statistics Server\RTSSHooksLoader64.exe", 'GPU overclock tool'),
    ('GPU Tweak III', "$pf (x86)\ASUS\GPUTweakIII\GPU Tweak III.exe", 'GPU overclock tool'), ('Monitor', "$pf (x86)\ASUS\GPUTweakIII\Monitor.exe", 'GPU overclock tool'), ('faceitclient', "$pf\FACEIT AC\faceitclient.exe", 'anti-cheat'), ('StartMenu', "$pf\Open-Shell\StartMenu.exe", 'Start menu'), ('FanControl', 'C:\Tools\FanControl.exe', 'fan control'),
    ('Discord', 'C:\Users\x\AppData\Local\Discord\Discord.exe', ''), ('OneDrive', "$pf\Microsoft OneDrive\OneDrive.exe", ''), ('steamvr_fake', 'C:\Windows2\a.exe', '')) { Assert "background app $($k[0])" "$(Get-KeepReason $k[0] $k[1])" $k[2] }
  $run = @(Get-RunningApp); Assert 'background apps, this program is left alone' @($run.Processes | Where-Object Id -eq $PID).Count 0
  Assert 'background apps, Windows itself always stays' @($run | Where-Object { $_.Name -in 'explorer', 'dwm', 'csrss', 'winlogon', 'sihost' -and -not $_.Keep }).Count 0
  Assert 'arguments of a program' "$(Get-ArgumentText '"C:\a b\x.exe" --min "c d"')|$(Get-ArgumentText 'C:\x.exe -a')|$(Get-ArgumentText '"C:\a b\x.exe" ')" '--min "c d"|-a|'
  $some = @([pscustomobject]@{ Title = 'a'; Keep = $null; Processes = @([pscustomobject]@{ Id = 1 }, [pscustomobject]@{ Id = 2 }) }, [pscustomobject]@{ Title = 'b'; Keep = 'Steam'; Processes = @([pscustomobject]@{ Id = 3 }) }, [pscustomobject]@{ Title = 'c'; Keep = $null; Processes = @([pscustomobject]@{ Id = 4 }) })
  Assert 'left windows, only apps that may be closed and show one' "$((Select-Leftover $some @(2, 3)).Title)" 'a'
  # hiding and bringing back, with an own registry key and file
  $am = Get-Module BenchApps; $real = & $am { $script:State, $script:TrayKey }; $tray = 'HKCU:\SOFTWARE\CS2BenchTrayTest'; $state = "$tmp-apps.json"
  try {
    & $am { param($s, $t) $script:State = $s; $script:TrayKey = $t } $state $tray
    foreach ($i in 0, 1, 2) { [void](New-Item "$tray\$i" -Force); Set-ItemProperty "$tray\$i" ExecutablePath "C:\a\app$i.exe"; if ($i -lt 2) { Set-ItemProperty "$tray\$i" IsPromoted $i } }
    function Get-Icons { (0, 1, 2 | ForEach-Object { "[$((Get-ItemProperty "$tray\$_").IsPromoted)]" }) -join '' }
    Assert 'icons, only shown ones are hidden' "$(Hide-TrayIcon) $(Get-Icons) $(Test-AppState)" 'app1 [0][0][] True'
    Assert 'icons come back' "$(Restore-App) $(Get-Icons) $(Test-AppState)" 'The icons beside the clock are visible again [0][1][] False'
    $gone = [pscustomobject]@{ Title = 'Gone'; Path = 'C:\gone\gone_app.exe'; Starts = @(''); HadWindow = $false }
    & $am { param($a) Save-AppState ([pscustomobject]@{ Boot = Get-BootTime; Apps = @($a); Icons = @(); Windows = @() }) } $gone
    Assert 'an app that cannot be started is named once' "$(Restore-App)|$(Restore-App)" 'Please start these yourself: Gone (C:\gone\gone_app.exe is gone)|'
    & $am { param($a) Save-AppState ([pscustomobject]@{ Boot = '2020-01-01T00:00:00'; Apps = @($a); Icons = @(); Windows = @() }) } $gone
    Assert 'no apps are started after a restart of the PC' "[$(Restore-App)] $(Test-AppState)" '[] False'
    foreach ($bad in '{"Boot":"2026', ("`0" * 200), '') { [IO.File]::WriteAllText($state, $bad); Assert 'a damaged file does no harm' "[$(Restore-App)] $(Test-AppState)" '[] False' }
  } finally { & $am { param($r) $script:State, $script:TrayKey = $r } $real; Remove-Item $tray -Recurse; Remove-Item "$tmp-apps.json*" }
  $two = [pscustomobject]@{ Starts = @('a', 'b'); HadWindow = $false }; $was = [pscustomobject]@{ Starts = @('a'); HadWindow = $true }
  $on = [pscustomobject]@{ Starts = @('b'); HasWindow = $true }; $off = [pscustomobject]@{ Starts = @('x'); HasWindow = $false }
  Assert 'which copies have to be started' "$(Get-MissingStart $two $null)|$(Get-MissingStart $two $on)|$(Get-MissingStart $was $on)|$(Get-MissingStart $was $off)" 'a b|a||a'
  Assert 'install folders' ((('C:\Program Files\Epic Games\a\b\x.exe', 'C:\Users\u\AppData\Local\Programs\Ollama\lib\y.exe', 'D:\s\steamapps\common\G\bin\g.exe', 'C:\t\z.exe') | ForEach-Object { Get-InstallFolder $_ }) -join '|') 'C:\Program Files\Epic Games|C:\Users\u\AppData\Local\Programs\Ollama|D:\s\steamapps\common\G|C:\t'
  Assert 'terminal programs are recognized' "$(Test-ConsoleProgram "$env:windir\System32\cmd.exe") $(Test-ConsoleProgram "$env:windir\explorer.exe")" 'True False'
  # HWiNFO64's settings always come back. Uses its own file, folder and registry key, not the real ones.
  $hwm = Get-Module BenchHwInfo; $real = & $hwm { $script:Ini, $script:Key, $script:Backup }; $box = "$tmp-box"; [void](New-Item -ItemType Directory $box)
  $testKey = 'HKCU:\SOFTWARE\CS2BenchTest'; if (Test-Path $testKey) { Remove-Item $testKey -Recurse }
  try {
    & $hwm { param($b) $script:Ini = "$b\HWiNFO64.INI"; $script:Key = 'HKCU\SOFTWARE\CS2BenchTest'; $script:Backup = "$b\hwinfo-backup" } $box
    $own = "[Settings]`r`nTheme=1`r`nSensorLogMaxTime=115`r`n"; [IO.File]::WriteAllText("$box\HWiNFO64.INI", $own)
    [void](New-Item "$testKey\Sensors\Fan" -Force); Set-ItemProperty "$testKey\Sensors\Fan" Enabled 0
    function Get-Now { "$([IO.File]::ReadAllText("$box\HWiNFO64.INI") -ceq $own) $((Get-ItemProperty "$testKey\Sensors\Fan" -ErrorAction SilentlyContinue).Enabled) $(Test-Path "$testKey\Sensors\New") $(Test-Path "$box\hwinfo-backup")" }
    Set-HwInfoLogSetting; Assert 'HWiNFO64 settings for the test' "$(Get-Now) $(Test-Path "$testKey\Sensors")" 'False  False True False'
    [void](New-Item "$testKey\Sensors\New" -Force) # HWiNFO64 writes its own list during the test
    [void](Restore-HwInfoSetting); Assert 'HWiNFO64 settings come back' (Get-Now) 'True 0 False False'
    Assert 'nothing to repair after a normal end' "$(Repair-HwInfoSetting)" ''
    Set-HwInfoLogSetting; [void](New-Item "$testKey\Sensors\New" -Force); [IO.File]::WriteAllText("$box\HWiNFO64.INI", 'newer') # crash, then changed by the user
    $said = Repair-HwInfoSetting; $kept = @(Get-ChildItem "$box\hwinfo-replaced-*")[0].FullName
    Assert 'HWiNFO64 settings come back after a crash' "$(Get-Now) $($said -match 'were put back')" 'True 0 False False True'
    Assert 'replaced settings are kept' "$([IO.File]::ReadAllText("$kept\HWiNFO64.INI")) $((Get-Content "$kept\HWiNFO64.reg" -Raw) -match 'Sensors\\New')" 'newer True'
  } finally {
    & $hwm { param($r) $script:Ini, $script:Key, $script:Backup = $r } $real
    if (Test-Path $testKey) { Remove-Item $testKey -Recurse }; Remove-Item -LiteralPath $box -Recurse
  }
  # the window's plan: HWiNFO64 last, and nothing else when only its tests are wanted
  $o = @{ Dust2 = $true; Demo = $true; HwInfoOnly = $false; HwInfoAtEnd = $true; Details = $true; OwnResolution = $true; Label = 'plan test'; Runs = 2; Width = '1280'; Height = '720'; DemoFile = $PSCommandPath }
  $plan = @(Get-BenchPlan $o)
  Assert 'plan order' (($plan | ForEach-Object { "$($_.Test) $($_.Kind) $($_.Units)" }) -join ', ') 'Dust2 Scored 3, Demo Scored 3, Dust2 HWiNFO64 1, Demo HWiNFO64 1'
  Assert 'plan, scored Dust2' $plan[0].Arguments '-Label "plan test" -Width 1280 -Height 720 -Runs 2'
  Assert 'plan, demo with HWiNFO64' $plan[3].Arguments "-Label `"plan test`" -Demo `"$PSCommandPath`" -UseGameResolution -HwInfoOnly"
  Assert 'plan has no problems' @(Get-PlanProblem $o).Count 0
  $o.HwInfoOnly = $true; Assert 'plan with only HWiNFO64' ((Get-BenchPlan $o | ForEach-Object { "$($_.Test) $($_.Kind)" }) -join ', ') 'Dust2 HWiNFO64, Demo HWiNFO64'
  $o.HwInfoOnly = $false; $o.HwInfoAtEnd = $false; $o.Details = $false; $o.Demo = $false
  Assert 'plan without extras' ((Get-BenchPlan $o | ForEach-Object { "$($_.Units) $($_.Arguments)" }) -join ', ') '2 -Label "plan test" -Width 1280 -Height 720 -Runs 2 -SkipDetails'
  $o.Label = 'bad"name'; $o.Width = 'abc'; Assert 'plan finds a bad name and resolution' @(Get-PlanProblem $o).Count 2
  $o.Label = '-name'; $o.Width = '640'; $o.Height = '400'; Assert 'plan finds what the scripts would refuse' @(Get-PlanProblem $o).Count 2
  $o.Demo = $true; $o.Dust2 = $false; $o.Label = 'Dust2_x'; Assert 'plan finds a demo name that looks like Dust2' @(Get-PlanProblem $o).Count 1
  # every script a plan starts must know every option it is given
  foreach ($p in $plan) { $known = (Get-Command $p.Script).Parameters.Keys; $bad = @([regex]::Matches(($p.Arguments -replace '"[^"]*"', ''), '-(\w+)') | Where-Object { $known -notcontains $_.Groups[1].Value }); Assert "options of $($p.Title)" $bad.Count 0 }
  Assert 'progress lines' (@('Run 2 of 3 ...', 'Detail run (not scored) ...', 'LatencyMon run ...', 'HWiNFO64 run (not scored) ...', '  1090 FPS average', '  FOCUS: x. Trying once more') | Where-Object { Test-UnitStart $_ }).Count 4
  # the look: text that can be read, layouts that load, and an eclipse that burns clockwise
  foreach ($t in ('Ink', 'Panel'), ('Ink', 'Line'), ('Muted', 'Raised'), ('Muted', 'Card'), ('Quiet', 'Card'), ('Alert', 'Card'), ('Void', 'Fire'), ('Void', 'Glow'), ('Void', 'Coal')) { Assert "text $($t[0]) on $($t[1]) can be read" ((Get-Contrast $t[0] $t[1]) -ge 4.5) $true }
  foreach ($t in 'Fire', 'Light', 'Win', 'Loss', 'Quiet') { Assert "bar $t can be seen" ((Get-Contrast $t 'Panel') -ge 3) $true }
  $err = ''; try { Expand-Theme '{{Nope}}' } catch { $err = "$_" }; Assert 'an unknown color is an error' ($err -match 'unknown color Nope') $true
  Initialize-Theme
  foreach ($l in ('Benchmark-Window.xaml', 'ui', ''), ('Close-Apps.xaml', 'd', 'Show-AppDialog'), ('Question.xaml', 'd', 'Show-Question'), ('Question.xaml', 'd', 'Show-Notice')) {
    $ui = New-ThemeWindow $l[0]; $code = [IO.File]::ReadAllText("$PSScriptRoot\$(if ($l[0] -eq 'Question.xaml') { 'BenchTheme.psm1' } else { 'Benchmark-Window.ps1' })")
    if ($l[2]) { $code = [regex]::Match($code, "(?ms)^function $($l[2])\b.*?^}").Value }
    $used = @([regex]::Matches($code, ('\$' + $l[1] + '\.([A-Z]\w+)')) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    Assert "$($l[0]) has everything its code uses" "$($used.Count -gt 2) $(@($used | Where-Object { -not $ui[$_] }) -join ' ')" 'True '
  }
  function Get-Heat($Picture, [double]$Turn) { # how much more red than blue the rim has, at a part of a full turn from the top
    $n = $Picture.PixelWidth; $a = $Turn * 2 * [math]::PI; $p = New-Object byte[] 4; $x = [int]($n / 2 + [math]::Sin($a) * $n * 0.193); $y = [int]($n / 2 - [math]::Cos($a) * $n * 0.193)
    $Picture.CopyPixels((New-Object Windows.Int32Rect $x, $y, 1, 1), $p, 4, 0); $p[2] - $p[0]
  }
  Assert 'the eclipse burns as far as the progress' ((0, 0.4, 1 | ForEach-Object { $e = [BenchSky]::Eclipse(300, 57, $_); (0.2, 0.6, 0.9 | ForEach-Object { [int]((Get-Heat $e $_) -gt 40) }) -join '' }) -join ' ') '000 100 111'
  # the movement: how smooth it is, that Windows can switch it off, and that nothing of it is left while a test runs
  Assert 'animations ask for 1.25 times the refresh rate' ((240, 144, 60, 59, 0 | ForEach-Object { [BenchRate]::GetFrameRate($_) }) -join ' ') '300 180 75 74 75'
  Assert 'every animation does' ([Windows.Media.Animation.Timeline]::GetDesiredFrameRate((New-Object Windows.Media.Animation.DoubleAnimation))) ([BenchRate]::GetFrameRate([BenchRate]::GetRefreshRate()))
  $motion = foreach ($on in $true, $false) { & (Get-Module BenchTheme) { param($on) function Test-Motion { $on }; Expand-Theme '{{Quick}} {{Calm}}' } $on }; Assert 'without motion everything takes no time' ($motion -join ', ') '0:0:0.12 0:0:0.2, 0:0:0 0:0:0'
  Assert 'nothing in the layouts moves forever' @(Get-ChildItem "$PSScriptRoot\*.xaml" | Select-String 'RepeatBehavior|AutoReverse').Count 0
  $theme = [xml](Expand-Theme ([IO.File]::ReadAllText("$PSScriptRoot\BenchTheme.xaml"))); $boards = @($theme.GetElementsByTagName('Storyboard')) # with motion off, a way back that lets go of its value would leave a button lit
  Assert 'every way back also works without motion' "$($boards.Count -gt 10) $(@($boards | Where-Object { $_.FillBehavior -eq 'Stop' } | ForEach-Object { $_.ChildNodes } | Where-Object { $_.To }).Count)" 'True 0'
  Assert 'the note between two runs does not fade in' ($null -eq (New-Notice 'x').Content.Style) $true
  function Wait-Window([int]$Milliseconds) {
    $f = New-Object Windows.Threading.DispatcherFrame; $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromMilliseconds($Milliseconds)
    $t.Add_Tick({ $f.Continue = $false; $t.Stop() }.GetNewClosure()); $t.Start(); [Windows.Threading.Dispatcher]::PushFrame($f)
  }
  function Test-NextFrame { # whether WPF is about to draw again. It keeps this to itself, so if it cannot be asked the answer is no.
    $find = [Reflection.BindingFlags]'NonPublic, Static, Instance'; $c = [Windows.Media.CompositionTarget].Assembly.GetType('System.Windows.Media.MediaContext')
    try { $m = $c.GetProperty('TimeManager', $find).GetValue($c.GetProperty('CurrentMediaContext', $find).GetValue($null, $null), $null); $m.GetType().GetMethod('GetNextTickNeeded', $find).Invoke($m, $null).Ticks -ge 0 } catch { $false }
  }
  function Get-BrightDot($Sky) { # how many pixels of the clouds are bright
    $r = New-Object Windows.Media.Imaging.RenderTargetBitmap 300, 200, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); $r.Render($Sky); $p = New-Object byte[] 240000; $r.CopyPixels($p, 1200, 0)
    $n = 0; for ($i = 1; $i -lt $p.Length; $i += 4) { if ($p[$i] -gt 150) { $n++ } }; $n
  }
  $ui = New-ThemeWindow 'Benchmark-Window.xaml'; $w = $ui.Window; $night = Add-NightSky $ui; $night.Motion = $false; $night.Arrange((New-Object Windows.Rect 0, 0, 300, 200)); $still = Get-BrightDot $night; $night.Seconds = 0.02; $moved = Get-BrightDot $night
  Assert 'the dots of the clouds stay sharp between two pixels' ($still -gt 300 -and [math]::Abs($moved / $still - 1) -lt 0.05) $true
  $night.Seconds = 0; $night.Motion = $true; $w.WindowStartupLocation = 'Manual'; $w.Left = -20000; $w.ShowActivated = $false; $w.ShowInTaskbar = $false
  try {
    $moves = @($night.Moving); $w.Show(); $moves += $night.Moving; Wait-Window 600; $moves += @(($night.Seconds -gt 0.1), (Test-NextFrame))
    Assert 'the sky moves as soon as its window can be seen' ($moves -join ' ') 'False True True True'
    Assert 'the sky asks for fewer frames than the menus' $night.Rate ([math]::Min(90, [BenchRate]::GetFrameRate([BenchRate]::GetRefreshRate())))
    $night.Testing = $true; $at = $night.Seconds; Wait-Window 300; Assert 'a test stops it, even in a visible window' "$($night.Moving) $($night.HasAnimatedProperties) $($night.Seconds -eq $at) $(Test-NextFrame)" 'False False True False'
    $w.Hide(); $night.Testing = $false; Wait-Window 300; Assert 'a hidden window keeps it still' "$($night.Moving) $($night.Seconds -eq $at) $(Test-NextFrame)" 'False True False'
    $w.Show(); Wait-Window 300; Assert 'afterwards it goes on where it was' "$($night.Moving) $($night.Seconds -gt $at -and $night.Seconds -lt $at + 2)" 'True True'
  } finally { $w.Close() }
  $start = [regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\Benchmark-Window.ps1"), '(?ms)^function Start-Bench\b.*?^}').Value; $stop = $start.IndexOf('$night.Testing = $true')
  Assert 'the sky stops before the first test starts' ($stop -gt 0 -and $stop -lt $start.IndexOf('Start-NextStep')) $true
  # a failing cleanup step must not stop the next one
  $steps = @{ Next = $false }; Invoke-Safely 'testing a failing step (expected)' { throw 'on purpose' }; Invoke-Safely 'testing' { $steps.Next = $true }
  Assert 'cleanup continues after an error' $steps.Next $true
  # the known answers must also hold on a PC that writes numbers with a comma
  $culture = [Threading.Thread]::CurrentThread.CurrentCulture; [Threading.Thread]::CurrentThread.CurrentCulture = 'de-DE'
  try { Add-ResultRow $tmp ([pscustomobject]@{ Label = 'c'; Fps = 3.5 }) } finally { [Threading.Thread]::CurrentThread.CurrentCulture = $culture }
  Assert 'numbers are written with a point' @(Import-Csv $tmp)[2].Fps '3.5'
} finally { if (Test-Path $tmp) { Remove-Item -LiteralPath $tmp } }
if ($script:failed) { Write-Host "$($script:failed) checks failed" -ForegroundColor Red; exit 1 }
Write-Host 'All checks passed'
