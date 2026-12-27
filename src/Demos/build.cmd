@echo off
rem Builds bin\cs2-demo.exe, our own reader and player of demos. It needs Go 1.27 or newer (https://go.dev) and gets its libraries from the internet the first time.
setlocal
cd /d "%~dp0"
where go >nul 2>&1 || set PATH=%PATH%;%ProgramFiles%\Go\bin
set CGO_ENABLED=0
go vet . || exit /b 1
go build -trimpath -ldflags "-s -w" -o bin\cs2-demo.exe . || exit /b 1
echo Built bin\cs2-demo.exe
exit /b 0
