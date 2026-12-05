$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -Path "$tools\Swing.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

$full = "$work\cupcake.png"   # graded cupcake with the pigtails attached (488x407)
$polyL = [int[]](0,38, 100,38, 100,166, 92,166, 92,206, 0,206)
$polyR = [int[]](410,36, 488,36, 488,172, 452,172, 436,160, 425,152, 410,146)

# masks: 0 at the hinge, 1 toward the tips, fading to 0 within 12px of any head pixel
$mL = [Swing]::Mask($full, $polyL, $polyR, 100, 20, 12, "$work\mask_pigtail_l_preview.png")
$mR = [Swing]::Mask($full, $polyL, $polyR, 410, 470, 12, "$work\mask_pigtail_r_preview.png")
[WeTex]::WriteR8Tex($mL, 488, 407, "$work\cupcake_pigtail_l.tex")
[WeTex]::WriteR8Tex($mR, 488, 407, "$work\cupcake_pigtail_r.tex")

# swing settings (UV mode, phase 0 = whole pigtail moves together)
$S = @{ ratio = 4.85; strength = 0.65; power = 1.0 }
$Ls = 2.4; $Rs = 2.0
"left  at t=1.3: " + [Swing]::Offsets(488, 407, 1.3, $Ls, $S.strength, $S.ratio)
"left  at t=3.9: " + [Swing]::Offsets(488, 407, 3.9, $Ls, $S.strength, $S.ratio)

# simulate 6 moments (both effects stacked, like WE runs them) and make a sheet of the head area
$times = 0, 1.64, 4.26, 13.3, 31, 44
$sheet = New-Object System.Drawing.Bitmap (488 * 3), (300 * 2)
$g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::FromArgb(255, 22, 24, 14))
for ($k = 0; $k -lt $times.Count; $k++) {
    [Swing]::Apply($full, $mL, "$work\sw_a.png", $times[$k], $Ls, $S.strength, $S.ratio, $S.power)
    [Swing]::Apply("$work\sw_a.png", $mR, "$work\sw_$k.png", $times[$k], $Rs, $S.strength, $S.ratio, $S.power)
    $im = [System.Drawing.Image]::FromFile("$work\sw_$k.png")
    $g.DrawImage($im, [System.Drawing.Rectangle]::new([int](($k % 3) * 488), [int]([math]::Floor($k / 3) * 300), 488, 300), [System.Drawing.Rectangle]::new(0, 0, 488, 300), [System.Drawing.GraphicsUnit]::Pixel)
    $im.Dispose()
}
$g.Dispose(); $sheet.Save("$work\swing_sheet.png"); $sheet.Dispose()
"saved"
