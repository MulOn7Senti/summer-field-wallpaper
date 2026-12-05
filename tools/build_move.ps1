$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -Path "$tools\Swing.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\Parallax.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing
$utf8 = New-Object Text.UTF8Encoding $false
$texJson = "{`n`t`"bleedtransparentcolors`" : true,`n`t`"clampuvs`" : true,`n`t`"format`" : `"rgba8888`",`n`t`"halfmip`" : true,`n`t`"nonpoweroftwo`" : true`n}"

function Install-Layer($name, $png) {
    Copy-Item $png "$proj\materials\$name.png" -Force
    [WeTex]::WritePngTex("$proj\materials\$name.png", "$proj\materials\$name.tex")
    [IO.File]::WriteAllText("$proj\materials\$name.tex-json", $texJson, $utf8)
    $mat = "{`n`t`"passes`" : `n`t[`n`t`t{`n`t`t`t`"blending`" : `"translucent`",`n`t`t`t`"combos`" : {},`n`t`t`t`"cullmode`" : `"nocull`",`n`t`t`t`"depthtest`" : `"disabled`",`n`t`t`t`"depthwrite`" : `"disabled`",`n`t`t`t`"shader`" : `"genericimage4`",`n`t`t`t`"textures`" : [ `"$name`" ]`n`t`t}`n`t]`n}"
    [IO.File]::WriteAllText("$proj\materials\$name.json", $mat, $utf8)
    [IO.File]::WriteAllText("$proj\models\$name.json", "{`n`t`"autosize`" : true,`n`t`"material`" : `"materials/$name.json`"`n}", $utf8)
    [WeTex]::ExtractMip0("$proj\materials\$name.tex", "$work\$name.roundtrip.png") | Out-Null
    if ((Get-FileHash "$proj\materials\$name.png").Hash -ne (Get-FileHash "$work\$name.roundtrip.png").Hash) { throw "tex round-trip mismatch for $name" }
    $im = [System.Drawing.Image]::FromFile("$proj\materials\$name.png"); "$name : $($im.Width)x$($im.Height)"; $im.Dispose()
}

# 1) cupcake back in one piece (pigtails attached), swing done inside the layer by two masked UV sways
Install-Layer "cupcake" "$work\cupcake.png"
$polyL = [int[]](0,38, 100,38, 100,166, 92,166, 92,206, 0,206)
$polyR = [int[]](410,36, 488,36, 488,172, 452,172, 436,160, 425,152, 410,146)
$mL = [Swing]::Mask("$work\cupcake.png", $polyL, $polyR, 100, 20, 12, [NullString]::Value)
$mR = [Swing]::Mask("$work\cupcake.png", $polyL, $polyR, 410, 470, 12, [NullString]::Value)
[WeTex]::WriteR8Tex($mL, 488, 407, "$proj\materials\masks\cupcake_pigtail_l.tex")
[WeTex]::WriteR8Tex($mR, 488, 407, "$proj\materials\masks\cupcake_pigtail_r.tex")
"masks cupcake_pigtail_l/r : 488x407"

# 2) background photo, mirror-padded so it can move too
$bgPad = 96; $bgMaskPad = 48   # masks are half resolution (1280x720)
[Parallax]::MirrorPad("$work\IMG_2104_bg.png", "$work\IMG_2104_bgpad.png", $bgPad)
Install-Layer "IMG_2104_bgpad" "$work\IMG_2104_bgpad.png"
foreach ($id in "bbf9ea40", "31df72d1", "ad7a0c76") {
    [WeTex]::ExtractMip0("$proj\materials\masks\foliagesway_mask_$id.tex", "$work\mask_$id.png") | Out-Null
    $nw = 0; $nh = 0
    $data = [Parallax]::MirrorPadR8("$work\mask_$id.png", $bgMaskPad, [ref]$nw, [ref]$nh)
    [WeTex]::WriteR8Tex($data, $nw, $nh, "$proj\materials\masks\bg_pad_$id.tex")
    "mask bg_pad_$id : ${nw}x${nh}"
}
