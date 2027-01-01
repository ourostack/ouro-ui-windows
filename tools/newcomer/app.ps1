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
  run = @{ FilePath = "dotnet"; ArgumentList = "run"; WorkingDirectory = "$Work\app" }
  publish = @{ FilePath = "$Work\publish\HelloOuro.exe" }
}
$bad = 0
foreach ($way in $apps.Keys) {
  $start = $apps[$way]
  $null = Start-Process @start
  $ok = $false
  try {
    $button = Wait-OuroElement HelloOuro "action.add_shopping_list_item"
    $window = Get-OuroWindow HelloOuro
    $said = @()
    [OuroHeard]::Times = 0
    [OuroHeard]::Listen($window)
    $inputPattern = (Find-ByAutomationId $window "input.name").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $buttonPattern = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $typedWords = @("", "  ") + @(1..20 | ForEach-Object { "oat milk $_" })
    $checks = @()
    foreach ($typed in $typedWords) {
      $inputPattern.SetValue($typed)
      $buttonPattern.Invoke()
      Start-Sleep -Milliseconds 700
      # Empty, the line is not in the tree yet.
      $status = Find-ByAutomationId $window "Result"
      $actual = if ($status) { $status.Current.Name } else { "" }
      $said += $actual
      $expected = if ($checks.Count -lt 2) { "Give the item a name, such as oat milk." } else { "Added $typed. $($checks.Count - 1) on your list." }
      $checks += [ordered]@{ typed = $typed; expected = $expected; actual = $actual; passed = $actual -eq $expected }
    }
    $checks | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 "$Evidence\newcomer-$way.json"
    if ($env:GITHUB_STEP_SUMMARY) {
      "### Immediate SetValue then Invoke ($way)`n" + '```json' + "`n" + ($checks | ConvertTo-Json -Depth 4) + "`n" + '```' | Add-Content $env:GITHUB_STEP_SUMMARY
    }
    & "$PSScriptRoot\..\screenshot.ps1" -ProcessName HelloOuro -Out "$Evidence\newcomer-$way.png"
    Write-Host "newcomer ${way}: button '$($button.Current.Name)'; $(@($checks | Where-Object { $_.passed }).Count)/$($checks.Count) immediate presses matched; announced $([OuroHeard]::Times) times"
    $ok = $button.Current.Name -eq "Add to list" -and @($checks | Where-Object { -not $_.passed }).Count -eq 0 -and [OuroHeard]::Times -eq $typedWords.Count
  } catch { Write-Host "newcomer ${way}: $_" }
  finally { [System.Windows.Automation.Automation]::RemoveAllEventHandlers(); Get-Process HelloOuro -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null } }
  if (-not $ok) { $bad++; Write-Host "::error::The README's app doesn't work from its $way" }
}
exit $bad
