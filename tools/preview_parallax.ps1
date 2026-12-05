$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$decoded = Join-Path (Split-Path $tools) "decoded"
$mat = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit\materials"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\Seam.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

function Compose($photo, $fg, $fgX, $fgY, $cx, $cy, $out) {
    [Fg]::Overlay($photo, "$mat\cupcake.png", 1310 + $cx, 836 + $cy, "$work\pv_a.png")
    [Fg]::Overlay("$work\pv_a.png", "$mat\pigtail_left.png", 1310 + $cx, 832 + $cy, "$work\pv_b.png")
    [Fg]::Overlay("$work\pv_b.png", "$mat\pigtail_right.png", 1715 + $cx, 830 + $cy, "$work\pv_c.png")
    [Fg]::Overlay("$work\pv_c.png", $fg, $fgX, $fgY, $out)
}

# the current wallpaper at rest vs the new layers at rest
Compose "$decoded\IMG_2104.jpg" "$mat\foreground_cutout.png" 0 0 0 0 "$work\pv_old_rest.png"
Compose "$mat\IMG_2104_bg.png" "$mat\foreground_pad.png" -128 -128 0 0 "$work\pv_rest.png"
"rest, new vs current: " + [Seam]::Diff("$work\pv_rest.png", "$work\pv_old_rest.png", 24)

# mouse pushed around: grass (depth 0.7) moves 60px, cupcake (depth 0.3) 26px, photo (depth 0) stays
$states = @(
    @{ n = "left";  gx = -60; gy = 0;   cx = -26; cy = 0 },
    @{ n = "right"; gx = 60;  gy = 0;   cx = 26;  cy = 0 },
    @{ n = "up";    gx = 0;   gy = -30; cx = 0;   cy = -13 },
    @{ n = "down";  gx = 0;   gy = 30;  cx = 0;   cy = 13 })
foreach ($s in $states) { Compose "$mat\IMG_2104_bg.png" "$mat\foreground_pad.png" (-128 + $s.gx) (-128 + $s.gy) $s.cx $s.cy "$work\pv_$($s.n).png" }

# sheet: 3x2 crops around the cupcake and the grass line (900x700 at 0.6)
$names = "old_rest", "rest", "left", "right", "up", "down"
$labels = "current (no parallax)", "new, at rest", "mouse left", "mouse right", "mouse up", "mouse down"
$cw = 540; $ch = 420
$sheet = New-Object System.Drawing.Bitmap ($cw * 3 + 20), ($ch * 2 + 10)
$g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::Black); $g.InterpolationMode = 'HighQualityBicubic'
$font = New-Object System.Drawing.Font "Segoe UI", 13
for ($k = 0; $k -lt 6; $k++) {
    $im = [System.Drawing.Image]::FromFile("$work\pv_$($names[$k]).png")
    $dx = ($k % 3) * ($cw + 10); $dy = [math]::Floor($k / 3) * ($ch + 10)
    $g.DrawImage($im, [System.Drawing.Rectangle]::new([int]$dx, [int]$dy, $cw, $ch), [System.Drawing.Rectangle]::new(1150, 700, 900, 700), [System.Drawing.GraphicsUnit]::Pixel)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 0, 0, 0))), [float]$dx, [float]$dy, 230, 26)
    $g.DrawString($labels[$k], $font, [System.Drawing.Brushes]::White, [float]($dx + 4), [float]($dy + 2))
    $im.Dispose()
}
$g.Dispose(); $sheet.Save("$work\parallax_sheet.png"); $sheet.Dispose()

# full-frame view of the most extreme state, to check the screen edges
$im = [System.Drawing.Image]::FromFile("$work\pv_left.png"); $full = New-Object System.Drawing.Bitmap 1280, 720
$g = [System.Drawing.Graphics]::FromImage($full); $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($im, 0, 0, 1280, 720); $g.Dispose(); $im.Dispose()
$full.Save("$work\parallax_full_left.png"); $full.Dispose()
"saved"
