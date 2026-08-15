# 生成 TouchpadControl 图标（TouchpadControl.ico）
# 设计：蓝色渐变圆角触摸板 + 三指圆点 + 拖动箭头
# 用法: pwsh -File make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-AppIcon([int]$size) {
    $s = $size / 256.0
    $bmp = [System.Drawing.Bitmap]::new($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    # ---- 触摸板主体（圆角矩形） ----
    $rect = [System.Drawing.RectangleF]::new(32 * $s, 44 * $s, 192 * $s, 168 * $s)
    $r = 28 * $s
    $d = $r * 2
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.X + $rect.Width - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.X + $rect.Width - $d, $rect.Y + $rect.Height - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Y + $rect.Height - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $grad = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 82, 205, 255),  # 顶部亮蓝
        [System.Drawing.Color]::FromArgb(255, 0, 112, 210),   # 底部深蓝
        90.0)
    $g.FillPath($grad, $path)

    $border = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(90, 0, 60, 130), [Math]::Max(1.0, 2.0 * $s))
    $g.DrawPath($border, $path)

    # ---- 拖动箭头（两个向右的尖角） ----
    $chev = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(235, 255, 255, 255), [Math]::Max(1.0, 7.0 * $s))
    $chev.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chev.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chev.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    for ($i = 0; $i -lt 2; $i++) {
        $cx = (88 + $i * 44) * $s
        $cy = 94 * $s
        $w = 16 * $s
        $h = 24 * $s
        $g.DrawLine($chev, $cx, $cy - $h, $cx + $w, $cy)
        $g.DrawLine($chev, $cx, $cy + $h, $cx + $w, $cy)
    }

    # ---- 三指圆点（带投影） ----
    $dotR = 20 * $s
    $dotY = 156 * $s
    foreach ($x in @(84, 128, 172)) {
        # 投影
        $shadow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(70, 0, 0, 0))
        $g.FillEllipse($shadow, $x * $s - $dotR + 3 * $s, $dotY - $dotR + 4 * $s, $dotR * 2, $dotR * 2)
        $shadow.Dispose()
        # 圆点
        $dot = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
        $g.FillEllipse($dot, $x * $s - $dotR, $dotY - $dotR, $dotR * 2, $dotR * 2)
        $dot.Dispose()
    }

    $border.Dispose(); $grad.Dispose(); $chev.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

$outDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$sizes = @(256, 64, 48, 32, 24, 16)
$pngs = @{}
foreach ($sz in $sizes) {
    $bmp = New-AppIcon $sz
    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs[$sz] = $ms.ToArray()
    $ms.Dispose(); $bmp.Dispose()
}

# ---- 打包为 ICO（PNG 载荷，Vista+ 支持多尺寸） ----
$out = [System.IO.MemoryStream]::new()
$bw = [System.IO.BinaryWriter]::new($out)
$bw.Write([uint16]0)          # reserved
$bw.Write([uint16]1)          # type: icon
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($sz in $sizes) {
    $data = $pngs[$sz]
    $b = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$b)       # width (0=256)
    $bw.Write([byte]$b)       # height
    $bw.Write([byte]0)        # color count
    $bw.Write([byte]0)        # reserved
    $bw.Write([uint16]1)      # planes
    $bw.Write([uint16]32)     # bit count
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($sz in $sizes) {
    $bw.Write($pngs[$sz])
}
$bw.Flush()
$icoPath = Join-Path $outDir 'TouchpadControl.ico'
[System.IO.File]::WriteAllBytes($icoPath, $out.ToArray())
$bw.Dispose(); $out.Dispose()

# ---- 预览图（256px PNG，便于检查） ----
$bmp256 = New-AppIcon 256
$preview = Join-Path $outDir 'icon-preview.png'
$bmp256.Save($preview, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp256.Dispose()

Write-Host "已生成: $icoPath ($( (Get-Item $icoPath).Length ) bytes)"
Write-Host "预览:   $preview"
