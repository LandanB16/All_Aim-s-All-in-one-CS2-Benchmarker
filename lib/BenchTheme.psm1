# The look of the benchmark window and its graphs: a dotted night sky, black cards and fire.
# The colors are those of a FACEIT profile. All of them are here, so the window and the graphs always match. The times of all animations are here too.
$ErrorActionPreference = 'Stop'
$script:Colors = @{
  Void = '#060606'; Card = '#0c0c0c'; Panel = '#121212'; Raised = '#1d1d1d'; Hover = '#2e2e2e'; Line = '#242424'; Edge = '#383838'; Strong = '#5d5d5d'
  Quiet = '#7d7d7d'; Muted = '#a7a7a7'; Ink = '#f1f1f1'; Fire = '#ff4b00'; Glow = '#ff6a2b'; Coal = '#dc4000'; Win = '#05ff00'; Loss = '#ef0000'; Alert = '#ff4a4a'
  Light = '#ffb08a'; Dark = '#a33000' # with Fire, three steps of one color for average, 1% low and 0.1% low
}
$script:Times = @{ Quick = '0:0:0.12'; Calm = '0:0:0.2' }
function Get-ThemeColor([string]$Name) { if (-not $script:Colors.ContainsKey($Name)) { throw "unknown color $Name" }; $script:Colors[$Name] }
# How well text can be read: 4.5 or more is good for normal text.
function Get-Contrast([string]$Text, [string]$Back) {
  $l = foreach ($n in $Text, $Back) {
    $h = Get-ThemeColor $n; $v = foreach ($i in 1, 3, 5) { $s = [Convert]::ToInt32($h.Substring($i, 2), 16) / 255.0; if ($s -le 0.03928) { $s / 12.92 } else { [math]::Pow(($s + 0.055) / 1.055, 2.4) } }
    0.2126 * $v[0] + 0.7152 * $v[1] + 0.0722 * $v[2]
  }
  ([math]::Max($l[0], $l[1]) + 0.05) / ([math]::Min($l[0], $l[1]) + 0.05)
}
# Whether things may move. Windows has a switch for it: Settings, Accessibility, Visual effects, Animation effects.
function Test-Motion { [Windows.SystemParameters]::ClientAreaAnimation }
# XAML with names like {{Fire}} instead of colors and {{Quick}} instead of times. If nothing may move, everything takes no time.
function Expand-Theme([string]$Text) {
  [regex]::Replace($Text, '\{\{(\w+)\}\}', { param($m) $n = $m.Groups[1].Value; if (-not $script:Times.ContainsKey($n)) { Get-ThemeColor $n } elseif (Test-Motion) { $script:Times[$n] } else { '0:0:0' } })
}

# Makes the look available to all windows of this process.
function Initialize-Theme {
  Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
  if (-not ('BenchSky' -as [type])) { Add-Type -Path "$PSScriptRoot\BenchTheme.cs" -ReferencedAssemblies PresentationFramework, PresentationCore, WindowsBase, System.Xaml; [BenchRate]::Apply() }
  $app = [Windows.Application]::Current; if (-not $app) { $app = New-Object Windows.Application }; $app.ShutdownMode = 'OnExplicitShutdown'
  $app.Resources = [Windows.Markup.XamlReader]::Parse((Expand-Theme ([IO.File]::ReadAllText("$PSScriptRoot\BenchTheme.xaml"))))
  $width = [int][math]::Max(1920, [Windows.SystemParameters]::VirtualScreenWidth); $height = [int][math]::Max(1080, [Windows.SystemParameters]::VirtualScreenHeight)
  $app.Resources['Stars'] = [BenchSky]::Stars($width, $height); $app.Resources['Icon'] = [BenchSky]::Eclipse(64, 19, 1)
  [BenchTitle]::SetAppId('CS2Benchmark')
}
# The night sky behind a window, in the control named Sky. It moves by itself while the window is in front. The caller sets Testing while a test runs.
# Without a graphics card that helps drawing, it would keep the processor busy, so it stands still.
function Add-NightSky($Ui) {
  $n = New-Object BenchNight $Ui.Window, $Ui.MoonGlow, ([Windows.Application]::Current.Resources['Stars'])
  $n.Motion = (Test-Motion) -and [Windows.Media.RenderCapability]::Tier -ge 0x10000; $Ui.Sky.Child = $n; $n
}
# Loads a window from its XAML file. Returns its named controls, and the window itself as "Window".
function New-ThemeWindow([string]$File) {
  $xaml = Expand-Theme ([IO.File]::ReadAllText("$PSScriptRoot\$File")); $w = [Windows.Markup.XamlReader]::Parse($xaml); $w.Icon = [Windows.Application]::Current.Resources['Icon']
  $c = foreach ($n in 'Void', 'Edge', 'Ink') { [Windows.Media.ColorConverter]::ConvertFromString((Get-ThemeColor $n)) }; [BenchTitle]::Paint($w, $c[0], $c[1], $c[2])
  # On a small or enlarged screen a window that is too high would have its title bar outside of the screen.
  $area = [Windows.SystemParameters]::WorkArea; if ($w.Height -gt $area.Height) { $w.MinHeight = [math]::Min($w.MinHeight, $area.Height); $w.Height = $area.Height }; if ($w.Width -gt $area.Width) { $w.MinWidth = [math]::Min($w.MinWidth, $area.Width); $w.Width = $area.Width }
  $ui = @{ Window = $w }; foreach ($m in [regex]::Matches($xaml, 'x:Name="(\w+)"')) { $ui[$m.Groups[1].Value] = $w.FindName($m.Groups[1].Value) }
  $ui
}
# A question in the same look. Returns whether the first answer was chosen.
function Show-Question($Owner, [string]$Text, [string]$Yes, [string]$No) {
  $d = New-ThemeWindow 'Question.xaml'; $d.Window.Owner = $Owner; $d.Text.Text = $Text; $d.Yes.Content = $Yes; $d.No.Content = $No
  $d.Yes.Add_Click({ $d.Window.DialogResult = $true }.GetNewClosure()); [bool]$d.Window.ShowDialog()
}
# A message with one button.
function Show-Notice($Owner, [string]$Text) {
  $d = New-ThemeWindow 'Question.xaml'; $d.Window.Owner = $Owner; $d.Text.Text = $Text; $d.No.Visibility = 'Collapsed'; $d.Yes.Content = 'OK'; $d.Yes.IsDefault = $true
  $d.Yes.Add_Click({ $d.Window.DialogResult = $true }.GetNewClosure()); [void]$d.Window.ShowDialog()
}
# A message at the top of the screen that takes no focus and has no buttons. The caller closes it. It is shown between two runs, so it does not fade in like other windows.
function New-Notice([string]$Text) {
  $d = New-ThemeWindow 'Question.xaml'; $w = $d.Window; $d.Text.Text = $Text; $d.Text.Margin = '0,0,0,4'; $d.No.Visibility = 'Collapsed'; $d.Yes.Visibility = 'Collapsed'; $w.Content.Style = $null
  $w.WindowStyle = 'None'; $w.ShowActivated = $false; $w.Topmost = $true; $w.Focusable = $false; $w.WindowStartupLocation = 'Manual'; $w.Top = 40; $w.Left = ([Windows.SystemParameters]::PrimaryScreenWidth - 540) / 2; $w
}
Export-ModuleMember -Function *-*
