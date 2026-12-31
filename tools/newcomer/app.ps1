# Does what the README's "Use it" says, as somebody who installed Ouro.UI.Windows and has no clone: both packages from a local feed, the
# README's own files, the generate command and a build. Then it opens the window, presses the button with nothing typed, with spaces and with an item,
# reads what the window says and counts the announcements a screen reader gets. Then the same from a publish.
param([Parameter(Mandatory)][string]$Work, [Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\..\uia.ps1"
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes -TypeDefinition @"
using System.Threading; using System.Windows.Automation;
public static class OuroHeard {
  public static int Times;
  public static void Listen(AutomationElement window) {
    Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, window, TreeScope.Subtree, (s, e) => Interlocked.Increment(ref Times));
  }
}
"@
function Check([string]$What) { if ($LASTEXITCODE) { throw "$What exited $LASTEXITCODE" } }

New-Item -ItemType Directory -Force -Path "$Work\feed", "$Work\app" | Out-Null
$Work = (Resolve-Path $Work).Path
$env:NUGET_PACKAGES = "$Work\cache"
foreach ($p in "Ouro.Actions", "Ouro.UI.Windows") { dotnet pack "$repo\src\$p" -c Release -o "$Work\feed" "-p:Version=0.0.0-newcomer"; Check "dotnet pack $p" }
Push-Location "$Work\app"
try {
  node "$repo\tools\newcomer\from-readme.mts" . HelloOuro.csproj App.xaml App.xaml.cs my.actions.mts ShoppingHandler.cs MainWindow.xaml MainWindow.xaml.cs; Check "from-readme"
  dotnet new nugetconfig; Check "dotnet new nugetconfig"
  dotnet nuget add source "$Work\feed" --name local; Check "dotnet nuget add source"
  dotnet add package Ouro.UI.Windows --version 0.0.0-newcomer; Check "dotnet add package"
  dotnet build "-t:OuroActions"; Check "dotnet build -t:OuroActions"
  dotnet build; Check "dotnet build"
  dotnet publish -c Release -o "$Work\publish"; Check "dotnet publish"
} finally { Pop-Location }

$apps = [ordered]@{
  build = (Get-ChildItem "$Work\app\bin\Debug" -Recurse -Filter HelloOuro.exe | Select-Object -First 1).FullName
  publish = "$Work\publish\HelloOuro.exe"
}
$bad = 0
foreach ($way in $apps.Keys) {
  $exe = $apps[$way]
  $pris = (Get-ChildItem (Split-Path $exe) -Filter *.pri | ForEach-Object Name) -join ", "
  Write-Host "newcomer ${way}: PRI files: $pris"
  $app = Start-Process -FilePath $exe -PassThru
  $ok = $false
  try {
    $button = Wait-OuroElement HelloOuro "action.add_shopping_list_item"
    $window = Get-OuroWindow HelloOuro
    $said = @()
    [OuroHeard]::Times = 0
    [OuroHeard]::Listen($window)
    foreach ($typed in "", "  ", "oat milk") {
      (Find-ByAutomationId $window "input.name").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($typed)
      Invoke-OuroButton $button
      Start-Sleep -Milliseconds 700
      # Empty, the line is not in the tree yet.
      $status = Find-ByAutomationId $window "Result"
      $said += if ($status) { $status.Current.Name } else { "" }
    }
    & "$PSScriptRoot\..\screenshot.ps1" -ProcessName HelloOuro -Out "$Evidence\newcomer-$way.png"
    Write-Host "newcomer ${way}: button '$($button.Current.Name)'; nothing typed: '$($said[0])'; spaces: '$($said[1])'; oat milk: '$($said[2])'; announced $([OuroHeard]::Times) times"
    $ok = $button.Current.Name -eq "Add to list" -and $said[0] -eq "Give the item a name, such as oat milk." -and $said[1] -eq $said[0] -and $said[2] -eq "Added oat milk. 1 on your list." -and [OuroHeard]::Times -eq 3
  } catch { Write-Host "newcomer ${way}: $_" }
  finally { [System.Windows.Automation.Automation]::RemoveAllEventHandlers(); if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit(5000) | Out-Null } }
  if (-not $ok) { $bad++; Write-Host "::error::The README's app doesn't work from its $way" }
}
exit $bad
