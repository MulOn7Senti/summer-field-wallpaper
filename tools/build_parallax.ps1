$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$decoded = Join-Path (Split-Path $tools) "decoded"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -Path "$tools\Parallax.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

$pad = 128      # foreground overscan in scene px on every side
$maskPad = 64   # same overscan at the masks' 1280x720 resolution

# 1) photo without the near-grass blades: fill under solid foreground pixels (alpha >= 200, grown by 2px);
#    the feathered top of the grass (half-transparent) keeps the real photo under it
#    smooth fill fed only by dark pixels (lum <= 60), so it reads as shadow, not a grey average with the far field
[Parallax]::FillUnder("$decoded\IMG_2104.jpg", "$proj\materials\foreground_cutout.png", "$work\IMG_2104_bg.png", "$work\fill_mask.png", 2, 7, 200, 60)

# 2) foreground grass, mirror-padded past the screen edges
[Parallax]::MirrorPad("$proj\materials\foreground_cutout.png", "$work\foreground_pad.png", $pad)

# 3) the foreground's three sway masks, padded the same way (decoded from the project's own .tex files)
foreach ($id in "bbf9ea40", "31df72d1", "ad7a0c76") {
    [WeTex]::ExtractMip0("$proj\materials\masks\foliagesway_mask_$id.tex", "$work\mask_$id.png") | Out-Null
    $nw = 0; $nh = 0
    $data = [Parallax]::MirrorPadR8("$work\mask_$id.png", $maskPad, [ref]$nw, [ref]$nh)
    [WeTex]::WriteR8Tex($data, $nw, $nh, "$proj\materials\masks\fg_pad_$id.tex")
    "mask fg_pad_$id : ${nw}x${nh}"
}

# 4) install the two new images as layers (png + tex + tex-json + material + model)
$utf8 = New-Object Text.UTF8Encoding $false
$texJson = "{`n`t`"bleedtransparentcolors`" : true,`n`t`"clampuvs`" : true,`n`t`"format`" : `"rgba8888`",`n`t`"halfmip`" : true,`n`t`"nonpoweroftwo`" : true`n}"
foreach ($name in "IMG_2104_bg", "foreground_pad") {
    Copy-Item "$work\$name.png" "$proj\materials\$name.png" -Force
    [WeTex]::WritePngTex("$proj\materials\$name.png", "$proj\materials\$name.tex")
    [IO.File]::WriteAllText("$proj\materials\$name.tex-json", $texJson, $utf8)
    $mat = "{`n`t`"passes`" : `n`t[`n`t`t{`n`t`t`t`"blending`" : `"translucent`",`n`t`t`t`"combos`" : {},`n`t`t`t`"cullmode`" : `"nocull`",`n`t`t`t`"depthtest`" : `"disabled`",`n`t`t`t`"depthwrite`" : `"disabled`",`n`t`t`t`"shader`" : `"genericimage4`",`n`t`t`t`"textures`" : [ `"$name`" ]`n`t`t}`n`t]`n}"
    [IO.File]::WriteAllText("$proj\materials\$name.json", $mat, $utf8)
    [IO.File]::WriteAllText("$proj\models\$name.json", "{`n`t`"autosize`" : true,`n`t`"material`" : `"materials/$name.json`"`n}", $utf8)
    [WeTex]::ExtractMip0("$proj\materials\$name.tex", "$work\$name.roundtrip.png") | Out-Null
    if ((Get-FileHash "$proj\materials\$name.png").Hash -ne (Get-FileHash "$work\$name.roundtrip.png").Hash) { throw "tex round-trip mismatch for $name" }
    $im = [System.Drawing.Image]::FromFile("$proj\materials\$name.png"); "$name : $($im.Width)x$($im.Height)"; $im.Dispose()
}
