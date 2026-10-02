#Requires -Version 7
<#
  Starts the unpackaged app, creates a task with the keyboard, opens it in the details pane,
  renames and completes it, deletes another one into the trash, restarts the app and checks
  the data file and that the tasks load back. Along the way it prints what UI Automation sees (fields,
  rows, buttons and where they are), fails if rows overlap the composer or each other,
  and takes screenshots. Fails if the app crashes.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $Out = 'screenshots'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Smoke -Name Win32 -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);'
$UIA = [System.Windows.Automation.AutomationElement]
$Types = [System.Windows.Automation.ControlType]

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

function Find-All([System.Diagnostics.Process] $p, $type) {
    $root = $UIA::FromHandle($p.MainWindowHandle)
    $condition = [System.Windows.Automation.PropertyCondition]::new($UIA::ControlTypeProperty, $type)
    @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) | Where-Object { -not $_.Current.IsOffscreen })
}

function Find-Named([System.Diagnostics.Process] $p, $type, [string] $name) {
    Find-All $p $type | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1
}

function Get-Value($element) {
    try { $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { '' }
}

function Format-Rect($element) {
    $r = $element.Current.BoundingRectangle
    '{0},{1} {2}x{3}' -f [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height
}

# What a person would see: text fields (with value and focus), list rows and buttons.
function Show-State([System.Diagnostics.Process] $p, [string] $label) {
    Write-Host "--- $label"
    foreach ($e in Find-All $p $Types::Edit) {
        Write-Host ("  field  '{0}' = '{1}'{2} at {3}" -f $e.Current.Name, (Get-Value $e), ($(if ($e.Current.HasKeyboardFocus) { ' [focus]' } else { '' })), (Format-Rect $e))
    }
    foreach ($e in Find-All $p $Types::ListItem) {
        Write-Host ("  row    '{0}' at {1}" -f $e.Current.Name, (Format-Rect $e))
    }
    foreach ($e in Find-All $p $Types::Button) {
        if ($e.Current.Name) { Write-Host ("  button '{0}' enabled={1} at {2}" -f $e.Current.Name, $e.Current.IsEnabled, (Format-Rect $e)) }
    }
}

function Test-Within($element, $ancestor) {
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    for ($e = $walker.GetParent($element); $null -ne $e; $e = $walker.GetParent($e)) {
        if ([System.Windows.Automation.Automation]::Compare($e, $ancestor)) { return $true }
    }
    return $false
}

# Rows must not overlap each other, nor the fields and buttons of the composer or the details pane
# (a row's own button, the round check mark, is part of it).
function Test-Overlaps([System.Diagnostics.Process] $p, [string] $label) {
    $rows = Find-All $p $Types::ListItem
    $others = @(Find-All $p $Types::Edit) + @(Find-All $p $Types::Button | Where-Object { $_.Current.Name })
    $found = 0
    for ($i = 0; $i -lt $rows.Count; $i++) {
        $a = $rows[$i].Current.BoundingRectangle
        foreach ($b in @($rows | Select-Object -Skip ($i + 1)) + $others) {
            if (Test-Within $b $rows[$i]) { continue }
            $r = [System.Windows.Rect]::Intersect($a, $b.Current.BoundingRectangle)
            if (-not $r.IsEmpty -and $r.Width -gt 1 -and $r.Height -gt 1) {
                Write-Host "::error::$label - '$($rows[$i].Current.Name)' overlaps '$($b.Current.Name)'."
                $found++
            }
        }
    }
    if ($found -eq 0) { Write-Host "$label - no overlaps among $($rows.Count) rows and $($others.Count) controls." }
    $script:overlaps += $found
}

function Find-Row([System.Diagnostics.Process] $p, [string] $name) {
    Find-All $p $Types::ListItem | Where-Object { $_.Current.Name -like "$name*" } | Select-Object -First 1
}

function Select-Item($element) {
    $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 800
}

function Invoke-Button([System.Diagnostics.Process] $p, [string] $name) {
    $button = Find-Named $p $Types::Button $name
    if (-not $button) {
        Write-Host "::error::No button '$name'."
        Show-State $p "looking for '$name'"
        exit 1
    }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
}

function Fail([System.Diagnostics.Process] $p, [string] $message) {
    Write-Host "::error::$message"
    Show-State $p 'at the failure'
    Stop-App $p
    exit 1
}

function Send-Keys([System.Diagnostics.Process] $p, [string] $keys) {
    [void] [Smoke.Win32]::SetForegroundWindow($p.MainWindowHandle)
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

function Assert-Running([System.Diagnostics.Process] $p, [string] $step) {
    if ($p.HasExited) {
        Write-Host "::error::The app exited $step."
        Show-CrashInfo
        exit 1
    }
}

$script:overlaps = 0

# 1. Startup.
$app = Start-App
Save-Screenshot '01-start'
Show-State $app 'started'

# 2. Create a task with the keyboard: Ctrl+N, type, Enter (creates, composer stays), Esc.
Send-Keys $app '^n'
Send-Keys $app 'Comprar pao'
Save-Screenshot '02-typing'
Show-State $app 'after Ctrl+N and typing'
Send-Keys $app '{ENTER}'
Save-Screenshot '03-created'
Show-State $app 'after Enter'
Test-Overlaps $app 'Composer open'
Send-Keys $app '{ESC}'
Save-Screenshot '04-list'
Show-State $app 'after Esc'
Test-Overlaps $app 'Composer closed'
Assert-Running $app 'while creating a task'

# The runner's desktop doesn't always take synthetic keys; if they didn't arrive, drive the
# same controls through UI Automation so creating and saving are still checked.
$created = @(Find-All $app $Types::ListItem | Where-Object { $_.Current.Name -like 'Comprar pao*' }).Count -gt 0
if (-not $created) {
    Write-Host '::warning::The keyboard didn''t create the task here; trying the buttons through UI Automation.'
    $new = Find-Named $app $Types::Button 'Nova tarefa'
    $new.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
    $title = Find-Named $app $Types::Edit 'Título da tarefa'
    $title.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Comprar pao')
    Start-Sleep -Milliseconds 500
    Show-State $app 'composer through UI Automation'
    Test-Overlaps $app 'Composer open (UI Automation)'
    $create = Find-Named $app $Types::Button 'Criar tarefa'
    $create.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
    Save-Screenshot '04b-created-uia'
    Show-State $app 'after Criar tarefa'
    Assert-Running $app 'while creating a task through UI Automation'
}

# 3. Open it in the details pane, rename it and complete it: it stays in Today, struck through.
Select-Item (Find-Row $app 'Comprar pao')
Save-Screenshot '05-details'
Show-State $app 'details pane open'
Test-Overlaps $app 'Details pane open'
$title = Find-Named $app $Types::Edit 'Título'
if (-not $title) { Fail $app 'The details pane did not open.' }
$title.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Comprar pao e leite')
Start-Sleep -Milliseconds 500
Invoke-Button $app 'Concluir Comprar pao e leite'
Save-Screenshot '06-completed'
Show-State $app 'after completing'
if (-not (Find-Named $app $Types::Button 'Reabrir Comprar pao e leite')) { Fail $app 'The task does not show as completed.' }

# On a screen this narrow the pane takes the list's place, so close it to see the list again.
Invoke-Button $app 'Fechar'
Save-Screenshot '06b-closed'
Show-State $app 'pane closed'
Test-Overlaps $app 'Pane closed'
if (-not (Find-Row $app 'Comprar pao')) { Fail $app 'A task completed today left its list.' }
if (-not (Find-Named $app $Types::Button 'Reabrir Comprar pao e leite')) { Fail $app 'The row does not show the task as completed.' }

# 4. Create another task and delete it from the pane: it leaves the list and shows in the trash.
Send-Keys $app '^n'
Send-Keys $app 'Apagar isto'
Send-Keys $app '{ENTER}'
Send-Keys $app '{ESC}'
$row = Find-Row $app 'Apagar isto'
if (-not $row) { Fail $app 'The second task was not created.' }
Select-Item $row
Invoke-Button $app 'Apagar'
Save-Screenshot '07-deleted'
Show-State $app 'after Apagar'
if (Find-Row $app 'Apagar isto') { Fail $app 'The deleted task is still in the list.' }
Select-Item (Find-All $app $Types::ListItem | Where-Object { $_.Current.Name -eq 'Lixo' } | Select-Object -First 1)
Save-Screenshot '08-trash'
Show-State $app 'trash'
Test-Overlaps $app 'Trash'
if (-not (Find-Row $app 'Apagar isto')) { Fail $app 'The deleted task is not in the trash.' }
Assert-Running $app 'while editing and deleting'

# 5. Close it and check what reached the data file.
Stop-App $app
if (-not (Test-Path $dataFile)) {
    Write-Host "::error::No data file at $dataFile."
    exit 1
}
$json = Get-Content $dataFile -Raw
Write-Host "Saved: $json"
$items = ($json | ConvertFrom-Json).Items
$done = $items | Where-Object Title -eq 'Comprar pao e leite'
$trashed = $items | Where-Object Title -eq 'Apagar isto'
if (-not $done -or -not $done.IsDone -or -not $done.CompletedAt) {
    Write-Host '::error::The renamed, completed task was not saved as such.'
    exit 1
}
if (-not $trashed -or -not $trashed.IsTrashed -or -not $trashed.TrashedAt) {
    Write-Host '::error::The deleted task was not saved in the trash.'
    exit 1
}

# 6. Start again: the completed task loads back, still in Today until the day ends.
$app = Start-App
Save-Screenshot '09-relaunch'
Show-State $app 'relaunched'
if (-not (Find-Row $app 'Comprar pao')) { Fail $app 'The saved task did not load back.' }
Stop-App $app

if ($script:overlaps -gt 0) {
    Write-Host "::error::$($script:overlaps) overlapping element(s)."
    exit 1
}
Write-Host 'Smoke run passed.'
