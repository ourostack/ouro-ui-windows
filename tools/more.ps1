# A page that gets more at its end and brings something into view, as a person uses it: by touch, wheel and key, on the gallery's page of orders.
# First Ouro Shop goes through both on real controls (MoreCheck.cs).
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
. "$PSScriptRoot\touch.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class OuroMoreHands {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);
}
'@
[OuroTouch]::Init()
$result = [ordered]@{}

$checks = "$Out.checks.json"
$app = Start-Process -FilePath $Command -ArgumentList "--more-check `"$checks`" --theme light" -PassThru
if (-not $app.WaitForExit(120000)) { $app.Kill() }
$said = @()
if (Test-Path $checks) {
  # Windows PowerShell 5.1 hands a parsed array on whole.
  $said = Get-Content -Raw -Encoding utf8 $checks | ConvertFrom-Json
  foreach ($r in $said) { $result[$r.what] = [bool]$r.ok; if (-not $r.ok) { Write-Host "$($r.what): $($r.saw)" } }
} else { Get-Content "$env:LOCALAPPDATA\OuroShop\crash.txt" -ErrorAction SilentlyContinue }
$result.ranEveryCheck = $said.Count -gt 20

function Get-Hwnd { [IntPtr](Get-OuroWindow $ProcessName).Current.NativeWindowHandle }
function Start-Page([string]$More, [string]$Theme = "light") {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page screen-more --more $More --theme $Theme" | Out-Null
  [void](Wait-OuroElement $ProcessName "screen.status")
  [void][OuroMoreHands]::MoveWindow((Get-Hwnd), 0, 0, 420, 720, $true)
  [void][OuroTouch]::SetForegroundWindow((Get-Hwnd))
  Start-Sleep -Milliseconds 1000
}
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Box([string]$Id) { (Find $Id).Current.BoundingRectangle }
function Shown([string]$Id) { $e = Find $Id; [bool]($e -and -not $e.Current.IsOffscreen -and $e.Current.BoundingRectangle.Height -gt 10) }
# A row of the app's own that isn't a control, so UI Automation has only its words.
function Late {
  $named = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, "Order 17: limes, late")
  (Get-OuroWindow $ProcessName).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $named)
}
function LateShown { $e = Late; [bool]($e -and -not $e.Current.IsOffscreen) }
function Said { (Find "screen.status").Current.Name }
function Asked { [int][regex]::Match((Said), 'Asked for more: (\d+)').Groups[1].Value }
function Told { ([regex]::Matches((Said), 'order-\d+')).Count }
function Scrolled { (Find "screen.orders.viewport").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).Current.VerticalScrollPercent }
function Focused { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId }
function Invoke([string]$Id) { (Find $Id).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Shot([string]$Name) { & "$PSScriptRoot\screenshot.ps1" -Out (Join-Path $Shots "$Name.png") -ProcessName $ProcessName | Out-Null }
# The mark's own colour, at the left edge of what it is on, half way down. Read from the picture, because nothing else says that it was drawn.
function MarkIn([string]$Name, $Box, [double]$Left) {
  $colour = [regex]::Match((Find "screen.orders").Current.ItemStatus, 'mark=#..([0-9A-F]{6})').Groups[1].Value
  $whole = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
  $picture = [System.Drawing.Bitmap]::new((Join-Path $Shots "$Name.png"))
  try { $seen = $picture.GetPixel([int][Math]::Floor($Box.X - $whole.X + $Left + 1), [int]($Box.Y - $whole.Y + $Box.Height / 2)) } finally { $picture.Dispose() }
  $want = [System.Drawing.ColorTranslator]::FromHtml("#$colour")
  $off = [Math]::Abs($seen.R - $want.R) + [Math]::Abs($seen.G - $want.G) + [Math]::Abs($seen.B - $want.B)
  if ($off -gt 24) { Write-Host "$($Name): $seen at the edge, where the mark is $want" }
  $off -le 24
}
function WaitFor([scriptblock]$Done, [int]$Ms = 5000) {
  $clock = [Diagnostics.Stopwatch]::StartNew()
  while ($clock.ElapsedMilliseconds -lt $Ms) { if (& $Done) { return $true }; Start-Sleep -Milliseconds 30 }
  return $false
}
function Notch([int]$Notches) { foreach ($i in 1..[Math]::Abs($Notches)) { [OuroMoreHands]::mouse_event(0x800, 0, 0, 120 * [Math]::Sign($Notches), [UIntPtr]::Zero); Start-Sleep -Milliseconds 20 } }
function Point {
  $b = Box "screen.orders.viewport"
  [void][OuroDpi]::SetCursorPos([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2))
}
function Wheel([int]$Notches) { Point; Notch $Notches; Start-Sleep -Milliseconds 800 }
function Flick {
  $b = Box "screen.orders.viewport"
  [OuroTouch]::Play([string[]]@("0 down $([int]($b.X + 60)) $([int]($b.Bottom - 40))", "0 move 0 $(-[int]($b.Height - 100))", "0 up"))
  Start-Sleep -Milliseconds 300
}
function Tap([string]$Id) {
  $b = Box $Id
  [OuroTouch]::Play([string[]]@("0 down $([int]($b.X + $b.Width / 2)) $([int]($b.Y + $b.Height / 2))", "0 up"))
}

# The button, by a finger.
Start-Page "press"
Wheel -60
$result.waitsForItsButton = (Asked) -eq 0 -and (Shown "screen.orders.more")
Shot "more-button"
Tap "screen.orders.more"
[void](WaitFor { (Asked) -eq 1 })
Start-Sleep -Milliseconds 400
Shot "more-loading"
Tap "screen.orders.more"
$result.secondTapDoesNothing = (Asked) -eq 1
$result.moreComes = WaitFor { Find "screen.order-50" }
$result.lastRowStays = Shown "screen.order-30"

# By itself, while a finger scrolls to the end.
Start-Page "near"
$result.nearWaitsAtTheTop = (Asked) -eq 0
foreach ($i in 1..12) { if ((Asked) -gt 0) { break }; Flick }
$result.nearAsks = WaitFor { (Asked) -eq 1 }
[void](WaitFor { Find "screen.order-50" })
foreach ($i in 1..25) { if (Shown "screen.order-50") { break }; Flick }
Start-Sleep -Milliseconds 2500
Flick; Flick
Start-Sleep -Milliseconds 800
$result.nearSaid = Said
# Once for each last row: 30 and 50. The second answer had nothing.
$result.nearAsksOnceForEachEnd = (Asked) -eq 2

# Something far down the page, which the picture catches while it is marked.
foreach ($theme in "light", "dark") {
  Start-Page "press" $theme
  Invoke "screen.find-far"
  $result["$theme comes"] = (WaitFor { (Told) -eq 1 }) -and (Shown "screen.order-28")
  Shot "show-row-$theme"
  $result["$theme mark is drawn"] = MarkIn "show-row-$theme" (Box "screen.order-28") 0
  $result["$theme takes the focus"] = (Focused) -eq "screen.order-28"
  Invoke "screen.find-late"
  [void](WaitFor { (Told) -eq 2 })
  $result["$theme comes back"] = LateShown
  Shot "show-own-colour-$theme"
  # Its words start 16 in.
  $result["$theme mark is drawn on a colour"] = MarkIn "show-own-colour-$theme" (Late).Current.BoundingRectangle -16
}

# The person scrolls while the page is on its way: it goes where they take it.
Start-Page "press"
Invoke "screen.find-far"
[void](WaitFor { (Told) -eq 1 })
Start-Sleep -Milliseconds 300
$there = Scrolled
foreach ($hand in "wheel", "finger") {
  $tries = @()
  foreach ($try in 1..6) {
    Wheel 60
    $before = Told
    Point
    $b = Box "screen.orders.viewport"
    Invoke "screen.find-far"
    $moving = WaitFor { (Scrolled) -gt 0 } 1000
    $at = Scrolled
    if ($hand -eq "wheel") { Notch 2 }
    else { [OuroTouch]::Play([string[]]@("0 down $([int]($b.X + 60)) $([int]($b.Y + 200))", "0 move 0 60", "0 up")) }
    Start-Sleep -Milliseconds 700
    $left = Scrolled
    Start-Sleep -Milliseconds 1500
    $tries += [pscustomobject]@{ caught = $at; left = $left; stays = (Scrolled); told = (Told) - $before }
    if ($moving -and $at -lt $there - 5) { break }
  }
  $last = $tries[-1]
  $result["$hand said"] = "$there is the row; " + (($tries | ForEach-Object { "caught at $($_.caught), left at $($_.left), then $($_.stays), told $($_.told)" }) -join "; ")
  $result["$hand stops it on its way"] = $last.caught -lt $there - 5 -and $last.left -lt $there - 1
  $result["$hand is never pulled back"] = [Math]::Abs($last.left - $last.stays) -lt 0.5 -and $last.told -eq 1
}

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) { Write-Host "::error::A page's more and show: $($wrong -join '; ')"; exit 1 }
Write-Host "behaviour screen/more: pass"
