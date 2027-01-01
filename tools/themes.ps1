# Reads every spec case of Ouro Shop's cases page (tools/walk) in each of these themes, light and dark. Exits 1 when any reading has a fault, after making them all.
param([Parameter(Mandatory)][string[]]$Themes, [string]$Suffix = "")
$failed = 0
foreach ($theme in $Themes) {
  foreach ($mode in "light", "dark") {
    $setting = "$theme-$mode$Suffix"
    & out\walk\OuroShop.Walk.exe read $env:APP "$env:EV\tree-$setting.json" $setting --ouro-theme $theme --theme $mode
    if ($LASTEXITCODE) { $failed = 1 }
  }
}
exit $failed
