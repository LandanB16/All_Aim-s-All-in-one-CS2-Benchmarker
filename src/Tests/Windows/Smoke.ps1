# Starts the finished app the way a user does, looks at the graphs, and closes it. Its files are only in "bin", so this also shows that it finds them.
param([string]$Layout, [string]$Samples, [string]$Pictures)
$ErrorActionPreference = 'Stop'
# two of our own programs are not built by .NET, and the build goes on without them
foreach ($tool in 'cs2-latency', 'cs2-sensors', 'cs2-frames', 'cs2-demo') { if (-not (Test-Path "$Layout\bin\tools\$tool.exe")) { throw "$tool.exe is missing in the finished app" } }
$home2 = Join-Path $env:TEMP 'CS2 Benchmark smoke'; if (Test-Path $home2) { Remove-Item $home2 -Recurse -Force }
Copy-Item $Layout $home2 -Recurse; Copy-Item "$Samples\*" $home2 -Recurse
# as after a download: Windows has marked the files. The program itself is left out, because the question that Windows then asks would wait for ever
Get-ChildItem "$home2\bin" -Recurse -File | ForEach-Object { Set-Content -LiteralPath $_.FullName -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3" }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Smoke -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags); [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Ri, B; } [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);'
function Save-Window($p, [string]$file) {
  $p.Refresh(); $r = New-Object Smoke.Native+R; [void][Smoke.Native]::GetWindowRect($p.MainWindowHandle, [ref]$r)
  $b = New-Object Drawing.Bitmap ($r.Ri - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc(); [void][Smoke.Native]::PrintWindow($p.MainWindowHandle, $dc, 2); $g.ReleaseHdc($dc); $g.Dispose(); $b.Save($file); $b.Dispose()
}
$t = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process "$home2\CS2 Benchmark.exe" -PassThru; $null = $p.Handle
while ($t.Elapsed.TotalSeconds -lt 30 -and -not $p.HasExited -and $p.MainWindowHandle -eq 0) { Start-Sleep -Milliseconds 50; $p.Refresh() }
if ($p.HasExited -or $p.MainWindowHandle -eq 0) { throw 'The window did not open' }
Write-Host "The window opened after $([math]::Round($t.Elapsed.TotalSeconds, 1)) s and has the title '$($p.MainWindowTitle)'"
if ($p.MainWindowTitle -ne 'CS2 Benchmark') { throw 'This is not the window of the app' }
Start-Sleep 4; Save-Window $p "$Pictures\smoke-1.png"
[void][Smoke.Native]::SetForegroundWindow($p.MainWindowHandle); Start-Sleep -Milliseconds 300; [Windows.Forms.SendKeys]::SendWait('^3'); Start-Sleep 5; Save-Window $p "$Pictures\smoke-2.png"
$p.Refresh(); Write-Host "Memory: $([math]::Round($p.PrivateMemorySize64 / 1MB)) MB"
$modules = @($p.Modules | ForEach-Object ModuleName); if ($modules -notcontains 'libSkiaSharp.dll') { throw 'The graphs did not load' }
[void]$p.CloseMainWindow(); if (-not $p.WaitForExit(15000)) { $p.Kill(); throw 'The window did not close' }
if ($p.ExitCode -ne 0) { throw "The app ended with code $($p.ExitCode)" }
if (-not (Test-Path "$home2\cs2-benchmark-settings.json")) { throw 'The settings were not saved' }
Write-Host 'The finished app starts, draws its graphs and closes'
