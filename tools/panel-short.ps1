# Opens a ConfirmDialog, a Dialog and a Sheet in a window too short for them with text at 225%, and checks that a person can read the title first and reach the last button,
# with the keyboard and with a finger. Set the text size with a11y.ps1 before this.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
. "$PSScriptRoot\touch.ps1"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class OuroShortWindow { [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint); }'
[OuroTouch]::Init()

function Find-Named($Panel, [string]$Name, $Type) {
  $is = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($script:Uia::NameProperty, $Name)), (New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, $Type)))
  $Panel.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $is)
}
# How much of it shows: UI Automation leaves out what a scroller or the window cuts off.
function Get-Shown($Element) {
  if (-not $Element -or $Element.Current.IsOffscreen) { return 0 }
  $w = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
  $r = $Element.Current.BoundingRectangle
  [Math]::Round([Math]::Max(0, [Math]::Min($r.Bottom, $w.Bottom) - [Math]::Max($r.Top, $w.Top)))
}
function Save-Shot([string]$Name) {
  $r = (Get-OuroWindow $ProcessName).Current.BoundingRectangle
  $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size)
  $bmp.Save((Join-Path $Shots "$Name.png"), [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
}
function Send-Key([string]$Key) { [System.Windows.Forms.SendKeys]::SendWait($Key); Start-Sleep -Milliseconds 900 }

$cases = @(
  @{ id = "confirm-dialog.consequential-action"; title = "Share list?"; last = "Share"; height = 400 },
  @{ id = "dialog.edit-recipe"; title = "Edit recipe"; last = "Save"; height = 400 },
  @{ id = "sheet.save-to-cookbook"; title = "Save to cookbook"; last = "Save"; height = 260 }
)
$result = [ordered]@{}
function Open-Panel([string]$Id, [int]$Height) {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 800
  Start-Process -FilePath $Command -ArgumentList "--page cases --theme light" | Out-Null
  $open = Wait-OuroElement $ProcessName "open.$Id"
  Start-Sleep -Milliseconds 1500
  $window = [IntPtr](Get-OuroWindow $ProcessName).Current.NativeWindowHandle
  [void][OuroShortWindow]::MoveWindow($window, 0, 0, 320, $Height, $true)
  Start-Sleep -Milliseconds 800
  [void][OuroTouch]::SetForegroundWindow($window)
  Invoke-OuroButton $open
  Wait-OuroElement $ProcessName "case.$Id"
  Start-Sleep -Milliseconds 1500
}
foreach ($case in $cases) {
  $panel = Open-Panel $case.id $case.height
  $kind = $case.id.Split(".")[0]
  $title = Find-Named $panel $case.title ([System.Windows.Automation.ControlType]::Text)
  $last = Find-Named $panel $case.last ([System.Windows.Automation.ControlType]::Button)
  $focused = [System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name
  $said = [ordered]@{ focused = $focused; opened = "title $(Get-Shown $title), $($case.last) $(Get-Shown $last)" }
  Save-Shot "$kind-short-opened"
  # A line of the title at this size is over 40 high, and a button at least 44.
  $opensAtTitle = (Get-Shown $title) -ge 40
  # Otherwise it all fits, and the rest would pass whatever the panel does.
  $startsTooTall = (Get-Shown $last) -lt 44
  Send-Key "{END}"
  $said.end = "title $(Get-Shown $title), $($case.last) $(Get-Shown $last)"
  Save-Shot "$kind-short-end"
  $endShowsLast = (Get-Shown $last) -ge 44
  Send-Key "{HOME}"
  $said.home = "title $(Get-Shown $title), $($case.last) $(Get-Shown $last)"
  $homeShowsTitle = (Get-Shown $title) -ge 40
  $r = $title.Current.BoundingRectangle
  foreach ($i in 1..3) { [OuroTouch]::Play([string[]]@("0 down $([int]($r.X + 40)) $($case.height - 60)", "0 move 0 $(130 - $case.height)", "0 up")); Start-Sleep -Milliseconds 1200 }
  $said.touch = "title $(Get-Shown $title), $($case.last) $(Get-Shown $last)"
  $scrolls = $homeShowsTitle -and (Get-Shown $last) -ge 44
  Send-Key "{HOME}"
  # The drags can leave focus on the last button, and only moving to it scrolls. So Tab leaves it first and comes round.
  $tabs = 0
  do { Send-Key "{TAB}"; $tabs++ } until ($tabs -eq 8 -or [System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name -eq $case.last)
  $said.tab = "$tabs presses, focus on $([System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name), $($case.last) $(Get-Shown $last)"
  $result[$kind] = [ordered]@{
    said = $said; startsTooTall = $startsTooTall; opensAtTitle = $opensAtTitle; endShowsLast = $endShowsLast; homeShowsTitle = $homeShowsTitle; aFingerScrollsToTheLast = $scrolls
    tabShowsTheLast = [System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name -eq $case.last -and (Get-Shown $last) -ge 44
  }
}
# Content that grows once the whole panel scrolls takes its new height, so its end isn't left behind in the room it had.
$panel = Open-Panel "dialog.grows" 300
$save = Find-Named $panel "Save" ([System.Windows.Automation.ControlType]::Button)
$tooTall = (Get-Shown $save) -lt 44
Invoke-OuroButton (Find-Named $panel "Show steps" ([System.Windows.Automation.ControlType]::Button))
Start-Sleep -Milliseconds 900
Send-Key "{END}"
Save-Shot "dialog-short-grown"
$step = Find-Named $panel "Step 8" ([System.Windows.Automation.ControlType]::Text)
$result["dialog that grows"] = [ordered]@{
  said = "Step 8 $(Get-Shown $step), Save $(Get-Shown $save)"; startsTooTall = $tooTall; endShowsTheLastStep = (Get-Shown $step) -ge 30; endShowsLast = (Get-Shown $save) -ge 44
}
$result | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @(foreach ($kind in $result.Keys) { foreach ($k in $result[$kind].Keys) { if ($result[$kind][$k] -is [bool] -and -not $result[$kind][$k]) { "$kind $k" } } })
if ($wrong) { Write-Host "panels in a short window: FAIL: $($wrong -join ', ')"; exit 1 }
Write-Host "panels in a short window: pass"
