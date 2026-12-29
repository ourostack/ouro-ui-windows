# Turns the Ring on the gallery's ring page by touch, by key and through UI Automation, and checks through UI Automation that each picks a thing: a tap, a drag that
# rests before it lifts, a flick that coasts, the arrow keys, Home and End, and selecting a thing as a screen reader or an agent does. With -Reduced (run it with Windows'
# animations off) a flick doesn't coast. With -Film it saves the frames of a flick's coast there, for a film.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [switch]$Reduced, [string]$Film, [string]$Screenshot)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class OuroTurnTouch {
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
  [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
  static void Send(int x, int y, uint flags) {
    var p = new TouchInfo { Pointer = new PointerInfo { Type = 2, Id = 0, Flags = flags, Pixel = new Point { X = x, Y = y } } };
    if (!InjectTouchInput(1, new[] { p })) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  public static void Init() {
    if (!InitializeTouchInjection(1, 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
    timeBeginPeriod(1);
  }
  static int X(double cx, double r, double a) { return (int)Math.Round(cx + r * Math.Sin(a * Math.PI / 180)); }
  static int Y(double cy, double r, double a) { return (int)Math.Round(cy - r * Math.Cos(a * Math.PI / 180)); }
  public static void Tap(int x, int y) {
    Send(x, y, 0x10006);
    Thread.Sleep(60);
    Send(x, y, 0x40000);
  }
  // A finger on the ring's track from angle `from` to `to`, degrees clockwise from the top, in `steps` moves `every` ms apart; it rests there `rest` ms before it lifts.
  public static void Arc(double cx, double cy, double r, double from, double to, int steps, int every, int rest) {
    Send(X(cx, r, from), Y(cy, r, from), 0x10006);
    Thread.Sleep(every);
    for (int i = 1; i <= steps; i++) {
      double a = from + (to - from) * i / steps;
      Send(X(cx, r, a), Y(cy, r, a), 0x20006);
      Thread.Sleep(every);
    }
    for (int t = 0; t < rest; t += 20) { Send(X(cx, r, to), Y(cy, r, to), 0x20006); Thread.Sleep(20); }
    Send(X(cx, r, to), Y(cy, r, to), 0x40000);
  }
}
'@

$id = "gallery.ring.size"
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process -FilePath $Command -ArgumentList "--self-report --page ring --theme light" | Out-Null
[void](Wait-OuroElement $ProcessName $id)
$window = Get-Process -Name $ProcessName | Select-Object -First 1
[void][OuroTurnTouch]::SetForegroundWindow($window.MainWindowHandle)
Start-Sleep -Seconds 2
[OuroTurnTouch]::Init()

function Ring { Find-ByAutomationId (Get-OuroWindow $ProcessName) $id }
function Report {
  $r = @{}
  foreach ($kv in ((Ring).Current.ItemStatus -replace '^.*ouro:ring;', '').Split(';')) { $k, $v = $kv.Split('=', 2); $r[$k] = $v }
  return $r
}
function Wait-Rest {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  Start-Sleep -Milliseconds 100
  while ($sw.ElapsedMilliseconds -lt 8000 -and (Report).atRest -ne "true") { Start-Sleep -Milliseconds 50 }
  Start-Sleep -Milliseconds 150
}
function Chosen {
  $s = (Ring).GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
  if ($s.Count -ne 1) { return "($($s.Count) chosen)" }
  return $s[0].Current.Name
}
function Thing([string]$Name) {
  $c = New-Object System.Windows.Automation.AndCondition(
    (New-Object System.Windows.Automation.PropertyCondition($script:Uia::NameProperty, $Name)),
    (New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
  return (Ring).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}
function Key([string]$Keys) {
  [System.Windows.Forms.SendKeys]::SendWait($Keys)
  Wait-Rest
}
$sizes = "XS", "S", "M", "L", "XL", "XXL"
$b = (Ring).Current.BoundingRectangle
$cx = $b.X + $b.Width / 2
$cy = $b.Y + $b.Height / 2
# Where the things sit, halfway out between the middle of each thing and the ring's edge, so the finger is on the ring.
$r = [math]::Min($b.Width, $b.Height) / 2 - 22 * ((Get-OuroTree $ProcessName).systemDpi / 96)
$result = [ordered]@{ reduced = [bool]$Reduced; report = (Report).reduced -eq ([string]([bool]$Reduced)).ToLowerInvariant() }
$result.startsOnM = (Chosen) -eq "M"
if ($Screenshot) { & "$PSScriptRoot\screenshot.ps1" -Out $Screenshot -ProcessName $ProcessName | Out-Null }

if (-not $Reduced) {
  # The keyboard: the chosen thing is the ring's one tab stop, and the arrows, Home and End choose another.
  (Thing "M").SetFocus()
  Start-Sleep -Milliseconds 300
  Key "{DOWN}"; $result.downChoosesNext = (Chosen) -eq "L"
  $result.focusFollows = $script:Uia::FocusedElement.Current.Name -eq "L"
  Key "{UP}{UP}"; $result.upChoosesPrevious = (Chosen) -eq "S"
  Key "{END}"; $result.endChoosesLast = (Chosen) -eq "XXL"
  Key "{RIGHT}"; $result.rightGoesRound = (Chosen) -eq "XS"
  Key "{HOME}"; $result.homeChoosesFirst = (Chosen) -eq "XS"
  $result.rotationAtStop = [math]::Abs([double](Report).rotation % 60) -lt 0.01

  # A screen reader or an agent selects a thing.
  (Thing "XL").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
  Wait-Rest
  $result.selectChooses = (Chosen) -eq "XL"
  $result.selectedSaysSo = (Thing "XL").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected

  # A tap on a thing turns it to the top.
  $t = (Thing "M").Current.BoundingRectangle
  [OuroTurnTouch]::Tap([int]($t.X + $t.Width / 2), [int]($t.Y + $t.Height / 2))
  Wait-Rest
  $result.tapChooses = (Chosen) -eq "M"

  # A drag that rests before it lifts turns the ring as far as the finger did, two places clockwise, and doesn't coast.
  [OuroTurnTouch]::Arc($cx, $cy, $r, -30, 90, 24, 16, 300)
  Wait-Rest
  $result.dragChose = Chosen
  $result.dragChooses = $result.dragChose -eq "XS"
}

# A flick: a quarter turn, quick, the other way. It coasts on past where the finger left it, unless motion is reduced.
$before = [double](Report).rotation
$start = Chosen
$frames = New-Object System.Collections.Generic.List[System.Drawing.Bitmap]
$box = New-Object System.Drawing.Rectangle ([int]$b.X - 16), ([int]$b.Y - 16), ([int]$b.Width + 32), ([int]$b.Height + 32)
function Frame {
  $bmp = New-Object System.Drawing.Bitmap $box.Width, $box.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($box.X, $box.Y, 0, 0, $bmp.Size); $g.Dispose()
  $frames.Add($bmp)
}
if ($Film) { 1..8 | ForEach-Object { Frame; Start-Sleep -Milliseconds 25 } }
[OuroTurnTouch]::Arc($cx, $cy, $r, 40, -40, 8, 8, 0)
$sw = [Diagnostics.Stopwatch]::StartNew()
if ($Film) { while ($sw.ElapsedMilliseconds -lt 3500) { Frame; Start-Sleep -Milliseconds 25 } }
$filmed = $sw.Elapsed.TotalSeconds
Wait-Rest
$turned = [double](Report).rotation - $before
$result.flickTurned = $turned
$result.flickChose = Chosen
$result.flickAtStop = [math]::Abs($turned % 60) -lt 0.01
$result.flickChoosesTop = $result.flickChose -eq $sizes[((([int][math]::Round(-[double](Report).rotation / 60)) % 6) + 6) % 6]
if ($Reduced) { $result.flickDoesNotCoast = [math]::Abs($turned + 60) -lt 0.01 } else { $result.flickCoasts = $turned -lt -120 }
$result.flickMoved = $result.flickChose -ne $start

if ($Film) {
  New-Item -ItemType Directory -Force -Path $Film | Out-Null
  for ($i = 0; $i -lt $frames.Count; $i++) { $frames[$i].Save((Join-Path $Film ("frame{0:d3}.png" -f $i)), [System.Drawing.Imaging.ImageFormat]::Png); $frames[$i].Dispose() }
  $result.filmFrames = $frames.Count
  $result.filmFps = [math]::Round(($frames.Count - 8) / $filmed, 1)
}

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and $_ -ne "reduced" -and -not $result[$_] })
$name = if ($Reduced) { "ring/turn-with-reduced-motion" } else { "ring/turn" }
if ($wrong) {
  Write-Host "behaviour ${name}: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour ${name}: pass"
