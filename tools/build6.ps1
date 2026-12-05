$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$cupSrc = "C:\Users\krist\AppData\Local\Temp\claude\29abb69cf93759cc\f3f557b5-0ee9-4a6e-a438-0d82582c9f3b\images\2.png"

# same 440px-wide cupcake, but 16px transparent padding so swaying tips are not clipped (472x391 total)
[Fg]::ScaleToPng($cupSrc, "$work\cupcake_flat.png", 440, 16)
[Fg]::Grade("$work\cupcake_flat.png", "$work\cupcake.png", 0.62, 1.0, 0.84, 0.64, 0.06, 0.35, 0.30, -0.85, -0.55, 255, 190, 105, 0.85, 12, 4)

# hair mask: baseW, reach (px beyond hair), faceFade (px)
$raw = New-Object 'byte[][]' 1
[Fg]::BuildHairMask("$work\cupcake_flat.png", "$work\hair_mask.png", "$work\hair_mask_debug.png", $raw, 0.15, 12, 14)
[IO.File]::WriteAllBytes("$work\hair_mask.r8", $raw[0])
