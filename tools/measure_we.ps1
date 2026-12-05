param([string]$shot)
$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
$proj = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit"
if (-not ("Match" -as [type])) { Add-Type -Path "$tools\Match.cs" -ReferencedAssemblies System.Drawing }
if (-not ("Fg" -as [type])) { Add-Type -Path "$tools\Fg.cs" -ReferencedAssemblies System.Drawing }
Add-Type -AssemblyName System.Drawing
$im = [System.Drawing.Image]::FromFile($shot); $W = $im.Width; $H = $im.Height; $im.Dispose()
$s = [math]::Max($W / 2560, $H / 1440)
function ToScreen($sx, $sy) { , @((($sx - 1280) * $s + $W / 2), (($sy - 720) * $s + $H / 2)) }

# templates (scene-res crops): photo tree line + barn, grass bottom strip, cupcake face
if (-not (Test-Path "$work\t_photo.png")) {
    [Fg]::Crop("$work\IMG_2104_bg.png", 100, 560, 700, 260, "$work\t_photo.png")
    [Fg]::Crop("$proj\materials\foreground_pad.png", 128 + 300, 128 + 1280, 900, 150, "$work\t_grass.png")
}
$items = @(
    @{ n = "photo";   t = "$work\t_photo.png"; x = 100; y = 560; ty0 = 0; ty1 = 260 },
    @{ n = "grass";   t = "$work\t_grass.png"; x = 300; y = 1280; ty0 = 0; ty1 = 150 },
    @{ n = "cupcake"; t = "$work\cupcake.png"; x = 1554.40161 - 244; y = 1440 - 400.31796 - 203.5; ty0 = 70; ty1 = 230 }
)
[Match]::zncc = $true
foreach ($it in $items) {
    $p = ToScreen $it.x $it.y
    $ex = [int][math]::Round($p[0]); $ey = [int][math]::Round($p[1])
    $r = [Match]::Find($shot, $it.t, $s, $s, 1, $ex - 90, $ex + 91, $ey - 60, $ey + 61, $it.ty0, $it.ty1)
    $f = $r.Split(' ')
    $dx = ([int]$f[1] - $p[0]) / $s; $dy = ([int]$f[2] - $p[1]) / $s
    "{0,-8} rest@({1:0},{2:0}) found ({3},{4}) {5} -> shift scene px dx {6:0} dy {7:0} (screen-down +)" -f $it.n, $p[0], $p[1], $f[1], $f[2], ($f[3..4] -join ' '), $dx, $dy
}
