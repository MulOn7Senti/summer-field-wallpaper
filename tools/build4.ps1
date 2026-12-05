$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$photo = Join-Path (Split-Path $tools) "decoded\IMG_2104.jpg"

# near grass only, tip zone below row 955, only blades connected to the grass mass
#    fieldTop, yStart, litT, win, smooth, tipH, ramp, keyLo, keyHi, tipFloor, connectedTips
[Fg]::ApplyNearGrass("$work\fg_trees.png", $photo, "$work\foreground_cutout.png", "$work\mask_debug.png", 0, 1000, 22, 40, 30, 110, 12, 24, 40, 955, $true)

# preview at the position the user dragged it to (scene origin 1554.40161 400.31796, 448x367)
$lx = [int](1554.40161 - 224); $ly = [int]((1440 - 400.31796) - 183.5)
[Fg]::Composite($photo, "$work\cupcake.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview_moved.png")
[Fg]::Crop("$work\preview_moved.png", $lx - 60, $ly - 20, 568, 420, "$work\preview_moved_zoom.png")
