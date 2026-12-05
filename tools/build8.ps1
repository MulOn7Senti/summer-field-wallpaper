$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

# graded full cupcake (488x407) is the source; cut pieces from it so lighting stays continuous
$full = "$work\cupcake.png"

# left pigtail: hinge = vertical line x=100 (layer's right edge); below y=166 only x<92 (keeps side lock)
$L = @{ poly = [int[]](0,38, 100,38, 100,166, 92,166, 92,206, 0,206); rx = 0; ry = -4; rw = 100; rh = 252 }
# right tuft + ribbon tails: hinge = vertical line x=410 (layer's left edge); stops above the side lock
#   bottom edge runs through the gap between the lower ribbon tail and the side lock of hair
$R = @{ poly = [int[]](410,36, 488,36, 488,172, 452,172, 436,160, 425,152, 410,146); rx = 410; ry = -6; rw = 78; rh = 220 }

[Fg]::CutPiece($full, "$work\main_tmp.png", "$work\pigtail_left.png", $L.poly, $L.rx, $L.ry, $L.rw, $L.rh)
[Fg]::CutPiece("$work\main_tmp.png", "$work\cupcake_main.png", "$work\pigtail_right.png", $R.poly, $R.rx, $R.ry, $R.rw, $R.rh)

# no butt joints (they showed a 1px seam in WE): each pigtail overlaps the head by 5 columns past its hinge,
# 2 solid then fading out, so its edge blends into identical hair; the hinge edge of the quad is the new outer column
Add-Type -Path "$tools\Seam.cs" -ReferencedAssemblies System.Drawing
$feather = [double[]](1.0, 1.0, 0.75, 0.5, 0.25)
[Seam]::ExtendPiece("$work\pigtail_left.png", $full, "$work\pigtail_left.png", $L.rx, $L.ry, $true, 38, 166, $feather, 250)
[Seam]::ExtendPiece("$work\pigtail_right.png", $full, "$work\pigtail_right.png", $R.rx, $R.ry, $false, 36, 150, $feather, 250)
# where the right piece's bottom diagonal starts (x 410-414, y ~146) it still cuts through solid hair: keep hair under it
"underlay right diagonal start: " + [Seam]::UnderlayRect("$work\cupcake_main.png", $full, "$work\cupcake_main.png", 410, 420, 140, 156, 250) + " px"
$L.rw += $feather.Length
$R.rx -= $feather.Length; $R.rw += $feather.Length
# the step under the left pigtail (x 92 / y 166) is not on the hinge: keep solid head hair underneath it instead
"underlay left step: " + [Seam]::UnderlayRect("$work\cupcake_main.png", $full, "$work\cupcake_main.png", 86, 100, 156, 206, 250) + " px"
"left piece: rx $($L.rx) rw $($L.rw)   right piece: rx $($R.rx) rw $($R.rw)"

# swing settings (vertex mode): strength, speed, phase (5.88 => no resting tilt), direction weights
$Ls = @{ strength = 0.09; speed = 2.4 }
$Rs = @{ strength = 0.10; speed = 2.0 }
$phase = 5.88

# simulate 6 moments and assemble main + both pieces, on dark-grass background, 2x zoom of the head area
$times = 0, 1.3, 2.6, 3.9, 5.2, 6.5
$cellW = 488; $cellH = 260
$sheet = New-Object System.Drawing.Bitmap ($cellW * 3), ($cellH * 2)
$g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::FromArgb(255, 22, 24, 14))
for ($k = 0; $k -lt $times.Count; $k++) {
    $t = $times[$k]
    [Fg]::SimulateHinge("$work\pigtail_left.png", "$work\simL.png", $t, $Ls.speed, $Ls.strength, $phase, 0.1, 1.0, $true)
    [Fg]::SimulateHinge("$work\pigtail_right.png", "$work\simR.png", $t, $Rs.speed, $Rs.strength, $phase, 0.1, 1.0, $false)
    [Fg]::Overlay("$work\cupcake_main.png", "$work\simL.png", $L.rx, $L.ry, "$work\sim_a.png")
    [Fg]::Overlay("$work\sim_a.png", "$work\simR.png", $R.rx, $R.ry, "$work\sim_frame_$k.png")
    $im = [System.Drawing.Image]::FromFile("$work\sim_frame_$k.png")
    $dst = [System.Drawing.Rectangle]::new([int](($k % 3) * $cellW), [int]([math]::Floor($k / 3) * $cellH), $cellW, $cellH)
    $srcR = [System.Drawing.Rectangle]::new(0, 0, $cellW, $cellH)
    $g.DrawImage($im, $dst, $srcR, [System.Drawing.GraphicsUnit]::Pixel)
    $im.Dispose()
}
$g.Dispose(); $sheet.Save("$work\hinge_sheet.png"); $sheet.Dispose()

# rest pose must equal the original exactly
[Fg]::Overlay("$work\cupcake_main.png", "$work\pigtail_left.png", $L.rx, $L.ry, "$work\rest_a.png")
[Fg]::Overlay("$work\rest_a.png", "$work\pigtail_right.png", $R.rx, $R.ry, "$work\rest.png")
$a = New-Object System.Drawing.Bitmap "$work\rest.png"; $b = New-Object System.Drawing.Bitmap $full
$maxd = 0; for ($y = 0; $y -lt $b.Height; $y += 2) { for ($x = 0; $x -lt $b.Width; $x += 2) { $p = $a.GetPixel($x, $y); $q = $b.GetPixel($x, $y); if ($q.A -gt 0) { $d = [math]::Abs($p.R - $q.R) + [math]::Abs($p.G - $q.G) + [math]::Abs($p.B - $q.B) + [math]::Abs($p.A - $q.A); if ($d -gt $maxd) { $maxd = $d } } } }
$a.Dispose(); $b.Dispose()
"rest pose vs original max diff: $maxd"

