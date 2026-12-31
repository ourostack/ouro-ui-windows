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
    if (!InitializeTouchInjection(3, 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  static readonly Point[] at = new Point[3];
  static readonly bool[] down = new bool[3];
  // Every finger that is down has to be in every frame.
  static void Frame(int id, uint flags) {
    var all = new System.Collections.Generic.List<TouchInfo>();
    for (int i = 0; i < 3; i++) if (down[i]) all.Add(Finger((uint)i, at[i].X, at[i].Y, i == id ? flags : Move));
    Send(all.ToArray());
  }
  // One step at a time, for up to three fingers: "0 down 100 200", "0 move 0 -50" (from where it is), "0 up".
  public static void Play(params string[] steps) {
    foreach (string step in steps) {
      string[] part = step.Split(' ');
      int id = int.Parse(part[0]);
      if (part[1] == "up") {
        Frame(id, Up);
        down[id] = false;
      } else {
        int x = int.Parse(part[2]), y = int.Parse(part[3]);
        if (part[1] == "down") {
          at[id] = new Point { X = x, Y = y };
          down[id] = true;
          Frame(id, Down);
        } else {
          Point from = at[id];
          int count = Math.Min(20, Math.Max(Math.Abs(x), Math.Abs(y)));
          for (int i = 1; i <= count; i++) {
            Thread.Sleep(20);
            at[id] = new Point { X = from.X + x * i / count, Y = from.Y + y * i / count };
            Frame(id, Move);
          }
        }
      }
      Thread.Sleep(50);
    }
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
  static Thread holding;
  static volatile bool held;
  static volatile Exception lost;
  // Goes across, then down, and stays there until Lift. Windows drops a finger that sends nothing for a while, so it keeps sending.
  public static void AcrossThenDown(int x, int y, int dx, int dy) { AcrossThenDown(x, y, dx, dy, 0, 0); }
  // The same, and then back towards where it landed: up by backY and across by backX.
  public static void AcrossThenDown(int x, int y, int dx, int dy, int backX, int backY) {
    Send(x, y, Down);
    for (int i = 1; i <= 20; i++) { Thread.Sleep(20); Send(x + dx * i / 20, y, Move); }
    for (int i = 1; i <= dy; i++) { Thread.Sleep(10); Send(x + dx, y + i, Move); }
    int steps = Math.Max(backX, backY);
    for (int i = 1; i <= steps; i++) { Thread.Sleep(10); Send(x + dx - backX * i / steps, y + dy - backY * i / steps, Move); }
    int endX = x + dx - backX, endY = y + dy - backY;
    held = true;
    lost = null;
    holding = new Thread(() => {
      try {
        while (held) { Send(endX, endY, Move); Thread.Sleep(20); }
        Send(endX, endY, Up);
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
# What pressed during a gesture, in turn.
function Get-PressedBy([string[]]$Steps) {
  $before = (Find-Now "sheet.touch.presses").Current.HelpText
  [OuroTouch]::Play($Steps)
  Start-Sleep -Milliseconds 1500
  return (Find-Now "sheet.touch.presses").Current.HelpText.Substring($before.Length).Trim()
}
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

# The last of three fingers can still drag it, once the others have lifted.
Open-Sheet "overlays" "gallery.sheet.filters"
[OuroTouch]::Play([string[]]@("0 down $x $y", "1 down $($x + 50) $y", "2 down $($x + 100) $y", "0 up", "1 up", "2 move 0 100", "2 up"))
Start-Sleep -Milliseconds 1500
$result.thirdFingerDragCloses = Test-Closed "gallery.sheet.filters"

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
# The button takes the next touch after a drag that left the sheet open.
Drag-Down $x $y 20
$result.pressesAfterAShortDrag = Get-Presses
Drag-Down $x $y 0
$result.tapAfterAShortDragPresses = $result.pressesAfterAShortDrag -eq "1 presses" -and (Get-Presses) -eq "2 presses"
Drag-Down $x $y 150
$result.said = (Find-Now "sheet.touch.presses").Current.Name
$result.dragOnButtonCloses = $null -eq (Find-Now "sheet.touch") -and $result.said -eq "2 presses, closed by Drag"

Open-Sheet "sheet" "sheet.touch"
$scroll = (Find-Now "sheet.touch.scroller").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$x, $y = Get-Middle (Find-Now "sheet.touch.button")
$x2, $y2 = Get-Middle (Find-Now "sheet.touch.other")
# Windows gives the focus to the second button as it is pressed, and the first one then lets its finger go, as in any app.
$result.twoTaps = Get-PressedBy @("0 down $x $y", "1 down $x2 $y2", "0 up", "1 up")
$result.overlappingTapsPressTheLaterOne = $result.twoTaps -eq "other"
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
# One finger moves and the other rests on its button. The content follows the one that moves.
foreach ($case in @(@("first", -100, 0), @("second", 0, -100))) {
  Reset-Scroll
  [OuroTouch]::TwoFingerDrag($x, $y, $x2, $y2, $case[1], $case[2])
  Start-Sleep -Milliseconds 1500
  $result["only_$($case[0])_finger_moves_scrolledTo"] = $scroll.Current.VerticalScrollPercent
  $result["only_$($case[0])_finger_moves_scrolls"] = $scroll.Current.VerticalScrollPercent -gt 0
}
# When one of two fingers on the same words lifts, the other still scrolls.
Reset-Scroll
$b = (Find-Now "sheet.touch.step1").Current.BoundingRectangle
$stepX, $stepY = [int]($b.X + 10), [int]($b.Y + $b.Height / 2)
[OuroTouch]::Play([string[]]@("0 down $stepX $stepY", "1 down $($stepX + 80) $stepY", "0 up", "1 move 0 -100", "1 up"))
Start-Sleep -Milliseconds 1500
$result.remainingFingerScrolledTo = $scroll.Current.VerticalScrollPercent
$result.remainingFingerScrolls = $result.remainingFingerScrolledTo -gt 0
Reset-Scroll
[OuroTouch]::Play([string[]]@("0 down $stepX $stepY", "1 down $($stepX + 50) $stepY", "2 down $($stepX + 100) $stepY", "0 up", "1 up", "2 move 0 -100", "2 up"))
Start-Sleep -Milliseconds 1500
$result.thirdFingerScrolledTo = $scroll.Current.VerticalScrollPercent
$result.thirdFingerScrolls = $result.thirdFingerScrolledTo -gt 0
# A finger resting on the words leaves another one's tap alone: still, rolling a little during the tap, or having drifted before it.
$rest = "0 down $stepX $stepY"
$cases = [ordered]@{
  still = @($rest, "1 down $x $y", "1 up", "0 up")
  rolling = @($rest, "1 down $x $y", "0 move 0 4", "1 up", "0 up")
  drifted = @($rest, "0 move 20 0", "1 down $x $y", "0 move 1 0", "1 up", "0 up")
  towardTheEdge = @($rest, "0 move 0 6", "1 down $x $y", "0 move 0 2", "1 up", "0 up")
}
$sheetY = (Find-Now "sheet.touch").Current.BoundingRectangle.Y
foreach ($case in $cases.Keys) {
  Reset-Scroll
  $result["tapBesideAFinger_${case}_pressed"] = Get-PressedBy $cases[$case]
  $result["tapBesideAFinger_${case}_presses"] = $result["tapBesideAFinger_${case}_pressed"] -eq "button" -and $scroll.Current.VerticalScrollPercent -eq 0 -and [Math]::Abs((Find-Now "sheet.touch").Current.BoundingRectangle.Y - $sheetY) -le 1
}
# Two fingers scroll in the middle of a drag too, and the one that rested on a button presses nothing. The content moves half as far as the finger does, so the button stays under the other one. After the drag, the button is lower by as much as the sheet moved.
$cases = [ordered]@{
  scrollDuringADrag = @($rest, "0 move 0 30", "1 down $x $($y + 20)", "0 move 0 -50", "1 up", "0 up")
  restingOnAButton = @($rest, "1 down $x $($y - 10)", "0 move 0 -50", "1 up", "0 up")
}
foreach ($case in $cases.Keys) {
  Reset-Scroll
  $result["${case}_pressed"] = Get-PressedBy $cases[$case]
  $result["${case}_scrolledTo"] = $scroll.Current.VerticalScrollPercent
  $result["${case}_scrollsAndPressesNothing"] = $result["${case}_pressed"] -eq "" -and $result["${case}_scrolledTo"] -gt 0
}
# A row takes no focus as it is pressed, so a tap on it and one on a button both press.
Reset-Scroll
$b = (Find-Now "sheet.touch.row").Current.BoundingRectangle
$rowX, $rowY = [int]($b.X + 30), [int]($b.Y + $b.Height / 2)
$result.rowThenButton = Get-PressedBy @("0 down $rowX $rowY", "1 down $x $y", "0 up", "1 up")
$result.rowThenButtonPressBoth = $result.rowThenButton -eq "row button"
$result.buttonThenRow = Get-PressedBy @("0 down $x $y", "1 down $rowX $rowY", "0 up", "1 up")
$result.buttonThenRowPressBoth = $result.buttonThenRow -eq "button row"
# A finger that something else keeps doesn't stop the other one, whichever lands first. For the slider this checks only the scroll.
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
# What handles its own touch still gets its moves while another finger scrolls, whichever lands first.
foreach ($first in $true, $false) {
  Reset-Scroll
  $before = [int](Find-Now "sheet.touch.own").Current.HelpText
  if ($first) { [OuroTouch]::TwoFingerDrag($keptX, $keptY, $stepX, $stepY, 12, -100) } else { [OuroTouch]::TwoFingerDrag($stepX, $stepY, $keptX, $keptY, -100, 12) }
  Start-Sleep -Milliseconds 1500
  $result["own_touch_moves_landing_first_$first"] = [int](Find-Now "sheet.touch.own").Current.HelpText - $before
  $result["own_touch_is_kept_landing_first_$first"] = [int](Find-Now "sheet.touch.own").Current.HelpText - $before -ge 3
}
Reset-Scroll
# So does what only says that it handled the press: the sheet doesn't move with it.
$keptX, $keptY = Get-Middle (Find-Now "sheet.touch.handles")
Drag-Down $keptX $keptY 150
$result.handledPressKeepsSheet = $null -ne (Find-Now "sheet.touch")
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
$said = Get-Presses
Drag-Down $x $y 150
$result.dragOnBusyButtonCloses = $null -eq (Find-Now "sheet.touch") -and (Get-Presses) -eq "$said, closed by Drag"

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

# Across and then far enough down closes it, from its words as from its title. Under 320 high a shorter drag would do, which couldn't tell where the drag is counted from.
$result.acrossThenDownCloses = foreach ($from in "words", "title") {
  Open-Sheet "sheet" "sheet.touch"
  $sheet = (Find-Now "sheet.touch").Current.BoundingRectangle
  $b = (Find-Now "sheet.touch.words").Current.BoundingRectangle
  $y = if ($from -eq "title") { [int]($sheet.Y + 30) } else { [int]($b.Y + $b.Height / 2) }
  [OuroTouch]::AcrossThenDown([int]($b.X + 20), $y, 60, 130)
  [OuroTouch]::Lift()
  Start-Sleep -Milliseconds 1500
  "$from of $([int]$sheet.Height): $(Test-ClosedByDrag)"
}
$result.acrossThenDownClosesFromBoth = @($result.acrossThenDownCloses | Where-Object { $_ -match "^\w+ of (\d+): True$" -and [int]$Matches[1] -ge 320 }).Count -eq 2

# A sheet put back where it rests stays, however far the finger then is from where it landed.
Open-Sheet "sheet" "sheet.touch"
$top = (Find-Now "sheet.touch").Current.BoundingRectangle.Y
$b = (Find-Now "sheet.touch.words").Current.BoundingRectangle
[OuroTouch]::AcrossThenDown([int]($b.X + 20), [int]($b.Y + $b.Height / 2), 100, 160, 60, 60)
try { $result.putBackAt = (Find-Now "sheet.touch").Current.BoundingRectangle.Y - $top } finally { [OuroTouch]::Lift() }
Start-Sleep -Milliseconds 1500
$result.aSheetPutBackStays = [Math]::Abs($result.putBackAt) -lt 10 -and $null -ne (Find-Now "sheet.touch")

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour sheet/touch-drag-closes: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour sheet/touch-drag-closes: pass"
