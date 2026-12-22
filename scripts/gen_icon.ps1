Add-Type -AssemblyName System.Drawing

$outDir = 'C:\Users\felix\.gemini\antigravity\scratch\Sweeply\assets'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$icoPath = Join-Path $outDir 'Sweeply.ico'

function New-SweeplyBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$size
    $pad = $s * 0.06
    $w = $s - ($pad * 2)
    $r = $w * 0.24

    # Rounded squircle background path
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($pad, $pad, $d, $d, 180, 90)
    $path.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
    $path.AddArc($pad + $w - $d, $pad + $w - $d, $d, $d, 0, 90)
    $path.AddArc($pad, $pad + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    # Vibrant Windows 11 Fluent gradient (Royal Blue -> Cyan-Indigo)
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, $w, $w)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 14, 116, 224),
        [System.Drawing.Color]::FromArgb(255, 59, 130, 246),
        45.0
    )
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend
    $blend.Colors = @(
        [System.Drawing.Color]::FromArgb(255, 29, 78, 216),
        [System.Drawing.Color]::FromArgb(255, 2, 132, 199),
        [System.Drawing.Color]::FromArgb(255, 6, 182, 212)
    )
    $blend.Positions = @(0.0, 0.55, 1.0)
    $grad.InterpolationColors = $blend
    $g.FillPath($grad, $path)

    # Subtle top highlight sheen
    $sheenPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(55, 255, 255, 255), [Math]::Max(1.0, $s * 0.02))
    $g.DrawPath($sheenPen, $path)

    # Minimalist stylized sweep / sparkle glyph in pure white
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $softWhite = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(215, 255, 255, 255))

    # Sweeping curved swoosh (clean arc)
    $swooshPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.6, $s * 0.095))
    $swooshPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $swooshPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($swooshPen,
        ($s * 0.25), ($s * 0.68),
        ($s * 0.42), ($s * 0.78),
        ($s * 0.65), ($s * 0.56),
        ($s * 0.76), ($s * 0.30))

    # Secondary lighter motion trail
    $trailPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(165, 255, 255, 255), [Math]::Max(1.1, $s * 0.055))
    $trailPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $trailPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($trailPen,
        ($s * 0.36), ($s * 0.76),
        ($s * 0.52), ($s * 0.79),
        ($s * 0.69), ($s * 0.66),
        ($s * 0.78), ($s * 0.50))

    # 4-point sparkle star top-left
    $cx = $s * 0.34
    $cy = $s * 0.34
    $ro = $s * 0.145
    $ri = $s * 0.045
    $star = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        (New-Object System.Drawing.PointF($cx, ($cy - $ro))),
        (New-Object System.Drawing.PointF(($cx + $ri), ($cy - $ri))),
        (New-Object System.Drawing.PointF(($cx + $ro), $cy)),
        (New-Object System.Drawing.PointF(($cx + $ri), ($cy + $ri))),
        (New-Object System.Drawing.PointF($cx, ($cy + $ro))),
        (New-Object System.Drawing.PointF(($cx - $ri), ($cy + $ri))),
        (New-Object System.Drawing.PointF(($cx - $ro), $cy)),
        (New-Object System.Drawing.PointF(($cx - $ri), ($cy - $ri)))
    )
    $star.AddPolygon($pts)
    $g.FillPath($whiteBrush, $star)

    # Small accent sparkle dot
    $dotR = $s * 0.042
    $g.FillEllipse($softWhite, ($s * 0.54 - $dotR), ($s * 0.25 - $dotR), ($dotR * 2), ($dotR * 2))

    $star.Dispose(); $trailPen.Dispose(); $swooshPen.Dispose()
    $softWhite.Dispose(); $whiteBrush.Dispose(); $sheenPen.Dispose()
    $grad.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

# Build multi-resolution PNG-compressed ICO (16, 32, 48, 256)
$sizes = @(16, 32, 48, 256)
$pngBlobs = @()
foreach ($sz in $sizes) {
    $b = New-SweeplyBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs += ,($ms.ToArray())
    $ms.Dispose()
    $b.Dispose()
}

$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $blob = $pngBlobs[$i]
    $bw.Write($dim)         # width
    $bw.Write($dim)         # height
    $bw.Write([byte]0)      # color count
    $bw.Write([byte]0)      # reserved
    $bw.Write([UInt16]1)    # planes
    $bw.Write([UInt16]32)   # bpp
    $bw.Write([UInt32]$blob.Length)
    $bw.Write([UInt32]$offset)
    $offset += $blob.Length
}
for ($i = 0; $i -lt $pngBlobs.Count; $i++) {
    $bw.Write($pngBlobs[$i])
}
$bw.Flush(); $bw.Close(); $fs.Close()
Write-Host "Generated $icoPath ($([math]::Round((Get-Item $icoPath).Length / 1KB, 1)) KB)"
