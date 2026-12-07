# Иконка «Навигатор» (NaviBridge): тёмная стеклянная плитка, светящийся указатель направления (красный → янтарный).
# Выход: icon_1024.png (мастер) и res/mipmap-*/ic_launcher.png (192/144/96/72/48).
# Запуск:  powershell -ExecutionPolicy Bypass -File "E:\p200build\NaviBridge\tools\make_icon.ps1"
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$S = 1024

function RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $gp.AddArc($x, $y, $d, $d, 180, 90)
    $gp.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $gp.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $gp.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $gp.CloseFigure()
    return $gp
}
function Col([int]$a, [int]$r, [int]$g, [int]$b) { return [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function F([double]$v) { return [float]$v }

$bmp = New-Object System.Drawing.Bitmap($S, $S)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
$g.Clear([System.Drawing.Color]::Transparent)

# --- фон ---
$m = $S * 0.02
$shape = RoundedPath (F $m) (F $m) (F ($S - 2 * $m)) (F ($S - 2 * $m)) (F ($S * 0.225))
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, $S, $S)), (Col 255 26 36 66), (Col 255 4 6 16), 60.0)
$g.FillPath($bg, $shape)
$g.SetClip($shape)

# --- свечение ---
$cx = $S * 0.5; $cy = $S * 0.5
$gl = New-Object System.Drawing.Drawing2D.GraphicsPath
$gl.AddEllipse((F ($cx - $S * 0.44)), (F ($cy - $S * 0.44)), (F ($S * 0.88)), (F ($S * 0.88)))
$glow = New-Object System.Drawing.Drawing2D.PathGradientBrush($gl)
$glow.CenterColor = Col 64 255 61 22
$glow.SurroundColors = @((Col 0 255 61 22))
$g.FillPath($glow, $gl)

# --- указатель направления: «воздушный змей», повёрнутый на 45° (остриё вправо-вверх) ---
$u = $S * 0.27
$kite = @(@(0.0, -1.0), @(0.76, 0.88), @(0.0, 0.80), @(-0.76, 0.88))
$cos45 = [Math]::Cos([Math]::PI / 4); $sin45 = [Math]::Sin([Math]::PI / 4)
$pts = New-Object System.Collections.Generic.List[System.Drawing.PointF]
foreach ($k in $kite) {
    $x = $k[0]; $y = $k[1]
    $xr = $x * $cos45 - $y * $sin45
    $yr = $x * $sin45 + $y * $cos45
    $pts.Add((New-Object System.Drawing.PointF((F ($cx + $xr * $u)), (F ($cy + $yr * $u)))))
}
$arrow = New-Object System.Drawing.Drawing2D.GraphicsPath
$arrow.AddPolygon($pts.ToArray())
# тень
$g.TranslateTransform(0, (F ($S * 0.014)))
$g.FillPath((New-Object System.Drawing.SolidBrush((Col 100 0 0 0))), $arrow)
$g.ResetTransform()
# заливка красный → янтарный по диагонали
$box = New-Object System.Drawing.Rectangle([int]($cx - $u), [int]($cy - $u), [int](2 * $u), [int](2 * $u))
$fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush($box, (Col 255 255 61 45), (Col 255 255 170 20), 35.0)
$g.FillPath($fill, $arrow)
# блик: тонкая светлая кромка
$edge = New-Object System.Drawing.Pen((Col 120 255 235 225), (F ($S * 0.006)))
$g.DrawPath($edge, $arrow)

# --- мягкий свет сверху ---
$hl = New-Object System.Drawing.Drawing2D.GraphicsPath
$hl.AddEllipse((F (-$S * 0.15)), (F (-$S * 0.42)), (F ($S * 1.3)), (F ($S * 1.1)))
$hlBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($hl)
$hlBrush.CenterColor = Col 24 235 242 255
$hlBrush.SurroundColors = @((Col 0 235 242 255))
$g.FillPath($hlBrush, $hl)
$g.ResetClip()

$master = Join-Path $root 'icon_1024.png'
$bmp.Save($master, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Output ("OK " + $master)

# --- уменьшение (не $s: PowerShell не различает регистр и затёр бы $S) ---
$sizes = [ordered]@{ mdpi = 48; hdpi = 72; xhdpi = 96; xxhdpi = 144; xxxhdpi = 192 }
foreach ($k in $sizes.Keys) {
    $sz = [int]$sizes[$k]
    $small = New-Object System.Drawing.Bitmap($sz, $sz)
    $gs = [System.Drawing.Graphics]::FromImage($small)
    $gs.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $gs.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $gs.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $gs.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $gs.Clear([System.Drawing.Color]::Transparent)
    $gs.DrawImage($bmp, (New-Object System.Drawing.Rectangle(0, 0, $sz, $sz)), 0, 0, $S, $S, [System.Drawing.GraphicsUnit]::Pixel)
    $dir = Join-Path $root ("res\mipmap-" + $k)
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $out = Join-Path $dir 'ic_launcher.png'
    $small.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $gs.Dispose(); $small.Dispose()
    Write-Output ("OK " + $out)
}
$g.Dispose(); $bmp.Dispose()
