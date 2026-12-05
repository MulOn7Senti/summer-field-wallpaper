$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
$work = Join-Path (Split-Path $tools) "build"
if (-not ("Cap" -as [type])) { Add-Type -Path "$tools\Cap.cs" -ReferencedAssemblies System.Drawing }
if (-not ("Match" -as [type])) { Add-Type -Path "$tools\Match.cs" -ReferencedAssemblies System.Drawing }
Add-Type -AssemblyName System.Windows.Forms
$we = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe"
$projJson = "C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\projects\myprojects\summer-field-edit\project.json"

$shots = @()
foreach ($pos in @(@(1240, 40), @(0, 680))) {
    & $we -control openWallpaper -file $projJson -playInWindow "cctest" -width 1280 -height 720 -x $pos[0] -y $pos[1] -borderless
    $h = [IntPtr]::Zero
    for ($i = 0; $i -lt 40 -and $h -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 250; $h = [Cap]::Find("cctest") }
    Start-Sleep -Seconds 5
    for ($k = 0; $k -lt 3; $k++) {
        $c = [System.Windows.Forms.Cursor]::Position
        $f = "$work\we_p$($pos[0])_$k.png"
        $null = [Cap]::Grab($h, $f)
        $shots += [pscustomobject]@{ file = $f; wx = $pos[0]; wy = $pos[1]; cx = $c.X; cy = $c.Y }
        Start-Sleep -Milliseconds 1500
    }
    & $we -control closeWallpaper -location "cctest"
    Start-Sleep -Seconds 2
}

# measure the photo layer (depth 0.1) in each capture: exact template, so the fit is sharp
[Match]::zncc = $true
foreach ($sh in $shots) {
    $im = [System.Drawing.Image]::FromFile($sh.file); $W = $im.Width; $H = $im.Height; $im.Dispose()
    $s = [math]::Max($W / 2560, $H / 1440)
    $px = (100 - 1280) * $s + $W / 2; $py = (560 - 720) * $s + $H / 2
    $r = [Match]::Find($sh.file, "$work\t_photo.png", $s, $s, 1, [int]$px - 60, [int]$px + 61, [int]$py - 40, [int]$py + 41, 0, 260).Split(' ')
    "window ({0},{1}) {2}x{3} cursor ({4},{5}) cursor-in-window ({6},{7}) photo shift scene px dx {8:0.0} dy {9:0.0} zncc {10}" -f $sh.wx, $sh.wy, $W, $H, $sh.cx, $sh.cy, ($sh.cx - $sh.wx), ($sh.cy - $sh.wy), (([int]$r[1] - $px) / $s), (([int]$r[2] - $py) / $s), $r[4]
}
