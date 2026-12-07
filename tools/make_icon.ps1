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

function Chrome($rect) {
    $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, (Col 255 255 255 255), (Col 255 80 84 92), 90.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(6)
    $blend.Colors = @((Col 255 252 253 255), (Col 255 214 218 226), (Col 255 150 156 168), (Col 255 86 90 100), (Col 255 168 174 186), (Col 255 236 239 244))
    $blend.Positions = @([float]0, [float]0.3, [float]0.48, [float]0.52, [float]0.78, [float]1)
    $b.InterpolationColors = $blend
    $b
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
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, (Col 255 44 47 56), (Col 255 10 11 14), 90.0)
    $g.FillPath($bg, $tile)
    $g.SetClip($tile)

    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse((F (-$Z * 0.2)), (F (-$Z * 0.55)), (F ($Z * 1.4)), (F ($Z * 1.05)))
    $glow = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glow.CenterColor = Col 40 255 255 255
    $glow.SurroundColors = @((Col 0 255 255 255))
    $g.FillPath($glow, $glowPath)

    if ($small) { $cx = 0.47; $cy = 0.47; $r = 0.33; $sw = 0.16 } else { $cx = 0.475; $cy = 0.465; $r = 0.315; $sw = 0.095 }
    $ring = New-Object System.Drawing.RectangleF((F ($Z * ($cx - $r))), (F ($Z * ($cy - $r))), (F ($Z * 2 * $r)), (F ($Z * 2 * $r)))
    $outer = New-Object System.Drawing.RectangleF((F ($Z * ($cx - $r - $sw / 2))), (F ($Z * ($cy - $r - $sw / 2))), (F ($Z * (2 * $r + $sw))), (F ($Z * (2 * $r + $sw))))
    if (-not $small) {
        $g.TranslateTransform(0, (F ($Z * 0.018)))
        $g.DrawEllipse((New-Object System.Drawing.Pen((Col 120 0 0 0), (F ($Z * $sw)))), $ring)
        $g.ResetTransform()
    }
    $ringPen = New-Object System.Drawing.Pen((Chrome $outer), (F ($Z * $sw)))
    $g.DrawEllipse($ringPen, $ring)
    if (-not $small) {
        $g.DrawEllipse((New-Object System.Drawing.Pen((Col 90 255 255 255), (F ([Math]::Max(1.0, $Z * 0.007))))), $outer)
    }

    $a = [Math]::PI / 4
    $x1 = $cx + ($r - $sw * 0.2) * [Math]::Cos($a); $y1 = $cy + ($r - $sw * 0.2) * [Math]::Sin($a)
    $len = if ($small) { 0.14 } else { 0.135 }
    $x2 = $x1 + $len * [Math]::Cos($a); $y2 = $y1 + $len * [Math]::Sin($a)
    $x0 = $x1 - ($sw * 0.75) * [Math]::Cos($a); $y0 = $y1 - ($sw * 0.75) * [Math]::Sin($a)
    $tw = if ($small) { 0.17 } else { 0.125 }
    $cut = New-Object System.Drawing.Pen($bg, (F ($Z * ($tw + 0.06))))
    $cut.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $cut.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($cut, (F ($Z * $x0)), (F ($Z * $y0)), (F ($Z * $x2)), (F ($Z * $y2)))
    $tailRect = New-Object System.Drawing.RectangleF((F ($Z * $x0)), (F ($Z * $y0)), (F ($Z * ($x2 - $x0) + 1)), (F ($Z * ($y2 - $y0) + 1)))
    $red = New-Object System.Drawing.Drawing2D.LinearGradientBrush($tailRect, (Col 255 238 40 66), (Col 255 150 0 30), 45.0)
    $tail = New-Object System.Drawing.Pen($red, (F ($Z * $tw)))
    $tail.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $tail.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($tail, (F ($Z * $x0)), (F ($Z * $y0)), (F ($Z * $x2)), (F ($Z * $y2)))

    if (-not $small) {
        $top = $cy - 0.15; $headTop = $cy + 0.005; $tip = $cy + 0.125; $shaftW = 0.075; $headW = 0.21
        $c = $Z * $cx
        $arrow = New-Object System.Drawing.Drawing2D.GraphicsPath
        $arrow.AddPolygon(@(
            (New-Object System.Drawing.PointF((F ($c - $Z * $shaftW / 2)), (F ($Z * $top)))),
            (New-Object System.Drawing.PointF((F ($c + $Z * $shaftW / 2)), (F ($Z * $top)))),
            (New-Object System.Drawing.PointF((F ($c + $Z * $shaftW / 2)), (F ($Z * $headTop)))),
            (New-Object System.Drawing.PointF((F ($c + $Z * $headW / 2)), (F ($Z * $headTop)))),
            (New-Object System.Drawing.PointF((F $c), (F ($Z * $tip)))),
            (New-Object System.Drawing.PointF((F ($c - $Z * $headW / 2)), (F ($Z * $headTop)))),
            (New-Object System.Drawing.PointF((F ($c - $Z * $shaftW / 2)), (F ($Z * $headTop))))))
        $ab = $arrow.GetBounds()
        $g.FillPath((Chrome $ab), $arrow)
    }

    if (-not $small) {
        $g.ResetClip()
        $edge = Rounded ($m + 0.5) ($m + 0.5) ($w - 1) ($w - 1) ($w * 0.235)
        $g.DrawPath((New-Object System.Drawing.Pen((Col 50 255 255 255), (F ([Math]::Max(1.0, $Z * 0.006))))), $edge)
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
