@echo off
rem Opens the benchmark window. It asks for administrator rights, which PresentMon needs.
start "" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%~dp0lib\Benchmark-Window.ps1"
