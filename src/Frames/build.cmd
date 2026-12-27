@echo off
rem Builds bin\cs2-frames.exe, our own recorder of frames. It needs Visual C++ and the Windows SDK, but nothing else.
setlocal
cd /d "%~dp0"
set FOUND=
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set FOUND=%%i
if not defined FOUND echo Visual C++ was not found& exit /b 1
call "%FOUND%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist obj mkdir obj
if not exist bin mkdir bin
del /q obj\*.obj 2>nul
(for /r %%f in (*.cpp) do @echo "%%f") > obj\files.rsp
cl /nologo /MP /c /O2 /Oi /Gy /GL /MT /EHsc /sdl /guard:cf /permissive- /std:c++latest /W3 /I. /DNDEBUG /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0601 /DNTDDI_VERSION=0x06010000 /DWIN32_LEAN_AND_MEAN /D_CONSOLE /Foobj\ @obj\files.rsp || exit /b 1
rem the program reads the description of some events out of itself
mc -um -h obj -r obj -z ddETWExternalEvents PresentMon\ddETWExternal.xml || exit /b 1
rc /nologo /I obj /fo obj\ddETWExternalEvents.res PresentMon\ddETWExternalRcWrapper.rc || exit /b 1
link /nologo /LTCG /OPT:REF /OPT:ICF /guard:cf /CETCOMPAT /SUBSYSTEM:CONSOLE /OUT:bin\cs2-frames.exe obj\*.obj obj\ddETWExternalEvents.res advapi32.lib shell32.lib tdh.lib user32.lib ole32.lib delayimp.lib /DELAYLOAD:advapi32.dll /DELAYLOAD:shell32.dll /DELAYLOAD:tdh.dll /DELAYLOAD:user32.dll || exit /b 1
echo Built bin\cs2-frames.exe
exit /b 0
