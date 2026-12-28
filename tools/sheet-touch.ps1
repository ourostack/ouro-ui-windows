# Injects a touch drag into the Sheet on the overlays page and checks the result through UI Automation.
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
  public static void Drag(int x, int y, int dy) {
    Send(x, y, 0x10006);
    Thread.Sleep(50);
    for (int i = 1; i <= 20; i++) { Send(x, y + dy * i / 20, 0x20006); Thread.Sleep(20); }
    Send(x, y + dy, 0x40002);
  }
}
"@

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process -FilePath $Command -ArgumentList "--page overlays" | Out-Null
$sheet = Wait-OuroElement $ProcessName "gallery.sheet.filters"
$window = Get-Process -Name $ProcessName | Select-Object -First 1
[void][OuroTouch]::SetForegroundWindow($window.MainWindowHandle)
Start-Sleep -Seconds 2
$r = $sheet.Current.BoundingRectangle
$x = [int]($r.X + 32)
$y = [int]($r.Y + 32)
[OuroTouch]::Init()
[OuroTouch]::Drag($x, $y, 10)
Start-Sleep -Milliseconds 500
$shortStays = $null -ne (Find-ByAutomationId (Get-OuroWindow $ProcessName) "gallery.sheet.filters")
[OuroTouch]::Drag($x, $y, 100)
Start-Sleep -Milliseconds 500
$longCloses = $null -eq (Find-ByAutomationId (Get-OuroWindow $ProcessName) "gallery.sheet.filters")
[ordered]@{ shortDragStays = $shortStays; edgeDragCloses = $longCloses } | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
if (-not $shortStays -or -not $longCloses) {
  Write-Host "behaviour sheet/touch-drag-closes: FAIL: short drag or edge drag gave the wrong result"
  exit 1
}
Write-Host "behaviour sheet/touch-drag-closes: pass"
