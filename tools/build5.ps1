$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$photo = Join-Path (Split-Path $tools) "decoded\IMG_2104.jpg"
$cupSrc = "C:\Users\krist\AppData\Local\Temp\claude\29abb69cf93759cc\f3f557b5-0ee9-4a6e-a438-0d82582c9f3b\images\2.png"

# ungraded copy at the same size as the installed one (448x367 incl. padding)
[Fg]::ScaleToPng($cupSrc, "$work\cupcake_flat.png", 440, 4) | Out-Null

# exposure, tint RGB, desat, bottomDark, sideDark, lightX, lightY (toward sun: up-left), rim RGB, rimStrength, rimDist, grain
[Fg]::Grade("$work\cupcake_flat.png", "$work\cupcake.png", 0.62, 1.0, 0.84, 0.64, 0.06, 0.35, 0.30, -0.85, -0.55, 255, 190, 105, 0.85, 12, 4)

# preview at the user's position (scene origin 1554.40161 400.31796)
$lx = [int](1554.40161 - 224); $ly = [int]((1440 - 400.31796) - 183.5)
[Fg]::Composite($photo, "$work\cupcake.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview_graded.png")
[Fg]::Crop("$work\preview_graded.png", $lx - 260, $ly - 120, 968, 560, "$work\preview_graded_zoom.png")
[Fg]::Composite($photo, "$work\cupcake_flat.png", $lx, $ly, "$work\foreground_cutout.png", "$work\preview_flat.png")
[Fg]::Crop("$work\preview_flat.png", $lx - 260, $ly - 120, 968, 560, "$work\preview_flat_zoom.png")

