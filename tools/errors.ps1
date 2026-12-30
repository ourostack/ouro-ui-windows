# Presses the gallery's failing buttons (--page errors) and checks that each error reaches the app's Application.UnhandledException with the message a
# developer needs, and that an app that handles it carries on: a row and a control's own button refused for their names, and the app's own exception from
# Ran, OnEvent, OnPress and a sheet's Closed. Windows ends the app without calling the handler when such an error is thrown from a queued callback or after
# an await. Then checks an app that doesn't carry on: the message is on stderr, and a press waiting behind the failure never starts.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
$log = Join-Path $env:LOCALAPPDATA "OuroShop\crash.txt"
$kept = "$log.before-errors"
$stderr = Join-Path ([IO.Path]::GetTempPath()) "ouro-errors-stderr.txt"
$noName = 'The name of this OuroItem, "",'
$twoLines = 'The name of this OuroReorderHandle, "Reorder Two'
$answered = "The next press was answered."
$result = [ordered]@{}
$passed = $false

function Stop-Shop { Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500 }
function Start-Errors([string]$More) {
  Stop-Shop
  $p = Start-Process -FilePath $Command -ArgumentList "--page errors --theme light $More" -RedirectStandardError $stderr -PassThru
  # Read now, or Windows PowerShell can't say how the process ended.
  [void]$p.Handle
  [void](Wait-OuroElement $ProcessName "errors.unnamed")
  Start-Sleep -Seconds 1
  return $p
}
function Find([string]$Id) {
  $e = Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id
  if (-not $e) { throw "No '$Id' on the errors page. $(Get-OuroWhy $ProcessName)" }
  return $e
}
function Find-Named([string]$Name) {
  $cond = New-Object System.Windows.Automation.PropertyCondition($script:Uia::NameProperty, $Name)
  return (Get-OuroWindow $ProcessName).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Wait-Until([scriptblock]$Test, [int]$Seconds = 30) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.Elapsed.TotalSeconds -lt $Seconds) { if (& $Test) { return $true }; Start-Sleep -Milliseconds 200 }
  return $false
}
# Tries again while the app is writing: a missed read would make an older error look new.
function Read-Text([string]$Path) {
  for ($try = 1; Test-Path $Path; $try++) {
    try { return "$(Get-Content -Raw $Path)" } catch { if ($try -ge 50) { throw }; Start-Sleep -Milliseconds 100 }
  }
  return ""
}
# Does something that fails, waits for the app to log it, and says whether the app was still there a second later.
function Judge([string]$Name, $Process, [string]$Says, [scriptblock]$Do) {
  $before = (Read-Text $log).Length
  & $Do
  $heard = Wait-Until { (Read-Text $log).Substring($before) -like "*Application.UnhandledException: *$Says*" -or $Process.HasExited }
  Start-Sleep -Seconds 1
  $text = (Read-Text $log).Substring($before)
  $script:result["$($Name)Heard"] = $text.Substring(0, [Math]::Min(300, $text.Length))
  $script:result["$($Name)ReachesTheApp"] = $text -like "*Application.UnhandledException: *$Says*"
  $script:result["$($Name)AppCarriesOn"] = -not $Process.HasExited
}
function Test-Press([string]$Name, [string]$Id, [string]$Says) {
  $p = Start-Errors "--keep-running"
  Judge $Name $p $Says { Invoke-OuroButton (Find $Id) }
  return $p
}
function Open-Sheet {
  Invoke-OuroButton (Find "errors.sheet")
  if (-not (Wait-Until { Find-Named "Close the notes" })) { throw "The sheet didn't open. $(Get-OuroWhy $ProcessName)" }
}

# What earlier steps logged is put aside: a case judges only what it caused, and a failed run still has it.
if (Test-Path $log) { Move-Item -Force $log $kept }
try {
  [void](Test-Press "unnamed" "errors.unnamed" $noName)
  [void](Test-Press "ran" "errors.ran" "Ran failed.")
  $p = Start-Errors "--keep-running"
  Judge "onEvent" $p "OnEvent failed." { Invoke-OuroButton (Find "screen.fail"); Invoke-OuroButton (Find "screen.next") }
  $result.pressBehindItIsAnswered = Wait-Until { (Read-Text $stderr) -like "*$answered*" } 10
  [void](Test-Press "onPress" "composed.add_item" "OnPress failed.")
  # The handle is named again when the theme changes, from the kit's own queue.
  $p = Test-Press "handle" "errors.rows" $twoLines
  if (-not $p.HasExited) { Judge "handleAfterThemeChange" $p $twoLines { Invoke-OuroButton (Find "errors.theme") } }

  # A sheet's Closed, when focus leaves it for the page and when its button closes it. It goes either way.
  $p = Start-Errors "--keep-running"
  Open-Sheet
  (Find-Named "Close the notes").SetFocus()
  Start-Sleep -Milliseconds 500
  Judge "focusLeaves" $p "Closed failed." { (Find "errors.ran").SetFocus() }
  $result.focusLeavesSheetIsGone = -not $p.HasExited -and -not (Find-Named "Close the notes")
  $p = Start-Errors "--keep-running"
  Open-Sheet
  Judge "closeButton" $p "Closed failed." { Invoke-OuroButton (Find-Named "Close the notes") }
  $result.closeButtonSheetIsGone = -not $p.HasExited -and -not (Find-Named "Close the notes")

  $p = Start-Errors ""
  Invoke-OuroButton (Find "errors.unnamed")
  $result.refusedNameEndsTheApp = $p.WaitForExit(30000)
  $result.exitCode = if ($p.HasExited) { "0x{0:x8}" -f $p.ExitCode } else { $null }
  $result.stderr = Read-Text $stderr
  $result.stderrSaysWhatToFix = $result.stderr -like "*$noName*"

  # An app that the first failure ends never starts on the press behind it.
  $p = Start-Errors ""
  Invoke-OuroButton (Find "screen.fail")
  Invoke-OuroButton (Find "screen.next")
  $result.failedAnswerEndsTheApp = $p.WaitForExit(30000)
  $said = Read-Text $stderr
  $result.pressBehindItNeverStarts = $said -like "*OnEvent failed.*" -and $said -notlike "*$answered*"

  # Once the last window has closed, the app may be gone before it could hear the error.
  $p = Start-Errors ""
  Invoke-OuroButton (Find "errors.close")
  $result.closingEndsTheApp = $p.WaitForExit(30000)
  $result.closingErrorIsOnStderr = (Read-Text $stderr) -like "*Closing failed.*"

  $result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
  Get-Content $Out
  $wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
  $passed = $wrong.Count -eq 0
} finally {
  Stop-Shop
  # These errors were on purpose, so a later step mustn't find them; when this check fails they are kept beside its result.
  if (-not $passed -and (Test-Path $log)) { Copy-Item $log "$Out.log.txt" }
  Remove-Item $log, $stderr -ErrorAction SilentlyContinue
  if (Test-Path $kept) { Move-Item -Force $kept $log }
}
if (-not $passed) {
  Write-Host "behaviour errors: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour errors: pass"
