# Decides which scripts the benchmark window runs, and in which order. HWiNFO64 always comes after every scored run.
$script:Root = Split-Path $PSScriptRoot
$script:UnitSeconds = @{ Dust2 = 165; Demo = 110 } # how long one game start with its test takes, only used for the progress bar

function Get-SafeLabel([string]$Label) { $Label -replace '[^\w\-]', '_' }
function Get-TestFolder([string]$Test, [string]$Label) { Join-Path $script:Root ($(if ($Test -eq 'Dust2') { 'dust2_' }) + (Get-SafeLabel $Label)) }

# $Options: Dust2, Demo, HwInfoOnly, HwInfoAtEnd, Details, OwnResolution (true or false), Label, Runs, Width, Height, DemoFile
function Get-BenchPlan([hashtable]$Options) {
  $tests = @(if ($Options.Dust2) { 'Dust2' }; if ($Options.Demo) { 'Demo' }); $kinds = @(if (-not $Options.HwInfoOnly) { 'Scored' }; if ($Options.HwInfoOnly -or $Options.HwInfoAtEnd) { 'HWiNFO64' })
  foreach ($kind in $kinds) {
    foreach ($test in $tests) {
      $hw = $kind -eq 'HWiNFO64'; $a = @('-Label', "`"$($Options.Label)`"")
      if ($test -eq 'Dust2') { $script = 'Run-Dust2-Benchmark.ps1'; $a += '-Width', $Options.Width, '-Height', $Options.Height }
      else { $script = 'Run-CS2-Benchmark.ps1'; $a += '-Demo', "`"$($Options.DemoFile)`""; if ($Options.OwnResolution) { $a += '-UseGameResolution' } }
      if ($hw) { $a += '-HwInfoOnly' } else { $a += '-Runs', $Options.Runs; if (-not $Options.Details) { $a += $(if ($test -eq 'Dust2') { '-SkipDetails' } else { '-SkipLatencyMon' }) } }
      $units = if ($hw) { 1 } else { [int]$Options.Runs + [int][bool]$Options.Details }
      [pscustomobject]@{ Test = $test; Kind = $kind; Title = "$test, $(if ($hw) { 'HWiNFO64 run (not scored)' } else { 'scored runs' })"; Script = Join-Path $script:Root $script; Arguments = $a -join ' '; Units = $units; Seconds = $units * $script:UnitSeconds[$test] }
    }
  }
}
# Everything that is already wrong before the first test starts.
function Get-PlanProblem([hashtable]$Options) {
  if (-not $Options.Dust2 -and -not $Options.Demo) { 'Choose Dust2, the demo or both' }
  if ($Options.Label -notmatch '^\w[\w\- ]{0,59}$') { 'The name must start with a letter or number and may only have letters, numbers, spaces, - and _' }
  elseif ($Options.Demo -and $Options.Label -like 'dust2_*') { 'The name of a demo test must not start with dust2_, because the Dust2 results use that' }
  else {
    foreach ($test in 'Dust2', 'Demo') {
      if (-not $Options[$test]) { continue }
      $folder = Get-TestFolder $test $Options.Label; if ($Options.HwInfoOnly) { $folder = "$folder\hwinfo.csv" }
      if (Test-Path -LiteralPath $folder) { "The name '$($Options.Label)' was already used for $test. Choose another name" }
    }
  }
  if ($Options.Dust2 -and ("$($Options.Width)" -notmatch '^\d{3,4}$' -or "$($Options.Height)" -notmatch '^\d{3,4}$' -or [int]$Options.Width -notin 640..7680 -or [int]$Options.Height -notin 480..4320)) { 'The resolution needs two numbers, for example 1280 and 720 (at least 640 and 480)' }
  if ($Options.Demo -and ($Options.DemoFile -match '"' -or -not (Test-Path -LiteralPath $Options.DemoFile -PathType Leaf))) { 'The demo file was not found' }
}
# The start of a new game run in a script's output.
function Test-UnitStart([string]$Line) { $Line -match '^(Run \d+ of \d+|Detail run|LatencyMon run|HWiNFO64 run) ?.*\.\.\.' }

Export-ModuleMember -Function *-*
