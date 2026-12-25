param(
    [string]$RepoRoot = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if (-not $RepoRoot) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}

function New-RoundedRectPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Draw-AppIcon([System.Drawing.Graphics]$g, [single]$size) {
    $s = $size / 256.0
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

    $bg = [System.Drawing.Color]::FromArgb(255, 14, 19, 29)
    $border = [System.Drawing.Color]::FromArgb(255, 42, 51, 70)
    $accent = [System.Drawing.Color]::FromArgb(255, 224, 138, 46)
    $accentDark = [System.Drawing.Color]::FromArgb(255, 190, 112, 30)

    $card = New-RoundedRectPath (8 * $s) (8 * $s) (240 * $s) (240 * $s) (54 * $s)
    $bgBrush = New-Object System.Drawing.SolidBrush($bg)
    $g.FillPath($bgBrush, $card)
    $borderPen = New-Object System.Drawing.Pen($border, ([single](6 * $s)))
    $g.DrawPath($borderPen, $card)

    $shield = New-Object System.Drawing.Drawing2D.GraphicsPath
    $shield.AddLine(([single](78 * $s)), ([single](82 * $s)), ([single](128 * $s)), ([single](56 * $s)))
    $shield.AddLine(([single](128 * $s)), ([single](56 * $s)), ([single](178 * $s)), ([single](82 * $s)))
    $shield.AddLine(([single](178 * $s)), ([single](82 * $s)), ([single](178 * $s)), ([single](130 * $s)))
    $shield.AddBezier(([single](178 * $s)), ([single](130 * $s)), ([single](178 * $s)), ([single](166 * $s)), ([single](158 * $s)), ([single](194 * $s)), ([single](128 * $s)), ([single](210 * $s)))
    $shield.AddBezier(([single](128 * $s)), ([single](210 * $s)), ([single](98 * $s)), ([single](194 * $s)), ([single](78 * $s)), ([single](166 * $s)), ([single](78 * $s)), ([single](130 * $s)))
    $shield.CloseFigure()
    $shieldBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, ([single](56 * $s)))),
        (New-Object System.Drawing.PointF(0, ([single](210 * $s)))),
        $accent, $accentDark)
    $g.FillPath($shieldBrush, $shield)

    $keyBrush = New-Object System.Drawing.SolidBrush($bg)
    $g.FillEllipse($keyBrush, ([single](112 * $s)), ([single](102 * $s)), ([single](32 * $s)), ([single](32 * $s)))
    $stem = New-Object System.Drawing.Drawing2D.GraphicsPath
    [System.Drawing.PointF[]]$stemPoints = @(
        (New-Object System.Drawing.PointF(([single](118 * $s)), ([single](128 * $s)))),
        (New-Object System.Drawing.PointF(([single](138 * $s)), ([single](128 * $s)))),
        (New-Object System.Drawing.PointF(([single](146 * $s)), ([single](168 * $s)))),
        (New-Object System.Drawing.PointF(([single](128 * $s)), ([single](182 * $s)))),
        (New-Object System.Drawing.PointF(([single](110 * $s)), ([single](168 * $s))))
    )
    $stem.AddPolygon($stemPoints)
    $g.FillPath($keyBrush, $stem)

    $gloss = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(38, 255, 255, 255))
    $g.FillEllipse($gloss, ([single](88 * $s)), ([single](76 * $s)), ([single](40 * $s)), ([single](24 * $s)))
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.Clear([System.Drawing.Color]::Transparent)
        Draw-AppIcon $g $size
    }
    finally {
        $g.Dispose()
    }
    return $bmp
}

function Get-IconDibBytes([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width
    $h = $bmp.Height
    $pixelBytes = New-Object byte[] ($w * $h * 4)
    $idx = 0
    for ($y = $h - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $w; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $pixelBytes[$idx++] = $c.B
            $pixelBytes[$idx++] = $c.G
            $pixelBytes[$idx++] = $c.R
            $pixelBytes[$idx++] = $c.A
        }
    }
    $andRow = ([int]([math]::Ceiling($w / 32.0))) * 4
    $andBytes = New-Object byte[] ($andRow * $h)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([uint32]40)
    $bw.Write([int32]$w)
    $bw.Write([int32]($h * 2))
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]0)
    $bw.Write([uint32]($pixelBytes.Length + $andBytes.Length))
    $bw.Write([int32]0)
    $bw.Write([int32]0)
    $bw.Write([uint32]0)
    $bw.Write([uint32]0)
    $bw.Write($pixelBytes)
    $bw.Write($andBytes)
    $bw.Flush()
    return ,$ms.ToArray()
}

function Write-Ico([string]$path, [int[]]$sizes) {
    $images = @()
    foreach ($size in $sizes) {
        $bmp = New-IconBitmap $size
        try {
            if ($size -ge 256) {
                $ms = New-Object System.IO.MemoryStream
                $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
                [byte[]]$pngBytes = $ms.ToArray()
                $images += [pscustomobject]@{ Size = $size; Data = $pngBytes; IsPng = $true }
            }
            else {
                [byte[]]$dibBytes = Get-IconDibBytes $bmp
                $images += [pscustomobject]@{ Size = $size; Data = $dibBytes; IsPng = $false }
            }
        }
        finally {
            $bmp.Dispose()
        }
    }
    $dir = Split-Path -Parent $path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $fs = [System.IO.File]::Create($path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]$images.Count)
        $offset = 6 + (16 * $images.Count)
        foreach ($img in $images) {
            [byte[]]$bytes = [byte[]]$img.Data
            $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
            $bw.Write([byte]$dim)
            $bw.Write([byte]$dim)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$bytes.Length)
            $bw.Write([uint32]$offset)
            $offset += $bytes.Length
        }
        foreach ($img in $images) {
            [byte[]]$bytes = [byte[]]$img.Data
            $bw.Write($bytes)
        }
    }
    finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}

function Write-SetupBanner([string]$path) {
    $w = 404
    $h = 772
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $bg = [System.Drawing.Color]::FromArgb(255, 11, 14, 20)
        $panel = [System.Drawing.Color]::FromArgb(255, 18, 23, 34)
        $accent = [System.Drawing.Color]::FromArgb(255, 224, 138, 46)
        $text = [System.Drawing.Color]::FromArgb(255, 233, 238, 247)
        $muted = [System.Drawing.Color]::FromArgb(255, 141, 152, 173)
        $g.Clear($bg)

        $linePen = New-Object System.Drawing.Pen($accent, 3)
        $g.DrawLine($linePen, 36, 96, 140, 96)

        $iconBmp = New-IconBitmap 220
        $g.DrawImage($iconBmp, 92, 170, 220, 220)
        $iconBmp.Dispose()

        $titleFont = New-Object System.Drawing.Font('Segoe UI', 40, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $subFont = New-Object System.Drawing.Font('Segoe UI', 18, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
        $textBrush = New-Object System.Drawing.SolidBrush($text)
        $mutedBrush = New-Object System.Drawing.SolidBrush($muted)
        $sf = New-Object System.Drawing.StringFormat
        $sf.Alignment = [System.Drawing.StringAlignment]::Center
        $titleRect = [System.Drawing.RectangleF]::new(0, 420, [single]$w, 70)
        $subRect = [System.Drawing.RectangleF]::new(0, 494, [single]$w, 40)
        $noteRect = [System.Drawing.RectangleF]::new(46, 648, [single]($w - 92), 40)
        $g.DrawString('PiaConfig', $titleFont, $textBrush, $titleRect, $sf)
        $g.DrawString('Unofficial AmneziaWG client', $subFont, $mutedBrush, $subRect, $sf)

        $panelBrush = New-Object System.Drawing.SolidBrush($panel)
        $g.FillRectangle($panelBrush, 36, 610, [single]($w - 72), 96)
        $smallFont = New-Object System.Drawing.Font('Segoe UI', 15, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
        $g.DrawString('Not affiliated with Private Internet Access', $smallFont, $mutedBrush, $noteRect, $sf)
    }
    finally {
        $g.Dispose()
    }
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Write-SetupSmallLogo([string]$path) {
    $bmp = New-IconBitmap 220
    try {
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bmp.Dispose()
    }
}

$iconPath = Join-Path $RepoRoot 'desktop\src\PiaConfig\app.ico'
Write-Ico $iconPath @(16, 24, 32, 48, 64, 128, 256)
Write-Host ('wrote ' + $iconPath)

$bannerPath = Join-Path $RepoRoot 'desktop\setup\setup-banner.png'
Write-SetupBanner $bannerPath
Write-Host ('wrote ' + $bannerPath)

$smallPath = Join-Path $RepoRoot 'desktop\setup\setup-small.png'
Write-SetupSmallLogo $smallPath
Write-Host ('wrote ' + $smallPath)
