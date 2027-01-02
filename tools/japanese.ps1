# Makes Windows' Japanese input method the one new windows start with, for the current user. For CI, on a machine of its own. GitHub's Windows machines have
# it already; its language pack adds only ten minutes of download.
$ErrorActionPreference = "Stop"
$tip = "{03B5835F-F03C-411B-9CE2-AA23E1171E36}"
if (-not (Test-Path "HKLM:\SOFTWARE\Microsoft\CTF\TIP\$tip")) { throw "This machine has no Japanese input method. Fix: Add-WindowsCapability -Online -Name Language.Basic~~~ja-JP~0.0.1.0" }
$languages = New-WinUserLanguageList "ja-JP"
$languages.Add("en-US")
Set-WinUserLanguageList $languages -Force
Set-WinDefaultInputMethodOverride -InputTip "0411:$tip{A76C93D9-5523-4E90-AAFA-4DB112F9AC76}"
if (-not (Get-Process ctfmon -ErrorAction SilentlyContinue)) { Start-Process ctfmon.exe }
Start-Sleep -Seconds 3
Get-WinUserLanguageList | Format-List LanguageTag, InputMethodTips | Out-String | Write-Host
