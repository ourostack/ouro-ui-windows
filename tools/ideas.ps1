param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class IdeasWindow {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
}
'@
$results = [ordered]@{}
$folder = Split-Path -Parent ([IO.Path]::GetFullPath($Out))
$shots = Join-Path $folder ([IO.Path]::GetFileNameWithoutExtension($Out))
$app = $null
function Window {
  $condition = New-Object System.Windows.Automation.PropertyCondition($script:Uia::ProcessIdProperty, $script:app.Id)
  return $script:Uia::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)
}
function Find([string]$Id) {
  $window = Window
  if ($window) { return Find-ByAutomationId $window $Id }
  return $null
}
function Has-Words([string]$Words) {
  $condition = New-Object System.Windows.Automation.PropertyCondition($script:Uia::NameProperty, $Words)
  return [bool]((Window).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition))
}
function Wait-Words([string]$Words) {
  $timer = [Diagnostics.Stopwatch]::StartNew()
  while ($timer.ElapsedMilliseconds -lt 5000) {
    if (Has-Words $Words) { return $true }
    Start-Sleep -Milliseconds 100
  }
  return $false
}
function Wait-Id([string]$Id) {
  $timer = [Diagnostics.Stopwatch]::StartNew()
  while ($timer.ElapsedMilliseconds -lt 30000) {
    $element = Find $Id
    if ($element) { return $element }
    if ($script:app.HasExited) { throw "The idea board exited before $Id appeared." }
    Start-Sleep -Milliseconds 100
  }
  throw "The idea board didn't show $Id."
}
function Key-Press([string]$Id, [string]$Key = "{ENTER}") {
  Focus-Id $Id
  [System.Windows.Forms.SendKeys]::SendWait($Key)
  Start-Sleep -Milliseconds 300
}
function Focus-Id([string]$Id) {
  (Wait-Id $Id).SetFocus()
  $timer = [Diagnostics.Stopwatch]::StartNew()
  while ($timer.ElapsedMilliseconds -lt 5000) {
    if ($script:Uia::FocusedElement.Current.AutomationId -eq $Id) { return }
    Start-Sleep -Milliseconds 100
  }
  throw "The idea board didn't focus $Id."
}
function Stop-App {
  if ($script:app -and -not $script:app.HasExited) { Stop-Process -Id $script:app.Id -Force }
}
function Start-Board([string]$Mode = "ideas", [string]$Theme = "light") {
  Stop-App
  $script:app = Start-Process -FilePath $Command -ArgumentList "--self-report --page $Mode --theme $Theme" -PassThru
  [void](Wait-Id "ideas.entry")
  [void][IdeasWindow]::SetForegroundWindow($script:app.MainWindowHandle)
}
try {
  $proof = "$shots-agent.json"
  $app = Start-Process -FilePath $Command -ArgumentList "--ideas-proof `"$proof`"" -PassThru
  if (-not $app.WaitForExit(60000)) { throw "The idea board's agent cases didn't finish." }
  if ($app.ExitCode -ne 0 -or -not (Test-Path $proof)) { throw "The idea board's agent cases failed." }
  $agent = Get-Content -Raw $proof | ConvertFrom-Json
  foreach ($property in $agent.PSObject.Properties) { $results["agent-$($property.Name)"] = $property.Value }

  Start-Board
  [void][IdeasWindow]::MoveWindow($app.MainWindowHandle, 0, 0, 360, 740, $true)
  Key-Press "ideas.entry"
  $results.question = (Wait-Id "ideas.answer").Current.Name -eq "Yes, that!: Group my groceries by aisle"
  & "$PSScriptRoot\screenshot.ps1" -Out "$shots-question.png" -ProcessName OuroShop.WinUI | Out-Null
  Key-Press "ideas.detail-back"
  $results.privacyBeforeSend = Has-Words "Everyone can see your idea, without your name."
  $results.pageReadersOverrideApp = -not (Has-Words "Everyone can see your idea, without your name. Example's AI reads it first.")
  $paper = Wait-Id "ideas.paper"
  Focus-Id "ideas.paper"
  [System.Windows.Forms.SendKeys]::SendWait("Remember my usual groceries")
  $timer = [Diagnostics.Stopwatch]::StartNew()
  while ($paper.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne "Remember my usual groceries" -and $timer.ElapsedMilliseconds -lt 5000) {
    Start-Sleep -Milliseconds 100
  }
  $results.keyboardTyped = $paper.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq "Remember my usual groceries"
  Key-Press "ideas.send"
  $results.keyboardSend = Wait-Words "Remember my usual groceries"
  if (-not $results.keyboardSend) {
    Get-OuroTree OuroShop.WinUI | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 "$shots-send.json"
  }
  $results.paperCleared = (Wait-Id "ideas.paper").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq ""
  Key-Press "ideas.open.aisles"
  Key-Press "ideas.answer" " "
  $results.keyboardAnswer = -not [bool](Find "ideas.answer")
  Key-Press "ideas.detail-back"
  Key-Press "ideas.open.recipes"
  $results.wantNamesItsIdea = (Wait-Id "ideas.want").Current.Name -eq "I want this: Add ingredients from a recipe"
  Key-Press "ideas.want"
  $results.keyboardWant = -not [bool](Find "ideas.want") -and (Has-Words "We'll tell you when it's in the app.")
  $results.reportNamesItsIdea = (Wait-Id "ideas.report").Current.Name -eq "Report this: Add ingredients from a recipe"
  Key-Press "ideas.detail-back"
  Key-Press "ideas.take-back"
  $results.inlineConfirmation = [bool](Wait-Id "ideas.keep")
  Key-Press "ideas.keep" "{ESC}"
  $results.escapeCancelsConfirmation = -not [bool](Find "ideas.take-back-confirm")
  $results.focusReturns = $script:Uia::FocusedElement.Current.AutomationId -eq "ideas.take-back"
  Key-Press "ideas.paper" "{ESC}"
  $results.escapeReturnsToEntry = $script:Uia::FocusedElement.Current.AutomationId -eq "ideas.entry"

  foreach ($theme in "light", "dark") {
    Start-Board -Theme $theme
    [void][IdeasWindow]::MoveWindow($app.MainWindowHandle, 0, 0, 360, 740, $true)
    Key-Press "ideas.entry"
    Key-Press "ideas.detail-back"
    Start-Sleep -Milliseconds 500
    & "$PSScriptRoot\screenshot.ps1" -Out "$shots-$theme-phone.png" -ProcessName OuroShop.WinUI | Out-Null
    $results["phone-$theme-paper"] = (Wait-Id "ideas.paper").Current.BoundingRectangle.Width -le 360
    $scroll = (Wait-Id "ideas.scroll").GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
    $results["phone-$theme-no-horizontal-scroll"] = -not $scroll.Current.HorizontallyScrollable
    $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 100)
    Start-Sleep -Milliseconds 300
    $last = (Wait-Id "ideas.take-back").Current.BoundingRectangle
    $viewport = (Wait-Id "ideas.scroll").Current.BoundingRectangle
    $results["phone-$theme-reaches-bottom"] = $last.Y -ge $viewport.Y -and $last.Bottom -le $viewport.Bottom + 1
    $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0)
    [void][IdeasWindow]::MoveWindow($app.MainWindowHandle, 0, 0, 1000, 740, $true)
    & "$PSScriptRoot\screenshot.ps1" -Out "$shots-$theme.png" -ProcessName OuroShop.WinUI | Out-Null
  }
  Start-Board "ideas-shut"
  Key-Press "ideas.entry"
  Key-Press "ideas.detail-back"
  $results.shutHasNoPaper = -not [bool](Find "ideas.paper")
  $results.shutKeepsIdeas = [bool](Wait-Id "ideas.open.aisles")
  Stop-App
  $app = Start-Process -FilePath $Command -ArgumentList "--page ideas-off" -PassThru
  [void]$app.WaitForInputIdle(30000)
  Start-Sleep -Seconds 2
  $results.noConfigHasNoAccessibleEntry = -not $app.HasExited -and [bool](Window) -and -not [bool](Find "ideas.entry")
} finally {
  Stop-App
  $results | ConvertTo-Json | Set-Content -Encoding utf8 $Out
}
Get-Content $Out
$failed = @($results.Keys | Where-Object { $results[$_] -eq $false })
if ($failed.Count -gt 0) { throw "Idea board cases failed: $($failed -join ', ')" }
