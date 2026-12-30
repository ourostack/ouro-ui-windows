# Presses the gallery's failing buttons (--page errors) and checks that each error reaches the app's Application.UnhandledException, with the message a
# developer needs: a row the kit refuses for having no name, and the app's own exception from Ran, OnEvent and OnPress. Windows ends the app without
# calling the handler when such an error is thrown from a queued callback. Then checks that a refused name reaches stderr in an app that doesn't carry on.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
$log = Join-Path $env:LOCALAPPDATA "OuroShop\crash.txt"
$stderr = Join-Path ([IO.Path]::GetTempPath()) "ouro-errors-stderr.txt"
$noName = 'The name of this OuroItem, "",'
$cases = @(
  @{ name = "unnamed"; id = "errors.unnamed"; says = $noName },
  @{ name = "ran"; id = "errors.ran"; says = "Ran failed." },
  @{ name = "onEvent"; id = "screen.fail"; says = "OnEvent failed." },
  @{ name = "onPress"; id = "composed.add_item"; says = "OnPress failed." }
)

function Stop-Shop { Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500 }
function Start-Errors([string]$More) {
  Stop-Shop
  Remove-Item $log, $stderr -ErrorAction SilentlyContinue
  $p = Start-Process -FilePath $Command -ArgumentList "--page errors --theme light $More" -RedirectStandardError $stderr -PassThru
  # Read now, or Windows PowerShell can't say how the process ended.
  [void]$p.Handle
  [void](Wait-OuroElement $ProcessName "errors.unnamed")
  Start-Sleep -Seconds 1
  return $p
}
function Press([string]$Id) {
  $w = Get-OuroWindow $ProcessName
  $button = Find-ByAutomationId $w $Id
  if (-not $button) { throw "No button for '$Id' on the errors page. $(Get-OuroWhy $ProcessName)" }
  Invoke-OuroButton $button
}
function Read-Text([string]$Path) { if (Test-Path $Path) { "$(Get-Content -Raw $Path)" } else { "" } }

$result = [ordered]@{}
foreach ($c in $cases) {
  $p = Start-Errors "--keep-running"
  Press $c.id
  Start-Sleep -Seconds 3
  $heard = Read-Text $log
  $result["$($c.name)Heard"] = $heard
  $result["$($c.name)ReachesTheApp"] = $heard -like "*Application.UnhandledException: *$($c.says)*"
  $result["$($c.name)AppCanCarryOn"] = -not $p.HasExited
}

$p = Start-Errors ""
Press "errors.unnamed"
$result.refusedNameEndsTheApp = $p.WaitForExit(30000)
$result.exitCode = if ($p.HasExited) { "0x{0:x8}" -f $p.ExitCode } else { $null }
$result.stderr = Read-Text $stderr
$result.stderrSaysWhatToFix = $result.stderr -like "*Ouro: $noName*"
Stop-Shop
# What these cases logged was on purpose, so it isn't left for a later step to blame.
Remove-Item $log, $stderr -ErrorAction SilentlyContinue

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) {
  Write-Host "behaviour errors: FAIL: $($wrong -join ', ')"
  exit 1
}
Write-Host "behaviour errors: pass"
