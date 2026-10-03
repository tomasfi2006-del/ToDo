#Requires -Version 7
<#
  Starts the unpackaged app, creates a task with the keyboard, opens it in the details pane,
  renames and completes it, deletes another one into the trash, makes a list with two tasks,
  filters it by tag, searches, deletes the list, restarts the app and checks the data file
  and that the tasks and lists load back. Along the way it prints what UI Automation sees
  (fields, rows, buttons and where they are), fails if rows overlap the composer or each other,
  and takes screenshots. Fails if the app crashes.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $Out = 'screenshots'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Smoke -Name Win32 -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
'@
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

# What's on screen; with -Offscreen, also what is scrolled out of view.
function Find-All([System.Diagnostics.Process] $p, $type, [switch] $Offscreen) {
    $root = $UIA::FromHandle($p.MainWindowHandle)
    $condition = [System.Windows.Automation.PropertyCondition]::new($UIA::ControlTypeProperty, $type)
    @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) | Where-Object { $Offscreen -or -not $_.Current.IsOffscreen })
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
    # A tall composer can push its buttons below the window; they still work through UI Automation.
    if (-not $button) { $button = Find-All $p $Types::Button -Offscreen | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1 }
    if (-not $button) {
        Write-Host "::error::No button '$name'."
        Show-State $p "looking for '$name'"
        exit 1
    }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
}

function Set-Value($element, [string] $value) {
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
    Start-Sleep -Milliseconds 500
}

# Side menu entries are list items too.
# On a short screen the menu scrolls (the footer keeps its place), so an entry may be out of view.
function Find-Nav([System.Diagnostics.Process] $p, [string] $name) {
    $item = Find-All $p $Types::ListItem | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1
    if (-not $item) { $item = Find-All $p $Types::ListItem -Offscreen | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1 }
    $item
}

# The search box's text field, inside the title bar's AutoSuggestBox.
function Find-SearchBox([System.Diagnostics.Process] $p) {
    Find-All $p $Types::Edit |
        Where-Object { $_.Current.Name -like 'Pesquis*' -or $_.Current.AutomationId -eq 'TextBox' } |
        Select-Object -First 1
}

# Drags with the mouse from the middle of one element to a point of another (0..1 of its height).
function Move-Mouse([System.Diagnostics.Process] $p, $from, $to, [double] $atHeight = 0.5) {
    $a = $from.Current.BoundingRectangle
    $b = $to.Current.BoundingRectangle
    $x1 = [int]($a.X + $a.Width / 2); $y1 = [int]($a.Y + $a.Height / 2)
    $x2 = [int]($b.X + $b.Width / 2); $y2 = [int]($b.Y + $b.Height * $atHeight)
    # Moves go through mouse_event (absolute, 0..65535 across the screen) so the app sees real
    # pointer moves with the button down, as a drag needs; SetCursorPos alone isn't enough.
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    function Move-To([int] $x, [int] $y) {
        [Smoke.Win32]::mouse_event(0x8001, [uint32]($x * 65535 / $screen.Width), [uint32]($y * 65535 / $screen.Height), 0, [UIntPtr]::Zero)
    }
    [void] [Smoke.Win32]::SetForegroundWindow($p.MainWindowHandle)
    Move-To $x1 $y1
    Start-Sleep -Milliseconds 300
    [Smoke.Win32]::mouse_event(0x2, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 300
    # A few small moves first, past the drag threshold.
    for ($i = 1; $i -le 5; $i++) {
        Move-To $x1 ($y1 + $i * 2)
        Start-Sleep -Milliseconds 60
    }
    for ($i = 1; $i -le 25; $i++) {
        Move-To ([int]($x1 + ($x2 - $x1) * $i / 25)) ([int]($y1 + ($y2 - $y1) * $i / 25))
        Start-Sleep -Milliseconds 50
    }
    Start-Sleep -Milliseconds 500
    Move-To $x2 ($y2 + 1)
    Start-Sleep -Milliseconds 300
    [Smoke.Win32]::mouse_event(0x4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 1200
}

# A drop-down button opens its menu by expanding rather than by being invoked.
function Open-DropDown([System.Diagnostics.Process] $p, [string] $name) {
    # The composer sits on top of the page, so it comes last when the details pane has a button of the same name.
    $button = Find-All $p $Types::Button -Offscreen | Where-Object { $_.Current.Name -eq $name } | Select-Object -Last 1
    if (-not $button) { Fail $p "No button '$name'." }
    try { $button.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
    catch { $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Start-Sleep -Milliseconds 800
}

# Invokes an element, or clicks the middle of it if it can't be invoked.
function Invoke-Element([System.Diagnostics.Process] $p, $element) {
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    }
    catch {
        Write-Host "  (clicking '$($element.Current.Name)': it can't be invoked)"
        $r = $element.Current.BoundingRectangle
        [void] [Smoke.Win32]::SetForegroundWindow($p.MainWindowHandle)
        [void] [Smoke.Win32]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
        [Smoke.Win32]::mouse_event(0x2, 0, 0, 0, [UIntPtr]::Zero)
        [Smoke.Win32]::mouse_event(0x4, 0, 0, 0, [UIntPtr]::Zero)
    }
    Start-Sleep -Milliseconds 800
}

# A menu can open in a window of its own, so look on the whole desktop if it isn't in the app's.
function Invoke-MenuItem([System.Diagnostics.Process] $p, [string] $name) {
    $item = Find-Named $p $Types::MenuItem $name
    if (-not $item) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new($UIA::ControlTypeProperty, $Types::MenuItem),
            [System.Windows.Automation.PropertyCondition]::new($UIA::NameProperty, $name))
        $item = $UIA::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    if (-not $item) { Fail $p "No menu item '$name'." }
    Invoke-Element $p $item
}

# A menu entry that opens a submenu: expands it, so its own entries can be found.
function Open-SubMenu([System.Diagnostics.Process] $p, [string] $name) {
    $item = Find-Named $p $Types::MenuItem $name
    if (-not $item) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new($UIA::ControlTypeProperty, $Types::MenuItem),
            [System.Windows.Automation.PropertyCondition]::new($UIA::NameProperty, $name))
        $item = $UIA::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    if (-not $item) { Fail $p "No menu item '$name'." }
    try { $item.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
    catch { Invoke-Element $p $item }
    Start-Sleep -Milliseconds 600
}

# Makes a list through "Nova lista" and its dialog.
function New-List([System.Diagnostics.Process] $p, [string] $name) {
    $newList = Find-Nav $p 'Nova lista'
    if (-not $newList) { Fail $p 'No "Nova lista" in the menu.' }
    Invoke-Element $p $newList
    Start-Sleep -Milliseconds 500
    $box = Find-Named $p $Types::Edit 'Nome da lista'
    if (-not $box) { Fail $p 'The "Nova lista" dialog did not open.' }
    Set-Value $box $name
    Save-Screenshot "list-dialog-$name"
    Invoke-Button $p 'Criar'
    if (-not (Find-Nav $p $name)) { Fail $p "The list '$name' is not in the menu." }
}

# The composer's tag box sits in the flyout of its "Etiquetas" button. A flyout can open in a
# window of its own, so look on the whole desktop if it isn't in the app's.
function Open-ComposerTagBox([System.Diagnostics.Process] $p) {
    Open-DropDown $p 'Etiquetas'
    $box = Find-Fields $p 'Nova etiqueta' | Select-Object -Last 1
    if (-not $box) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new($UIA::ControlTypeProperty, $Types::Edit),
            [System.Windows.Automation.PropertyCondition]::new($UIA::NameProperty, 'Nova etiqueta'))
        $box = $UIA::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    if (-not $box) { Fail $p 'No tag box in the composer.' }
    $box
}

# Closes the flyout, so it doesn't stay over the list once the composer closes. What's typed
# in the box still counts when the task is created.
function Close-ComposerTagBox([System.Diagnostics.Process] $p) {
    $button = Find-All $p $Types::Button -Offscreen | Where-Object { $_.Current.Name -eq 'Etiquetas' } | Select-Object -First 1
    try { $button.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() }
    catch { Write-Host "::warning::Could not close the tag flyout: $_" }
    Start-Sleep -Milliseconds 500
}

# Creates a task through the composer's fields and its button.
function New-Task([System.Diagnostics.Process] $p, [string] $title, [string] $tags = '') {
    Invoke-Button $p 'Nova tarefa'
    $box = Find-Named $p $Types::Edit 'Título da tarefa'
    if (-not $box) { Fail $p 'The composer did not open.' }
    Set-Value $box $title
    if ($tags) {
        Set-Value (Open-ComposerTagBox $p) $tags
        Close-ComposerTagBox $p
    }
    Invoke-Button $p 'Criar tarefa'
    if (-not (Find-Row $p $title)) { Fail $p "The task '$title' is not in the list." }
}

# The big title of the list on screen (the menu has small texts with the same names).
function Find-HeaderTitle([System.Diagnostics.Process] $p, [string] $name) {
    Find-All $p $Types::Text | Where-Object { $_.Current.Name -eq $name } |
        Sort-Object { $_.Current.BoundingRectangle.Height } -Descending | Select-Object -First 1
}

# Every field with this name, also those scrolled out of view, in order.
function Find-Fields([System.Diagnostics.Process] $p, [string] $name) {
    @(Find-All $p $Types::Edit -Offscreen | Where-Object { $_.Current.Name -eq $name })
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

# 1b. The header sits in the same place in every list, whatever its subtitle says.
$tops = @{}
foreach ($view in 'Hoje', 'Entrada', 'Lixo') {
    if ($view -ne 'Hoje') { Select-Item (Find-Nav $app $view) }
    $title = Find-HeaderTitle $app $view
    if (-not $title) { Fail $app "No header title in '$view'." }
    $tops[$view] = $title.Current.BoundingRectangle.Y
    Write-Host "Header title of '$view' at y=$($tops[$view])"
}
Select-Item (Find-Nav $app 'Hoje')
foreach ($view in 'Entrada', 'Lixo') {
    if ([Math]::Abs($tops[$view] - $tops['Hoje']) -gt 1) { Fail $app "The header of '$view' is not level with Today's ($($tops[$view]) vs $($tops['Hoje']))." }
}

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
# As in step 2: if the runner dropped keys, use the composer's fields (the keyboard is step 2's job).
if (-not $row) {
    Write-Host '::warning::The keyboard didn''t create the second task here; using the composer''s fields.'
    Show-State $app 'second task by keyboard'
    if (-not (Find-Named $app $Types::Edit 'Título da tarefa')) { Invoke-Button $app 'Nova tarefa' }
    Set-Value (Find-Named $app $Types::Edit 'Título da tarefa') 'Apagar isto'
    Invoke-Button $app 'Criar tarefa'
    $row = Find-Row $app 'Apagar isto'
}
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

# 5. Make the list "Casa": it opens, and tasks made there go in it.
New-List $app 'Casa'
Save-Screenshot '09-list'
Show-State $app 'list Casa'
if (-not (Find-Named $app $Types::Button 'Ações da lista')) { Fail $app 'The new list did not open.' }
New-Task $app 'Lavar loica' '#casa'
New-Task $app 'Regar'
Save-Screenshot '10-list-tasks'
Show-State $app 'two tasks in Casa'
Test-Overlaps $app 'List with tasks and tags'

# 6. The tag bar: "casa · 1" leaves only the task with it; picking it again shows both. Tags show
# as pills without the '#'.
$chip = Find-Named $app $Types::Button 'casa, 1 tarefa'
if (-not $chip) {
    $names = (Find-All $app $Types::Button | Where-Object { $_.Current.Name -like 'casa*' } | ForEach-Object { $_.Current.Name }) -join "', '"
    Fail $app "No 'casa, 1 tarefa' in the tag bar (found '$names')."
}
if (-not (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq 'casa' })) { Fail $app 'The row does not show the tag casa.' }
if (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq '#casa' }) { Fail $app 'A tag still shows its #.' }
$chip.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep -Milliseconds 800
Save-Screenshot '11-tag-filter'
Show-State $app 'filtered by casa'
Test-Overlaps $app 'Tag bar with a filter on'
if (-not (Find-Row $app 'Lavar loica') -or (Find-Row $app 'Regar')) { Fail $app 'The casa filter did not leave only "Lavar loica".' }
(Find-Named $app $Types::Button 'casa, 1 tarefa').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep -Milliseconds 800
if (-not (Find-Row $app 'Regar')) { Fail $app 'Picking casa again did not show every task.' }

# 7. A task in a list also shows in its "Quando" list, naming the list.
Select-Item (Find-Nav $app 'A qualquer altura')
Save-Screenshot '12-anytime'
Show-State $app 'A qualquer altura'
$row = Find-Row $app 'Lavar loica'
if (-not $row) { Fail $app 'The list''s task is not in "A qualquer altura".' }
if ($row.Current.Name -notlike '*lista Casa*') { Fail $app "The row doesn't name its list: '$($row.Current.Name)'." }

# 8. Search, with an accent the task doesn't have.
$search = Find-SearchBox $app
if (-not $search) { Fail $app 'No search box.' }
Set-Value $search 'loiça'
Start-Sleep -Milliseconds 800
Save-Screenshot '13-search'
Show-State $app 'search for loiça'
Test-Overlaps $app 'Search results'
if (-not (Find-Named $app $Types::Text 'Pesquisa')) { Fail $app 'The search results did not show.' }
if (-not (Find-Row $app 'Lavar loica')) { Fail $app 'Searching "loiça" did not find "Lavar loica".' }
if (Find-Row $app 'Regar') { Fail $app 'The search found a task without the word.' }
Set-Value $search ''
Start-Sleep -Milliseconds 500

# 9. Delete the list: after confirming, its tasks are in the trash and the list is gone.
Select-Item (Find-Nav $app 'Casa')
Invoke-Button $app 'Ações da lista'
Invoke-MenuItem $app 'Eliminar lista'
Save-Screenshot '14-delete-list'
Show-State $app 'confirm delete'
Invoke-Button $app 'Eliminar'
Save-Screenshot '15-list-deleted'
Show-State $app 'list deleted'
if (Find-Nav $app 'Casa') { Fail $app 'The deleted list is still in the menu.' }
Select-Item (Find-Nav $app 'Lixo')
Show-State $app 'trash after deleting the list'
if (-not (Find-Row $app 'Lavar loica') -or -not (Find-Row $app 'Regar')) { Fail $app 'The list''s tasks are not in the trash.' }

# 10. One more list, to see it come back after a restart.
New-List $app 'Trabalho'
Assert-Running $app 'while working with lists'

# 10b. A task with two named checklists: both show open on the row, and an item ticks there.
Invoke-Button $app 'Nova tarefa'
Set-Value (Find-Named $app $Types::Edit 'Título da tarefa') 'Viagem'
Invoke-Button $app 'Adicionar checklist'
Invoke-Button $app 'Adicionar checklist'
$titles = Find-Fields $app 'Título da checklist'
$newItems = Find-Fields $app 'Novo item da checklist'
if ($titles.Count -ne 2 -or $newItems.Count -ne 2) { Fail $app "Expected two checklists in the composer, found $($titles.Count)." }
Set-Value $titles[0] 'Mala'
Set-Value $newItems[0] 'Escova'
Set-Value $titles[1] 'Documentos'
Set-Value $newItems[1] 'Passaporte'
Save-Screenshot '15b-checklists-composer'
# However much it holds, the composer keeps its buttons in view (the fields in between scroll),
# and its toolbar wraps instead of running past the edge of the card.
if (-not (Find-Named $app $Types::Button 'Criar tarefa')) { Fail $app 'With two checklists, "Criar tarefa" went out of view.' }
$edge = (Find-Named $app $Types::Edit 'Título da tarefa').Current.BoundingRectangle.Right
foreach ($name in 'Quando', 'Lista', 'Prazo', 'Repetir', 'Lembrete', 'Etiquetas', 'Subtarefas', 'Adicionar checklist') {
    $pill = Find-All $app $Types::Button -Offscreen | Where-Object { $_.Current.Name -eq $name } | Select-Object -Last 1
    if (-not $pill) { Fail $app "No '$name' in the composer's toolbar." }
    if ($pill.Current.BoundingRectangle.Right -gt $edge + 1) { Fail $app "'$name' runs past the composer's edge ($($pill.Current.BoundingRectangle.Right) > $edge)." }
}
Invoke-Button $app 'Criar tarefa'
Save-Screenshot '15c-checklists-row'
Show-State $app 'task with checklists'
Test-Overlaps $app 'Rows with open checklists'
foreach ($text in 'Mala', 'Documentos') {
    if (-not (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq $text })) { Fail $app "The row does not show the checklist '$text'." }
}
$passport = Find-All $app $Types::CheckBox -Offscreen | Where-Object { $_.Current.Name -eq 'Passaporte' } | Select-Object -First 1
if (-not $passport) { Fail $app 'The row does not show the checklist items.' }
$passport.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep -Milliseconds 800
if (-not (Find-Row $app 'Viagem')) { Fail $app 'Ticking an item on the row changed the list.' }

# 10c. Tags: the box suggests tags in use; a new tag shows as a chip with × on the task;
# "Etiquetas" in the menu renames and recolours a tag on every task.
Invoke-Button $app 'Nova tarefa'
Set-Value (Find-Named $app $Types::Edit 'Título da tarefa') 'Praia'
$tagBox = Open-ComposerTagBox $app
Set-Value $tagBox 'ca'
Start-Sleep -Milliseconds 800
Save-Screenshot '15d-tag-suggestions'
if (Find-All $app $Types::ListItem -Offscreen | Where-Object { $_.Current.Name -eq 'casa' }) { Write-Host 'The tag box suggests #casa.' }
else { Write-Host '::warning::No suggestion for "ca" showed (the text may not count as typing here).' }
Set-Value $tagBox 'ferias'
Close-ComposerTagBox $app
Invoke-Button $app 'Criar tarefa'
if (-not (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq 'ferias' })) { Fail $app 'The new tag does not show on the row.' }
Select-Item (Find-Row $app 'Praia')
Save-Screenshot '15e-tag-chips'
# The details pane has the composer's buttons, each showing what the task has.
foreach ($name in 'Quando', 'Lista', 'Prazo', 'Repetir', 'Lembrete', 'Etiquetas', 'Adicionar checklist') {
    if (-not (Find-All $app $Types::Button -Offscreen | Where-Object { $_.Current.Name -eq $name })) { Fail $app "The details pane has no '$name' button." }
}
Test-Overlaps $app 'Tag pills in the details pane'
Invoke-Button $app 'Tirar a etiqueta ferias'
if (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq 'ferias' }) { Fail $app 'The × did not take the tag off.' }
Invoke-Button $app 'Fechar'

Invoke-Element $app (Find-Nav $app 'Etiquetas')
Start-Sleep -Milliseconds 500
Save-Screenshot '15f-tags-dialog'
Show-State $app 'tags dialog'
$name = Find-Named $app $Types::Edit 'Nome de #casa'
if (-not $name) { Fail $app 'The tags dialog does not list #casa.' }
Set-Value $name 'lar'
Invoke-Button $app 'Guardar o nome de #casa'
Open-DropDown $app 'Cor de #lar'
Invoke-MenuItem $app 'Azul'
Save-Screenshot '15g-tag-renamed'
Invoke-Button $app 'Fechar'
Assert-Running $app 'while editing tags'

# 10d. Subtasks: add one from the pane; it sits indented under its parent, and completing the
# parent completes it.
Select-Item (Find-Row $app 'Viagem')
# The field can sit below the pane's fold; it works there just the same.
$newSubtask = Find-Fields $app 'Nova subtarefa' | Select-Object -First 1
if (-not $newSubtask) { Fail $app 'No "Nova subtarefa" in the pane.' }
Set-Value $newSubtask 'Bilhetes'
$newSubtask.SetFocus()
Send-Keys $app '{ENTER}'
Save-Screenshot '15h-subtask-pane'
Invoke-Button $app 'Fechar'
Save-Screenshot '15i-subtask-row'
Show-State $app 'subtask'
Test-Overlaps $app 'Subtask under its parent'
$child = Find-Row $app 'Bilhetes'
if (-not $child) { Fail $app 'The subtask is not in the list.' }
if ($child.Current.Name -notlike '*subtarefa de Viagem*') { Fail $app "The subtask's row doesn't name its parent: '$($child.Current.Name)'." }
$parentCheck = Find-Named $app $Types::Button 'Concluir Viagem'
$childCheck = Find-Named $app $Types::Button 'Concluir Bilhetes'
if ($childCheck.Current.BoundingRectangle.X -lt $parentCheck.Current.BoundingRectangle.X + 20) { Fail $app 'The subtask is not indented under its parent.' }
Invoke-Button $app 'Concluir Viagem'
if (-not (Find-Named $app $Types::Button 'Reabrir Bilhetes')) { Fail $app 'Completing the parent did not complete its subtask.' }

# 10e. Several tasks at once: with the menu folded there's room for the pane beside the list.
# Pick two tasks (as Ctrl+click does) and complete them together, then tag them together.
Invoke-Button $app 'Close Navigation'
New-Task $app 'Mapa'
(Find-Row $app 'Praia').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 500
(Find-Row $app 'Mapa').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).AddToSelection()
Start-Sleep -Milliseconds 800
Save-Screenshot '15j-two-selected'
Show-State $app 'two tasks selected'
Test-Overlaps $app 'Pane for two tasks'
if (-not (Find-Named $app $Types::Text '2 tarefas')) { Fail $app 'Picking two tasks did not open the pane for both.' }
Set-Value (Find-Named $app $Types::Edit 'Etiqueta para todas') 'grupo'
Invoke-Button $app 'Juntar a todas'
Invoke-Button $app 'Concluir as tarefas'
Save-Screenshot '15k-two-done'
if (-not (Find-Named $app $Types::Button 'Reabrir Praia') -or -not (Find-Named $app $Types::Button 'Reabrir Mapa')) { Fail $app 'Completing the selection did not complete both tasks.' }
Invoke-Button $app 'Fechar a seleção'
Invoke-Button $app 'Open Navigation'
Assert-Running $app 'while acting on several tasks'

# 10f. Dragging with the mouse: "Correr" above "Ler", then "Ler" onto "Algum dia" in the menu.
# A runner may not turn synthetic mouse moves into a drag; then this only warns (the rules
# behind dragging are covered by the core's tests).
New-Task $app 'Ler'
New-Task $app 'Correr'
$read = Find-Row $app 'Ler'
$run = Find-Row $app 'Correr'
Move-Mouse $app $run $read 0.1
Save-Screenshot '15l-dragged'
Show-State $app 'after dragging'
Assert-Running $app 'while dragging'
$read = Find-Row $app 'Ler'
$run = Find-Row $app 'Correr'
$script:dragged = $run -and $read -and $run.Current.BoundingRectangle.Y -lt $read.Current.BoundingRectangle.Y
if ($script:dragged) { Write-Host 'Dragging reordered the list.' } else { Write-Host '::warning::Dragging did not reorder the rows here.' }
if ($read) {
    Move-Mouse $app $read (Find-Nav $app 'Algum dia')
    Save-Screenshot '15m-dropped-on-menu'
    Assert-Running $app 'while dropping on the menu'
}

# 10f2. "Duplicar" in the pane makes the same task again, right next to it.
Select-Item (Find-Nav $app 'Hoje')
New-Task $app 'Copiar isto'
Select-Item (Find-Row $app 'Copiar isto')
Invoke-Button $app 'Duplicar'
Invoke-Button $app 'Fechar'
Save-Screenshot '15m2-duplicated'
$copies = @(Find-All $app $Types::ListItem | Where-Object { $_.Current.Name -like 'Copiar isto*' })
if ($copies.Count -ne 2) { Fail $app "Expected two 'Copiar isto' after duplicating, found $($copies.Count)." }

# 10g. A task that repeats every day: completing it puts the next one in "Próximos", for tomorrow;
# reopening it takes that one back.
Select-Item (Find-Nav $app 'Hoje')
Invoke-Button $app 'Nova tarefa'
Set-Value (Find-Named $app $Types::Edit 'Título da tarefa') 'Regar plantas'
Open-DropDown $app 'Repetir'
Invoke-MenuItem $app 'Todos os dias'
if (-not (Find-All $app $Types::Text -Offscreen | Where-Object { $_.Current.Name -eq 'Todos os dias' })) { Fail $app 'The composer does not say the task repeats.' }
Invoke-Button $app 'Criar tarefa'
$row = Find-Row $app 'Regar plantas'
if (-not $row) { Fail $app 'The repeating task is not in Today.' }
if ($row.Current.Name -notlike '*repete-se todos os dias*') { Fail $app "The row doesn't say it repeats: '$($row.Current.Name)'." }
Invoke-Button $app 'Concluir Regar plantas'
Save-Screenshot '15n-repeated'
Select-Item (Find-Nav $app 'Próximos')
Show-State $app 'Próximos after completing a daily task'
if (-not (Find-Row $app 'Regar plantas')) { Fail $app 'Completing a daily task did not put the next one in "Próximos".' }
Select-Item (Find-Nav $app 'Hoje')
Invoke-Button $app 'Reabrir Regar plantas'
Select-Item (Find-Nav $app 'Próximos')
if (Find-Row $app 'Regar plantas') { Fail $app 'Reopening the task did not take the next one back.' }
Assert-Running $app 'while repeating a task'

# 10g1. Areas and headings: the list "Trabalho" goes into a new area "Casa", gets a heading "Antes",
# and "Viagem" goes under it from the details pane.
Select-Item (Find-Nav $app 'Trabalho')
Invoke-Button $app 'Ações da lista'
Open-SubMenu $app 'Mover para área'
Invoke-MenuItem $app 'Nova área…'
$areaName = Find-Named $app $Types::Edit 'Nome da área'
if (-not $areaName) { Fail $app 'The "Nova área" dialog did not open.' }
Set-Value $areaName 'Casa'
Invoke-Button $app 'Criar'
if (-not (Find-Nav $app 'Trabalho')) { Fail $app 'The list left the menu when it moved to an area.' }
Select-Item (Find-Nav $app 'Trabalho')
Invoke-Button $app 'Ações da lista'
Invoke-MenuItem $app 'Novo cabeçalho'
$headingName = Find-Named $app $Types::Edit 'Título do cabeçalho'
if (-not $headingName) { Fail $app 'The "Novo cabeçalho" dialog did not open.' }
Set-Value $headingName 'Antes'
Invoke-Button $app 'Criar'
Save-Screenshot '15n3-heading'
Show-State $app 'list with a heading'
if (-not (Find-All $app $Types::ListItem | Where-Object { $_.Current.Name -eq 'Antes' })) { Fail $app 'The list does not show its heading "Antes".' }
Select-Item (Find-Row $app 'Viagem')
Open-DropDown $app 'Cabeçalho'
Invoke-MenuItem $app 'Antes'
Save-Screenshot '15n4-under-heading'
Invoke-Button $app 'Fechar'
Assert-Running $app 'while working with areas and headings'

# 10g2. The Logbook says how much got done: tasks were completed today, so the line says so.
Select-Item (Find-Nav $app 'Registo')
Save-Screenshot '15n1-logbook-stats'
$summary = Find-All $app $Types::Text | Where-Object { $_.Current.Name -like 'Hoje * · 7 dias *' } | Select-Object -First 1
if (-not $summary) { Fail $app 'The Logbook shows no summary of what got done.' }
Write-Host "Logbook summary: $($summary.Current.Name)"
if ($summary.Current.Name -like 'Hoje 0 *') { Fail $app "Tasks were completed today, but the Logbook says '$($summary.Current.Name)'." }

# 10h. "Aparência": compact rows are shown at once and kept in settings.json.
Invoke-Element $app (Find-Nav $app 'Aparência')
Start-Sleep -Milliseconds 500
$compact = Find-All $app $Types::RadioButton | Where-Object { $_.Current.Name -eq 'Compacta' } | Select-Object -First 1
if (-not $compact) { Fail $app 'The appearance dialog has no "Compacta".' }
$compact.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Save-Screenshot '15n2-appearance'
Invoke-Button $app 'Guardar'
Save-Screenshot '15o-compact'
Assert-Running $app 'while changing the appearance'

# 11. Close it and check what reached the data file.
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
$lists = @(($json | ConvertFrom-Json).Projects)
if ((($lists | ForEach-Object Name) -join ',') -ne 'Trabalho') {
    Write-Host "::error::Expected only the list 'Trabalho' in the file, found '$(($lists | ForEach-Object Name) -join ',')'."
    exit 1
}
$washing = $items | Where-Object Title -eq 'Lavar loica'
# (Its tag is checked below: #casa was renamed #lar on the way.)
if (-not $washing -or -not $washing.IsTrashed -or $washing.ProjectId) {
    Write-Host '::error::The deleted list''s task was not saved in the trash, without its list.'
    exit 1
}

$trip = $items | Where-Object Title -eq 'Viagem'
if (-not $trip -or (($trip.Checklists | ForEach-Object Title) -join ',') -ne 'Mala,Documentos' -or
    $trip.Checklists[0].Items[0].Text -ne 'Escova' -or $trip.Checklists[0].Items[0].IsDone -or
    $trip.Checklists[1].Items[0].Text -ne 'Passaporte' -or -not $trip.Checklists[1].Items[0].IsDone) {
    Write-Host '::error::The task''s checklists, or the item ticked on the row, were not saved.'
    exit 1
}

$tickets = $items | Where-Object Title -eq 'Bilhetes'
if (-not $tickets -or $tickets.ParentId -ne $trip.Id -or -not $tickets.IsDone -or -not $trip.IsDone) {
    Write-Host '::error::The subtask, or its completion with the parent, was not saved.'
    exit 1
}
$read = $items | Where-Object Title -eq 'Ler'
$run = $items | Where-Object Title -eq 'Correr'
if (-not $read -or -not $run) {
    Write-Host '::error::The tasks for the drag were not saved.'
    exit 1
}
if ($script:dragged -and $run.Order -ge $read.Order) { Write-Host '::warning::The dragged order was shown but not saved.' }
if ($read.When -eq 'Someday') { Write-Host 'Dropping on "Algum dia" moved the task there.' }
else { Write-Host "::warning::Dropping on the menu did not move the task here (When=$($read.When))." }
$map = $items | Where-Object Title -eq 'Mapa'
if (-not $map -or -not $map.IsDone -or $map.Tags -ne '#grupo') {
    Write-Host '::error::The tasks completed and tagged together were not saved as such.'
    exit 1
}
$beach = $items | Where-Object Title -eq 'Praia'
if (-not $beach -or $beach.Tags -ne '#grupo' -or -not $beach.IsDone) {
    Write-Host '::error::Praia should have lost #ferias (×) and gained #grupo with the selection.'
    exit 1
}
if (($items | Where-Object Title -eq 'Lavar loica').Tags -ne '#lar') {
    Write-Host '::error::Renaming #casa to #lar did not reach the tasks.'
    exit 1
}
$area = @(($json | ConvertFrom-Json).Areas) | Where-Object Name -eq 'Casa' | Select-Object -First 1
$workList = @(($json | ConvertFrom-Json).Projects) | Where-Object Name -eq 'Trabalho' | Select-Object -First 1
if (-not $area -or $workList.AreaId -ne $area.Id) {
    Write-Host '::error::The list "Trabalho" was not saved in the area "Casa".'
    exit 1
}
$heading = @(($json | ConvertFrom-Json).Headings) | Where-Object Title -eq 'Antes' | Select-Object -First 1
if (-not $heading -or $heading.ProjectId -ne $workList.Id -or ($items | Where-Object Title -eq 'Viagem').HeadingId -ne $heading.Id) {
    Write-Host '::error::The heading "Antes", or "Viagem" under it, was not saved.'
    exit 1
}
$settingsFile = Join-Path $dataDir 'settings.json'
if (-not (Test-Path $settingsFile) -or -not ((Get-Content $settingsFile -Raw) | ConvertFrom-Json).Compact) {
    Write-Host '::error::The compact density was not saved in settings.json.'
    exit 1
}
$water = @($items | Where-Object Title -eq 'Regar plantas')
if ($water.Count -ne 1 -or $water[0].IsDone -or $water[0].Repeat -ne 'Daily') {
    Write-Host "::error::Expected one open 'Regar plantas' repeating daily after reopening it, found $($water.Count)."
    exit 1
}
$tagColours = @(($json | ConvertFrom-Json).Tags)
if (-not ($tagColours | Where-Object { $_.Name -eq 'lar' -and $_.Color -eq 5 })) {
    Write-Host '::error::The colour picked for #lar was not saved.'
    exit 1
}

# 11b. While the app is closed: a reminder that came due two minutes ago for "Correr", and a
# deadline that passed yesterday for "Regar plantas".
$at = (Get-Date).AddMinutes(-2).ToString('yyyy-MM-ddTHH:mm:ss.fffzzz')
$withReminder = $json -replace '("Title":\s*"Correr")', ('$1,"Reminder":"' + $at + '"')
if ($withReminder -eq $json) { Write-Host '::error::Could not add a reminder to "Correr" in the data file.'; exit 1 }
$yesterday = (Get-Date).AddDays(-1).ToString('yyyy-MM-dd')
$withDeadline = $withReminder -replace '("Title":\s*"Regar plantas")', ('$1,"Deadline":"' + $yesterday + '"')
if ($withDeadline -eq $withReminder) { Write-Host '::error::Could not add a deadline to "Regar plantas" in the data file.'; exit 1 }
# ...and a colour and an icon picked for the list "Trabalho".
$withStyle = $withDeadline -replace '("Name":\s*"Trabalho")', '$1,"Color":3,"Icon":"\uE80F"'
if ($withStyle -eq $withDeadline) { Write-Host '::error::Could not add a colour to the list "Trabalho" in the data file.'; exit 1 }
Set-Content -Path $dataFile -Value $withStyle -Encoding utf8NoBOM -NoNewline

# 12. Start again: the completed task loads back, still in Today until the day ends, and so does the list.
$app = Start-App
Save-Screenshot '16-relaunch'
Show-State $app 'relaunched'
if (-not (Find-Row $app 'Comprar pao')) { Fail $app 'The saved task did not load back.' }
if (-not (Find-Nav $app 'Trabalho')) { Fail $app 'The saved list did not load back.' }

# 12a0. Today opens with the late task first, under "Em atraso"; "Reagendar para hoje" clears it.
Show-State $app 'Today with a late task'
Save-Screenshot '16a-overdue'
if (-not (Find-All $app $Types::Text | Where-Object { $_.Current.Name -eq 'Em atraso' })) { Fail $app 'Today has no "Em atraso" section for a task whose deadline passed.' }
Invoke-Button $app 'Reagendar para hoje'
if (Find-All $app $Types::Text | Where-Object { $_.Current.Name -eq 'Em atraso' }) { Fail $app '"Reagendar para hoje" did not clear the "Em atraso" section.' }
if (-not (Find-Row $app 'Regar plantas')) { Fail $app 'The rescheduled task left Today.' }

# 12a. The reminder is given on opening: the bar above the list says so, and "Abrir" opens the task.
Start-Sleep -Seconds 2
Save-Screenshot '16b-reminder'
Show-State $app 'reminder'
if (-not (Find-Named $app $Types::Button 'Abrir')) { Fail $app 'The reminder that came due did not show.' }
Invoke-Button $app 'Abrir'
$title = Find-Named $app $Types::Edit 'Título'
if (-not $title -or (Get-Value $title) -ne 'Correr') { Fail $app '"Abrir" did not open the task of the reminder.' }
Invoke-Button $app 'Fechar'

# 12b. A second copy doesn't open a window of its own: it brings the first to the front and quits.
$second = Start-Process -FilePath $Exe -PassThru
if (-not $second.WaitForExit(15000)) {
    $second.Kill()
    Fail $app 'A second copy of the app stayed open.'
}
Assert-Running $app 'when a second copy was started'
Write-Host 'A second copy closed and left the first one running.'
Stop-App $app
$run = ((Get-Content $dataFile -Raw) | ConvertFrom-Json).Items | Where-Object Title -eq 'Correr'
$water = ((Get-Content $dataFile -Raw) | ConvertFrom-Json).Items | Where-Object Title -eq 'Regar plantas'
if ($water.Deadline -ne (Get-Date -Format 'yyyy-MM-dd')) {
    Write-Host "::error::Rescheduling should have moved the deadline of 'Regar plantas' to today, found '$($water.Deadline)'."
    exit 1
}
$work = ((Get-Content $dataFile -Raw) | ConvertFrom-Json).Projects | Where-Object Name -eq 'Trabalho'
if ($work.Color -ne 3 -or $work.Icon -ne [string][char]0xE80F) {
    Write-Host "::error::The colour and icon of the list were not kept (Color=$($work.Color), Icon=$($work.Icon))."
    exit 1
}
if (-not $run.RemindedAt) {
    Write-Host '::error::The reminder given was not saved as given.'
    exit 1
}

# 13. The assistant, against a fake Gemini on this machine (the app takes its address from
# TETA_ASSISTANT_URL). First without a key: the pane asks for it. Then with a key typed into
# settings.json, which the app takes up, encrypts and asks the person to agree to; a sentence
# becomes an offer, "Aceitar" makes the task, and "Desfazer" takes it back.
$port = 18765
$assistantRequest = Join-Path $Out 'assistant-request.json'
Remove-Item $assistantRequest -ErrorAction SilentlyContinue
$fake = Start-Job -ArgumentList $port, $assistantRequest -ScriptBlock {
    param($port, $file)
    $listener = [System.Net.HttpListener]::new()
    $listener.Prefixes.Add("http://127.0.0.1:$port/")
    $listener.Start()
    while ($true) {
        $context = $listener.GetContext()
        $body = [System.IO.StreamReader]::new($context.Request.InputStream, [System.Text.Encoding]::UTF8).ReadToEnd()
        @{ Path = $context.Request.Url.AbsolutePath; Key = $context.Request.Headers['x-goog-api-key']; Body = $body } |
            ConvertTo-Json | Set-Content -Path $file -Encoding utf8NoBOM
        $answer = @{
            reply = 'Vou criar uma tarefa.'
            tasks = @(@{ title = 'Ligar a avo'; when = 'Tomorrow'; tags = @('familia'); subtasks = @('Ver o que ela precisa') })
            actions = @()
        } | ConvertTo-Json -Depth 6 -Compress
        $payload = @{ candidates = @(@{ content = @{ role = 'model'; parts = @(@{ text = $answer }) } }) } | ConvertTo-Json -Depth 8 -Compress
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
        $context.Response.ContentType = 'application/json'
        $context.Response.ContentLength64 = $bytes.Length
        $context.Response.OutputStream.Write($bytes, 0, $bytes.Length)
        $context.Response.Close()
    }
}
Start-Sleep -Seconds 2
$env:TETA_ASSISTANT_URL = "http://127.0.0.1:$port"

# 13a. No key yet: "Assistente" opens a pane that asks for it.
$app = Start-App
Invoke-Element $app (Find-Nav $app 'Assistente')
Start-Sleep -Seconds 1
Save-Screenshot '17a-assistant-key'
Show-State $app 'assistant asks for the key'
if (-not (Find-Named $app $Types::Edit 'Chave da API do Gemini') -or -not (Find-Named $app $Types::Button 'Guardar a chave')) {
    Fail $app 'The assistant pane did not ask for the API key.'
}
Stop-App $app

# 13b. A key typed into the file: the pane asks for the person's agreement, then takes questions.
$settingsFile = Join-Path $dataDir 'settings.json'
$settings = Get-Content $settingsFile -Raw | ConvertFrom-Json
$settings | Add-Member -NotePropertyName AssistantKey -NotePropertyValue 'test-key-0123456789' -Force
Set-Content -Path $settingsFile -Value ($settings | ConvertTo-Json) -Encoding utf8NoBOM -NoNewline

$app = Start-App
Invoke-Element $app (Find-Nav $app 'Assistente')
Start-Sleep -Seconds 1
Save-Screenshot '17b-assistant-consent'
if (-not (Find-Named $app $Types::Button 'Aceito')) { Fail $app 'The assistant did not ask for the person''s agreement before the first question.' }
Invoke-Button $app 'Aceito'

function Ask-Assistant([System.Diagnostics.Process] $p, [string] $text) {
    $box = Find-Named $p $Types::Edit 'Mensagem para o assistente'
    if (-not $box) { Fail $p 'The assistant has no box for a message.' }
    Set-Value $box $text
    Invoke-Button $p 'Enviar'
    for ($i = 0; $i -lt 30 -and -not (Find-Named $p $Types::Button 'Aceitar'); $i++) { Start-Sleep -Milliseconds 500 }
    if (-not (Find-Named $p $Types::Button 'Aceitar')) {
        Show-State $p 'no offer from the assistant'
        Fail $p 'The assistant''s offer ("Aceitar") did not show.'
    }
}

Ask-Assistant $app 'amanha ligar a avo'
Save-Screenshot '17c-assistant-offer'
Show-State $app 'assistant offer'
if (-not (Find-All $app $Types::Text | Where-Object { $_.Current.Name -like '*Ligar a avo*' })) { Fail $app 'The offer does not say what task it would create.' }
Invoke-Button $app 'Aceitar'
if (-not (Find-All $app $Types::Text | Where-Object { $_.Current.Name -eq 'Tarefa criada.' })) { Fail $app 'Accepting the offer did not say the task was created.' }
Save-Screenshot '17d-assistant-accepted'

# Undo takes the task back (into the trash); a second question makes it again.
$undo = Find-Named $app $Types::Button 'Desfazer'
if ($undo) { Invoke-Button $app 'Desfazer'; $script:undone = $true } else { Write-Host '::warning::No "Desfazer" button on the notice after accepting.' }
Ask-Assistant $app 'amanha ligar a avo outra vez'
Invoke-Button $app 'Aceitar'
Stop-App $app
Remove-Item Env:\TETA_ASSISTANT_URL
Stop-Job $fake
Remove-Job $fake -Force

if (-not (Test-Path $assistantRequest)) { Write-Host '::error::The assistant never reached the fake Gemini.'; exit 1 }
$request = Get-Content $assistantRequest -Raw | ConvertFrom-Json
if ($request.Key -ne 'test-key-0123456789' -or $request.Path -ne '/models/gemini-2.5-flash-lite:generateContent') {
    Write-Host "::error::The request to Gemini was wrong (key '$($request.Key)', path '$($request.Path)')."
    exit 1
}
if ($request.Body -notlike '*Regar plantas*' -or $request.Body -notlike '*ligar a avo*') {
    Write-Host '::error::The request to Gemini lacked the message or the summary of the tasks.'
    exit 1
}
$saved = Get-Content $settingsFile -Raw
if ($saved -like '*test-key-0123456789*' -or -not (($saved | ConvertFrom-Json).AssistantKeyProtected) -or -not (($saved | ConvertFrom-Json).AssistantConsent)) {
    Write-Host '::error::The key was not stored encrypted, or the agreement was not kept, in settings.json.'
    exit 1
}
$made = @(((Get-Content $dataFile -Raw) | ConvertFrom-Json).Items | Where-Object Title -eq 'Ligar a avo')
$open = @($made | Where-Object { -not $_.IsTrashed })
if ($open.Count -lt 1 -or -not $open[0].ScheduledDate -or $open[0].Tags -notlike '*familia*') {
    Write-Host "::error::The assistant's task was not saved as offered (found $($made.Count), open $($open.Count))."
    exit 1
}
if ($script:undone -and ($made | Where-Object IsTrashed).Count -lt 1) {
    Write-Host '::error::Undoing the assistant''s task did not put it in the trash.'
    exit 1
}
$children = @(((Get-Content $dataFile -Raw) | ConvertFrom-Json).Items | Where-Object { $_.Title -eq 'Ver o que ela precisa' -and $_.ParentId -eq $open[0].Id })
if ($children.Count -ne 1) { Write-Host '::error::The offered subtask was not saved under the new task.'; exit 1 }

if ($script:overlaps -gt 0) {
    Write-Host "::error::$($script:overlaps) overlapping element(s)."
    exit 1
}
Write-Host 'Smoke run passed.'
