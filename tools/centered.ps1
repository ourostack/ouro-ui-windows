# A page's centred group as a person sees it: Ouro Shop measures core's centred layouts on real controls (CenteredCheck.cs) at the usual text size
# and at 225%, then pictures of the gallery's welcome page in light, dark, the largest text size and read from the right.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class OuroCenteredWindow {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
}
'@
$result = [ordered]@{}
$cases = Join-Path (Split-Path $PSScriptRoot) "vendor\core\screens-page.cases.json"
function Stop-App { Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force }

# Core's layouts for this text size, and the checks of the kit's own.
function Measure-Layouts([string]$Size) {
  $file = "$Out.$Size.json"
  Stop-App
  $app = Start-Process -FilePath $Command -ArgumentList "--centered-check `"$file`" --cases `"$cases`" --theme light" -PassThru
  if (-not $app.WaitForExit(60000)) { $app.Kill() }
  $said = @()
  if (Test-Path $file) {
    # Windows PowerShell 5.1 hands a parsed array on whole.
    $said = Get-Content -Raw -Encoding utf8 $file | ConvertFrom-Json
    foreach ($r in $said) { $result["${Size}: $($r.what)"] = [bool]$r.ok; Write-Host "$(if ($r.ok) { 'ok' } else { 'WRONG' }) ${Size}: $($r.what): $($r.saw)" }
  } else { Get-Content "$env:LOCALAPPDATA\OuroShop\crash.txt" -ErrorAction SilentlyContinue }
  # The check says this last, with how many layouts core has for the text size.
  $result["${Size}: ran to its end"] = @($said | ForEach-Object { $_.what }) -contains "Every layout for this text size was measured"
}
function Save-Picture([string]$Name, [string]$Extra) {
  Stop-App
  Start-Sleep -Milliseconds 500
  Start-Process -FilePath $Command -ArgumentList "--page screen-centered $Extra" | Out-Null
  [void](Wait-OuroElement $ProcessName "screen.later")
  $window = [IntPtr](Get-OuroWindow $ProcessName).Current.NativeWindowHandle
  [void][OuroCenteredWindow]::MoveWindow($window, 0, 0, 420, 720, $true)
  [void][OuroCenteredWindow]::SetForegroundWindow($window)
  Start-Sleep -Milliseconds 1000
  & "$PSScriptRoot\screenshot.ps1" -Out (Join-Path $Shots "centered-$Name.png") -ProcessName $ProcessName
}

Measure-Layouts "usual"
Save-Picture "light" "--theme light"
Save-Picture "dark" "--theme dark"
Save-Picture "rtl" "--theme light --direction rtl"
try {
  & "$PSScriptRoot\a11y.ps1" -TextScale 225 | Out-Null
  Measure-Layouts "largest"
  Save-Picture "text225" "--theme light"
} finally { & "$PSScriptRoot\a11y.ps1" -TextScale 100 | Out-Null }
Stop-App

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
$wrong = @($result.Keys | Where-Object { -not $result[$_] })
if ($wrong) { Write-Host "::error::A centred group: $($wrong -join '; ')"; exit 1 }
Write-Host "behaviour screen/centered: pass"
