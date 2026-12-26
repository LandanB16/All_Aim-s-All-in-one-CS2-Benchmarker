# Finds the apps that run beside Windows, closes the chosen ones, hides what stays open, and later brings everything back.
$ErrorActionPreference = 'Stop'
# What always stays open. Everything in the Windows folder stays too, which includes the drivers' own programs.
$script:Keep = [ordered]@{
  'Steam'              = '^(steam|steamwebhelper|steamservice|steamerrorreporter.*|cs2)$'
  'anti-cheat'         = '^(faceit.*|EasyAntiCheat.*|BEService.*|vgtray|vgc|vgm)$'
  'Start menu'         = '^(StartMenu|StartMenuHelper.*|StartAllBack.*|Start11.*|ExplorerPatcher.*)$'
  'GPU overclock tool' = '^(MSIAfterburner|RTSS.*|EncoderServer.*|DesktopOverlayHost.*|GPU ?Tweak.*|PrecisionX.*|FireStorm.*|ThunderMaster.*|EXPERTool.*|VelocityX.*|TuneIT.*|TriXX.*|Xtreme ?Tuner.*|AORUS.*|GCC|OverdriveNTool|MorePowerTool|nvidiaInspector|nvidiaProfileInspector|NVIDIA App|NVIDIA Overlay|nvcontainer|NVDisplay.*|nvcplui|RadeonSoftware|AMDRS.*|cncmd)$'
  'fan control'        = '^(FanControl|SpeedFan|ArgusMonitor.*|iCUE.*|Corsair.*|NZXT CAM.*|ArmouryCrate.*|MSI ?Center.*|L-?Connect.*|SignalRgb.*)$'
}
# What has to be brought back. It is a file, so it still works if the window or the PC stopped without doing it.
$script:State = "$PSScriptRoot\apps-to-bring-back.json"
$script:TrayKey = 'HKCU:\Control Panel\NotifyIconSettings'
$script:KeepFolder = '\\(MSI Afterburner|RivaTuner Statistics Server|GPU ?Tweak ?III?|Precision X1?)\\'


# Why a program stays open, or nothing if it may be closed.
function Get-KeepReason([string]$Name, [string]$Path) {
  if (-not $Path) { return 'protected' }
  if ($Path.StartsWith("$env:windir\", [StringComparison]::OrdinalIgnoreCase) -or $Path -match '\\(Windows Defender|Windows Security)[^\\]*\\') { return 'Windows' }
  foreach ($k in $script:Keep.Keys) { if ($Name -match $script:Keep[$k]) { return $k } }
  if ($Path -match $script:KeepFolder) { return 'GPU overclock tool' }
  if (Test-ConsoleProgram $Path) { 'runs in a terminal' }
}
# A program for the terminal may be working on something, and nobody would see that. The type is in the file's header.
function Test-ConsoleProgram([string]$Path) {
  try {
    $f = [IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite, Delete')
    try { $r = New-Object IO.BinaryReader $f; $f.Position = 0x3C; $f.Position = $r.ReadInt32() + 0x5C; $r.ReadUInt16() -eq 3 } finally { $f.Dispose() }
  } catch { $false }
}
# The part of a command line after the program.
function Get-ArgumentText([string]$CommandLine) { if ($CommandLine -match '^\s*(?:"[^"]*"|[^"\s]\S*)\s+(.*\S)\s*$') { $Matches[1] } else { '' } }
# The folder an app was installed in. Its helper programs are often in other folders below it.
function Get-InstallFolder([string]$Path) {
  foreach ($p in '^(.+\\steamapps\\common\\[^\\]+)\\', '^(\w:\\Program Files(?: \(x86\))?\\WindowsApps\\[^\\]+)\\', '^(\w:\\Program Files(?: \(x86\))?\\[^\\]+)\\', '^(.+\\AppData\\Local\\Programs\\[^\\]+)\\', '^(.+\\AppData\\(?:Local|Roaming)\\(?!Temp\\)[^\\]+)\\') { if ($Path -match $p) { return $Matches[1] } }
  Split-Path $Path
}
function Test-AppWindow($Process) { $Process.Refresh(); -not $Process.HasExited -and $Process.MainWindowHandle -ne [IntPtr]::Zero -and [bool]$Process.MainWindowTitle }

# One entry per app of the signed-in user. Processes of other users and Windows services are left out.
function Get-RunningApp {
  $session = (Get-Process -Id $PID).SessionId; $info = @{}; $all = @{}; $groups = [ordered]@{}
  foreach ($c in Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CommandLine) { $info[[int]$c.ProcessId] = $c }
  foreach ($p in Get-Process) { if ($p.SessionId -eq $session -and $p.Id -ne $PID -and $info.ContainsKey($p.Id)) { $all[$p.Id] = $p } }
  foreach ($p in $all.Values | Sort-Object Name, Id) {
    # A helper belongs to the app that started it: the web view of another app, or a program from the same install folder.
    $owner = $p
    for ($i = 0; $i -lt 8; $i++) {
      $up = $all[[int]$info[$owner.Id].ParentProcessId]
      if (-not $up -or -not $up.Path -or -not $owner.Path -or $up.StartTime -gt $owner.StartTime -or (Get-KeepReason $up.Name $up.Path) -eq 'Windows') { break }
      if ($owner.Name -ne 'msedgewebview2' -and (Get-InstallFolder $owner.Path) -ne (Get-InstallFolder $up.Path)) { break }
      $owner = $up
    }
    $key = if ($owner.Path) { $owner.Path } else { $owner.Name }
    if (-not $groups.Contains($key)) { $groups[$key] = @{ Name = $owner.Name; Path = $owner.Path; List = @(); Starts = [ordered]@{} } }
    $groups[$key].List += $p; $groups[$key].Starts["$($owner.Id)"] = Get-ArgumentText $info[$owner.Id].CommandLine
  }
  foreach ($g in $groups.Values) {
    $keep = Get-KeepReason $g.Name $g.Path; $title = if ($g.Path) { "$((Get-Item -LiteralPath $g.Path -ErrorAction SilentlyContinue).VersionInfo.FileDescription)".Trim() }
    if (-not $keep) { foreach ($p in $g.List) { try { $null = $p.Handle } catch { } } } # keeps the process number from being used for another program
    # Starts: the arguments of each separately started copy
    [pscustomobject]@{ Name = $g.Name; Title = $(if ($title) { $title } else { $g.Name }); Path = $g.Path; Starts = @($g.Starts.Values); Keep = $keep; Processes = @($g.List)
      MB = [math]::Round(($g.List | Measure-Object WorkingSet64 -Sum).Sum / 1MB); HasWindow = [bool]($g.List | Where-Object { Test-AppWindow $_ }) }
  }
}
function Wait-Ended($Processes, [double]$Seconds) {
  $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt $Seconds -and ($Processes | Where-Object { -not $_.HasExited })) { Start-Sleep -Milliseconds 100 }
}
# Waits a second without freezing the window that called this.
function Start-Pause {
  $pump = 'Windows.Threading.Dispatcher' -as [type]
  for ($i = 0; $i -lt 10; $i++) { if ($pump) { [void]$pump::CurrentDispatcher.Invoke([Windows.Threading.DispatcherPriority]::Background, [Action] { }) }; Start-Sleep -Milliseconds 100 }
}
# Ends an app without a window only after it was asked to close and then did nothing for 10 seconds: no writing,
# hardly any CPU time and nothing on the screen. After 30 seconds, what still runs stays open.
function Wait-AppClosed($Apps, $Asked) {
  $t = [Diagnostics.Stopwatch]::StartNew(); $last = @{}; $quiet = @{}
  while ($t.Elapsed.TotalSeconds -lt 30) {
    Start-Pause
    $left = @($Apps | Where-Object { $_.Processes | Where-Object { -not $_.HasExited } }); $hidden = @($left | Where-Object { -not $_.HasWindow -and $Asked[$_.Path] })
    if (-not $left -or (-not $hidden -and $t.Elapsed.TotalSeconds -ge 4)) { return }
    $work = @{}; try { foreach ($c in Get-CimInstance Win32_Process -Property ProcessId, WriteTransferCount, WriteOperationCount, OtherTransferCount) { $work[[int]$c.ProcessId] = "$($c.WriteTransferCount) $($c.WriteOperationCount) $($c.OtherTransferCount)" } } catch { $quiet = @{}; continue }
    foreach ($a in $hidden) {
      $alive = @($a.Processes | Where-Object { -not $_.HasExited }); $k = $a.Path
      try {
        $written = ''; $cpu = 0.0; $shows = $false
        foreach ($p in $alive) { $p.Refresh(); $time = $p.TotalProcessorTime; if ($null -eq $time -or -not $work[$p.Id]) { throw 'unreadable' }; $written += "$($p.Id) $($work[$p.Id]);"; $cpu += $time.TotalSeconds; if ([BenchWindow]::ShowsWindow($p.Id)) { $shows = $true } }
        $idle = -not $shows -and $last[$k] -and $last[$k].Written -eq $written -and [math]::Abs($cpu - $last[$k].Cpu) -lt 0.2
        $last[$k] = @{ Written = $written; Cpu = $cpu }
      } catch { $idle = $false } # it ended just now, or cannot be looked at
      $quiet[$k] = if ($idle) { $quiet[$k] + 1 } else { 0 }
      if ($quiet[$k] -ge 10) { foreach ($p in $alive) { try { $p.Kill() } catch { } }; Wait-Ended $alive 3 }
    }
  }
}
# Asks every app to close. One with a window is never ended by force, because it may be asking to save something.
# Returns the names of the closed apps and of those that stayed open.
function Close-RunningApp($Apps) {
  $Apps = @($Apps | Where-Object { -not $_.Keep })
  # The user may have opened or closed something since the list was made.
  foreach ($a in $Apps) { $a.Processes = @($a.Processes | Where-Object { -not $_.HasExited }); $a.HasWindow = [bool]($a.Processes | Where-Object { Test-AppWindow $_ }) }
  $Apps = @($Apps | Where-Object { $_.Processes })
  # Written before anything is closed. An app that asks to save first may close later, so it stays in the file as well.
  $state = Read-AppState; $state.Apps = @($state.Apps) + @($Apps | ForEach-Object { [pscustomobject]@{ Title = $_.Title; Path = $_.Path; Starts = $_.Starts; HadWindow = $_.HasWindow } }); Save-AppState $state
  $asked = @{}
  foreach ($a in $Apps) {
    if ($a.HasWindow) { foreach ($p in $a.Processes) { if (Test-AppWindow $p) { [void]$p.CloseMainWindow() } } }
    else { foreach ($p in $a.Processes) { if ([BenchWindow]::AskToClose($p.Id)) { $asked[$a.Path] = $true } } }
  }
  Wait-AppClosed $Apps $asked
  $open = @($Apps | Where-Object { $_.Processes | Where-Object { -not $_.HasExited } } | ForEach-Object Title)
  [pscustomobject]@{ Closed = @($Apps | ForEach-Object Title | Where-Object { $open -notcontains $_ }); Open = $open }
}

# ---------- hiding ----------
# Icons beside the clock that Windows shows all the time move behind the arrow. Returns the names of the changed ones.
function Hide-TrayIcon {
  $state = Read-AppState
  foreach ($k in Get-ChildItem $script:TrayKey -ErrorAction SilentlyContinue) {
    $i = Get-ItemProperty $k.PSPath; if ($i.IsPromoted -ne 1) { continue }
    $state.Icons = @($state.Icons) + $k.PSChildName; Save-AppState $state
    Set-ItemProperty $k.PSPath IsPromoted 0 -Type DWord; [IO.Path]::GetFileNameWithoutExtension("$($i.ExecutablePath)")
  }
}
# Every window that can be seen, except this program's and the parts of the desktop. Folder windows belong to them too.
function Get-ShownWindow {
  foreach ($w in [BenchWindow]::VisibleWindows()) {
    $p = Get-Process -Id $w.Pid -ErrorAction SilentlyContinue; if (-not $p -or ($p.Name -eq 'explorer' -and $w.Class -ne 'CabinetWClass')) { continue }
    [pscustomobject]@{ Id = $w.Pid; Window = [long]$w.Handle; Maximized = [HwWindow]::IsZoomed($w.Handle) }
  }
}
function Hide-AppWindow {
  $state = Read-AppState; $new = @(Get-ShownWindow)
  $state.Windows = @($state.Windows) + $new; Save-AppState $state
  foreach ($w in $new) { [HwWindow]::Minimize([IntPtr]$w.Window) }
}

# Which of these apps still show a window and may be closed. $Ids are the numbers of the processes with a window.
function Select-Leftover($Apps, [int[]]$Ids) { $Apps | Where-Object { -not $_.Keep -and ($_.Processes | Where-Object { $Ids -contains $_.Id }) } }
# Closes the apps whose windows could not be hidden: it asks them first and ends them after 4 seconds, also when they ask
# to save something. What must stay open is never touched. Returns the names of the closed ones.
function Close-LeftoverApp($Apps = (Get-RunningApp)) {
  $ids = @(Get-ShownWindow | ForEach-Object Id); if (-not $ids) { return }
  $left = @(Select-Leftover $Apps $ids); if (-not $left) { return }
  $state = Read-AppState; $known = @($state.Apps | ForEach-Object Path)
  $state.Apps = @($state.Apps) + @($left | Where-Object { $known -notcontains $_.Path } | ForEach-Object { [pscustomobject]@{ Title = $_.Title; Path = $_.Path; Starts = $_.Starts; HadWindow = $true } }); Save-AppState $state
  foreach ($a in $left) { foreach ($p in $a.Processes) { [void][BenchWindow]::AskToClose($p.Id) } }
  $all = @($left | ForEach-Object Processes); Wait-Ended $all 4
  foreach ($p in $all) { if (-not $p.HasExited) { try { $p.Kill() } catch { } } }; Wait-Ended $all 3
  $left | ForEach-Object Title
}

# ---------- bringing back ----------
function Get-BootTime { (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToString('s') }
# Windows calculates this time again each time, so it can differ a little.
function Test-SameBoot([string]$Boot) { $Boot -and [math]::Abs(([DateTime]$Boot - [DateTime](Get-BootTime)).TotalSeconds) -lt 60 }
function Read-AppState {
  if (Test-Path -LiteralPath $script:State) {
    try {
      $s = [IO.File]::ReadAllText($script:State) | ConvertFrom-Json; if (-not $s.Boot) { throw 'empty' }
      return [pscustomobject]@{ Boot = $s.Boot; Apps = @($s.Apps | Where-Object { $_ }); Icons = @($s.Icons | Where-Object { $_ }); Windows = @($s.Windows | Where-Object { $_ }) }
    } catch { Move-Item -LiteralPath $script:State "$script:State.damaged" -Force } # a damaged file must not stop the benchmark
  }
  [pscustomobject]@{ Boot = Get-BootTime; Apps = @(); Icons = @(); Windows = @() }
}
function Save-AppState($State) {
  if (-not $State.Apps -and -not $State.Icons -and -not $State.Windows) { if (Test-Path -LiteralPath $script:State) { Remove-Item -LiteralPath $script:State }; return }
  # Written beside it first, so a crash never leaves half a file.
  [IO.File]::WriteAllText("$script:State.new", ($State | ConvertTo-Json -Depth 5)); Move-Item -LiteralPath "$script:State.new" $script:State -Force
}
function Test-AppState { Test-Path -LiteralPath $script:State }
# Starts an app through the desktop. Otherwise it would get the administrator rights of the benchmark window.
function Start-UserApp([string]$Path, [string]$Arguments, [bool]$ShowWindow) {
  if ($Path -match '\\WindowsApps\\([^\\_]+)_[^\\]*__([^\\_]+)\\') { # an app from the Store can only be started by its own name
    $family = "$($Matches[1])_$($Matches[2])!"; $id = @(Get-StartApps | Where-Object { $_.AppID -like "$family*" })[0].AppID
    if (-not $id) { throw 'it is not in the Start menu' }
    Start-Process explorer.exe "shell:AppsFolder\$id"; return
  }
  if (-not (Test-Path -LiteralPath $Path)) { throw "$Path is gone" }
  $desktop = (New-Object -ComObject Shell.Application).Windows().FindWindowSW(0, 0, 8, [ref]0, 1)
  if (-not $desktop) { Start-Process explorer.exe "`"$Path`""; return }
  $desktop.Document.Application.ShellExecute($Path, $Arguments, (Split-Path $Path), 'open', $(if ($ShowWindow) { 4 } else { 7 })) # without taking the focus
}
# Which copies of a closed app have to be started. $Now is the same app as it runs at this moment, or nothing.
function Get-MissingStart($App, $Now) {
  if (-not $Now) { return $App.Starts }
  # It never closed, but its window went away, for example to the icons beside the clock. Starting it again shows the window.
  if ($App.HadWindow -and -not $Now.HasWindow) { return $App.Starts | Select-Object -First 1 }
  if (@($App.Starts).Count -gt 1) { $App.Starts | Where-Object { $Now.Starts -notcontains $_ } }
}
# Brings back icons, windows and apps. Returns one line of text for each group, or nothing if there was nothing to do.
function Restore-App {
  if (-not (Test-AppState)) { return }
  $state = Read-AppState; $same = Test-SameBoot $state.Boot
  if ($state.Icons) {
    foreach ($i in $state.Icons) { if (Test-Path "$script:TrayKey\$i") { Set-ItemProperty "$script:TrayKey\$i" IsPromoted 1 -Type DWord } }
    $state.Icons = @(); Save-AppState $state; 'The icons beside the clock are visible again'
  }
  # After a restart of the PC there are no old windows, and Windows has already started what belongs to it.
  $windows = $state.Windows; $state.Windows = @(); Save-AppState $state
  if ($same -and $windows) { foreach ($w in $windows) { [HwWindow]::Restore([IntPtr][long]$w.Window, [uint32]$w.Id, [bool]$w.Maximized) }; 'The minimized windows are back' }
  $started = @(); $failed = @()
  if ($same) {
    foreach ($a in $state.Apps) {
      $now = Get-RunningApp | Where-Object Path -eq $a.Path | Select-Object -First 1 # looked up each time, because one app can start another
      try { $n = 0; foreach ($arguments in @(Get-MissingStart $a $now)) { Start-UserApp $a.Path $arguments $a.HadWindow; $n++ }; if ($n) { $started += $a.Title } } catch { $failed += "$($a.Title) ($_)" }
    }
  }
  $state.Apps = @(); Save-AppState $state
  if ($started) { "Started again: $($started -join ', ')" }
  if ($failed) { "Please start these yourself: $($failed -join ', ')" }
}
Export-ModuleMember -Function *-*
