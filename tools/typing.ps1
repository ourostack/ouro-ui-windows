# Types on the gallery's screen-typing page (OuroScreen drawing Screen.TextFields) with a real keyboard, while its app takes a second to answer each
# event. Checks that nothing typed is lost, that what was typed reaches the app before the press or the Enter that followed it, and that minimising the
# window sends it to an app that never answers. First the app checks itself (--typing). With -Japanese it also composes words with Windows' Japanese input
# method, which tools/japanese.ps1 turns on: a slow tree and a finger must not disturb or lose a half-composed word, and the Enter that finishes one isn't
# a submit.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [switch]$Japanese)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class OuroKeys {
  [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
  [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint x, uint y, uint data, IntPtr extra);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int how);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
  [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
  public static string Layout() { return ((long)GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero)) & 0xFFFF).ToString("x4"); }
  public static void Key(byte key) {
    var scan = (byte)MapVirtualKey(key, 0);
    keybd_event(key, scan, 0, IntPtr.Zero);
    Thread.Sleep(15);
    keybd_event(key, scan, 2, IntPtr.Zero);
    Thread.Sleep(25);
  }
  // Letters only, as the keys of a US keyboard.
  public static void Type(string letters) { foreach (var c in letters.ToUpperInvariant()) Key((byte)c); }
  public static void Click(int x, int y) { SetCursorPos(x, y); Thread.Sleep(30); mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
}
'@

function Start-Typing([string]$Page = "screen-typing") {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--self-report --page $Page --theme light" | Out-Null
  [void](Wait-OuroElement $ProcessName $(if ($Page -eq "screen-code") { "screen.code" } else { "screen.send" }))
  $script:Window = (Get-Process -Name $ProcessName | Select-Object -First 1).MainWindowHandle
  [void][OuroKeys]::SetForegroundWindow($script:Window)
  Start-Sleep -Seconds 2
}
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
# The box people type in, not the field around it.
function Box([string]$Id) {
  $same = New-Object System.Windows.Automation.PropertyCondition($script:Uia::AutomationIdProperty, $Id)
  foreach ($e in (Get-OuroWindow $ProcessName).FindAll([System.Windows.Automation.TreeScope]::Descendants, $same)) {
    if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit) { return $e }
  }
  throw "No box for $Id"
}
function Words([string]$Id) { (Box $Id).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
function Heard { (Find "gallery.typing.heard").Current.Name }
function Composed { (Find "gallery.typing.composed").Current.Name }
function Focused { $script:Uia::FocusedElement.Current.AutomationId }
function Press([string]$Id) { $b = (Find $Id).Current.BoundingRectangle; [OuroKeys]::Click([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2)) }
function Keys([string]$Text) { [System.Windows.Forms.SendKeys]::SendWait($Text) }

$result = [ordered]@{}

# What a script outside the app can't time.
$inside = Join-Path (Split-Path $Out) "typing-inside.json"
Remove-Item $inside -ErrorAction SilentlyContinue
$app = Start-Process -FilePath $Command -ArgumentList "--self-report", "--typing", "`"$inside`"" -PassThru
if (-not $app.WaitForExit(120000)) { $app | Stop-Process -Force }
$replay = if (Test-Path $inside) { Get-Content -Raw -Encoding utf8 $inside | ConvertFrom-Json } else { $null }
$result.insideFailed = if ($replay) { @($replay.failed) } else { @("it wrote nothing") }
$result.inside = $result.insideFailed.Count -eq 0 -and @($replay.results).Count -gt 0

# A phone number in an email field, typed in bursts while each answer is a second away, then a press straight after the last key.
Start-Typing
$to = Box "screen.to"
$result.name = $to.Current.Name
$result.named = $to.Current.Name -eq "Phone number or email, required"
$to.SetFocus()
Start-Sleep -Milliseconds 200
Keys "^a"
foreach ($burst in "555", "-010", "-01") { Keys $burst; Start-Sleep -Milliseconds 700 }
Keys "23"
Press "screen.send"
Start-Sleep -Milliseconds 7000
$result.heard = Heard
$result.text = Words "screen.to"
$result.nothingLost = $result.text -eq "555-010-0123"
# It counts on from the tree's edit, 4: the whole text was replaced by 12 keys, so the last edit is 16.
# How many pauses it heard of depends on the machine: a Japanese input method is slow to start.
$result.changeBeforePress = $result.heard -like "to says 555*; to says 555-010-0123 at 16; send press"

# Enter sends what was typed first, and the app's answers leave the person in the field.
Start-Typing
(Box "screen.note").SetFocus()
Start-Sleep -Milliseconds 200
Keys "hello"
Keys "{ENTER}"
Start-Sleep -Milliseconds 3500
$result.enter = Heard
$result.changeBeforeSubmit = $result.enter -eq "note says hello at 5; note submit"
$result.focusStays = (Focused) -eq "screen.note"
Keys " you"
Start-Sleep -Milliseconds 2500
$result.typesOnAfterAnswers = (Words "screen.note") -eq "hello you"

# Minimised: the app hears at once of what it was never told, and again of what it never answered.
Start-Typing "screen-typing-silent"
(Box "screen.note").SetFocus()
Start-Sleep -Milliseconds 200
Keys "hi"
Start-Sleep -Milliseconds 1200
$result.beforeMinimising = Heard
[void][OuroKeys]::ShowWindow($script:Window, 6)
Start-Sleep -Milliseconds 1200
[void][OuroKeys]::ShowWindow($script:Window, 9)
Start-Sleep -Milliseconds 1200
$result.minimised = Heard
$result.minimisingSendsAgain = $result.beforeMinimising -eq "note says hi at 2" -and $result.minimised -eq "note says hi at 2; note says hi at 2"

if ($Japanese) {
  Start-Typing
  (Box "screen.note").SetFocus()
  Start-Sleep -Milliseconds 1000
  $result.layout = [OuroKeys]::Layout()
  # The key that turns the input method off, and the one that turns it on.
  [OuroKeys]::Key(0x1A)
  Start-Sleep -Milliseconds 300
  [OuroKeys]::Type("a")
  Start-Sleep -Milliseconds 600
  $result.beforeComposing = Heard
  [OuroKeys]::Key(0x16)
  Start-Sleep -Milliseconds 100
  [OuroKeys]::Type("nihongo")
  # The answer to the a arrives now.
  Start-Sleep -Milliseconds 2500
  $result.composing = Composed
  $result.composingWords = Words "screen.note"
  $result.composingHeard = Heard
  $hiragana = "a" + (-join [char[]](0x306B, 0x307B, 0x3093, 0x3054))
  $result.composes = $result.composing -like "*one is being composed"
  $result.slowTreeLeavesTheWord = $result.composingWords -eq $hiragana -and $result.composingHeard -eq "note says a at 1"
  [OuroKeys]::Key(0x0D)
  Start-Sleep -Milliseconds 3000
  $result.finished = Composed
  $result.finishedHeard = Heard
  $result.finishingIsNoSubmit = $result.finished -eq "1 words composed" -and $result.finishedHeard -match "^note says a at 1; note says $hiragana at \d+$"
  # A press in the middle of a word: the app hears the word as it stands, and then the press.
  [OuroKeys]::Type("neko")
  Start-Sleep -Milliseconds 150
  $result.midWord = Composed
  Press "screen.send"
  Start-Sleep -Milliseconds 5000
  $result.pressHeard = Heard
  $cat = -join [char[]](0x306D, 0x3053)
  $result.wordBeforePress = $result.midWord -like "*one is being composed" -and $result.pressHeard -match "note says $hiragana$cat at \d+; send press"
  $result.wordKept = (Words "screen.note") -eq "$hiragana$cat"
}

# The real UI Automation client, outside the app, fills through the native Value pattern.
Start-Typing "screen-code"
$code = Box "screen.code"
$code.SetFocus()
$value = $code.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
$value.SetValue("123456")
Start-Sleep -Milliseconds 600
$result.nativeWrongCodeCleared = $value.Current.Value -eq "" -and $code.Current.HelpText -like "*That code isn't right*"
$result.nativeFillOneChange = (Find "gallery.screen").Current.ItemStatus -match ";counted=1;"
$value.SetValue("654321")
Start-Sleep -Milliseconds 600
$result.nativeReplacement = $value.Current.Value -eq "654321" -and (Find "screen.code-status").Current.Name -eq "Code checked."
$result.nativeReplacementOneChange = (Find "gallery.screen").Current.ItemStatus -match ";counted=2;"
$result.nativeCodeFocusStays = (Focused) -eq "screen.code"

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content -Encoding utf8 $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour screen/typing: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour screen/typing: pass"
