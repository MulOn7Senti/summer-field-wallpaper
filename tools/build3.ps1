$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$photo = Join-Path (Split-Path $tools) "decoded\IMG_2104.jpg"
$cupSrc = "C:\Users\krist\AppData\Local\Temp\claude\29abb69cf93759cc\f3f557b5-0ee9-4a6e-a438-0d82582c9f3b\images\2.png"

# 1. foreground = sunlit near grass only (fieldTop 0 drops the tree line; tip zone never above row 955)
#    fieldTop, yStart, litT, win, smooth, tipH, ramp, keyLo, keyHi, tipFloor
[Fg]::ApplyNearGrass("$work\fg_trees.png", $photo, "$work\foreground_cutout.png", "$work\mask_debug.png", 0, 1000, 22, 40, 30, 110, 12, 20, 40, 955)

# 2. the cupcake, cropped to its visible pixels and scaled
$info = [Fg]::ScaleToPng($cupSrc, "$work\cupcake.png", 440, 4)
"cupcake: $info"
$tw, $th = ($info.Split(' ')[0..1]) | ForEach-Object { [int]$_ }
$cx = 1740; $bottom = 1165
$lx = [int]($cx - $tw / 2); $ly = [int]($bottom - $th)
"cupcake top-left (image coords): $lx, $ly"
"cupcake origin (scene coords, y up): $($lx + $tw / 2) $(1440 - ($ly + $th / 2))"

# 3. preview
[Fg]::Composite($photo, "$work\cupcake.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview.png")
[Fg]::Crop("$work\preview.png", 1340, 720, 800, 560, "$work\preview_zoom.png")

