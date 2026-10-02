#Requires -Version 7
<#
  Starts the unpackaged app, creates a task with the keyboard, restarts it and checks
  the task was saved. Takes screenshots along the way. Fails if the app crashes.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $Out = 'screenshots'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$dataDir = Join-Path $env:LOCALAPPDATA 'Teta'
$dataFile = Join-Path $dataDir 'teta.json'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
Remove-Item -Recurse -Force $dataDir -ErrorAction SilentlyContinue

function Save-Screenshot([string] $Name) {
    try {
        $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bmp = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
        $path = Join-Path $Out "$Name.png"
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose()
        $bmp.Dispose()
        Write-Host "Screenshot: $path ($($bounds.Width)x$($bounds.Height))"
    }
    catch {
        Write-Warning "Screenshot '$Name' failed: $_"
    }
}

function Show-CrashInfo {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $script:started } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in 'Application Error', '.NET Runtime', 'Windows Error Reporting' } |
        Select-Object -First 10 |
        Format-List TimeCreated, ProviderName, Message |
        Out-String -Width 400 |
        Write-Host
    $log = Join-Path $dataDir 'crash.log'
    if (Test-Path $log) { Get-Content $log | Write-Host }
    $out = (Resolve-Path (Split-Path $Exe)).Path
    Write-Host "Compiled XAML and resource indexes next to the app:"
    Get-ChildItem $out -Recurse -Include *.xbf, *.pri | ForEach-Object { Write-Host "  $($_.FullName.Substring($out.Length))" }
    Write-Host "Icon present: $(Test-Path (Join-Path $out 'Assets/AppIcon.ico'))"
}

function Start-App {
    $script:started = Get-Date
    $p = Start-Process -FilePath $Exe -PassThru
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        if ($p.HasExited) { break }
        $p.Refresh()
        if ($p.MainWindowHandle -ne 0) { break }
    }
    if ($p.HasExited) {
        Write-Host "::error::The app exited during startup (exit code $($p.ExitCode))."
        Show-CrashInfo
        exit 1
    }
    if ($p.MainWindowHandle -eq 0) { Write-Warning 'No main window after 30 s.' }
    Start-Sleep -Seconds 3 # let the first frame render
    return $p
}

function Send-Keys([System.Diagnostics.Process] $p, [string] $keys) {
    $shell = New-Object -ComObject WScript.Shell
    [void] $shell.AppActivate($p.Id)
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Start-Sleep -Milliseconds 700
}

function Stop-App([System.Diagnostics.Process] $p) {
    [void] $p.CloseMainWindow()
    if (-not $p.WaitForExit(10000)) {
        Write-Warning 'The app did not close within 10 s; killing it.'
        $p.Kill()
    }
}

# 1. Startup.
$app = Start-App
Save-Screenshot '01-start'

# 2. Create a task with the keyboard: Ctrl+N, type, Enter, Esc.
Send-Keys $app '^n'
Send-Keys $app 'Comprar pao'
Save-Screenshot '02-typing'
Send-Keys $app '{ENTER}'
Save-Screenshot '03-created'
Send-Keys $app '{ESC}'
Save-Screenshot '04-list'

if ($app.HasExited) {
    Write-Host '::error::The app exited while creating a task.'
    Show-CrashInfo
    exit 1
}

# 3. Close it and check that the task reached the data file.
Stop-App $app
if (-not (Test-Path $dataFile)) {
    Write-Host "::error::No data file at $dataFile."
    exit 1
}
$json = Get-Content $dataFile -Raw
if ($json -notmatch 'Comprar pao') {
    Write-Host "::error::The new task is not in $dataFile."
    Write-Host $json
    exit 1
}
Write-Host "Saved: $json"

# 4. Start again: the saved task must load back.
$app = Start-App
Save-Screenshot '05-relaunch'
Stop-App $app

Write-Host 'Smoke run passed.'
