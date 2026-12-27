New-Item -ItemType Directory -Force -Path $env:EV | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
foreach ($i in 1..30) {
  foreach ($way in "alone", "after") {
    "== $way $i"
    cmd /c "out\walk\OuroShop.Walk.exe keys $env:APP $env:EV\keys-$way-$i.json tools\scratch-116-$way.json 2>&1"
  }
}
exit 0
