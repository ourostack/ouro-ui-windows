New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
foreach ($i in 1..10) { cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys-$i.json tools\scratch-128.json 2>&1" }
foreach ($i in 1..3) { "== whole set $i"; cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\all-$i.json tools\walk\keys.json 2>&1" }
exit 0
