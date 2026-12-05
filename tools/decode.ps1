$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
$out = Join-Path (Split-Path $tools) "decoded"
New-Item -ItemType Directory -Force $out | Out-Null
[WeTex]::ExtractMip0("$proj\materials\IMG_2104.tex", "$out\IMG_2104.jpg")
foreach ($m in Get-ChildItem "$proj\materials\masks\*.tex") {
    [WeTex]::ExtractMip0($m.FullName, (Join-Path $out ($m.BaseName + ".png")))
}
# sanity check: re-read the reference editor-made tex
$ref = Get-ChildItem (Split-Path $proj) -Directory | Where-Object { $_.Name -like 'kuvat*_2026-' } | Select-Object -First 1
$refTex = Get-ChildItem -LiteralPath (Join-Path $ref.FullName 'materials') -Filter *.tex | Select-Object -First 1
[WeTex]::ExtractMip0($refTex.FullName, "$out\reference.png")
Get-ChildItem $out | Select-Object Name, Length
