# Replays core's fades cases on the sample's real OuroScreen controls and judges what it wrote: which pages were drawn, which one a screen reader and a
# finger could use, and where the focus went. It turns Windows' animations setting off and on again for the current user.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
$cases = Join-Path $PSScriptRoot "..\vendor\core\screens-fades.cases.json" | Resolve-Path
Remove-Item $Out -ErrorAction SilentlyContinue
$app = Start-Process -FilePath $Command -ArgumentList "--self-report", "--fades", "`"$Out`"", "--cases", "`"$cases`"" -PassThru
if (-not $app.WaitForExit(120000)) { $app | Stop-Process -Force }
if (-not (Test-Path $Out)) {
  Write-Host "behaviour screen/fades: FAIL: the replay wrote nothing"
  exit 1
}
$replay = Get-Content -Raw -Encoding utf8 $Out | ConvertFrom-Json
$replay.results | ForEach-Object { if ($_.waits) { "waits for $($_.waits): $($_.why)" } else { "replayed: $($_.why)" } } | Write-Host
$replay.results | Where-Object { -not $_.seen -and -not $_.waits } | ConvertTo-Json -Depth 5 | Write-Host
if ($replay.failed) {
  $replay.failed | ForEach-Object { Write-Host "behaviour screen/fades: FAIL: $_" }
  exit 1
}
Write-Host "behaviour screen/fades: pass"
