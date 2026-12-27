New-Item -ItemType Directory -Force -Path $env:EV, C:\dumps | Out-Null
$key = "HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\OuroShop.WinUI.exe"
New-Item -Force -Path $key | Out-Null
New-ItemProperty -Force -Path $key -Name DumpFolder -Value C:\dumps -PropertyType ExpandString | Out-Null
New-ItemProperty -Force -Path $key -Name DumpType -Value 2 -PropertyType DWord | Out-Null
New-ItemProperty -Force -Path $key -Name DumpCount -Value 10 -PropertyType DWord | Out-Null
& tools/a11y.ps1 -Animations on -TextScale 100 -Contrast off
$crashes = 0
foreach ($i in 1..20) {
  $mode = if ($i % 2) { "light" } else { "dark" }
  $log = "$env:EV\walk-$i.log"
  cmd /c "out\walk\OuroShop.Walk.exe read $env:APP $env:EV\tree-$i.json r$i --ouro-theme pearl --theme $mode > $log 2>&1"
  if ($LASTEXITCODE) {
    $crashes++
    "== read $i FAILED"
    Select-String -Path $log -Pattern "^stop" | Select-Object -Last 4 | ForEach-Object { $_.Line }
    Select-String -Path $log -Pattern "Stack overflow" | ForEach-Object { $_.Line }
  } else { "== read $i ok" }
}
"$crashes of 20 failed"
$cdb = "C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe"
"cdb there: $(Test-Path $cdb)"
Start-Sleep -Seconds 5
Get-ChildItem C:\dumps | Format-Table Name, Length
$n = 0
foreach ($dump in Get-ChildItem C:\dumps\*.dmp | Select-Object -First 2) {
  $n++
  & $cdb -z $dump.FullName -y "srv*C:\sym*https://msdl.microsoft.com/download/symbols" -c ".ecxr;kc 0xffff;q" > "$env:EV\stack-$n.txt" 2>&1
  $lines = Get-Content "$env:EV\stack-$n.txt"
  "== stack ${n}: $($lines.Count) lines, top"
  $lines | Select-Object -First 170
  "== bottom"
  $lines | Select-Object -Last 90
}
exit 0
