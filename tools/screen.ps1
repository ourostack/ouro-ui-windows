# Presses the app's own screen on the gallery's screen page (OuroScreen drawing Screen.Buttons) by touch, by key and through UI Automation, and checks
# that each press reaches the app once, with how it arrived; that a second tap on Send, landing before the app disabled it, is refused; that a tap on
# "Delete 3 photos", landing before it said 5, is refused and a tap on the 5 counts; that the pressed button keeps focus when a new tree arrives; and
# that an agent's card holding a Screen.Button is refused. The page's app takes a second to answer each press.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [string]$Screenshot)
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
}
'@

function Start-Screen {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page screen --theme light" | Out-Null
  [void](Wait-OuroElement $ProcessName "screen.send")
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
function Said { (Find "gallery.screen.said").Current.Name }
function Times([string]$Pattern) { ([regex]::Matches((Said), [regex]::Escape($Pattern))).Count }
# Where a button's middle is, read before tapping, so two taps in a row need no UI Automation between them.
function Spot([string]$Id) { $b = (Find $Id).Current.BoundingRectangle; return @([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2)) }
function Tap($Spot) { [OuroScreenTouch]::Tap($Spot[0], $Spot[1]) }
function TextInput([string]$Id) {
  $cond = New-Object System.Windows.Automation.PropertyCondition($script:Uia::AutomationIdProperty, $Id)
  $all = (Get-OuroWindow $ProcessName).FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
  foreach ($e in $all) { if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit) { return $e } }
  throw "No text input with automation id '$Id'"
}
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

# A text field shows each edit while the app's tree is slow. A later edit and a button tap both wait behind the change,
# and an email-typed field accepts a phone number without trying to validate it.
Start-Screen
$address = TextInput "screen.to"
$address.SetFocus()
Start-Sleep -Milliseconds 100
[System.Windows.Forms.SendKeys]::SendWait("^a")
[System.Windows.Forms.SendKeys]::SendWait("555")
Start-Sleep -Milliseconds 500
[System.Windows.Forms.SendKeys]::SendWait("-010-0123")
Tap (Spot "screen.all")
Start-Sleep -Milliseconds 5000
$activity = Said
$phoneChange = $activity.IndexOf("Changed to 555-010-0123", [StringComparison]::Ordinal)
$buttonPress = $activity.IndexOf("all pressed, by pointer.", [StringComparison]::Ordinal)
$valuePattern = $null
$phoneText = if ($address.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$valuePattern)) { $valuePattern.Current.Value } else { "" }
$result.textChangedBeforeButton = $phoneChange -ge 0 -and $buttonPress -gt $phoneChange
$result.emailTypeAcceptsPhone = $phoneChange -ge 0
$result.textSurvivesSlowTrees = $phoneText -eq "555-010-0123"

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
$result.agentCardRefused = (Find "gallery.screen.agent-refused").Current.Name -like "*Screen.Button is a screen part*"

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour screen/press: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour screen/press: pass"
