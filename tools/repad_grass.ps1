$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -Path "$tools\Parallax.cs" -ReferencedAssemblies System.Drawing
Add-Type -Path "$tools\WeTex.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

# measured in WE: a centred layer slides up to depth*320 px sideways (mouse at a screen edge); grass at 0.45 -> 144 px
$pad = 176; $maskPad = 88
[Parallax]::MirrorPad("$proj\materials\foreground_cutout.png", "$work\foreground_pad.png", $pad)
Copy-Item "$work\foreground_pad.png" "$proj\materials\foreground_pad.png" -Force
[WeTex]::WritePngTex("$proj\materials\foreground_pad.png", "$proj\materials\foreground_pad.tex")
[WeTex]::ExtractMip0("$proj\materials\foreground_pad.tex", "$work\foreground_pad.roundtrip.png") | Out-Null
if ((Get-FileHash "$proj\materials\foreground_pad.png").Hash -ne (Get-FileHash "$work\foreground_pad.roundtrip.png").Hash) { throw "round-trip mismatch" }
$im = [System.Drawing.Image]::FromFile("$proj\materials\foreground_pad.png"); "foreground_pad : $($im.Width)x$($im.Height)"; $im.Dispose()
foreach ($id in "bbf9ea40", "31df72d1", "ad7a0c76") {
    [WeTex]::ExtractMip0("$proj\materials\masks\foliagesway_mask_$id.tex", "$work\mask_$id.png") | Out-Null
    $nw = 0; $nh = 0
    $data = [Parallax]::MirrorPadR8("$work\mask_$id.png", $maskPad, [ref]$nw, [ref]$nh)
    [WeTex]::WriteR8Tex($data, $nw, $nh, "$proj\materials\masks\fg_pad_$id.tex")
    "mask fg_pad_$id : ${nw}x${nh}"
}
