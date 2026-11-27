# Generates mod\ModIcon.png and mod\ModPreview.png (shown in the game's mod list).
# Run from the repo root:  powershell -ExecutionPolicy Bypass -File tools\make-art.ps1
param([string]$OutDir = (Join-Path $PSScriptRoot "..\mod"))

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"

function New-Color([int]$r, [int]$g, [int]$b, [int]$a = 255) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }

function Draw-Radar([System.Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$r) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

    # drop shadow
    for ($i = 12; $i -ge 1; $i--) {
        $a = [int](10 * (13 - $i) / 2)
        $brush = New-Object System.Drawing.SolidBrush (New-Color 0 0 0 $a)
        $g.FillEllipse($brush, $cx - $r - $i, $cy - $r - $i + 6, 2 * ($r + $i), 2 * ($r + $i))
        $brush.Dispose()
    }

    # background
    $bg = New-Object System.Drawing.SolidBrush (New-Color 9 12 20 235)
    $g.FillEllipse($bg, $cx - $r, $cy - $r, 2 * $r, 2 * $r)

    # explored ground + terrain, clipped to the disc
    $clip = New-Object System.Drawing.Drawing2D.GraphicsPath
    $clip.AddEllipse($cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $g.SetClip($clip)
    $ground = New-Object System.Drawing.SolidBrush (New-Color 46 61 80 230)
    $rand = New-Object System.Random 7
    for ($i = 0; $i -lt 26; $i++) {
        $a = $i / 26.0 * [Math]::PI * 2
        $d = $r * (0.15 + 0.5 * $rand.NextDouble())
        $s = $r * (0.35 + 0.3 * $rand.NextDouble())
        $g.FillEllipse($ground, $cx + [Math]::Cos($a) * $d - $s / 2, $cy + [Math]::Sin($a) * $d - $s / 2, $s, $s)
    }
    $wall = New-Object System.Drawing.SolidBrush (New-Color 17 21 30 240)
    $edge = New-Object System.Drawing.Pen (New-Color 116 132 158 245), ([float]($r * 0.025))
    foreach ($b in @(@(-0.45, -0.2, 0.22, 0.34), @(0.3, 0.25, 0.3, 0.18), @(0.05, -0.55, 0.16, 0.16), @(-0.2, 0.45, 0.18, 0.12))) {
        $x = $cx + $b[0] * $r; $y = $cy + $b[1] * $r; $w = $b[2] * $r; $h = $b[3] * $r
        $g.FillEllipse($wall, $x, $y, $w, $h)
        $g.DrawEllipse($edge, $x, $y, $w, $h)
    }
    $ring = New-Object System.Drawing.Pen (New-Color 255 255 255 22), ([float]([Math]::Max(1, $r * 0.012)))
    $g.DrawEllipse($ring, $cx - $r / 2, $cy - $r / 2, $r, $r)
    $g.ResetClip()

    # frame
    $frame = New-Object System.Drawing.Pen (New-Color 222 198 146 240), ([float]($r * 0.05))
    $g.DrawEllipse($frame, $cx - $r * 0.955, $cy - $r * 0.955, 2 * $r * 0.955, 2 * $r * 0.955)

    # icons
    function Diamond($x, $y, $s, $color) {
        $pts = @(
            (New-Object System.Drawing.PointF $x, ($y - $s)),
            (New-Object System.Drawing.PointF ($x + $s), $y),
            (New-Object System.Drawing.PointF $x, ($y + $s)),
            (New-Object System.Drawing.PointF ($x - $s), $y))
        $outline = New-Object System.Drawing.Pen (New-Color 12 14 20 255), ([float]($s * 0.35))
        $g.DrawPolygon($outline, $pts)
        $fill = New-Object System.Drawing.SolidBrush $color
        $g.FillPolygon($fill, $pts)
    }
    function Dot($x, $y, $s, $color) {
        $outline = New-Object System.Drawing.SolidBrush (New-Color 12 14 20 255)
        $g.FillEllipse($outline, $x - $s * 1.3, $y - $s * 1.3, $s * 2.6, $s * 2.6)
        $fill = New-Object System.Drawing.SolidBrush $color
        $g.FillEllipse($fill, $x - $s, $y - $s, $s * 2, $s * 2)
    }
    function Glow($x, $y, $s, $color) {
        for ($i = 6; $i -ge 1; $i--) {
            $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb([int](22 * (7 - $i) / 3), $color))
            $g.FillEllipse($brush, $x - $s * $i / 2, $y - $s * $i / 2, $s * $i, $s * $i)
        }
    }

    Diamond ($cx + $r * 0.38) ($cy - $r * 0.32) ($r * 0.08) (New-Color 255 204 72)
    Dot ($cx - $r * 0.45) ($cy + $r * 0.2) ($r * 0.06) (New-Color 132 200 255)
    Dot ($cx + $r * 0.12) ($cy + $r * 0.5) ($r * 0.055) (New-Color 132 200 255)
    Diamond ($cx - $r * 0.15) ($cy - $r * 0.48) ($r * 0.07) (New-Color 255 128 72)
    Dot ($cx + $r * 0.5) ($cy + $r * 0.18) ($r * 0.05) (New-Color 255 156 64)
    Glow ($cx - $r * 0.62) ($cy - $r * 0.55) ($r * 0.16) (New-Color 255 40 30)
    Dot ($cx - $r * 0.62) ($cy - $r * 0.55) ($r * 0.08) (New-Color 255 64 64)

    # player arrow
    $s = $r * 0.12
    $pts = @(
        (New-Object System.Drawing.PointF $cx, ($cy - $s)),
        (New-Object System.Drawing.PointF ($cx + $s * 0.7), ($cy + $s * 0.85)),
        (New-Object System.Drawing.PointF $cx, ($cy + $s * 0.42)),
        (New-Object System.Drawing.PointF ($cx - $s * 0.7), ($cy + $s * 0.85)))
    $outline = New-Object System.Drawing.Pen (New-Color 12 14 20 255), ([float]($s * 0.28))
    $outline.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPolygon($outline, $pts)
    $g.FillPolygon([System.Drawing.Brushes]::White, $pts)
}

New-Item -ItemType Directory -Force $OutDir | Out-Null

# ---- Icon (128x128) --------------------------------------------------------------------
$icon = New-Object System.Drawing.Bitmap 128, 128
$g = [System.Drawing.Graphics]::FromImage($icon)
$g.Clear([System.Drawing.Color]::Transparent)
Draw-Radar $g 64 60 54
$g.Dispose()
$icon.Save((Join-Path $OutDir "ModIcon.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$icon.Dispose()

# ---- Preview (800x400) -----------------------------------------------------------------
$prev = New-Object System.Drawing.Bitmap 800, 400
$g = [System.Drawing.Graphics]::FromImage($prev)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$bgRect = New-Object System.Drawing.Rectangle 0, 0, 800, 400
$grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $bgRect, (New-Color 24 28 44), (New-Color 8 10 16), 35
$g.FillRectangle($grad, $bgRect)
$speck = New-Object System.Random 3
for ($i = 0; $i -lt 90; $i++) {
    $a = $speck.Next(10, 40)
    $brush = New-Object System.Drawing.SolidBrush (New-Color 222 198 146 $a)
    $sz = $speck.Next(1, 3)
    $g.FillEllipse($brush, $speck.Next(0, 800), $speck.Next(0, 400), $sz, $sz)
}
Draw-Radar $g 600 200 150

$gold = New-Object System.Drawing.SolidBrush (New-Color 222 198 146)
$white = New-Object System.Drawing.SolidBrush (New-Color 236 238 244)
$muted = New-Object System.Drawing.SolidBrush (New-Color 150 160 180)
$titleFont = New-Object System.Drawing.Font "Georgia", 44, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$subFont = New-Object System.Drawing.Font "Segoe UI", 20, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$bodyFont = New-Object System.Drawing.Font "Segoe UI", 17, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString("ROGUE", $titleFont, $gold, 48, 70)
$g.DrawString("MINIMAP", $titleFont, $white, 48, 118)
$g.DrawString("Never lose a chest or shrine again.", $subFont, $muted, 50, 182)
$bullet = [string][char]0x2022
$lines = @(
    "$bullet  Chests, shrines, altars, bosses, elites",
    "$bullet  Explored area and terrain",
    "$bullet  Big map (N), zoom (+ / -)",
    "$bullet  Fully configurable in Options")
$y = 232
foreach ($line in $lines) { $g.DrawString($line, $bodyFont, $white, 52, $y); $y += 27 }
$g.Dispose()
$prev.Save((Join-Path $OutDir "ModPreview.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$prev.Dispose()

Write-Output "Wrote ModIcon.png and ModPreview.png to $OutDir"
