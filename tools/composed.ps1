# Drives Ouro Shop's composed page as a person would, through UI Automation: types into the card's fields, ticks its box
# and picks an option, then presses a button that runs, one that confirms (Cancel first, then the confirm) and one that
# hands off. Then the agent updates the card while the person has typed, sends an update the card can't take, and sends
# the good one again. After each step it records the status line, the data model the page shows, the audit's length (one line per
# call the runtime saw) and, for the confirm, the dialog. tools/composed.mts judges the record.
# With -Short it only opens the confirm in a window 400 pixels tall, records whether its buttons are inside the window, and
# goes back from Cancel with Shift+Tab to scroll what it sends with the End key.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [string]$Screenshot, [switch]$Short)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class OuroPressInput {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
}
"@
$audit = Join-Path $env:LOCALAPPDATA "OuroShop\audit.jsonl"
$steps = New-Object System.Collections.ArrayList
$dialog = $null

function Get-AuditLines { if (Test-Path $audit) { @(Get-Content $audit).Count } else { 0 } }
function Get-AuditOrigin { if (Test-Path $audit) { (Get-Content $audit -Tail 1 | ConvertFrom-Json).origin } else { $null } }
function Get-Composed([string]$Id) {
  $w = Get-OuroWindow $ProcessName
  $e = if ($w) { Find-ByAutomationId $w $Id } else { $null }
  if (-not $e) { throw "No '$Id' on Ouro Shop's composed page. $(Get-OuroWhy $ProcessName)" }
  return $e
}
function Wait-Element([string]$Id, [int]$TimeoutMs = 15000) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
    $w = Get-OuroWindow $ProcessName
    if ($w) { $e = Find-ByAutomationId $w $Id; if ($e) { return $e } }
    Start-Sleep -Milliseconds 100
  }
  throw "No '$Id' after $TimeoutMs ms. $(Get-OuroWhy $ProcessName)"
}
function Get-Status { (Get-Composed "status").Current.Name }
function Wait-Status([string]$Before, [int]$TimeoutMs = 15000) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt $TimeoutMs) { $s = Get-Status; if ($s -ne $Before) { return $s }; Start-Sleep -Milliseconds 100 }
  return (Get-Status)
}
function Add-Step([string]$Name, [hashtable]$Extra = @{}) {
  $step = [ordered]@{ step = $Name; status = (Get-Status); data = (Get-Composed "composed.data").Current.Name; auditLines = (Get-AuditLines); origin = (Get-AuditOrigin) }
  foreach ($k in $Extra.Keys) { $step[$k] = $Extra[$k] }
  [void]$steps.Add($step)
  Write-Host "composed: $Name -> $($step.status)"
}
function Set-Field([string]$Id, [string]$Text) { (Get-Composed $Id).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Text) }
function Press([string]$Id) { Invoke-OuroButton (Get-Composed $Id) }
function Press-Key([string]$Id) {
  [void][OuroPressInput]::SetForegroundWindow((Get-OuroWindow $ProcessName).Current.NativeWindowHandle)
  $target = Get-Composed $Id
  $target.SetFocus()
  $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
  Write-Host "composed: before Enter on $Id, focused id '$($focused.Current.AutomationId)', name '$($focused.Current.Name)', target focused $($target.Current.HasKeyboardFocus), offscreen $($target.Current.IsOffscreen)"
  if (-not $target.Current.HasKeyboardFocus) { throw "Cannot press ${Id}: keyboard focus is on '$($focused.Current.AutomationId)'." }
  [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
}
# Where to click a button: its rectangle once the page is scrolled to show all of it. One scrolled away has no rectangle.
function Show-Element([string]$Id) {
  $target = Get-Composed $Id
  $inside = {
    $r = $target.Current.BoundingRectangle; $w = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
    -not $target.Current.IsOffscreen -and $r.Height -gt 0 -and $r.Top -ge $w.Top + 32 -and $r.Bottom -le $w.Bottom - 8
  }
  if (& $inside) { return $target.Current.BoundingRectangle }
  $walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
  $scroll = $null
  for ($up = $walker.GetParent($target); $up -and -not $scroll; $up = $walker.GetParent($up)) {
    $pattern = $null
    if ($up.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref]$pattern) -and $pattern.Current.VerticallyScrollable) { $scroll = $pattern }
  }
  if (-not $scroll) { throw "Cannot click ${Id}: it is off screen and nothing around it scrolls." }
  foreach ($percent in 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100) {
    $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $percent)
    Start-Sleep -Milliseconds 500
    if (& $inside) { return $target.Current.BoundingRectangle }
  }
  throw "Cannot click ${Id}: scrolling the page never showed all of it."
}
function Press-Pointer([string]$Id) {
  [void][OuroPressInput]::SetForegroundWindow((Get-OuroWindow $ProcessName).Current.NativeWindowHandle)
  $r = Show-Element $Id
  [void][OuroDpi]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
  [OuroPressInput]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 60
  [OuroPressInput]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}
function Wait-Audit([int]$Before) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt 15000) { if ((Get-AuditLines) -gt $Before) { Start-Sleep -Milliseconds 300; return }; Start-Sleep -Milliseconds 100 }
  throw "The press didn't reach the audit."
}
function Get-Name([string]$Id) { $w = Get-OuroWindow $ProcessName; $e = if ($w) { Find-ByAutomationId $w $Id } else { $null }; if ($e) { $e.Current.Name } else { $null } }
function Get-Value([string]$Id) { $w = Get-OuroWindow $ProcessName; $e = if ($w) { Find-ByAutomationId $w $Id } else { $null }; if ($e) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } else { $null } }
function Get-Card { @{ title = (Get-Name "composed.title"); low = (Get-Name "composed.low"); item = (Get-Value "composed.item"); quantity = (Get-Value "composed.quantity"); problem = (Get-Name "composed.problem") } }
function Send-Update([string]$Id) {
  $before = Get-Status
  Press $Id
  [void](Wait-Status $before)
  Start-Sleep -Milliseconds 800
}
function Read-Dialog {
  $primary = Wait-Element "composed.confirm"
  Start-Sleep -Milliseconds 600
  $w = Get-OuroWindow $ProcessName
  $rows = @(0..9 | ForEach-Object { Find-ByAutomationId $w "confirm.row.$_" } | Where-Object { $_ } | ForEach-Object { $_.Current.Name })
  $texts = @($w.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name })
  $close = Find-ByAutomationId $w "composed.cancel"
  $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
  return [ordered]@{ primary = $primary.Current.Name; close = if ($close) { $close.Current.Name } else { $null }; focused = $focused.Current.Name; rows = $rows; texts = $texts }
}

function Save-Shot {
  if (-not $Screenshot) { return }
  $r = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
  $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size)
  $bmp.Save($Screenshot, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
}

if ($Short) {
  function Read-Box($Element) { $r = $Element.Current.BoundingRectangle; [ordered]@{ top = $r.Top; bottom = $r.Bottom; offscreen = $Element.Current.IsOffscreen } }
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 800
  Start-Process -FilePath $Command -ArgumentList "--page composed" | Out-Null
  [void](Wait-OuroElement $ProcessName "composed.add_item")
  Start-Sleep -Milliseconds 1500
  Set-Field "composed.share_with" "pat@example.com"
  [void][OuroPressInput]::MoveWindow((Get-OuroWindow $ProcessName).Current.NativeWindowHandle, 0, 0, 700, 400, $true)
  Start-Sleep -Milliseconds 800
  Press "composed.share"
  $dialog = Read-Dialog
  Save-Shot
  $words = Get-Composed "composed.words"
  $scroll = $words.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
  $record = [ordered]@{
    window = Read-Box (Get-OuroWindow $ProcessName); cancel = Read-Box (Get-Composed "composed.cancel"); confirm = Read-Box (Get-Composed "composed.confirm")
    words = Read-Box $words; focused = $dialog.focused; scrollable = $scroll.Current.VerticallyScrollable; from = $scroll.Current.VerticalScrollPercent
  }
  [void][OuroPressInput]::SetForegroundWindow((Get-OuroWindow $ProcessName).Current.NativeWindowHandle)
  [System.Windows.Forms.SendKeys]::SendWait("+{TAB}")
  Start-Sleep -Milliseconds 300
  $record.back = [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId
  [System.Windows.Forms.SendKeys]::SendWait("{END}")
  Start-Sleep -Milliseconds 800
  $record.to = $scroll.Current.VerticalScrollPercent
  $record | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $Out
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Write-Host "composed: $Out"
  return
}

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
Start-Process -FilePath $Command -ArgumentList "--page list" | Out-Null
[void](Wait-OuroElement $ProcessName "action.add_shopping_list_item")
Start-Sleep -Milliseconds 1500
$direct = New-Object System.Collections.ArrayList
foreach ($way in @("pointer", "keyboard", "assistive-technology")) {
  Set-Field "input.name" "oat milk"
  $beforeAudit = Get-AuditLines
  switch ($way) {
    "pointer" { Press-Pointer "action.add_shopping_list_item" }
    "keyboard" { Press-Key "action.add_shopping_list_item" }
    default { Press "action.add_shopping_list_item" }
  }
  Wait-Audit $beforeAudit
  [void]$direct.Add((Get-Content $audit -Tail 1 | ConvertFrom-Json))
}
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
Start-Process -FilePath $Command -ArgumentList "--page composed" | Out-Null
[void](Wait-OuroElement $ProcessName "composed.add_item")
Start-Sleep -Milliseconds 1500
$auditAtStart = Get-AuditLines
Add-Step "start"

# The person answers: a field, a number, a box and an option. Nothing runs; the data model changes.
Set-Field "composed.item" "eggs"
Set-Field "composed.quantity" "3"
(Get-Composed "composed.organic").GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
$store = Get-Composed "composed.store"
$store.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep -Milliseconds 800
$w = Get-OuroWindow $ProcessName
$option = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)), (New-Object System.Windows.Automation.PropertyCondition($script:Uia::NameProperty, "Market Hall")))))
if (-not $option) { throw "The Store list didn't open with Market Hall in it" }
$option.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 500
$expand = $store.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) { $expand.Collapse() }
Start-Sleep -Milliseconds 500
Add-Step "answered"

# A write action runs at once, with what the person typed.
$before = Get-Status
Press "composed.add_item"
[void](Wait-Status $before)
Add-Step "run"
$beforeAudit = Get-AuditLines
Press-Key "composed.add_item"
Wait-Audit $beforeAudit
Add-Step "run-keyboard"
$beforeAudit = Get-AuditLines
Press-Pointer "composed.add_item"
Wait-Audit $beforeAudit
Add-Step "run-pointer"

# A consequential action shows what it will send and runs only on the person's yes: Cancel sends nothing.
Set-Field "composed.share_with" "pat@example.com"
Start-Sleep -Milliseconds 300
$before = Get-Status
Press "composed.share"
$dialog = Read-Dialog
Save-Shot
Press-Key "composed.cancel"
$sw = [Diagnostics.Stopwatch]::StartNew()
while ($sw.ElapsedMilliseconds -lt 15000 -and (Find-ByAutomationId (Get-OuroWindow $ProcessName) "composed.confirm")) { Start-Sleep -Milliseconds 100 }
if (Find-ByAutomationId (Get-OuroWindow $ProcessName) "composed.confirm") { throw "Cancel did not close the confirmation." }
Write-Host "composed: Cancel closed the confirmation in $($sw.ElapsedMilliseconds) ms"
Add-Step "cancelled"
Press-Key "composed.share"
[void](Read-Dialog)
Press-Pointer "composed.confirm"
[void](Wait-Status $before)
Add-Step "confirmed"

# A person-only action hands the person to the app's own screen, and never presses.
$before = Get-Status
Press "composed.order"
[void](Wait-Status $before)
Start-Sleep -Milliseconds 500
Add-Step "handoff"

# The agent updates the card after the person typed: a new heading and alert, and its own quantity. The person's item
# stays; their quantity gives way to the agent's.
Set-Field "composed.item" "bread"
Set-Field "composed.quantity" "5"
Start-Sleep -Milliseconds 300
Send-Update "agent.update"
Add-Step "updated" (Get-Card)
# An update for a node the card doesn't have: refused whole, with the short alert, and the card kept as the person left it.
Send-Update "agent.missing"
Add-Step "refused" (Get-Card)
# The good update again: it applies to the last card, with the person's answers.
Send-Update "agent.update"
Add-Step "corrected" (Get-Card)

[ordered]@{ auditAtStart = $auditAtStart; direct = @($direct); dialog = $dialog; steps = @($steps) } | ConvertTo-Json -Depth 6 | Set-Content -Encoding utf8 $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host "composed: $Out"
