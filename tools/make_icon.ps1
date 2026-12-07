Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null

function Col([int]$a, [int]$r, [int]$g, [int]$b) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function F([double]$v) { [float]$v }
function Rounded([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Max(0.5, $r * 2)
    $p.AddArc((F $x), (F $y), (F $d), (F $d), 180, 90)
    $p.AddArc((F ($x + $w - $d)), (F $y), (F $d), (F $d), 270, 90)
    $p.AddArc((F ($x + $w - $d)), (F ($y + $h - $d)), (F $d), (F $d), 0, 90)
    $p.AddArc((F $x), (F ($y + $h - $d)), (F $d), (F $d), 90, 90)
    $p.CloseFigure()
    $p
}

function Draw([int]$Z) {
    $bmp = New-Object System.Drawing.Bitmap($Z, $Z, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $small = $Z -lt 32

    $m = if ($Z -ge 48) { $Z * 0.035 } elseif ($Z -ge 24) { $Z * 0.02 } else { 0 }
    $w = $Z - 2 * $m
    $tile = Rounded $m $m $w $w ($w * 0.235)
    $rect = New-Object System.Drawing.RectangleF((F $m), (F $m), (F $w), (F $w))
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, (Col 255 79 70 229), (Col 255 6 182 212), 50.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @((Col 255 67 56 202), (Col 255 59 110 230), (Col 255 8 178 210))
    $blend.Positions = @([float]0, [float]0.5, [float]1)
    $bg.InterpolationColors = $blend
    $g.FillPath($bg, $tile)
    $g.SetClip($tile)

    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse((F (-$Z * 0.35)), (F (-$Z * 0.45)), (F ($Z * 1.2)), (F ($Z * 1.0)))
    $glow = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glow.CenterColor = Col 34 255 255 255
    $glow.SurroundColors = @((Col 0 255 255 255))
    $g.FillPath($glow, $glowPath)

    if ($small) { $sx = 0.13; $sy = 0.25; $sw = 0.74; $sh = 0.50; $sr = 0.10 }
    else        { $sx = 0.17; $sy = 0.27; $sw = 0.66; $sh = 0.42; $sr = 0.075 }
    $stroke = [Math]::Max(1.6, $Z * 0.052)
    $screen = Rounded ($Z * $sx) ($Z * $sy) ($Z * $sw) ($Z * $sh) ($Z * $sr)
    $g.FillPath((New-Object System.Drawing.SolidBrush((Col 46 255 255 255))), $screen)
    $pen = New-Object System.Drawing.Pen((Col 255 255 255 255), (F $stroke))
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($pen, $screen)

    $cx = $Z * 0.5
    if ($small) { $top = 0.08; $shaftW = 0.17; $headW = 0.46; $headTop = 0.38; $tip = 0.66 }
    else        { $top = 0.11; $shaftW = 0.12; $headW = 0.34; $headTop = 0.40; $tip = 0.60 }
    $arrow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        (New-Object System.Drawing.PointF((F ($cx - $Z * $shaftW / 2)), (F ($Z * $top)))),
        (New-Object System.Drawing.PointF((F ($cx + $Z * $shaftW / 2)), (F ($Z * $top)))),
        (New-Object System.Drawing.PointF((F ($cx + $Z * $shaftW / 2)), (F ($Z * $headTop)))),
        (New-Object System.Drawing.PointF((F ($cx + $Z * $headW / 2)), (F ($Z * $headTop)))),
        (New-Object System.Drawing.PointF((F $cx), (F ($Z * $tip)))),
        (New-Object System.Drawing.PointF((F ($cx - $Z * $headW / 2)), (F ($Z * $headTop)))),
        (New-Object System.Drawing.PointF((F ($cx - $Z * $shaftW / 2)), (F ($Z * $headTop))))
    )
    $arrow.AddPolygon($pts)
    $knock = New-Object System.Drawing.Pen($bg, (F ([Math]::Max(2.0, $Z * 0.075))))
    $knock.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($knock, $arrow)
    $g.FillPath((New-Object System.Drawing.SolidBrush((Col 46 255 255 255))), $arrow) | Out-Null
    if (-not $small) {
        $g.TranslateTransform(0, (F ($Z * 0.012)))
        $g.FillPath((New-Object System.Drawing.SolidBrush((Col 70 20 20 60))), $arrow)
        $g.ResetTransform()
    }
    $g.FillPath((New-Object System.Drawing.SolidBrush((Col 255 255 255 255))), $arrow)

    if (-not $small) {
        $bar = Rounded ($Z * 0.33) ($Z * 0.765) ($Z * 0.34) ($Z * 0.065) ($Z * 0.0325)
        $g.FillPath((New-Object System.Drawing.SolidBrush((Col 235 255 255 255))), $bar)
        $knob = New-Object System.Drawing.SolidBrush((Col 200 255 255 255))
        $kr = $Z * 0.042
        $g.FillEllipse($knob, (F ($Z * 0.215 - $kr)), (F ($Z * 0.7975 - $kr)), (F (2 * $kr)), (F (2 * $kr)))
        $g.FillEllipse($knob, (F ($Z * 0.785 - $kr)), (F ($Z * 0.7975 - $kr)), (F (2 * $kr)), (F (2 * $kr)))
    } else {
        $bar = Rounded ($Z * 0.30) ($Z * 0.81) ($Z * 0.40) ([Math]::Max(1.5, $Z * 0.09)) ($Z * 0.045)
        $g.FillPath((New-Object System.Drawing.SolidBrush((Col 235 255 255 255))), $bar)
    }

    if (-not $small) {
        $g.ResetClip()
        $edge = Rounded ($m + 0.5) ($m + 0.5) ($w - 1) ($w - 1) ($w * 0.235)
        $g.DrawPath((New-Object System.Drawing.Pen((Col 60 255 255 255), (F ([Math]::Max(1.0, $Z * 0.006))))), $edge)
    }
    $g.Dispose()
    $bmp
}

function PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $ms.ToArray()
}
function DibBytes($bmp) {
    $n = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40); $bw.Write([int]$n); $bw.Write([int]($n * 2))
    $bw.Write([int16]1); $bw.Write([int16]32); $bw.Write([int]0)
    $maskStride = [int]([Math]::Ceiling($n / 32.0) * 4)
    $bw.Write([int]($n * $n * 4 + $maskStride * $n)); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $n - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $n; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    $bw.Write((New-Object byte[] ($maskStride * $n)))
    $bw.Flush()
    $ms.ToArray()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($z in $sizes) {
    $b = Draw $z
    $data = if ($z -ge 256) { PngBytes $b } else { DibBytes $b }
    $frames += , @($z, $data)
    $b.Dispose()
}
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($ico)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $z = $f[0]; $len = $f[1].Length
    $dim = if ($z -ge 256) { 0 } else { $z }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$len); $w.Write([int]$offset)
    $offset += $len
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'app.ico'), $ico.ToArray())
Write-Output ("OK " + (Join-Path $assets 'app.ico'))

$logo = Draw 256
$logo.Save((Join-Path $assets 'logo.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$logo.Dispose()
Write-Output ("OK " + (Join-Path $assets 'logo.png'))

if ($args -contains '-preview') {
    $sheet = New-Object System.Drawing.Bitmap(720, 300)
    $gs = [System.Drawing.Graphics]::FromImage($sheet)
    $gs.Clear((Col 255 240 242 246))
    $x = 10
    foreach ($z in $sizes) {
        $b = Draw $z
        $gs.DrawImage($b, $x, 10, $z, $z)
        $x += $z + 10
        $b.Dispose()
    }
    $gs.FillRectangle((New-Object System.Drawing.SolidBrush((Col 255 32 33 36))), 0, 150, 720, 150)
    $x = 10
    foreach ($z in @(16, 24, 32, 48, 64)) {
        $b = Draw $z
        $gs.DrawImage($b, $x, 170, $z, $z)
        $gs.DrawImage($b, $x, 240, $z * 0 + [Math]::Min($z * 2, 128) / 2, [Math]::Min($z * 2, 128) / 2)
        $x += 140
        $b.Dispose()
    }
    $out = Join-Path $env:TEMP 'qashqai-icon-preview.png'
    $sheet.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output ("PREVIEW " + $out)
}
