param([string]$tag = "sim")
# Composite the three layers the way WE places them (measured model) for the mouse in two opposite
# corners, reading origin/size/depth from scene.json. Sway is ignored.
# shift = depth * (0.5*(origin - centre) + 0.25*(0.5 - mouse)*(2560,1440)); image-down y.
$ErrorActionPreference = 'Stop'
$work = Join-Path (Split-Path $PSScriptRoot) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
Add-Type -AssemblyName System.Drawing
$scene = Get-Content "$proj\scene.json" -Raw | ConvertFrom-Json
$tex = @{ 16 = "IMG_2104_bgpad"; 210 = "cupcake"; 200 = "foreground_pad" }
$layers = foreach ($id in 16, 210, 200) {
    $o = $scene.objects | Where-Object { $_.id -eq $id }
    $org = $o.origin.Split(' ') | ForEach-Object { [double]$_ }
    $sz = $o.size.Split(' ') | ForEach-Object { [double]$_ }
    $d = $o.parallaxDepth.Split(' ') | ForEach-Object { [double]$_ }
    @{ img = [System.Drawing.Image]::FromFile("$proj\materials\$($tex[$id]).png"); cx = $org[0]; cy = 1440 - $org[1]; w = $sz[0]; h = $sz[1]; dx = $d[0]; dy = $d[1] }
}
foreach ($st in @(@{ n = "tl"; u = 0; v = 0 }, @{ n = "br"; u = 1; v = 1 })) {
    $mx = 0.25 * (0.5 - $st.u) * 2560; $my = 0.25 * (0.5 - $st.v) * 1440
    $bmp = New-Object System.Drawing.Bitmap 2560, 1440
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::Magenta)
    $g.InterpolationMode = 'HighQualityBilinear'
    foreach ($L in $layers) {
        $sx = $L.dx * (0.5 * ($L.cx - 1280) + $mx); $sy = $L.dy * (0.5 * ($L.cy - 720) + $my)
        $g.DrawImage($L.img, [System.Drawing.RectangleF]::new($L.cx + $sx - $L.w / 2, $L.cy + $sy - $L.h / 2, $L.w, $L.h))
    }
    $g.Dispose(); $bmp.Save("$work\${tag}_$($st.n).png"); $bmp.Dispose()
}
foreach ($L in $layers) { $L.img.Dispose() }
"saved ${tag}_tl / ${tag}_br"
