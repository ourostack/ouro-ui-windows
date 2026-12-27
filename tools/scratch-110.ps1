New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
foreach ($i in 1..4) {
  "== round $i"
  cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys-$i.json tools\walk\keys.json 2>&1"
  $bad = @((Get-Content "$env:EV\keys-$i.json" -Raw -Encoding utf8 | ConvertFrom-Json) | Where-Object { -not $_.ok })
  foreach ($b in $bad) { "BAD round $i $($b.component).$($b.on): " + ($b.steps | ConvertTo-Json -Compress -Depth 5) }
  "ROUND $i bad=$($bad.Count)"
}
exit 0
