New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys.json tools\scratch-110.json 2>&1"
Get-Content "$env:EV\keys.json" -Raw -Encoding utf8
exit 0
