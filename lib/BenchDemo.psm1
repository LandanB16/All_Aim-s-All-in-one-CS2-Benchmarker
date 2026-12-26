# Finds the part of a demo that is worth measuring: a full-buy round, seen through the eyes of the player who runs the test.
$ErrorActionPreference = 'Stop'
$script:Analyzer = "$env:LOCALAPPDATA\Programs\cs-demo-manager\resources\static\csda.exe" # comes with CS Demo Manager
$script:Settle = 15 # seconds after the freeze time in which the teams only walk to their places

# The newest demo on the desktop or in the downloads, or nothing.
function Get-DefaultDemo {
  $folders = [Environment]::GetFolderPath('Desktop'), "$env:USERPROFILE\Desktop", "$env:USERPROFILE\Downloads" | Select-Object -Unique
  "$(Get-ChildItem $folders -Filter *.dem -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName)"
}
# The Steam ID of the account that is signed in, or the last one that was. Empty if Steam does not say.
function Get-OwnSteamId([string]$SteamFolder = 'C:\Program Files (x86)\Steam') {
  $user = [long]"0$((Get-ItemProperty 'HKCU:\Software\Valve\Steam\ActiveProcess' -ErrorAction SilentlyContinue).ActiveUser)"
  if ($user -gt 0) { return "$(76561197960265728 + $user)" }
  $file = "$SteamFolder\config\loginusers.vdf"; if (-not (Test-Path -LiteralPath $file)) { return '' }
  $all = @([regex]::Matches([IO.File]::ReadAllText($file), '"(7656\d{13})"\s*\{([^}]*)\}')); $last = @($all | Where-Object { $_.Groups[2].Value -match '(?i)"MostRecent"\s+"1"' })
  if ($last) { $last[0].Groups[1].Value } elseif ($all.Count -eq 1) { $all[0].Groups[1].Value } else { '' }
}
# Everything the analyzer finds in a demo. It takes a few seconds and needs no database.
function Read-Demo([string]$Demo) {
  if (-not (Test-Path $script:Analyzer)) { throw "Not found: $script:Analyzer. Update CS Demo Manager, or give the start with -StartTick" }
  $tmp = Join-Path $env:TEMP ('cs2bench_demo_' + [guid]::NewGuid().ToString('N')); [void](New-Item -ItemType Directory $tmp)
  try {
    $p = Start-Process $script:Analyzer -ArgumentList "-demo-path `"$Demo`" -output `"$tmp`" -format json -minify" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$tmp\out.txt" -RedirectStandardError "$tmp\err.txt"
    $null = $p.Handle; if (-not $p.WaitForExit(120000)) { $p.Kill(); throw 'The demo could not be analyzed within 2 minutes' }
    $file = Get-ChildItem $tmp -Filter *.json | Select-Object -First 1
    if ($p.ExitCode -ne 0 -or -not $file) { throw "The demo could not be analyzed: $((Get-Content "$tmp\out.txt", "$tmp\err.txt") -join ' ')" }
    [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
  } finally { Remove-Item -LiteralPath $tmp -Recurse -ErrorAction SilentlyContinue }
}
# Chooses the round, the tick at which the playback starts and the player to watch. The measured part begins in the middle of
# the round, or earlier if it would not fit otherwise. The view changes when the watched player dies, so a round in which
# the own player lives through the measured part comes first, then the longest one.
function Select-DemoRound($Data, [string]$SteamId, [int]$Seconds, [int]$WarmUp, [int]$TailSkip) {
  $rate = if ($Data.tickrate -gt 0) { [double]$Data.tickrate } else { 64.0 }; $players = @($Data.players.PSObject.Properties.Name); $own = [bool]$SteamId -and $players -contains $SteamId
  $rounds = @($Data.rounds | Where-Object { $_.endTick -gt $_.freezeTimeEndTick }); if (-not $rounds) { throw 'The demo has no complete round' }
  $full = @($rounds | Where-Object { $_.teamAEconomyType -eq 'full' -and $_.teamBEconomyType -eq 'full' })
  $use = if ($full) { $full } else { @($rounds | Sort-Object { $_.teamAEquipmentValue + $_.teamBEquipmentValue } -Descending)[0] }
  $found = foreach ($r in $use) {
    $died = @{}; foreach ($k in $Data.kills) { if ($k.roundNumber -eq $r.number) { $died["$($k.victimSteamId)"] = $k.tick } }
    $from = [double]$r.freezeTimeEndTick; $end = [double]$r.endTick
    $at = [math]::Max($from + $script:Settle * $rate, [math]::Min($from + ($end - $from) / 2, $end - ($Seconds + $TailSkip) * $rate)); $to = [math]::Min($end, $at + $Seconds * $rate)
    $lives = { param($id) $until = if ($died.ContainsKey($id)) { [double]$died[$id] } else { $end }; [math]::Max(0.0, ([math]::Min($until, $to) - $at) / $rate) }
    $who = if ($own) { $SteamId } else { $players | Sort-Object @{ Expression = { if ($died.ContainsKey($_)) { [double]$died[$_] } else { $end } }; Descending = $true }, { $_ } | Select-Object -First 1 }
    [pscustomobject]@{ Round = [int]$r.number; FullBuy = [bool]$full; Live = [math]::Round(($end - $from) / $rate, 1); Alive = [math]::Round((& $lives $who), 1); Over = [math]::Round([math]::Max(0.0, $at + ($Seconds + $TailSkip) * $rate - $end) / $rate, 1)
      Into = [math]::Round(($at - $from) / $rate, 1); StartTick = [int][math]::Max(1, $at - $WarmUp * $rate); Player = $who; PlayerName = "$($Data.players.$who.name)"; Own = $own }
  }
  $found | Sort-Object @{ Expression = { if ($own) { $_.Alive } else { 0 } }; Descending = $true }, @{ Expression = 'Live'; Descending = $true } | Select-Object -First 1
}
function Get-DemoRoundText($R, [int]$Seconds) {
  "Demo: round $($R.Round)$(if ($R.FullBuy) { ', both teams with a full buy' } else { '. No round has a full buy on both sides, so the one with the most equipment was taken' }). Measuring starts $($R.Into) s after the freeze time"
  if ($R.Over) { "  The round is too short for the whole measured part. The last $($R.Over) s are after its end" }
  if ($R.Own) { "  Seen from your own view ($($R.PlayerName))$(if ($R.Alive -lt $Seconds - $R.Over) { ". You die $($R.Alive) s into the measured part, then CS2 shows another player" })" } else { "  You did not play in this demo, so it is seen from the view of $($R.PlayerName)" }
}
# CS Demo Manager can only follow a player of a demo that is in its own database. A demo that is already there is skipped.
function Add-DemoToManager([string]$Csdm, [string]$Demo) {
  $text = (cmd.exe /c "`"`"$Csdm`" analyze `"$Demo`" 2>&1`"") -join ' '
  if ($LASTEXITCODE -ne 0) { throw "CS Demo Manager could not analyze the demo, which it needs to follow a player: $text" }
}
Export-ModuleMember -Function *-*
