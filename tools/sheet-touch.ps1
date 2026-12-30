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
  static void Send(int x, int y, uint flags) {
    var p = new TouchInfo { Pointer = new PointerInfo { Type = 2, Id = 0, Flags = flags, Pixel = new Point { X = x, Y = y } } };
    if (!InjectTouchInput(1, new[] { p })) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  public static void Init() {
    if (!InitializeTouchInjection(1, 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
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
$result.dragOnControlCloses = $null -eq (Find-Now "gallery.sheet.filters")

Open-Sheet "overlays" "gallery.sheet.filters"
Drag-Down $x $y 100
$result.headerDragCloses = $null -eq (Find-Now "gallery.sheet.filters")

Open-Sheet "sheet" "sheet.touch"
$b = (Find-Now "sheet.touch.words").Current.BoundingRectangle
Drag-Down ([int]($b.X + 20)) ([int]($b.Y + $b.Height / 2)) 150
$result.bodyDragCloses = $null -eq (Find-Now "sheet.touch")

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
Drag-Down $x $y 150
$result.scrollerAtTopCloses = $null -eq (Find-Now "sheet.touch")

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

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour sheet/touch-drag-closes: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour sheet/touch-drag-closes: pass"
