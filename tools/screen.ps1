# Presses the app's own screen on the gallery's screen page (OuroScreen drawing Screen.Buttons and Screen.Page) by touch, key and UI Automation.
# Checks that each press reaches the app once, with how it arrived; stale Send and Delete presses are refused; focus stays with a pressed button;
# the Page title, refresh button, live announcement, pull, keys, busy refusal and scroll anchor work; and an agent's card holding Screen.Button is refused.
# The page's app takes a second to answer each press. Then one page fades in over another (--page screen-fades): a press that began on the old one does
# nothing, UI Automation finds only the new one, and with -Film the frames of a fade are saved there.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [string]$Screenshot, [string]$Film)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class OuroScreenTouch {
  [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] struct PointerInfo {
    public uint Type, Id, FrameId, Flags;
    public IntPtr Source, Target;
    public Point Pixel, Himetric, PixelRaw, HimetricRaw;
    public uint Time, HistoryCount;
    public int InputData;
    public uint KeyStates;
    public ulong PerformanceCount;
    public uint ButtonChangeType;
  }
  [StructLayout(LayoutKind.Sequential)] struct TouchInfo {
    public PointerInfo Pointer;
    public uint TouchFlags, TouchMask;
    public Rect Contact, ContactRaw;
    public uint Orientation, Pressure;
  }
  [DllImport("user32.dll", SetLastError=true)] static extern bool InitializeTouchInjection(uint count, uint feedback);
  [DllImport("user32.dll", SetLastError=true)] static extern bool InjectTouchInput(uint count, TouchInfo[] contacts);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  static bool ready;
  static void Send(int x, int y, uint flags) {
    var p = new TouchInfo { Pointer = new PointerInfo { Type = 2, Id = 0, Flags = flags, Pixel = new Point { X = x, Y = y } } };
    if (!InjectTouchInput(1, new[] { p })) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  public static void Tap(int x, int y) {
    if (!ready) { if (!InitializeTouchInjection(1, 3)) throw new Win32Exception(Marshal.GetLastWin32Error()); ready = true; }
    Send(x, y, 0x10006);
    Thread.Sleep(60);
    Send(x, y, 0x40000);
  }
  // A finger that stays where it is for a while. Windows lifts one that isn't heard of.
  public static void Hold(int x, int y, int ms) {
    if (!ready) { if (!InitializeTouchInjection(1, 3)) throw new Win32Exception(Marshal.GetLastWin32Error()); ready = true; }
    Send(x, y, 0x10006);
    for (var t = 0; t < ms; t += 40) { Thread.Sleep(40); Send(x, y, 0x20006); }
    Send(x, y, 0x40000);
  }
  public static void Swipe(int x, int y, int toY) {
    if (!ready) { if (!InitializeTouchInjection(1, 3)) throw new Win32Exception(Marshal.GetLastWin32Error()); ready = true; }
    Send(x, y, 0x10006);
    Thread.Sleep(60);
    for (var i = 1; i <= 20; i++) {
      Send(x, y + (toY - y) * i / 20, 0x20006);
      Thread.Sleep(10);
    }
    Send(x, toY, 0x40000);
  }
}
'@

function Start-Screen([string]$Page = "screen", [string]$Ready = "screen.send") {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page $Page --theme light" | Out-Null
  [void](Wait-OuroElement $ProcessName $Ready)
  $window = Get-Process -Name $ProcessName | Select-Object -First 1
  [void][OuroScreenTouch]::SetForegroundWindow($window.MainWindowHandle)
  Start-Sleep -Seconds 2
}
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Report {
  $r = @{}
  foreach ($kv in ((Find "gallery.screen").Current.ItemStatus -replace '^.*ouro:screen;', '').Split(';')) { $k, $v = $kv.Split('=', 2); $r[$k] = $v }
  return $r
}
function Said { (Find "screen.status").Current.Name }
function Times([string]$Pattern) { ([regex]::Matches((Said), [regex]::Escape($Pattern))).Count }
# Where a button's middle is, read before tapping, so two taps in a row need no UI Automation between them.
function Spot([string]$Id) { $b = (Find $Id).Current.BoundingRectangle; return @([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2)) }
function Tap($Spot) { [OuroScreenTouch]::Tap($Spot[0], $Spot[1]) }
# Long enough for the app's answer, a second, and for any event that waited behind it.
function Settle { Start-Sleep -Milliseconds 3000 }

$result = [ordered]@{}

# Touch: a tap counts once, by pointer. A second tap lands while the app is still answering the first, on Send as it was, and is refused when
# its turn comes, because by then the app has disabled Send.
Start-Screen
if ($Screenshot) { & "$PSScriptRoot\screenshot.ps1" -Out $Screenshot -ProcessName $ProcessName | Out-Null }
$send = Spot "screen.send"
Tap $send
Start-Sleep -Milliseconds 120
Tap $send
Settle
$r = Report
$result.touch = Said
$result.touchCounts = (Times "send pressed, by pointer.") -eq 1
$result.secondTapRefused = $r.refused -eq "1" -and $r.refusal -like '*"send" is disabled.*'
$result.sendDisabledNow = -not (Find "screen.send").Current.IsEnabled

# The keyboard: Enter on Select all counts, by keyboard, and the button keeps focus when the app's new tree arrives.
Start-Screen
(Find "screen.all").SetFocus()
Start-Sleep -Milliseconds 300
[System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
Settle
$result.keyboard = Said
$result.keyboardCounts = (Times "all pressed, by keyboard.") -eq 1
$result.becameFive = (Find "screen.delete").Current.Name -eq "Delete 5 photos"
$result.focusKept = $script:Uia::FocusedElement.Current.AutomationId -eq "screen.all"

# A screen reader or an agent invokes Send: the same event as a finger's, by assistive technology.
(Find "screen.send").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Settle
$result.screenReader = Said
$result.screenReaderCounts = (Times "send pressed, by assistive technology.") -eq 1

# "Delete 3 photos" becomes 5 while the person taps it: their tap is refused. A tap on the 5 counts.
Start-Screen
$all = Spot "screen.all"
$delete = Spot "screen.delete"
Tap $all
Start-Sleep -Milliseconds 120
Tap $delete
Settle
$r = Report
$result.delete = Said
$result.deleteOnThreeRefused = (Times "delete pressed") -eq 0 -and $r.refusal -like '*"delete" changed after the person acted.*'
$result.deleteSaysFive = (Find "screen.delete").Current.Name -eq "Delete 5 photos"
Tap (Spot "screen.delete")
Settle
$result.deleteOnFiveCounts = (Times "delete pressed, by pointer.") -eq 1

# An agent's card can't hold a Screen.Button, though this app draws one on its own screen.
$result.agentCardRefused = (Find "screen.agent-refused").Current.Name -like "*Screen.Button is a screen part*"

# The app's own Page is a pane named by its level-1 title, and its refresh icon is a named, 44 epx button before the body.
Start-Screen
$page = Find "screen.photos"
$refresh = Find "screen.photos.refresh"
$pageRect = $page.Current.BoundingRectangle
$refreshRect = $refresh.Current.BoundingRectangle
$pageEndInset = 52 * [OuroDpi]::GetDpiForSystem() / 96
$result.pagePane = $page.Current.ControlType -eq [System.Windows.Automation.ControlType]::Pane -and $page.Current.Name -eq "Holiday photos"
$result.pageRefreshButton = $refresh.Current.Name -eq "Find new photos" -and $refresh.Current.IsKeyboardFocusable -and $refreshRect.Height -ge 44
$result.pageRefreshAtEnd = $refreshRect.Right -ge $pageRect.Right - $pageEndInset
$title = Find "screen.photos.title"
$heading = [int]$title.GetCurrentPropertyValue($script:HeadingLevel)
if ($heading -ge 80050) { $heading -= 80050 }
$result.pageHeading = $title.Current.Name -eq "Holiday photos" -and $heading -eq 1

# Ctrl+R and F5 each raise the same refresh once; a second key while the first is in flight does nothing. The polite
# live region changes once while the content remains usable.
$refresh.SetFocus()
[System.Windows.Forms.SendKeys]::SendWait("^r")
Start-Sleep -Milliseconds 150
$result.refreshAnnounced = (Find "screen.photos.refresh-status").Current.Name -eq "Finding new photos"
[System.Windows.Forms.SendKeys]::SendWait("^r")
Settle
$result.refreshCtrlR = (Times "photos pressed, by keyboard.") -eq 1
[System.Windows.Forms.SendKeys]::SendWait("{F5}")
Settle
$result.refreshF5 = (Times "photos pressed, by keyboard.") -eq 2

# The pull uses the same refresh event, as does a button's UI Automation Invoke.
Start-Screen
$view = (Find "screen.photos.viewport").Current.BoundingRectangle
[OuroScreenTouch]::Swipe([int]($view.X + $view.Width / 2), [int]($view.Y + 80), [int]($view.Y + 480))
Settle
$result.refreshPull = (Times "photos pressed, by pointer.") -eq 1
# A page whose content all fits still pulls, from a row and from the empty space under the last one.
$result.pullsWhenAllFits = @(foreach ($from in 110, 240) {
  Start-Screen "screen-plain" "screen.row-3"
  $view = (Find "screen.photos").Current.BoundingRectangle
  [OuroScreenTouch]::Swipe([int]($view.X + 60), [int]($view.Y + $from), [int]($view.Y + $from + 400))
  Settle
  "from $($from): $(Times "photos pressed, by pointer.")"
}) -join ", "
$result.refreshPullWhenAllFits = $result.pullsWhenAllFits -eq "from 110: 1, from 240: 1"
Start-Screen
(Find "screen.photos.refresh").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Settle
$result.refreshInvoke = (Times "photos pressed, by assistive technology.") -eq 1

# Photos added to the list above what a person is reading, out of sight, leave it where it was.
Start-Screen
$scroll = Find "screen.photos.viewport"
$scrollPattern = $scroll.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$scrollPattern.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 55)
Start-Sleep -Milliseconds 250
$row = Find "screen.row-20"
# Where each part is, and how tall: says which one moved the row when the check fails.
function Places {
  (@("count", "send", "status", "agent-refused", "refresh-count", "new-1", "row-1", "row-20") | ForEach-Object {
    $part = Find "screen.$_"
    if ($part) { $at = $part.Current.BoundingRectangle; "$_ $($at.Y)+$($at.Height)" }
  }) -join ", "
}
$places = @(Places)
$before = $row.Current.BoundingRectangle
(Find "screen.photos.refresh").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 300
$places += Places
Settle
$after = $row.Current.BoundingRectangle
$places += Places
$newest = Find "screen.new-1"
$result.anchorMoved = "$($before.Y) to $($after.Y)"
$result.anchorPlaces = $places
$result.refreshAnchor = -not $before.IsEmpty -and -not $after.IsEmpty -and [Math]::Abs($after.Y - $before.Y) -le 2
$result.refreshAddsAbove = $newest.Current.Name -eq "New photo added just now" -and $newest.Current.IsOffscreen

# One page fades in over another: focus is on its title, once, and the old page has gone.
function Start-Fades { Start-Screen "screen-fades" "screen.go" }
Start-Fades
$old = 0; $during = 0
# A slow machine can miss one whole fade, so this goes back and looks again until it has seen one.
for ($try = 0; $try -lt 5 -and $during -eq 0; $try++) {
  if ($try -gt 0) { Tap (Spot "screen.back"); Start-Sleep -Milliseconds 1500 }
  Tap (Spot "screen.go")
  $clock = [Diagnostics.Stopwatch]::StartNew()
  while ($clock.ElapsedMilliseconds -lt 1500) {
    if ((Find "screen.ask")) {
      $found = Find "screen.join"
      # The screen says it still draws both, so the old one was there to be found.
      if ((Report).pages -eq "join,ask") { $during++; if ($found) { $old++ } }
    }
  }
}
$result.fadeReads = "$during times during a fade, the old page found in $old, after $try tries"
$result.fadeHidesTheOldPage = $during -gt 0 -and $old -eq 0
$result.fadeFocusesTheTitle = $script:Uia::FocusedElement.Current.AutomationId -eq "screen.ask.title"
$title = Find "screen.ask.title"
$heading = [int]$title.GetCurrentPropertyValue($script:HeadingLevel)
if ($heading -ge 80050) { $heading -= 80050 }
$result.fadeTitleIsAHeading = $title.Current.Name -eq "One last question" -and $heading -eq 1 -and $title.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text
$result.fadePressCounts = (Find "screen.said").Current.Name -eq "Pressed: join go"
[System.Windows.Forms.SendKeys]::SendWait("{TAB}")
Start-Sleep -Milliseconds 300
$result.fadeTabGoesOn = $script:Uia::FocusedElement.Current.AutomationId -eq "screen.go"

# The app changes the page while a finger is down on a button; the new page has one with the same id in the same place. Lifting it does nothing.
Start-Fades
$go = Spot "screen.go"
Tap (Spot "screen.later")
Start-Sleep -Milliseconds 500
[OuroScreenTouch]::Hold($go[0], $go[1], 1600)
Settle
$r = Report
$result.fadeHeld = "$((Find "screen.said").Current.Name), on $($r.current)"
$result.fadeHeldPressDoesNothing = $r.current -eq "ask" -and (Find "screen.said").Current.Name -eq "Pressed: join later"

# The same, but the first page is back before the finger lifts: the press ended when the page did.
Start-Fades
$go = Spot "screen.go"
Tap (Spot "screen.peek")
Start-Sleep -Milliseconds 500
[OuroScreenTouch]::Hold($go[0], $go[1], 2000)
Settle
$r = Report
$result.fadeHeldBack = "$((Find "screen.said").Current.Name), on $($r.current)"
$result.fadeHeldPressStaysOver = $r.current -eq "join" -and (Find "screen.said").Current.Name -eq "Pressed: join peek"

if ($Film) {
  Add-Type -AssemblyName System.Drawing
  New-Item -ItemType Directory -Force -Path $Film | Out-Null
  Start-Fades
  $page = (Find "screen.join").Current.BoundingRectangle
  $size = New-Object System.Drawing.Size ([int]$page.Width), ([int][Math]::Min($page.Height, 420))
  $go = Spot "screen.go"
  $frames = New-Object System.Collections.Generic.List[System.Drawing.Bitmap]
  $clock = [Diagnostics.Stopwatch]::StartNew()
  $tapped = $false
  while ($clock.ElapsedMilliseconds -lt 1600) {
    if (-not $tapped -and $clock.ElapsedMilliseconds -gt 400) { Tap $go; $tapped = $true }
    $shot = New-Object System.Drawing.Bitmap $size.Width, $size.Height
    $g = [System.Drawing.Graphics]::FromImage($shot)
    $g.CopyFromScreen([int]$page.X, [int]$page.Y, 0, 0, $size)
    $g.Dispose()
    $frames.Add($shot)
    Start-Sleep -Milliseconds 8
  }
  $result.filmFps = [Math]::Round($frames.Count / $clock.Elapsed.TotalSeconds, 1)
  for ($i = 0; $i -lt $frames.Count; $i++) { $frames[$i].Save((Join-Path $Film ("frame{0:d3}.png" -f $i)), [System.Drawing.Imaging.ImageFormat]::Png); $frames[$i].Dispose() }
}

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour screen/press: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour screen/press: pass"
