# Installs Windows' Japanese input method and makes it the one new windows start with, for the current user. For CI, on a machine of its own.
$ErrorActionPreference = "Stop"
$clock = [Diagnostics.Stopwatch]::StartNew()
Add-WindowsCapability -Online -Name "Language.Basic~~~ja-JP~0.0.1.0" | Out-Null
$languages = New-WinUserLanguageList "ja-JP"
$languages.Add("en-US")
Set-WinUserLanguageList $languages -Force
Set-WinDefaultInputMethodOverride -InputTip "0411:{03B5835F-F03C-411B-9CE2-AA23E1171E36}{A76C93D9-5523-4E90-AAFA-4DB112F9AC76}"
if (-not (Get-Process ctfmon -ErrorAction SilentlyContinue)) { Start-Process ctfmon.exe }
Start-Sleep -Seconds 3
Get-WinUserLanguageList | Format-List LanguageTag, InputMethodTips | Out-String | Write-Host
Get-WindowsCapability -Online -Name "Language.Basic~~~ja-JP*" | Format-List Name, State | Out-String | Write-Host
Write-Host "Ready after $([int]$clock.Elapsed.TotalSeconds) s"
