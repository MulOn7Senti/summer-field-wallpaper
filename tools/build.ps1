$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
New-Item -ItemType Directory -Force $work | Out-Null
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$photo = Join-Path (Split-Path $tools) "decoded\IMG_2104.jpg"

# 1. foreground cutout (seedLum, softHi, softLo, band)
[Fg]::BuildForeground($photo, "$work\foreground_cutout.png", "$work\mask_debug.png", 125, 175, 105, 2)

# 2. test PNG: dark blue "TEST" (ARGB 0xEB1F2A5A)
$size = [Fg]::MakeTextPng("TEST", "Segoe UI Black", 400, 0xEB1F2A5A -bor 0, "$work\test_png.png", 8)
"test_png size: $size"
$tw, $th = $size.Split(' ') | ForEach-Object { [int]$_ }

# place it: centered at x=680, bottom of the glyphs at y=790 (image coords, y down)
$cx = 720; $bottom = 775
$lx = [int]($cx - $tw / 2); $ly = [int]($bottom - $th)
"test_png top-left (image coords): $lx, $ly"
"test_png origin (scene coords, y up): $($lx + $tw / 2) $(1440 - ($ly + $th / 2))"

# 3. preview composite + zoomed crops
[Fg]::Composite($photo, "$work\test_png.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview.png")
[Fg]::Crop("$work\preview.png", 300, 520, 900, 300, "$work\preview_zoom.png")
[Fg]::Crop("$work\mask_debug.png", 0, 300, 2560, 700, "$work\mask_zoom.png")

