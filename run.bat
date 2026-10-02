@echo off
rem Opens the app, building it first if it isn't built yet.
rem   run.bat            open (build only if needed)
rem   run.bat --rebuild  build again, then open
setlocal
chcp 65001 >nul
cd /d "%~dp0"
call :arch

rem Run it where the build put it: the compiled XAML and its resource index must stay together.
set "EXE=%~dp0bin\%PLATFORM%\Release\net10.0-windows10.0.26100.0\%RID%\Teta.exe"

if /i "%~1"=="--rebuild" goto :build
if exist "%EXE%" goto :start
echo A Teta ainda não está compilada: vou compilá-la agora.

:build
call "%~dp0update.bat" --no-pull
if errorlevel 1 goto :fail
if not exist "%EXE%" goto :missing

:start
start "" "%EXE%"
exit /b 0

:missing
echo Não encontrei a Teta compilada em:
echo   "%EXE%"
goto :fail

:fail
pause
exit /b 1

:arch
rem The project builds for the machine's own architecture; match its folder names.
set "ARCH=%PROCESSOR_ARCHITECTURE%"
if defined PROCESSOR_ARCHITEW6432 set "ARCH=%PROCESSOR_ARCHITEW6432%"
set "PLATFORM=x86"
set "RID=win-x86"
if /i "%ARCH%"=="AMD64" set "PLATFORM=x64"
if /i "%ARCH%"=="AMD64" set "RID=win-x64"
if /i "%ARCH%"=="ARM64" set "PLATFORM=ARM64"
if /i "%ARCH%"=="ARM64" set "RID=win-arm64"
goto :eof
