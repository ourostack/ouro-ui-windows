# Points at and presses the controls on the gallery's filled page with a real mouse, in light and dark, and checks that a pointer adds an edge in the row's words' colour to each
# and none to a disabled one,
# that a press on a control, or on a disabled one, never presses the row under it, that a press on the row's own words does, once, that selected words
# in a field can still be read, and that long actions beside a row's words leave the words room. Saves a picture of each theme.
param([Parameter(Mandatory)][string]$Command, [Parameter(Mandatory)][string]$ProcessName, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
. "$PSScriptRoot\uia.ps1"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, WindowsBase
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class OuroMouse {
  [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  public static void To(int x, int y) { mouse_event(0x8001, (uint)(x * 65535L / GetSystemMetrics(0)), (uint)(y * 65535L / GetSystemMetrics(1)), 0, UIntPtr.Zero); }
  public static void Press() { mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
"@
function Find([string]$Id) { Find-ByAutomationId (Get-OuroWindow $ProcessName) $Id }
function Box([string]$Id) {
  $e = Find $Id
  if (-not $e) { throw "No '$Id' on the filled page. $(Get-OuroWhy $ProcessName)" }
  return $e.Current.BoundingRectangle
}
function Shot($R) {
  $b = New-Object System.Drawing.Bitmap ([int]$R.Width), ([int]$R.Height)
  $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]$R.X, [int]$R.Y, 0, 0, $b.Size); $g.Dispose()
  return $b
}
# How many pixels of a picture are exactly a colour. The row's own hover shade is never its words' colour.
function Count($B, [int]$Argb) {
  $n = 0
  for ($y = 0; $y -lt $B.Height; $y++) { for ($x = 0; $x -lt $B.Width; $x++) { if ($B.GetPixel($x, $y).ToArgb() -eq $Argb) { $n++ } } }
  return $n
}
# How many pixels of one line of a picture, from (X, Y) for Length across or down, are exactly a colour.
function Line($B, [int]$X, [int]$Y, [int]$Length, [switch]$Down, [int]$Argb) {
  $n = 0
  for ($i = 0; $i -lt $Length; $i++) { if ($B.GetPixel($(if ($Down) { $X } else { $X + $i }), $(if ($Down) { $Y + $i } else { $Y })).ToArgb() -eq $Argb) { $n++ } }
  return $n
}
function Light($C) {
  $l = foreach ($v in $C.R, $C.G, $C.B) { $s = $v / 255; if ($s -le 0.04045) { $s / 12.92 } else { [Math]::Pow(($s + 0.055) / 1.055, 2.4) } }
  return 0.2126 * $l[0] + 0.7152 * $l[1] + 0.0722 * $l[2]
}
# The selected words' best contrast with the colour most of the selection is.
function Contrast($B) {
  $seen = @{}
  for ($y = 0; $y -lt $B.Height; $y++) { for ($x = 0; $x -lt $B.Width; $x++) { $k = $B.GetPixel($x, $y).ToArgb(); $seen[$k] = 1 + $seen[$k] } }
  $behind = Light ([System.Drawing.Color]::FromArgb(($seen.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key))
  $best = 1
  foreach ($k in $seen.Keys) { $w = Light ([System.Drawing.Color]::FromArgb($k)); $r = ([Math]::Max($w, $behind) + 0.05) / ([Math]::Min($w, $behind) + 0.05); if ($r -gt $best) { $best = $r } }
  return [Math]::Round($best, 2)
}
function Status { (Find "status").Current.Name }
function Away { [OuroMouse]::To(4, 4); Start-Sleep -Milliseconds 500 }

$result = [ordered]@{}
foreach ($theme in "light", "dark") {
  Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 800
  Start-Process -FilePath $Command -ArgumentList "--page filled --theme $theme" | Out-Null
  [void](Wait-OuroElement $ProcessName "filled.light")
  [void][OuroMouse]::SetForegroundWindow((Get-Process -Name $ProcessName | Select-Object -First 1).MainWindowHandle)
  Start-Sleep -Seconds 2
  Away
  & "$PSScriptRoot\screenshot.ps1" -Out ($Out -replace '\.json$', "-$theme.png") -ProcessName $ProcessName | Out-Null
  foreach ($row in "light", "dark") {
    # Black words on the light fill and white on the dark one, whatever the theme.
    $ink = if ($row -eq "light") { [System.Drawing.Color]::FromArgb(255, 0, 0, 0).ToArgb() } else { [System.Drawing.Color]::FromArgb(255, 255, 255, 255).ToArgb() }
    foreach ($part in "field", "select", "composer", "checkbox", "switch", "disabled") {
      $r = Box "filled.$row.$part"
      # The field's and the select's own box is their last line; the others are all control.
      $x = [int]($r.X + [Math]::Min(24, $r.Width / 2)); $y = [int]($r.Y + $r.Height - 14)
      $wide = New-Object System.Windows.Rect ($r.X - 4), ($r.Y - 4), ($r.Width + 8), ($r.Height + 8)
      Away
      $before = Shot $wide
      [OuroMouse]::To($x, $y); Start-Sleep -Milliseconds 500
      $after = Shot $wide
      $n = (Count $after $ink) - (Count $before $ink)
      $result["$theme.$row.$part.edgePixels"] = $n
      # A 2-point edge adds at least a line along the top and the bottom of the smallest control here, a 20-point box.
      if ($part -eq "disabled") { $result["$theme.$row.$part.noEdge"] = [Math]::Abs($n) -lt 10 } else { $result["$theme.$row.$part.edge"] = $n -ge 40 }
      $result["$theme.$row.$part.staysPut"] = (Box "filled.$row.$part") -eq $r
      if ($part -in "field", "select", "composer") {
        # Down the middle, clear of the words: 1 point of edge at the top and the bottom at rest, 2 under the pointer. Then each side, and the box's own colour.
        $w = $wide.Width; $h = $wide.Height; $mid = [int]($h - 26)
        $edges = foreach ($shot in $before, $after) { Line $shot ($w / 2) ($h - 62) 62 -Down -Argb $ink; Line $shot 0 $mid 10 -Argb $ink; Line $shot ($w - 10) $mid 10 -Argb $ink }
        $result["$theme.$row.$part.edges"] = $edges -join " "
        $result["$theme.$row.$part.edgeOnEverySide"] = ($edges -join " ") -eq "2 1 1 4 2 2"
        $result["$theme.$row.$part.keepsItsColour"] = $before.GetPixel($w / 2, $mid) -eq $after.GetPixel($w / 2, $mid)
      }
      [OuroMouse]::Press(); Start-Sleep -Milliseconds 500
      if ($part -eq "select") { [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 500 }
      if ($part -eq "field") {
        [System.Windows.Forms.SendKeys]::SendWait("^a"); Start-Sleep -Milliseconds 400
        # Inside the selected line, which is about 19 points high in the middle of a 44-point box, so nothing unselected is in it.
        $words = Shot (New-Object System.Windows.Rect ($r.X + 16), ($r.Y + $r.Height - 28), 70, 12)
        $words.Save(($Out -replace '\.json$', "-$theme-$row-selected.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $contrast = Contrast $words
        $result["$theme.$row.selected.contrast"] = $contrast
        $result["$theme.$row.selected.reads"] = $contrast -ge 4.5
      }
    }
    $result["$theme.$row.controlsLeaveTheRow"] = @((Status) -split " " | Where-Object { $_ -eq $row }).Count -eq 0
    $r = Box "filled.$row"
    [OuroMouse]::To([int]($r.X + $r.Width - 60), [int]($r.Y + 24)); Start-Sleep -Milliseconds 300
    [OuroMouse]::Press(); Start-Sleep -Milliseconds 500
    $result["$theme.$row.rowPressedOnce"] = @((Status) -split " " | Where-Object { $_ -eq $row }).Count -eq 1
  }
  $result["$theme.status"] = Status
}
$long = Find "filled.long-actions"
$button = $long.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition($script:Uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
# The words keep 96 points of the row, past its 16-point inset, and the button stays beside them and inside the row.
$row = $long.Current.BoundingRectangle; $act = $button.Current.BoundingRectangle
$result.longActionsLeaveRoom = $act.X -ge $row.X + 16 + 96 -and $act.Right -le $row.Right

$result | ConvertTo-Json | Set-Content -Encoding utf8 $Out
Get-Content $Out
Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
$wrong = @($result.Keys | Where-Object { $result[$_] -is [bool] -and -not $result[$_] })
if ($wrong) { Write-Host "::error::filled rows: $($wrong -join ', ')"; exit 1 }
Write-Host "behaviour filled/pointer: pass"
