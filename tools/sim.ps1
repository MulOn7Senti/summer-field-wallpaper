param([double]$strength = 0.7, [double]$speed = 1.5)
$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing
$mask = [IO.File]::ReadAllBytes("$work\hair_mask.r8")
$times = 0, 1.1, 2.3, 3.6
$frames = @()
foreach ($t in $times) {
    $f = "$work\sway_t$t.png"
    [Fg]::SimulateSway("$work\cupcake.png", $mask, $f, $t, $speed, $strength, 0.5, 1.0, 0.3)
    $frames += $f
}
# contact sheet on the scene's dark-grass color
$first = [System.Drawing.Image]::FromFile($frames[0]); $w = $first.Width; $h = $first.Height; $first.Dispose()
$sheet = New-Object System.Drawing.Bitmap ($w * 2), ($h * 2)
$g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::FromArgb(255, 22, 24, 14))
for ($k = 0; $k -lt 4; $k++) { $im = [System.Drawing.Image]::FromFile($frames[$k]); $g.DrawImage($im, ($k % 2) * $w, [math]::Floor($k / 2) * $h, $w, $h); $im.Dispose() }
$g.Dispose(); $sheet.Save("$work\sway_sheet.png"); $sheet.Dispose()
# how far do pixels actually move? compare frame t=1.1 vs t=2.3 alpha edges
"strength $strength speed $speed -> amp0 = $([math]::Round($strength*$strength*0.005, 5)), max x shift ~ $([math]::Round((1/((472/391)*0.3)) * $strength*$strength*0.005 * 2.5 * 472, 1)) px"
