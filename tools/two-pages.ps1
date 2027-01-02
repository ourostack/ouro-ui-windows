# Two pages as a person sees and uses them: pictures with room for one, side by side, and above and below a fold, in light, dark and at the largest
# text size; then the gallery's window made narrow and wide again, by key. First Ouro Shop replays core's rooms and changes on real controls
# (TwoPagesCheck.cs).
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class OuroPagesWindow {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
}
'@
$result = [ordered]@{}

$rooms = "$Out.rooms.json"
$cases = Join-Path (Split-Path $PSScriptRoot) "vendor\core\screens-page.cases.json"
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$app = Start-Process -FilePath $Command -ArgumentList "--two-pages-check `"$rooms`" --cases `"$cases`" --theme light" -PassThru
if (-not $app.WaitForExit(60000)) { $app.Kill() }
$said = @()
if (Test-Path $rooms) {
  # Windows PowerShell 5.1 hands a parsed array on whole.
  $said = Get-Content -Raw -Encoding utf8 $rooms | ConvertFrom-Json
  foreach ($r in $said) { $result[$r.what] = [bool]$r.ok; if (-not $r.ok) { Write-Host "$($r.what): $($r.saw)" } }
} else { Get-Content "$env:LOCALAPPDATA\OuroShop\crash.txt" -ErrorAction SilentlyContinue }
# 26 rooms and their count, six changes, and four of its own.
$result.replayedEverything = $said.Count -ge 37

function Get-Hwnd { [IntPtr](Get-OuroWindow $ProcessName).Current.NativeWindowHandle }
function Set-Size([int]$Width, [int]$Height) { [void][OuroPagesWindow]::MoveWindow((Get-Hwnd), 0, 0, $Width, $Height, $true); Start-Sleep -Milliseconds 700 }
function Start-Pages([string]$Extra, [int]$Width, [int]$Height) {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page screen-two-pages $Extra" | Out-Null
  [void](Wait-OuroElement $ProcessName "screen.add")
  Set-Size $Width $Height
  [void][OuroPagesWindow]::SetForegroundWindow((Get-Hwnd))
  Start-Sleep -Milliseconds 500
}
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Box([string]$Id) { (Find $Id).Current.BoundingRectangle }
function Focused { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId }
function Press([string]$Key) { [System.Windows.Forms.SendKeys]::SendWait($Key); Start-Sleep -Milliseconds 300 }
# Which pages are there, in the order a screen reader meets them.
function Reads {
  $pane = New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::Pane)
  @((Find "screen.both").FindAll([System.Windows.Automation.TreeScope]::Children, $pane) | ForEach-Object { $_.Current.Name }) -join ", "
}
$both = "Shopping list, Lemon orzo with peas"

function Save-Pictures([string]$Name, [string]$Theme) {
  foreach ($room in @(@("one", "", 420, 720), @("side", "", 1000, 740), @("book", "--fold upright", 1000, 740), @("fold", "--fold across", 700, 740))) {
    Start-Pages "--theme $Theme $($room[1])" $room[2] $room[3]
    & "$PSScriptRoot\screenshot.ps1" -Out (Join-Path $Shots "two-pages-$($room[0])-$Name.png") -ProcessName $ProcessName
    $reads = Reads
    $right = if ($room[0] -eq "one") { $reads -eq "Shopping list" } else {
      $list = Box "screen.list"; $recipe = Box "screen.recipe"
      $placed = switch ($room[0]) { "side" { [Math]::Abs($list.Right - $recipe.Left) -le 1 } "book" { $recipe.Left - $list.Right -ge 47 } "fold" { $recipe.Top - $list.Bottom -ge 47 } }
      $reads -eq $both -and $placed
    }
    $result["$($room[0]) $Name"] = [bool]$right
    if (-not $right) { Write-Host "$($room[0]) ${Name}: reads $reads" }
  }
}
Save-Pictures "light" "light"
Save-Pictures "dark" "dark"
try {
  & "$PSScriptRoot\a11y.ps1" -TextScale 225 | Out-Null
  Save-Pictures "text225" "light"
} finally { & "$PSScriptRoot\a11y.ps1" -TextScale 100 | Out-Null }

# The main page, then the other one, and a window made narrow and wide again.
Start-Pages "--theme light" 1000 740
(Find "screen.list.refresh").SetFocus()
$order = @(foreach ($i in 1..2) { Press "{TAB}"; Focused })
$result.tabOrderSaid = $order -join ", "
$result.tabOrder = $result.tabOrderSaid -eq "screen.add, screen.cook"
# F5 on a page that can't be refreshed refreshes the main one, once.
Press "{F5}"
$result.keysSaid = (Find "screen.status").Current.Name
$result.keysReachTheMainPage = $result.keysSaid -eq "list refreshed." -and (Focused) -eq "screen.cook"
Set-Size 420 740
$result.narrowSaid = "$(Reads); focus on $(Focused)"
$result.narrow = $result.narrowSaid -eq "Shopping list; focus on screen.list.title" -and -not (Find "screen.cook")
Set-Size 1000 740
$result.wideSaid = "$(Reads); focus on $(Focused)"
$result.wide = $result.wideSaid -eq "$both; focus on screen.cook"
Press " "
$result.pressed = (Find "screen.status").Current.Name -eq "list refreshed. cook pressed."

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) { Write-Host "::error::Two pages: $($wrong -join '; ')"; exit 1 }
Write-Host "behaviour screen/two-pages: pass"
