$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing
$cupSrc = "C:\Users\krist\AppData\Local\Temp\claude\29abb69cf93759cc\f3f557b5-0ee9-4a6e-a438-0d82582c9f3b\images\2.png"

# same 440px-wide cupcake, 24px transparent padding for a bigger swing (488x407 total)
[Fg]::ScaleToPng($cupSrc, "$work\cupcake_flat.png", 440, 24)
[Fg]::Grade("$work\cupcake_flat.png", "$work\cupcake.png", 0.62, 1.0, 0.84, 0.64, 0.06, 0.35, 0.30, -0.85, -0.55, 255, 190, 105, 0.85, 12, 4)

# hair mask: baseW, reach (px beyond hair), faceFade (px)
$raw = New-Object 'byte[][]' 1
[Fg]::BuildHairMask("$work\cupcake_flat.png", "$work\hair_mask.png", "$work\hair_mask_debug.png", $raw, 0.15, 18, 20)
[IO.File]::WriteAllBytes("$work\hair_mask.r8", $raw[0])

# motion check with the new settings: frames half a fast-period apart (pi / speed seconds)
$strength = 0.9; $speed = 1.5; $ratio = 0.2
$mask = $raw[0]
foreach ($t in 0.0, 2.09) { [Fg]::SimulateSway("$work\cupcake.png", $mask, "$work\sway_a_$t.png", $t, $speed, $strength, 0.5, 1.0, $ratio) }
$perUnit = (1 / ((488 / 407) * $ratio)) * $strength * $strength * 0.005 * 488
"horizontal swing per sine unit at full mask: $([math]::Round($perUnit, 1)) px (fast wave +-1 unit every $([math]::Round(2*[math]::PI/$speed,1)) s, plus slow drift)"
