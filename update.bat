@echo off
rem Gets the latest version from GitHub and builds the app, ready for run.bat.
rem   update.bat            update, then build
rem   update.bat --no-pull  only build (used by run.bat and the CI)
setlocal
chcp 65001 >nul
cd /d "%~dp0"

set "PULL=1"
if /i "%~1"=="--no-pull" set "PULL=0"
call :arch

where dotnet >nul 2>nul
if errorlevel 1 goto :no_dotnet

if "%PULL%"=="0" goto :build

where git >nul 2>nul
if errorlevel 1 goto :no_git

set "DIRTY="
for /f %%s in ('git status --porcelain --untracked-files=no') do set "DIRTY=1"
if defined DIRTY goto :dirty

echo A ir buscar a versão mais recente...
git pull --ff-only
if errorlevel 1 (
    echo Não foi possível atualizar: sem rede, ou esta cópia afastou-se da do GitHub.
    echo Vou compilar a versão que já tens.
)
goto :build

:no_git
echo Falta o Git, por isso não dá para ir buscar a versão mais recente.
echo Instala-o em https://git-scm.com e tenta outra vez. Vou compilar a versão que já tens.
goto :build

:dirty
echo Há ficheiros alterados nesta pasta: não vou atualizar, para não perderes essas alterações.
echo Vou compilar a versão que já tens.
goto :build

:build
echo.
echo A compilar a Teta para %PLATFORM%. Da primeira vez demora alguns minutos...
dotnet build Teta.csproj -c Release -p:Platform=%PLATFORM% -p:SelfContained=true -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true -nologo -v:minimal
if errorlevel 1 goto :build_failed
echo.
echo Pronto. Abre a Teta com run.bat.
if "%PULL%"=="1" pause
exit /b 0

:no_dotnet
echo Falta o SDK do .NET 10. Instala-o em https://dotnet.microsoft.com/download/dotnet/10.0 e tenta outra vez.
goto :fail

:build_failed
echo.
echo A compilação falhou. As mensagens acima dizem porquê.
goto :fail

:fail
if "%PULL%"=="1" pause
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
