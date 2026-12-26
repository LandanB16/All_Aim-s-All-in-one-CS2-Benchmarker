# The benchmark window. It starts the two benchmark scripts one after another and shows their progress and results.
# The tests run in their own process, and the window is minimized meanwhile, so it does not influence them.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms
$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  try { Start-Process powershell.exe -Verb RunAs -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -STA -File `"$PSCommandPath`"" }
  catch { [void][Windows.MessageBox]::Show('The benchmark needs administrator rights to record frames.', 'CS2 Benchmark') }
  exit
}
# A second window would take a running test for a crashed one and put everything back in the middle of it.
$first = $false; $only = New-Object Threading.Mutex $true, 'Local\CS2BenchmarkWindow', ([ref]$first)
if (-not $first) { [void][Windows.MessageBox]::Show('The benchmark window is already open. You find it in the taskbar.', 'CS2 Benchmark'); exit }
foreach ($m in 'BenchCommon', 'BenchHwInfo', 'BenchPlan', 'BenchCompare', 'BenchApps', 'BenchTheme') { Import-Module "$PSScriptRoot\$m.psm1" -Force -DisableNameChecking }
trap { [void][Windows.MessageBox]::Show("The benchmark window could not open:`n`n$_", 'CS2 Benchmark'); exit 1 }
$root = Split-Path $PSScriptRoot
$defaultDemo = "$env:USERPROFILE\Desktop\Upscaler from -Opus\demos\1-fd78b0e9-ff0c-46cf-91f5-f16c36cde73a-1-1.dem\1-fd78b0e9-ff0c-46cf-91f5-f16c36cde73a-1-1.dem"

Initialize-Theme; $ui = New-ThemeWindow 'Benchmark-Window.xaml'; $window = $ui.Window
$run = @{ Steps = @(); Index = -1; Process = $null; Files = $null; Started = 0; Unit = $null; Failed = @(); Stopping = $false; Messages = @() }
$hw = @{ Rows = @(); Folder = ''; Log = $null }
$sky = @{ Size = 0; Step = -1; Log = $false }
$cmp = @{ Rows = @(); Filling = $false; Newest = @{} }

# ---------- settings ----------
function Get-Option {
  @{ Dust2 = [bool]$ui.Dust2.IsChecked; Demo = [bool]$ui.Demo.IsChecked; HwInfoOnly = [bool]$ui.HwOnly.IsChecked; HwInfoAtEnd = [bool]$ui.HwEnd.IsChecked; Details = [bool]$ui.Details.IsChecked
    OwnResolution = [bool]$ui.OwnRes.IsChecked; Label = $ui.Label.Text.Trim(); Runs = [int]$ui.Runs.SelectedItem; Width = $ui.Wide.Text.Trim(); Height = $ui.High.Text.Trim(); DemoFile = $ui.DemoFile.Text.Trim() }
}
function Update-Option {
  $ui.FullOptions.IsEnabled = [bool]$ui.Full.IsChecked; $plan = @(Get-BenchPlan (Get-Option)); $ui.Problem.Text = ''
  $ui.Estimate.Text = if ($plan) { "CS2 starts $(($plan | Measure-Object Units -Sum).Sum) times. Takes about $([math]::Ceiling(($plan | Measure-Object Seconds -Sum).Sum / 60)) minutes." } else { 'Choose at least one test.' }
}

# ---------- the eclipse ----------
# It shows the progress: the part of its rim that burns. It is only drawn when something changed, and never while the window is minimized.
function Show-Eclipse {
  if ($window.WindowState -eq 'Minimized') { return }
  $size = if ($sky.Log) { 240 } else { [int][math]::Max(240.0, [math]::Min(500.0, $ui.Stage.ActualHeight - 240)) }; $step = [math]::Floor($ui.Bar.Value * 200) / 200
  if ($size -eq $sky.Size -and $step -eq $sky.Step) { return }
  $sky.Size = $size; $sky.Step = $step; $ui.Moon.Source = [BenchSky]::Eclipse($size, $size * 0.19, $step)
}
# Without a log the eclipse stands alone in the middle. With one it moves to the left, so the log has room.
function Update-Stage {
  $log = $ui.Log.Text -ne ''; if ($log -eq $sky.Log) { Show-Eclipse; return }
  $sky.Log = $log; $side = if ($log) { 'Left' } else { 'Center' }
  $ui.HeroRow.Height = if ($log) { [Windows.GridLength]::Auto } else { New-Object Windows.GridLength 1, 'Star' }; $ui.LogRow.Height = New-Object Windows.GridLength ([int]$log), 'Star'
  [Windows.Controls.DockPanel]::SetDock($ui.Moon, $(if ($log) { 'Left' } else { 'Top' })); $ui.Hero.HorizontalAlignment = if ($log) { 'Stretch' } else { 'Center' }
  $ui.HeroText.MaxWidth = if ($log) { [double]::PositiveInfinity } else { 600 }; $ui.HeroText.HorizontalAlignment = if ($log) { 'Stretch' } else { 'Center' }
  $ui.Status.TextAlignment = $side
  Show-Eclipse
}
function Set-Progress([double]$Value) { $ui.Bar.Value = $Value; $ui.Percent.Text = '{0:0} %' -f [math]::Floor($Value * 100); Show-Eclipse }
# The newest result as large numbers, like the statistics of a profile.
function Update-LastResult {
  $r = Get-NewestScore ([ordered]@{ Dust2 = "$root\dust2_results.csv"; Demo = "$root\results.csv" }); $ui.LastStats.Children.Clear()
  $ui.Last.Visibility = if ($r) { 'Visible' } else { 'Collapsed' }; if (-not $r) { return }
  $ui.LastTitle.Text = "Newest result: $($r.Test), $($r.Label), average of $($r.Runs) $(if ($r.Runs -eq 1) { 'run' } else { 'runs' })"
  foreach ($s in ('AvgFps', 'N0', 'Average FPS'), ('Low1', 'N0', '1% low'), ('Low01', 'N0', '0.1% low'), ('LatencyMs', '0.00', 'Latency (ms)')) {
    $p = New-Object Windows.Controls.StackPanel; $p.Margin = '0,0,8,0'
    $n = New-Object Windows.Controls.TextBlock; $n.Style = $window.FindResource('Title'); $n.FontSize = 26; $n.Text = if ($null -eq $r.($s[0])) { '-' } else { $r.($s[0]).ToString($s[1], [Globalization.CultureInfo]::InvariantCulture) }
    $l = New-Object Windows.Controls.TextBlock; $l.Style = $window.FindResource('Note'); $l.Text = $s[2]; [void]$p.Children.Add($n); [void]$p.Children.Add($l); [void]$ui.LastStats.Children.Add($p)
  }
}

# ---------- running the tests ----------
function Add-Log([string]$Text) { $ui.Log.AppendText($Text); $ui.Log.ScrollToEnd() }
# One damaged file must not keep the rest of the window from working.
function Invoke-Part([string]$What, [scriptblock]$Step) { try { & $Step } catch { Add-Log "Could not load ${What}: $_`r`n" } }
function Repair-Setting { $m = Repair-HwInfoSetting; if ($m) { Add-Log "$m`r`n" } }
# Lets the script of each chosen test check everything it needs, so a problem shows now and not after the first test.
function Get-ScriptProblem($Plan, [string]$Folder) {
  $window.Cursor = [Windows.Input.Cursors]::Wait
  try {
    $checks = @($Plan | Group-Object Test | ForEach-Object { $s = $_.Group[0]; $file = "$Folder\check-$($s.Test)"
        $p = Start-Process powershell.exe -PassThru -WindowStyle Hidden -RedirectStandardOutput "$file.txt" -RedirectStandardError "$file.err.txt" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$($s.Script)`" $($s.Arguments) -CheckOnly"
        $null = $p.Handle; @{ Process = $p; File = $file; Test = $s.Test } })
    foreach ($c in $checks) {
      if (-not $c.Process.WaitForExit(60000)) { Stop-Process -Id $c.Process.Id -Force; "$($c.Test): the check did not finish"; continue }
      if ($c.Process.ExitCode -eq 0) { continue }
      $found = @(Get-Content "$($c.File).txt" | Where-Object { $_ -match '^  \S' } | ForEach-Object { $_.Trim() })
      if ($found) { $found } else { "$($c.Test): $(Get-ErrorText "$($c.File).err.txt")" }
    }
  } finally { $window.Cursor = $null }
}
# The message of a script that stopped with an error, without PowerShell's own "At <file>:<line>" part.
function Get-ErrorText([string]$File) { ((([IO.File]::ReadAllText($File) -split '(?m)^At ')[0]) -replace '\s+', ' ').Trim() }
function Start-Bench {
  $o = Get-Option; $plan = @(Get-BenchPlan $o); $hwinfo = $o.HwInfoOnly -or $o.HwInfoAtEnd
  $work = Join-Path $env:TEMP ('cs2bench_' + [guid]::NewGuid().ToString('N')); [void](New-Item -ItemType Directory $work)
  $problems = @(Get-PlanProblem $o)
  if (-not $problems) { Repair-Setting; $problems = @(if ($hwinfo) { Get-HwInfoProblem }) + @(Get-ScriptProblem $plan $work) | Select-Object -Unique }
  if ($problems) { $ui.Problem.Text = $problems -join "`n"; return }
  $env:CS2BENCH_STOP = "$work\stop"
  $run.Steps = $plan; $run.Index = -1; $run.Failed = @(); $run.Messages = @(); $run.Problems = @(); $run.Stopping = $false; $run.Work = $work
  $ui.Problem.Text = ''; $ui.Log.Clear(); $ui.Options.IsEnabled = $false; $ui.Start.IsEnabled = $false; $ui.Apps.IsEnabled = $false; $ui.Stop.IsEnabled = $true; $ui.Tabs.SelectedIndex = 0; $ui.BarRow.Visibility = 'Visible'; $ui.Last.Visibility = 'Collapsed'; Set-Progress 0
  $window.WindowState = 'Minimized'; Start-NextStep
}
function Start-NextStep {
  $run.Index++
  # Without good scored runs, a HWiNFO64 run of the same test has nothing to explain.
  while ($run.Index -lt $run.Steps.Count -and $run.Failed -contains $run.Steps[$run.Index].Test) { Add-Log "$($run.Steps[$run.Index].Title) was skipped`r`n"; $run.Index++ }
  if ($run.Stopping -or $run.Index -ge $run.Steps.Count) { Complete-Bench; return }
  $s = $run.Steps[$run.Index]; $run.Started = 0; $run.Unit = [Diagnostics.Stopwatch]::StartNew()
  $prefix = "$($run.Work)\$($run.Index)"; $run.Files = @{ Out = "$prefix.txt"; Err = "$prefix.err.txt"; At = 0; Rest = '' }
  Add-Log "== $($s.Title) ==`r`n"
  try {
    $run.Process = Start-Process powershell.exe -PassThru -WindowStyle Hidden -RedirectStandardOutput $run.Files.Out -RedirectStandardError $run.Files.Err `
      -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$($s.Script)`" $($s.Arguments)"
    $null = $run.Process.Handle # otherwise the exit code is not available later
  } catch { if ($run.Process) { try { $run.Process.Kill() } catch { } }; $run.Process = $null; Add-Log "Could not start: $_`r`n"; $run.Failed += $s.Test; $run.Messages += $s.Title; Start-NextStep }
}
# New text of a file another program is still writing.
function Read-NewText($Files) {
  $f = [IO.File]::Open($Files.Out, 'Open', 'Read', 'ReadWrite')
  try {
    [void]$f.Seek($Files.At, 'Begin'); $bytes = New-Object byte[] ($f.Length - $Files.At); $n = $f.Read($bytes, 0, $bytes.Length); $Files.At += $n
    [Text.Encoding]::GetEncoding([Globalization.CultureInfo]::CurrentCulture.TextInfo.OEMCodePage).GetString($bytes, 0, $n)
  } finally { $f.Dispose() }
}
function Update-Progress {
  if (-not $run.Process) { return }
  $ended = $run.Process.HasExited; $text = Read-NewText $run.Files
  if ($text) {
    Add-Log $text; $lines = ($run.Files.Rest + $text) -split "`r?`n"; $run.Files.Rest = $lines[-1]
    foreach ($l in @($lines | Select-Object -SkipLast 1)) { if (Test-UnitStart $l) { $run.Started++; $run.Unit.Restart() }; if ($l -match '^\s*Problem while ') { $run.Problems += $l.Trim() } }
  }
  $s = $run.Steps[$run.Index]; $all = ($run.Steps | Measure-Object Seconds -Sum).Sum; $before = 0; for ($i = 0; $i -lt $run.Index; $i++) { $before += $run.Steps[$i].Seconds }
  $unit = $s.Seconds / $s.Units; $now = [math]::Max(0, $run.Started - 1) * $unit + [math]::Min($unit * 0.95, $run.Unit.Elapsed.TotalSeconds)
  Set-Progress (($before + [math]::Min($now, $s.Seconds)) / $all)
  $ui.Status.Text = if ($run.Stopping) { 'Stopping and putting your settings back ...' } else { "$($s.Title): $([math]::Max(1, $run.Started)) of $($s.Units)" }
  if (-not $ended) { return }
  if ($run.Process.ExitCode -eq 2) { $run.Messages += "$($s.Test), LatencyMon run" } # its scored runs are fine
  elseif ($run.Process.ExitCode -ne 0) {
    $message = Get-ErrorText $run.Files.Err
    if ($message -and $message -notmatch '^STOPPED') { Add-Log "$message`r`n" }
    if (-not $run.Stopping) { $run.Failed += $s.Test; $run.Messages += $s.Title }
  }
  Add-Log "`r`n"; $run.Process.Dispose(); $run.Process = $null; Start-NextStep
}
function Stop-Bench { if ($run.Process -and -not $run.Stopping) { $run.Stopping = $true; $ui.Stop.IsEnabled = $false; [IO.File]::WriteAllText($env:CS2BENCH_STOP, ''); Update-Progress } }
function Complete-Bench {
  $ui.Options.IsEnabled = $true; $ui.Start.IsEnabled = $true; $ui.Apps.IsEnabled = $true; $ui.Stop.IsEnabled = $false; $ui.BarRow.Visibility = 'Collapsed'; Set-Progress ([int](-not $run.Stopping))
  $ui.Status.Text = if ($run.Problems) { "$(if ($run.Stopping) { 'Stopped' } else { 'Finished' }), but look at this: $($run.Problems -join ' ')" }
  elseif ($run.Stopping) { 'Stopped. Your settings were put back.' } elseif ($run.Messages) { "Finished, but this did not work: $($run.Messages -join '; ')" } else { 'All tests are done' }
  $window.WindowState = 'Normal'; [void]$window.Activate()
  Invoke-Part 'the results' { Update-Result }; Invoke-Part 'the newest result' { Update-LastResult }; Invoke-Part 'the comparison' { Update-CompareList }
  Invoke-Part 'the HWiNFO64 results' { Update-HwList (Get-TestFolder $run.Steps[-1].Test $ui.Label.Text.Trim()) }; $ui.Label.Text = Get-Date -Format 'yyyy-MM-dd_HHmm'
}

# ---------- background apps ----------
function Update-AppButton { $ui.Apps.Content = if (Test-AppState) { 'BRING BACKGROUND APPS BACK' } else { 'CLOSE BACKGROUND APPS' } }
function Restore-Background {
  $window.Cursor = [Windows.Input.Cursors]::Wait
  try { foreach ($line in Restore-App) { Add-Log "$line`r`n" } } catch { Add-Log "Problem while bringing the apps back: $_`r`n" } finally { $window.Cursor = $null; Update-AppButton }
}
function Show-AppDialog {
  $apps = @(Get-RunningApp); $close = @($apps | Where-Object { -not $_.Keep } | Sort-Object HasWindow, @{ Expression = 'MB'; Descending = $true })
  $d = New-ThemeWindow 'Close-Apps.xaml'; $d.Window.Owner = $window; $list = $d.List; $ok = $d.Ok
  $d.Head.Text = if ($close) { 'Choose what to close' } else { 'No background apps are running' }
  foreach ($a in $close) {
    $c = New-Object Windows.Controls.CheckBox; $c.Margin = '0,5'; $c.IsChecked = -not $a.HasWindow; $c.Tag = $a
    $c.Content = New-Object Windows.Controls.TextBlock -Property @{ Text = "$($a.Title), $($a.MB) MB$(if ($a.HasWindow) { ' (open on your screen)' })"; TextWrapping = 'Wrap' }
    [Windows.Automation.AutomationProperties]::SetName($c, $a.Title); [void]$list.Children.Add($c)
  }
  $kept = @($apps | Where-Object { $_.Keep -and $_.Keep -notin 'Windows', 'protected' } | ForEach-Object { "$($_.Title) ($($_.Keep))" } | Select-Object -Unique)
  $d.Kept.Text = "Always stays open: Windows$(if ($kept) { ', ' + ($kept -join ', ') })."
  $label = { $n = @($list.Children | Where-Object IsChecked).Count; $ok.Content = if ($n) { "CLOSE $n" } else { 'ONLY HIDE' }; $ok.IsEnabled = $n -gt 0 -or $d.Hide.IsChecked }.GetNewClosure()
  foreach ($c in @($list.Children) + $d.Hide) { $c.Add_Checked($label); $c.Add_Unchecked($label) }; & $label
  $ok.Add_Click({ $d.Window.DialogResult = $true }.GetNewClosure())
  if (-not $d.Window.ShowDialog()) { return }
  $window.Cursor = [Windows.Input.Cursors]::Wait; $run.Busy = $true; $window.IsEnabled = $false
  try {
    $chosen = @($list.Children | Where-Object IsChecked | ForEach-Object Tag)
    if ($chosen) {
      $done = Close-RunningApp $chosen
      if ($done.Closed) { Add-Log "Closed: $($done.Closed -join ', ')`r`n" }
      if ($done.Open) { Add-Log "Still open: $($done.Open -join ', '). It may still be working or asking you to save something.`r`n" }
    }
    if ($d.Hide.IsChecked) {
      $paths = @($chosen | ForEach-Object Path); Hide-AppWindow @($apps | Where-Object { $paths -notcontains $_.Path -and $_.Keep -notin 'Windows', 'protected' })
      $icons = @(Hide-TrayIcon | Select-Object -Unique); Add-Log "The windows of the other apps were minimized. $(if ($icons) { "Icons hidden beside the clock: $($icons -join ', ')" } else { 'All icons beside the clock were already hidden' })`r`n"
    }
    $ui.Tabs.SelectedIndex = 0
  } finally { $run.Busy = $false; $window.IsEnabled = $true; $window.Cursor = $null; Update-AppButton }
}

# ---------- results ----------
function Add-Column($Grid, [string]$Header, [string]$Property, [switch]$Number, [int]$Width, [string]$Format) {
  $c = New-Object Windows.Controls.DataGridTextColumn; $c.Header = $Header; $c.Binding = New-Object Windows.Data.Binding $Property; if ($Format) { $c.Binding.StringFormat = $Format }
  if ($Width) { $c.Width = New-Object Windows.Controls.DataGridLength $Width }
  $style = New-Object Windows.Style ([Windows.Controls.TextBlock]); $style.Setters.Add((New-Object Windows.Setter ([Windows.FrameworkElement]::MarginProperty), (New-Object Windows.Thickness 6, 0, 9, 0)))
  if ($Number) { $style.Setters.Add((New-Object Windows.Setter ([Windows.Controls.TextBlock]::TextAlignmentProperty), ([Windows.TextAlignment]::Right))); $c.HeaderStyle = $window.FindResource('NumberHeader') }
  $c.ElementStyle = $style; $Grid.Columns.Add($c)
}
function Update-Result {
  $dust2 = $ui.ResultTest.SelectedIndex -eq 0; $csv = "$root\$(if ($dust2) { 'dust2_results.csv' } else { 'results.csv' })"; $png = "$root\$(if ($dust2) { 'dust2_comparison.png' } else { 'comparison.png' })"
  $rows = @(if (Test-Path $csv) { Import-Csv $csv }); [array]::Reverse($rows)
  $ui.ResultGrid.ItemsSource = @($rows | ForEach-Object { [pscustomobject]@{ Label = $_.Label; Run = ConvertTo-Value $_.Run; Date = $_.Date -replace 'T', ' '; Resolution = $_.Resolution; AvgFps = ConvertTo-Value $_.AvgFps; Low1 = ConvertTo-Value $_.Low1; Low01 = ConvertTo-Value $_.Low01; LongestMs = ConvertTo-Value $_.LongestMs; LatencyMs = ConvertTo-Value $_.LatencyMs } })
  $ui.Graph.Source = $null
  if (Test-Path $png) { # read completely, so the next test can replace the picture
    $b = New-Object Windows.Media.Imaging.BitmapImage; $b.BeginInit(); $b.CacheOption = 'OnLoad'; $b.CreateOptions = 'IgnoreImageCache'; $b.UriSource = $png; $b.EndInit(); $ui.Graph.Source = $b
  }
}
function Update-HwList([string]$Select) {
  $names = @(Get-ChildItem "$root\*\hwinfo-summary.csv" | Sort-Object LastWriteTime -Descending | ForEach-Object { $_.Directory.Name })
  $hw.Folder = ''; $ui.HwTest.ItemsSource = $names; $i = if ($Select) { [array]::IndexOf($names, (Split-Path $Select -Leaf)) } else { 0 }; if ($names) { $ui.HwTest.SelectedIndex = [math]::Max(0, $i) }
  if ($hw.Folder -ne $ui.HwTest.SelectedItem) { Show-HwTest } # the same test is still chosen, so the list did not report a change
}
function Show-HwTest {
  $hw.Log = $null; $hw.Rows = @(); $hw.Folder = $ui.HwTest.SelectedItem; Update-HwFilter # empty first, so a damaged file never shows the values of another test
  if ($hw.Folder) {
    $hw.Rows = @(Import-Csv "$root\$($hw.Folder)\hwinfo-summary.csv" | Where-Object { $_.Column -match '^\d+$' } | ForEach-Object { [pscustomobject]@{ Device = $_.Device; Sensor = $_.Sensor; Unit = $_.Unit; Min = ConvertTo-Value $_.Min; Average = ConvertTo-Value $_.Average; Max = ConvertTo-Value $_.Max; Column = [int]$_.Column } })
  }
  Update-HwFilter
}
function Update-HwFilter {
  $words = @($ui.Search.Text -split '\s+' | Where-Object { $_ })
  $ui.HwGrid.ItemsSource = @($hw.Rows | Where-Object { $t = "$($_.Device) $($_.Sensor) $($_.Unit)"; -not ($words | Where-Object { $t.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -lt 0 }) })
}
function Add-PlotText([string]$Text, [double]$X, [double]$Y) {
  $t = New-Object Windows.Controls.TextBlock; $t.Text = $Text; $t.Foreground = Get-ThemeColor 'Muted'; $t.FontSize = 12; [Windows.Controls.Canvas]::SetLeft($t, $X); [Windows.Controls.Canvas]::SetTop($t, $Y); [void]$ui.Plot.Children.Add($t)
}
function Show-Plot {
  $ui.Plot.Children.Clear(); $r = $ui.HwGrid.SelectedItem; $w = $ui.Plot.ActualWidth; $h = $ui.Plot.ActualHeight
  if (-not $r) { $ui.PlotTitle.Text = 'Select a value to see it over time'; return }
  $ui.PlotTitle.Text = "$($r.Sensor)$(if ($r.Unit) { " ($($r.Unit))" }), $($r.Device)"
  if ($null -eq $r.Min -or $w -lt 100 -or $h -lt 40) { return }
  if (-not $hw.Log) { $hw.Log = [HwLog]::Read("$root\$($hw.Folder)\hwinfo.csv") }
  $times = $hw.Log.Times; $v = $hw.Log.Values[$r.Column]; $range = $r.Max - $r.Min; $flat = $range -le 0; $left = 64; $bottom = $h - 18; $seconds = ($times[-1] - $times[0]).TotalSeconds
  foreach ($y in 2, $bottom) { $g = New-Object Windows.Shapes.Line; $g.X1 = $left; $g.X2 = $w; $g.Y1 = $y; $g.Y2 = $y; $g.Stroke = Get-ThemeColor 'Edge'; [void]$ui.Plot.Children.Add($g) }
  $points = New-Object Windows.Media.PointCollection
  for ($i = 0; $i -lt $v.Length; $i++) {
    if ([double]::IsNaN($v[$i])) { continue }
    $points.Add((New-Object Windows.Point ($left + ($times[$i] - $times[0]).TotalSeconds / $seconds * ($w - $left)), $(if ($flat) { $bottom / 2 } else { 2 + ($r.Max - $v[$i]) / $range * ($bottom - 2) })))
  }
  foreach ($look in (7, 0.16), (1.5, 1)) { # a wide faint line under the thin one, so it glows
    $line = New-Object Windows.Shapes.Polyline; $line.Points = $points; $line.Stroke = Get-ThemeColor 'Fire'; $line.StrokeThickness = $look[0]; $line.Opacity = $look[1]; $line.StrokeLineJoin = 'Round'; [void]$ui.Plot.Children.Add($line)
  }
  if ($flat) { Add-PlotText ('{0:N1}' -f $r.Max) 0 ($bottom / 2 - 8) } else { Add-PlotText ('{0:N1}' -f $r.Max) 0 0; Add-PlotText ('{0:N1}' -f $r.Min) 0 ($bottom - 14) }
  Add-PlotText '0 s' $left ($bottom + 2); Add-PlotText ('{0:N0} s' -f $seconds) ($w - 34) ($bottom + 2)
}

# ---------- comparison ----------
function Get-CompareSource {
  $dust2 = $ui.CmpWhat.SelectedIndex % 2 -eq 0
  @{ Dust2 = $dust2; Sensors = $ui.CmpWhat.SelectedIndex -ge 2; File = "$root\$(if ($dust2) { 'dust2_results.csv' } else { 'results.csv' })" }
}
# Newest set first. HWiNFO64's results are in the folders of the tests.
function Get-CompareName($Source) {
  if (-not $Source.Sensors) { return Get-ScoreLabel $Source.File }
  Get-ChildItem "$root\*\hwinfo-summary.csv" | Sort-Object LastWriteTime -Descending | ForEach-Object { $_.Directory.Name } | Where-Object { ($_ -like 'dust2_*') -eq $Source.Dust2 } | ForEach-Object { $_ -replace '^dust2_', '' }
}
function Update-CompareList {
  $names = @(Get-CompareName (Get-CompareSource)); $old = $ui.CmpBefore.SelectedItem, $ui.CmpAfter.SelectedItem; $what = $ui.CmpWhat.SelectedIndex
  $cmp.Filling = $true
  try {
    $ui.CmpBefore.ItemsSource = $names; $ui.CmpAfter.ItemsSource = $names
    if ($names) {
      # The chosen sets stay, unless there is a newer one: then that is what the user wants to see.
      $pair = if ($cmp.Newest[$what] -eq $names[0] -and $names -contains $old[0] -and $names -contains $old[1]) { $old } else { Get-DefaultPair $names }
      $cmp.Newest[$what] = $names[0]; $ui.CmpBefore.SelectedItem = $pair[0]; $ui.CmpAfter.SelectedItem = $pair[1]
    }
  } finally { $cmp.Filling = $false }
  Show-Compare
}
function Show-Compare {
  if ($cmp.Filling) { return }
  $s = Get-CompareSource; $a = $ui.CmpBefore.SelectedItem; $b = $ui.CmpAfter.SelectedItem; $cmp.Rows = @(); $cmp.Sensors = $s.Sensors
  $ui.CmpSearchBox.Visibility = if ($s.Sensors) { 'Visible' } else { 'Collapsed' }; $ui.CmpGrid.Columns[6].Visibility = if ($s.Sensors) { 'Collapsed' } else { 'Visible' }; $ui.CmpGrid.Columns[7].Visibility = if ($s.Sensors) { 'Visible' } else { 'Collapsed' }
  if (-not $a -or -not $b -or $a -eq $b) {
    $ui.CmpNote.Text = "There must be two different sets to compare. Run $(if ($s.Sensors) { 'the HWiNFO64 test' } else { 'the benchmark' }) again under another name, for example after changing a setting."
  } elseif ($s.Sensors) {
    $p = if ($s.Dust2) { 'dust2_' }; $cmp.Rows = @(Get-SensorComparison "$root\$p$a\hwinfo-summary.csv" "$root\$p$b\hwinfo-summary.csv")
    $ui.CmpNote.Text = "Averages of one HWiNFO64 run each, so small differences can be chance. $($cmp.Rows.Count) values were found in both."
  } else {
    $cmp.Rows = @(Get-ScoreComparison $s.File $a $b)
    $ui.CmpNote.Text = "$(Get-ScoreNote $s.File $a $b) 'Too close to call' means that the single runs of both sets overlap. Use at least 3 runs each for a reliable answer."
  }
  Update-CompareFilter
}
function Update-CompareFilter {
  $words = @(if ($cmp.Sensors) { $ui.CmpSearch.Text -split '\s+' | Where-Object { $_ } })
  $rows = @($cmp.Rows | Where-Object { $t = "$($_.Device) $($_.Name) $($_.Unit)"; -not ($words | Where-Object { $t.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -lt 0 }) })
  $ui.CmpGrid.ItemsSource = $rows
  $cmp.Drawn = @($rows | Where-Object { $null -ne $_.Percent -and ($words -or $_.Main) } | Select-Object -First 13); $cmp.Searched = [bool]$words; Show-ComparePlot
}
function Get-VerdictColor([string]$Tone) { Get-ThemeColor $(if ($cmp.Sensors) { 'Fire' } elseif ($Tone) { $Tone } else { 'Quiet' }) }
function Add-CompareText([string]$Text, [double]$Left, [double]$Top, [double]$Width, [string]$Align, [string]$Color) {
  $t = New-Object Windows.Controls.TextBlock; $t.Text = $Text; $t.FontSize = 12.5; $t.Foreground = Get-ThemeColor $Color; $t.Width = $Width; $t.TextAlignment = $Align; $t.TextTrimming = 'CharacterEllipsis'
  [Windows.Controls.Canvas]::SetLeft($t, $Left); [Windows.Controls.Canvas]::SetTop($t, $Top); [void]$ui.CmpPlot.Children.Add($t)
}
# One bar per value: to the right it went up, to the left it went down. The color says whether that is good.
function Show-ComparePlot {
  $ui.CmpPlot.Children.Clear(); $ui.CmpLegend.Children.Clear(); $rows = @($cmp.Drawn); $w = $ui.CmpPlot.ActualWidth; $h = $ui.CmpPlot.ActualHeight
  $ui.CmpTitle.Text = if ($rows) { "Change from $($ui.CmpBefore.SelectedItem) to $($ui.CmpAfter.SelectedItem)$(if ($cmp.Sensors) { if ($cmp.Searched) { ', first values found' } else { ', main values' } })" } else { 'Nothing to compare' }
  if (-not $rows -or $w -lt 300 -or $h -lt 40) { return }
  if (-not $cmp.Sensors) {
    foreach ($k in ('Better', 'Win'), ('Worse', 'Loss'), ('Too close to call', '')) {
      $box = New-Object Windows.Shapes.Rectangle; $box.Width = 11; $box.Height = 11; $box.Fill = Get-VerdictColor $k[1]; $box.Margin = '14,0,5,0'; $box.VerticalAlignment = 'Center'
      $t = New-Object Windows.Controls.TextBlock; $t.Text = $k[0]; $t.FontSize = 12.5; $t.Foreground = Get-ThemeColor 'Muted'; [void]$ui.CmpLegend.Children.Add($box); [void]$ui.CmpLegend.Children.Add($t)
    }
  }
  # The numbers need a decimal point here: [math]::Min(1, 0.3) is 0 in PowerShell.
  $names = 190; $space = 62; $half = ($w - $names - 2 * $space) / 2; $zero = $names + $space + $half; $step = [math]::Min(26.0, $h / $rows.Count); $bar = [math]::Max(6.0, $step - 10)
  $full = Get-BarScale $rows; if (@($rows | Where-Object { [math]::Abs($_.Percent) -gt $full })) { $ui.CmpTitle.Text += " (bars end at $('{0:0.#}' -f $full) %)" }
  $line = New-Object Windows.Shapes.Line; $line.X1 = $zero; $line.X2 = $zero; $line.Y2 = $step * $rows.Count; $line.Stroke = Get-ThemeColor 'Strong'; [void]$ui.CmpPlot.Children.Add($line)
  for ($i = 0; $i -lt $rows.Count; $i++) {
    $r = $rows[$i]; $top = $i * $step; $long = (Get-BarShare $r.Percent $full) * $half; $up = $r.Percent -ge 0
    Add-CompareText $r.Name 0 ($top + $step / 2 - 8) ($names - 8) 'Left' 'Ink'
    $b = New-Object Windows.Shapes.Rectangle; $b.Width = [math]::Max(1.0, $long); $b.Height = $bar; $b.Fill = Get-VerdictColor $r.Tone; $b.RadiusX = 2; $b.RadiusY = 2
    $b.ToolTip = "$($r.Name): $('{0:0.###}' -f $r.Before), then $('{0:0.###}' -f $r.After) $($r.Unit)$(if ($r.Verdict) { ". $($r.Verdict)" })"
    [Windows.Controls.Canvas]::SetLeft($b, $(if ($up) { $zero } else { $zero - $b.Width })); [Windows.Controls.Canvas]::SetTop($b, $top + ($step - $bar) / 2); [void]$ui.CmpPlot.Children.Add($b)
    $text = Format-Percent $r.Percent
    if ($up) { Add-CompareText $text ($zero + $long + 5) ($top + $step / 2 - 8) $space 'Left' 'Ink' } else { Add-CompareText $text ($zero - $long - $space - 5) ($top + $step / 2 - 8) $space 'Right' 'Ink' }
  }
}

# ---------- window ----------
1..10 | ForEach-Object { [void]$ui.Runs.Items.Add($_) }; $ui.Runs.SelectedIndex = 2
'Dust2', 'Demo' | ForEach-Object { [void]$ui.ResultTest.Items.Add($_) }
$ui.Label.Text = Get-Date -Format 'yyyy-MM-dd_HHmm'; $ui.DemoFile.Text = $defaultDemo
Add-Column $ui.ResultGrid 'Name' 'Label' -Width 125; Add-Column $ui.ResultGrid 'Run' 'Run' -Number; Add-Column $ui.ResultGrid 'Date' 'Date'; Add-Column $ui.ResultGrid 'Resolution' 'Resolution'
foreach ($c in ('Average FPS', 'AvgFps'), ('1% low', 'Low1'), ('0.1% low', 'Low01'), ('Longest (ms)', 'LongestMs'), ('Latency (ms)', 'LatencyMs')) { Add-Column $ui.ResultGrid $c[0] $c[1] -Number }
Add-Column $ui.HwGrid 'Device' 'Device' -Width 230; Add-Column $ui.HwGrid 'Value' 'Sensor' -Width 220
foreach ($c in ('Lowest', 'Min'), ('Average', 'Average'), ('Highest', 'Max')) { Add-Column $ui.HwGrid $c[0] $c[1] -Number }; Add-Column $ui.HwGrid 'Unit' 'Unit'
Add-Column $ui.CmpGrid 'Value' 'Name' -Width 205; Add-Column $ui.CmpGrid 'Before' 'Before' -Number -Format '0.###'; Add-Column $ui.CmpGrid 'After' 'After' -Number -Format '0.###'; Add-Column $ui.CmpGrid 'Unit' 'Unit'
Add-Column $ui.CmpGrid 'Difference' 'Difference' -Number -Format '+0.###;-0.###;0'; Add-Column $ui.CmpGrid 'Change' 'Percent' -Number -Format "+0.0' %';-0.0' %';0.0' %'"; Add-Column $ui.CmpGrid 'Result' 'Verdict'; Add-Column $ui.CmpGrid 'Device' 'Device' -Width 230
'Dust2 scores', 'Demo scores', 'Dust2 HWiNFO64', 'Demo HWiNFO64' | ForEach-Object { [void]$ui.CmpWhat.Items.Add($_) }

foreach ($n in 'Dust2', 'Demo', 'Details', 'HwEnd', 'Full', 'HwOnly') { $ui[$n].Add_Checked({ Update-Option }); $ui[$n].Add_Unchecked({ Update-Option }) }
$ui.Runs.Add_SelectionChanged({ Update-Option })
$ui.Apps.Add_Click({ if (Test-AppState) { Restore-Background; $ui.Tabs.SelectedIndex = 0; [void]$window.Activate() } else { Show-AppDialog } }); $ui.Start.Add_Click({ Start-Bench }); $ui.Stop.Add_Click({ Stop-Bench })
$ui.Browse.Add_Click({ $d = New-Object Microsoft.Win32.OpenFileDialog; $d.Filter = 'CS2 demo (*.dem)|*.dem'; if ($d.ShowDialog($window)) { $ui.DemoFile.Text = $d.FileName } })
$ui.ResultTest.Add_SelectionChanged({ Update-Result })
$ui.OpenFolder.Add_Click({ Start-Process explorer.exe "`"$root`"" }); $ui.OpenHw.Add_Click({ Start-Process explorer.exe "`"$(if ($hw.Folder) { "$root\$($hw.Folder)" } else { $root })`"" })
$ui.HwTest.Add_SelectionChanged({ Show-HwTest }); $ui.Search.Add_TextChanged({ Update-HwFilter }); $ui.HwGrid.Add_SelectionChanged({ Show-Plot }); $ui.Plot.Add_SizeChanged({ Show-Plot })
$ui.CmpWhat.Add_SelectionChanged({ Update-CompareList }); $ui.CmpBefore.Add_SelectionChanged({ Show-Compare }); $ui.CmpAfter.Add_SelectionChanged({ Show-Compare })
$ui.CmpSearch.Add_TextChanged({ Update-CompareFilter }); $ui.CmpPlot.Add_SizeChanged({ Show-ComparePlot })
$ui.Log.Add_TextChanged({ Update-Stage }); $ui.Stage.Add_SizeChanged({ Show-Eclipse }); $window.Add_StateChanged({ Show-Eclipse })
$window.Add_Closing({
  param($s, $e)
  if ($run.Busy) { $e.Cancel = $true; return } # apps are just being closed, and they have to be brought back afterwards
  if (-not $run.Process) { Restore-Background; return }
  $e.Cancel = $true; if ($window.WindowState -eq 'Minimized') { $window.WindowState = 'Normal' } # the question belongs to this window and would stay hidden with it
  if (Show-Question $window 'A test is running. Stop it?' 'STOP THE TEST' 'KEEP RUNNING') { Stop-Bench }
})
$window.Dispatcher.Add_UnhandledException({ param($s, $e) $e.Handled = $true; Add-Log "Problem in this window: $($e.Exception.Message)`r`n" })
$timer = New-Object Windows.Threading.DispatcherTimer; $timer.Interval = [TimeSpan]::FromSeconds(1); $timer.Add_Tick({ Update-Progress }); $timer.Start()
$sky.Log = $true; Update-Stage; Invoke-Part 'the newest result' { Update-LastResult }; Invoke-Part 'the results' { $ui.ResultTest.SelectedIndex = 0 }; Invoke-Part 'the comparison' { $ui.CmpWhat.SelectedIndex = 0 }
Invoke-Part 'the HWiNFO64 results' { Update-HwList '' }; Update-Option; Invoke-Part 'your HWiNFO64 settings' { Repair-Setting }
if (Test-AppState) { Restore-Background } # the window or the PC stopped before it could do that
[void]$window.ShowDialog(); $timer.Stop(); $only.Dispose()
