New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
foreach ($i in 1..15) { cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys-$i.json tools\scratch-116.json 2>&1" }
"== whole set"
cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys-all.json tools\walk\keys.json 2>&1"
exit 0
