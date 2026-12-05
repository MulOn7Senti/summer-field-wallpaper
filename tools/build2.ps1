$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$photo = Join-Path (Split-Path $tools) "decoded\IMG_2104.jpg"

# 1. sky/tree cutout (same as before), then replace the field part with near-grass-only
[Fg]::BuildForeground($photo, "$work\fg_trees.png", "$work\mask_trees.png", 125, 175, 105, 2)
# fieldTop, yStart, litT, win, smooth, tipH, ramp, keyLo, keyHi
[Fg]::ApplyNearGrass("$work\fg_trees.png", $photo, "$work\foreground_cutout.png", "$work\mask_debug.png", 860, 1000, 22, 40, 30, 140, 12, 16, 34)

# 2. test PNG: warm white "TEST" (ARGB 0xF0FFF4E0), sized for the circled spot
$size = [Fg]::MakeTextPng("TEST", "Segoe UI Black", 260, 0xF0FFF4E0 -bor 0, "$work\test_png.png", 8)
"test_png size: $size"
$tw, $th = $size.Split(' ') | ForEach-Object { [int]$_ }
$cx = 1740; $bottom = 1190
$lx = [int]($cx - $tw / 2); $ly = [int]($bottom - $th)
"test_png top-left (image coords): $lx, $ly"
"test_png origin (scene coords, y up): $($lx + $tw / 2) $(1440 - ($ly + $th / 2))"

# 3. preview composite + crops
[Fg]::Composite($photo, "$work\test_png.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview.png")
[Fg]::Crop("$work\preview.png", 1250, 820, 1000, 600, "$work\preview_zoom.png")
[Fg]::Crop("$work\mask_debug.png", 0, 820, 2560, 620, "$work\mask_zoom.png")


