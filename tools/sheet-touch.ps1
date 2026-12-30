# Injects touch drags into the Sheets on the overlays and sheet pages and checks each result through UI Automation.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class OuroTouch {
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
  const uint Down = 0x10006, Move = 0x20006, Up = 0x40000;
  static TouchInfo Finger(uint id, int x, int y, uint flags) {
    return new TouchInfo { Pointer = new PointerInfo { Type = 2, Id = id, Flags = flags, Pixel = new Point { X = x, Y = y } } };
  }
  static void Send(params TouchInfo[] fingers) {
    if (!InjectTouchInput((uint)fingers.Length, fingers)) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  static void Send(int x, int y, uint flags) { Send(Finger(0, x, y, flags)); }
  public static void Init() {
    if (!InitializeTouchInjection(2, 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  // The second finger lands before the first lifts, as when two thumbs type.
  public static void TwoTaps(int x, int y, int x2, int y2) {
    Send(x, y, Down);
    Thread.Sleep(50);
    Send(Finger(0, x, y, Move), Finger(1, x2, y2, Down));
    Thread.Sleep(50);
    Send(Finger(0, x, y, Up), Finger(1, x2, y2, Move));
    Thread.Sleep(50);
    Send(Finger(1, x2, y2, Up));
  }
  // Each finger goes its own distance, and both lift at the end.
  public static void TwoFingerDrag(int x, int y, int x2, int y2, int dy, int dy2) {
    Send(x, y, Down);
    Thread.Sleep(50);
    Send(Finger(0, x, y, Move), Finger(1, x2, y2, Down));
    for (int i = 1; i <= 20; i++) {
      Thread.Sleep(20);
      Send(Finger(0, x, y + dy * i / 20, Move), Finger(1, x2, y2 + dy2 * i / 20, Move));
    }
    Send(Finger(0, x, y + dy, Up), Finger(1, x2, y2 + dy2, Up));
  }
  // The first finger lifts before the second one moves.
  public static void LiftOneThenDrag(int x, int y, int x2, int y2, int dy) {
    Send(x, y, Down);
    Thread.Sleep(50);
    Send(Finger(0, x, y, Move), Finger(1, x2, y2, Down));
    Thread.Sleep(50);
    Send(Finger(0, x, y, Up), Finger(1, x2, y2, Move));
    for (int i = 1; i <= 20; i++) { Thread.Sleep(20); Send(Finger(1, x2, y2 + dy * i / 20, Move)); }
    Send(Finger(1, x2, y2 + dy, Up));
  }
  static Thread holding;
  static volatile bool held;
  static volatile Exception lost;
  // Goes across, then down, and stays there until Lift. Windows drops a finger that sends nothing for a while, so it keeps sending.
  public static void AcrossThenDown(int x, int y, int dx, int dy) {
    Send(x, y, Down);
    for (int i = 1; i <= 20; i++) { Thread.Sleep(20); Send(x + dx * i / 20, y, Move); }
    for (int i = 1; i <= dy; i++) { Thread.Sleep(10); Send(x + dx, y + i, Move); }
    held = true;
    lost = null;
    holding = new Thread(() => {
      try {
        while (held) { Send(x + dx, y + dy, Move); Thread.Sleep(20); }
        Send(x + dx, y + dy, Up);
      } catch (Exception e) { lost = e; }
    });
    holding.Start();
  }
  public static void Lift() {
    held = false;
    holding.Join();
    if (lost != null) throw lost;
  }
  public static void Drag(int x, int y, int dx, int dy) {
    Send(x, y, 0x10006);
    Thread.Sleep(50);
    for (int i = 1; i <= 20; i++) { Send(x + dx * i / 20, y + dy * i / 20, 0x20006); Thread.Sleep(20); }
    Send(x + dx, y + dy, 0x40000);
  }
}
"@

function Open-Sheet([string]$Page, [string]$Id) {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Process -FilePath $Command -ArgumentList "--page $Page" | Out-Null
  [void](Wait-OuroElement $ProcessName $Id)
  $window = Get-Process -Name $ProcessName | Select-Object -First 1
  [void][OuroTouch]::SetForegroundWindow($window.MainWindowHandle)
  Start-Sleep -Seconds 2
}
function Find-Now([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Drag-Down([int]$X, [int]$Y, [int]$Distance, [int]$Across = 0) {
  [OuroTouch]::Drag($X, $Y, $Across, $Distance)
  Start-Sleep -Milliseconds 1500
}
# Gone, with the app still running: a crash would take the sheet away too.
function Test-Closed([string]$Id) { $null -ne (Get-Process -Name $ProcessName -ErrorAction SilentlyContinue) -and $null -eq (Find-Now $Id) }
function Test-ClosedByDrag { (Test-Closed "sheet.touch") -and (Find-Now "sheet.touch.presses").Current.Name -like "*, closed by Drag" }
function Get-Presses { (Find-Now "sheet.touch.presses").Current.Name }
function Reset-Scroll {
  $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
  Start-Sleep -Milliseconds 500
}
function Get-Middle($Element) {
  $b = $Element.Current.BoundingRectangle
  return [int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2)
}

[OuroTouch]::Init()
$result = [ordered]@{}

Open-Sheet "overlays" "gallery.sheet.filters"
$r = (Find-Now "gallery.sheet.filters").Current.BoundingRectangle
$x = [int]($r.X + 32)
$y = [int]($r.Y + 32)
Drag-Down $x $y 10
$result.shortDragStays = $null -ne (Find-Now "gallery.sheet.filters")
$box = (Find-Now "gallery.sheet.filters").FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)))
$b = $box.Current.BoundingRectangle
$boxX, $boxY = [int]($b.X + 12), [int]($b.Y + $b.Height / 2)
$ticked = $box.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
$before = $ticked.Current.ToggleState
Drag-Down $boxX $boxY 20
$result.shortDragOnControlPressesNothing = $null -ne (Find-Now "gallery.sheet.filters") -and $ticked.Current.ToggleState -eq $before
# A fingertip rolls a little in a tap.
Drag-Down $boxX $boxY 6
$result.tapOnControlPresses = $null -ne (Find-Now "gallery.sheet.filters") -and $ticked.Current.ToggleState -ne $before
# Nothing in this sheet scrolls, so a finger that wanders and lifts on the control still presses it.
$before = $ticked.Current.ToggleState
Drag-Down $boxX $boxY 0 16
$result.sidewaysOnControlPresses = $null -ne (Find-Now "gallery.sheet.filters") -and $ticked.Current.ToggleState -ne $before
$before = $ticked.Current.ToggleState
Drag-Down $boxX ($boxY + 6) -14
$result.upwardOnControlPresses = $null -ne (Find-Now "gallery.sheet.filters") -and $ticked.Current.ToggleState -ne $before
Drag-Down $boxX $boxY 100
$result.dragOnControlCloses = Test-Closed "gallery.sheet.filters"

Open-Sheet "overlays" "gallery.sheet.filters"
Drag-Down $x $y 100
$result.headerDragCloses = Test-Closed "gallery.sheet.filters"

Open-Sheet "sheet" "sheet.touch"
$b = (Find-Now "sheet.touch.words").Current.BoundingRectangle
Drag-Down ([int]($b.X + 20)) ([int]($b.Y + $b.Height / 2)) 150
$result.bodyDragCloses = Test-ClosedByDrag

Open-Sheet "sheet" "sheet.touch"
$scroller = Find-Now "sheet.touch.scroller"
$scroll = $scroller.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$x, $y = Get-Middle $scroller
# A tap first, so the scroll also shows that a touch with no drag leaves the scroller working.
Drag-Down $x ($y + 60) 0
Drag-Down $x ($y + 60) -150
$result.scrolledTo = $scroll.Current.VerticalScrollPercent
$result.bodyScrolls = $result.scrolledTo -gt 0
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 50)
Start-Sleep -Milliseconds 500
Drag-Down $x $y 150
$result.scrolledBackTo = $scroll.Current.VerticalScrollPercent
$result.scrolledBodyKeepsSheet = $null -ne (Find-Now "sheet.touch") -and $result.scrolledBackTo -lt 50
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
Start-Sleep -Milliseconds 500
Drag-Down $x ($y + 40) 150
$result.scrollerAtTopCloses = Test-ClosedByDrag

Open-Sheet "sheet" "sheet.touch"
$scroll = (Find-Now "sheet.touch.scroller").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$x, $y = Get-Middle (Find-Now "sheet.touch.button")
Drag-Down $x $y 0
$result.presses = (Find-Now "sheet.touch.presses").Current.Name
$result.tapOnButtonPressesOnce = $result.presses -eq "1 presses"
Drag-Down $x $y -100
$result.dragOnButtonScrolls = $scroll.Current.VerticalScrollPercent -gt 0 -and (Find-Now "sheet.touch.presses").Current.Name -eq "1 presses"
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
Start-Sleep -Milliseconds 500
Drag-Down $x $y 150
$result.said = (Find-Now "sheet.touch.presses").Current.Name
$result.dragOnButtonCloses = $null -eq (Find-Now "sheet.touch") -and $result.said -eq "1 presses, closed by Drag"

Open-Sheet "sheet" "sheet.touch"
$scroll = (Find-Now "sheet.touch.scroller").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$x, $y = Get-Middle (Find-Now "sheet.touch.button")
$x2, $y2 = Get-Middle (Find-Now "sheet.touch.other")
# Windows gives the focus to the second button as it is pressed, and the first one then lets its finger go, as in any app.
[OuroTouch]::TwoTaps($x, $y, $x2, $y2)
Start-Sleep -Milliseconds 1500
$result.twoTaps = (Find-Now "sheet.touch.presses").Current.Name
$result.overlappingTapsPressTheLaterOne = $result.twoTaps -eq "1 presses"
[OuroTouch]::TwoFingerDrag($x, $y, $x2, $y2, -100, -100)
Start-Sleep -Milliseconds 1500
$result.twoFingersScrolledTo = $scroll.Current.VerticalScrollPercent
$result.twoFingersScrollAndPressNothing = $result.twoFingersScrolledTo -gt 0 -and (Find-Now "sheet.touch.presses").Current.Name -eq "1 presses"
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
Start-Sleep -Milliseconds 500
# More across than up, at the top: the content still follows it.
Drag-Down $x $y -80 100
$result.diagonalFromButtonScrolledTo = $scroll.Current.VerticalScrollPercent
$result.diagonalOnButtonScrolls = $result.diagonalFromButtonScrolledTo -gt 0 -and (Find-Now "sheet.touch.presses").Current.Name -eq "1 presses"
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
Start-Sleep -Milliseconds 500
$wordsX, $wordsY = Get-Middle (Find-Now "sheet.touch.scroller")
Drag-Down $wordsX ($wordsY + 40) -80 100
$result.diagonalFromWordsScrolledTo = $scroll.Current.VerticalScrollPercent
$result.diagonalOnWordsScrolls = $result.diagonalFromWordsScrolledTo -gt 0
# A finger that lifts on the button after a diagonal swipe doesn't press it.
Reset-Scroll
Drag-Down $x $y -14 16
$result.diagonalLiftedOnButtonPressesNothing = (Get-Presses) -eq "1 presses"
# One finger moves and the other rests on its button. The content follows the one that moves, and the resting one presses nothing.
foreach ($case in @(@("first", -100, 0), @("second", 0, -100))) {
  Reset-Scroll
  [OuroTouch]::TwoFingerDrag($x, $y, $x2, $y2, $case[1], $case[2])
  Start-Sleep -Milliseconds 1500
  $result["only_$($case[0])_finger_moves_scrolledTo"] = $scroll.Current.VerticalScrollPercent
  $result["only_$($case[0])_finger_moves_scrollsAndPressesNothing"] = $scroll.Current.VerticalScrollPercent -gt 0 -and (Get-Presses) -eq "1 presses"
}
# When one of two fingers on the same words lifts, the other still scrolls.
Reset-Scroll
$b = (Find-Now "sheet.touch.step1").Current.BoundingRectangle
$stepX, $stepY = [int]($b.X + 10), [int]($b.Y + $b.Height / 2)
[OuroTouch]::LiftOneThenDrag($stepX, $stepY, $stepX + 80, $stepY, -100)
Start-Sleep -Milliseconds 1500
$result.remainingFingerScrolledTo = $scroll.Current.VerticalScrollPercent
$result.remainingFingerScrolls = $result.remainingFingerScrolledTo -gt 0
# A finger that something else keeps doesn't stop the other one, whichever lands first.
foreach ($id in "slider", "own") {
  Reset-Scroll
  $keptX, $keptY = Get-Middle (Find-Now "sheet.touch.$id")
  [OuroTouch]::TwoFingerDrag($stepX, $stepY, $keptX, $keptY, -100, 0)
  Start-Sleep -Milliseconds 1500
  $result["finger_then_${id}_scrolls"] = $scroll.Current.VerticalScrollPercent -gt 0
  Reset-Scroll
  [OuroTouch]::TwoFingerDrag($keptX, $keptY, $stepX, $stepY, 0, -100)
  Start-Sleep -Milliseconds 1500
  $result["${id}_then_finger_scrolls"] = $scroll.Current.VerticalScrollPercent -gt 0
}
# What handles its own touch still gets its moves beside another finger, whichever lands first.
foreach ($first in $true, $false) {
  Reset-Scroll
  $before = [int](Find-Now "sheet.touch.own").Current.HelpText
  if ($first) { [OuroTouch]::TwoFingerDrag($keptX, $keptY, $stepX, $stepY, 6, 0) } else { [OuroTouch]::TwoFingerDrag($stepX, $stepY, $keptX, $keptY, 0, 6) }
  Start-Sleep -Milliseconds 1500
  $result["own_touch_moves_landing_first_$first"] = [int](Find-Now "sheet.touch.own").Current.HelpText - $before
  $result["own_touch_is_kept_landing_first_$first"] = [int](Find-Now "sheet.touch.own").Current.HelpText - $before -ge 3
}
Reset-Scroll
# A finger that went across first picks the sheet up where it then is.
$b = (Find-Now "sheet.touch.words").Current.BoundingRectangle
$top = (Find-Now "sheet.touch").Current.BoundingRectangle.Y
[OuroTouch]::AcrossThenDown([int]($b.X + 20), [int]($b.Y + $b.Height / 2), 60, 70)
try { $result.sheetMoved = (Find-Now "sheet.touch").Current.BoundingRectangle.Y - $top } finally { [OuroTouch]::Lift() }
$result.sheetFollowsWithoutAJump = $result.sheetMoved -gt 2 -and $result.sheetMoved -lt 25
Start-Sleep -Milliseconds 1500
$result.itStaysAfterASmallDrag = $null -ne (Find-Now "sheet.touch")
$scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
Start-Sleep -Milliseconds 500
$x, $y = Get-Middle (Find-Now "sheet.touch.busy")
Drag-Down $x $y 150
$result.dragOnBusyButtonCloses = $null -eq (Find-Now "sheet.touch") -and (Find-Now "sheet.touch.presses").Current.Name -eq "1 presses, closed by Drag"

Open-Sheet "sheet" "sheet.touch"
$x, $y = Get-Middle (Find-Now "sheet.touch.rowbutton")
Drag-Down $x $y 0
$result.rowPresses = (Find-Now "sheet.touch.presses").Current.Name
$result.buttonInARowPressesOnlyItself = $result.rowPresses -eq "1 presses"
# The sheet is as tall as its content after every change of it, with no room left behind.
$heights = @((Find-Now "sheet.touch").Current.BoundingRectangle.Height)
foreach ($i in 1..5) {
  (Find-Now "sheet.touch.content").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  Start-Sleep -Milliseconds 500
  $heights += (Find-Now "sheet.touch").Current.BoundingRectangle.Height
}
# All of it, a line, nothing, a line, all of it, nothing.
$result.heights = $heights -join ", "
$result.sheetShrinksWithItsContent = $heights[1] -lt $heights[0] -and $heights[2] -lt $heights[1] -and [Math]::Abs($heights[3] - $heights[1]) -le 1 -and [Math]::Abs($heights[4] - $heights[0]) -le 1 -and [Math]::Abs($heights[5] - $heights[2]) -le 1

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour sheet/touch-drag-closes: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour sheet/touch-drag-closes: pass"
