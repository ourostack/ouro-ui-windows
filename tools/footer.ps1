# A page's footer, as a person uses it: by touch, wheel and key, in a tall window where the footer stays and a short one where it scrolls with the page,
# and on a first-run page with no bar, also with text at 225%. First Ouro Shop replays core's footer cases on real controls (FooterCheck.cs).
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
. "$PSScriptRoot\touch.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class OuroFooterHands {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
'@
[OuroTouch]::Init()
$result = [ordered]@{}

$rooms = "$Out.rooms.json"
$cases = Join-Path (Split-Path $PSScriptRoot) "vendor\core\screens-page.cases.json"
$app = Start-Process -FilePath $Command -ArgumentList "--footer-check `"$rooms`" --cases `"$cases`" --theme light" -PassThru
if (-not $app.WaitForExit(60000)) { $app.Kill() }
$said = @()
if (Test-Path $rooms) {
  # Windows PowerShell 5.1 hands a parsed array on whole.
  $said = Get-Content -Raw -Encoding utf8 $rooms | ConvertFrom-Json
  foreach ($r in $said) { $result[$r.what] = [bool]$r.ok; if (-not $r.ok) { Write-Host "$($r.what): $($r.saw)" } }
} else { Get-Content "$env:LOCALAPPDATA\OuroShop\crash.txt" -ErrorAction SilentlyContinue }
$result.replayedEveryRoom = $said.Count -gt 16

function Get-Hwnd { [IntPtr](Get-OuroWindow $ProcessName).Current.NativeWindowHandle }
function Set-Size([int]$Width, [int]$Height) { [void][OuroFooterHands]::MoveWindow((Get-Hwnd), 0, 0, $Width, $Height, $true); Start-Sleep -Milliseconds 700 }
function Start-Page([string]$Page, [int]$Width, [int]$Height) {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page $Page --theme light" | Out-Null
  [void](Wait-OuroElement $ProcessName "screen.go")
  Set-Size $Width $Height
  [void][OuroTouch]::SetForegroundWindow((Get-Hwnd))
  Start-Sleep -Milliseconds 800
}
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Box([string]$Id) { (Find $Id).Current.BoundingRectangle }
function Shown([string]$Id) { $e = Find $Id; [bool]($e -and -not $e.Current.IsOffscreen -and $e.Current.BoundingRectangle.Height -gt 10) }
function Said { (Find "screen.status").Current.Name }
function Count([string]$Words) { ([regex]::Matches((Said), [regex]::Escape($Words))).Count }
function Scrolled { (Find "screen.reminders.viewport").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).Current.VerticalScrollPercent }
function Focused { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId }
function Press([string]$Key) { [System.Windows.Forms.SendKeys]::SendWait($Key); Start-Sleep -Milliseconds 400 }
function Shot([string]$Name) { & "$PSScriptRoot\screenshot.ps1" -Out (Join-Path $Shots "$Name.png") -ProcessName $ProcessName | Out-Null }
function Wheel([int]$Notches) {
  $b = Box "screen.reminders.viewport"
  [void][OuroDpi]::SetCursorPos([int]($b.X + $b.Width / 2), [int]($b.Y + 100))
  foreach ($i in 1..[Math]::Abs($Notches)) { [OuroFooterHands]::mouse_event(0x800, 0, 0, 120 * [Math]::Sign($Notches), [UIntPtr]::Zero); Start-Sleep -Milliseconds 50 }
  Start-Sleep -Milliseconds 700
}
function Drag([int]$By) {
  $b = Box "screen.reminders.viewport"
  $from = if ($By -lt 0) { $b.Bottom - 30 } else { $b.Y + 40 }
  [OuroTouch]::Play([string[]]@("0 down $([int]($b.X + 60)) $([int]$from)", "0 move 0 $By", "0 up")); Start-Sleep -Milliseconds 1200
}

# Tall: the footer stays, and the rest scrolls above it.
Start-Page "screen-footer" 420 720
Shot "footer-tall"
# The page's 16 at the leading edge is empty under the bar. Read from the picture, because UI Automation gives where things were laid out, not where they were drawn.
$whole = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
$view = Box "screen.reminders.viewport"
$edge = [OuroDpi]::GetDpiForSystem() / 96
$picture = [System.Drawing.Bitmap]::new((Join-Path $Shots "footer-tall.png"))
try {
  $seen = foreach ($x in 3, 8, 13) { for ($y = 3; $y -lt $view.Height - 3; $y += 2) { $picture.GetPixel([int]($view.X - $whole.X + $x * $edge), [int]($view.Y - $whole.Y + $y)).ToArgb() } }
  $result.tallInset = @($seen | Sort-Object -Unique).Count -eq 1
} finally { $picture.Dispose() }
$at = (Box "screen.go").Y
$result.tallStays = (Shown "screen.go") -and (Shown "screen.later")
# The bar, then what the page holds, then the footer, though the tree gives the footer first.
(Find "screen.reminders.refresh").SetFocus()
$order = @(foreach ($i in 1..3) { Press "{TAB}"; Focused })
$result.tabOrderSaid = $order -join ", "
$result.tabOrder = $result.tabOrderSaid -eq "screen.more, screen.go, screen.not-now"
Wheel -3
$result.tallWheelScrolls = (Scrolled) -gt 0
$result.tallFooterStill = (Box "screen.go").Y -eq $at
Wheel -30
$result.tallLastIsClear = (Shown "screen.row-20") -and (Box "screen.row-20").Bottom -le $at - 8
Shot "footer-tall-end"
# A press that is down when the footer starts to scroll still counts, once.
(Find "screen.go").SetFocus()
Start-Sleep -Milliseconds 200
[OuroFooterHands]::keybd_event(0x20, 0x39, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 150
Set-Size 420 300
[OuroFooterHands]::keybd_event(0x20, 0x39, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 700
$result.pressSaid = "$(Said) Focus on $(Focused)."
$result.pressKept = (Count "go pressed") -eq 1 -and (Focused) -eq "screen.go" -and (Shown "screen.go")

# Short: the footer comes after the rest.
Start-Page "screen-footer" 420 300
Shot "footer-short"
$result.shortFooterIsAfter = -not (Shown "screen.go")
Wheel -3
$wheel = Scrolled
$result.shortWheelScrolls = $wheel -gt 0
# A finger going down in the middle of the page scrolls it back up, and doesn't refresh.
Drag 90
$result.shortPullSaid = "$wheel to $(Scrolled)"
$result.shortPullScrolls = (Scrolled) -lt $wheel -and (Count "refreshed") -eq 0
$from = Scrolled
Drag -120
$result.shortFingerScrolls = (Scrolled) -gt $from
Wheel -40
$result.shortReachesFooter = (Shown "screen.go") -and (Box "screen.go").Y -ge (Box "screen.row-20").Bottom + 8
Shot "footer-short-end"
Wheel 50
# At the top, the same finger refreshes.
Drag 400
$result.shortPullAtTopSaid = "$(Scrolled), $(Said)"
$result.shortPullRefreshes = (Count "reminders refreshed") -eq 1
(Find "screen.reminders.refresh").SetFocus()
Press "{TAB}"; Press "{TAB}"
Start-Sleep -Milliseconds 500
$result.shortTabShowsIt = (Focused) -eq "screen.go" -and (Shown "screen.go")

# No bar: a step of a first run, and the same at the largest text size.
Start-Page "screen-first-run" 420 720
Shot "footer-first-run"
$pane = Find "screen.reminders"
$result.bareNamed = $pane.Current.Name -eq "Reminders" -and -not (Find "screen.reminders.title")
$result.bareFooterAtBottom = (Shown "screen.go") -and $pane.Current.BoundingRectangle.Bottom - (Box "screen.later").Bottom -lt 20 * [OuroDpi]::GetDpiForSystem() / 96
try {
  & "$PSScriptRoot\a11y.ps1" -TextScale 225 | Out-Null
  Start-Page "screen-first-run" 420 720
  Shot "footer-first-run-225"
  (Find "screen.go").SetFocus()
  Start-Sleep -Milliseconds 700
  $result.largestTextReachesIt = Shown "screen.go"
} finally { & "$PSScriptRoot\a11y.ps1" -TextScale 100 | Out-Null }

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) { Write-Host "::error::A page's footer: $($wrong -join '; ')"; exit 1 }
Write-Host "behaviour screen/footer: pass"
