$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
$utf8 = New-Object Text.UTF8Encoding $false
$texJson = "{`n`t`"bleedtransparentcolors`" : true,`n`t`"clampuvs`" : true,`n`t`"format`" : `"rgba8888`",`n`t`"halfmip`" : true,`n`t`"nonpoweroftwo`" : true`n}"

# layer name -> built image
$layers = [ordered]@{ "cupcake" = "$work\cupcake_main.png"; "pigtail_left" = "$work\pigtail_left.png"; "pigtail_right" = "$work\pigtail_right.png" }
foreach ($name in $layers.Keys) {
    Copy-Item $layers[$name] "$proj\materials\$name.png" -Force
    [WeTex]::WritePngTex("$proj\materials\$name.png", "$proj\materials\$name.tex")
    [IO.File]::WriteAllText("$proj\materials\$name.tex-json", $texJson, $utf8)
    $mat = "{`n`t`"passes`" : `n`t[`n`t`t{`n`t`t`t`"blending`" : `"translucent`",`n`t`t`t`"combos`" : {},`n`t`t`t`"cullmode`" : `"nocull`",`n`t`t`t`"depthtest`" : `"disabled`",`n`t`t`t`"depthwrite`" : `"disabled`",`n`t`t`t`"shader`" : `"genericimage4`",`n`t`t`t`"textures`" : [ `"$name`" ]`n`t`t}`n`t]`n}"
    [IO.File]::WriteAllText("$proj\materials\$name.json", $mat, $utf8)
    $model = "{`n`t`"autosize`" : true,`n`t`"material`" : `"materials/$name.json`"`n}"
    [IO.File]::WriteAllText("$proj\models\$name.json", $model, $utf8)
    [WeTex]::ExtractMip0("$proj\materials\$name.tex", "$work\$name.roundtrip.png") | Out-Null
    if ((Get-FileHash "$proj\materials\$name.png").Hash -ne (Get-FileHash "$work\$name.roundtrip.png").Hash) { throw "tex round-trip mismatch for $name" }
    Add-Type -AssemblyName System.Drawing
    $im = [System.Drawing.Image]::FromFile("$proj\materials\$name.png"); "$name : $($im.Width)x$($im.Height)"; $im.Dispose()
}
