New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
out\walk\OuroShop.Walk.exe keys $env:APP "$env:EV\keys.json" tools\walk\keys.json
"keys exit $LASTEXITCODE"
$bad = 0
foreach ($i in 1..20) {
  $mode = if ($i % 2) { "light" } else { "dark" }
  cmd /c "out\walk\OuroShop.Walk.exe read $env:APP $env:EV\tree-$i.json r$i --ouro-theme pearl --theme $mode 2>&1"
  if ($LASTEXITCODE) { $bad++ }
  $t = Get-Content "$env:EV\tree-$i.json" -Raw -Encoding utf8 | ConvertFrom-Json
  "== read ${i}: trees $(@($t.trees.PSObject.Properties).Count), forward $($t.forward.Count), back $($t.back.Count), panels $(@($t.panels.PSObject.Properties).Count), faults $(($t.faults.PSObject.Properties | ForEach-Object Name) -join ', ')"
}
"$bad of 20 reads had a fault"
exit 0
