<#
.SYNOPSIS
    Generates custom GoogleMCP application icons (appicon.png and multi-size icon.ico)
    featuring an original geometric hub-monogram in GitHub Dark style.
#>
param(
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\src\GoogleMCP.App\Assets')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param(
        [float]$X,
        [float]$Y,
        [float]$Width,
        [float]$Height,
        [float]$Radius
    )
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [float]($Radius * 2.0)
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc([float]($X + $Width - $d), $Y, $d, $d, 270, 90)
    $path.AddArc([float]($X + $Width - $d), [float]($Y + $Height - $d), $d, $d, 0, 90)
    $path.AddArc($X, [float]($Y + $Height - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-GoogleMcpBitmap {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$Size
    $pad = $s * 0.04
    $w = $s - ($pad * 2.0)
    $radius = $s * 0.22

    # Base GitHub Dark rounded square (#161b22 -> #0d1117)
    $bgPath = New-RoundedRectPath -X $pad -Y $pad -Width $w -Height $w -Radius $radius
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.PointF]::new(0, $s),
        [System.Drawing.Color]::FromArgb(255, 22, 27, 34),
        [System.Drawing.Color]::FromArgb(255, 13, 17, 23)
    )
    $g.FillPath($bgBrush, $bgPath)

    # Subtle GitHub Blue ambient radial glow (#58a6ff)
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowRect = [System.Drawing.RectangleF]::new($s * 0.14, $s * 0.14, $s * 0.72, $s * 0.72)
    $glowPath.AddEllipse($glowRect)
    $glowBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glowBrush.CenterColor = [System.Drawing.Color]::FromArgb(60, 88, 166, 255)
    $glowBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 88, 166, 255))
    $g.FillPath($glowBrush, $glowPath)

    # Outer GitHub Dark border (#30363d)
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 48, 54, 61), [Math]::Max(1.0, $s * 0.024))
    $g.DrawPath($borderPen, $bgPath)

    # Geometric "G" open ring in crisp GitHub Blue gradient (#58a6ff -> #2f81f7)
    $ringMargin = $s * 0.23
    $ringSize = $s - ($ringMargin * 2.0)
    $ringThickness = [Math]::Max(2.0, $s * 0.115)
    $ringBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        [System.Drawing.PointF]::new($ringMargin, $ringMargin),
        [System.Drawing.PointF]::new($ringMargin + $ringSize, $ringMargin + $ringSize),
        [System.Drawing.Color]::FromArgb(255, 230, 237, 243),
        [System.Drawing.Color]::FromArgb(255, 88, 166, 255)
    )
    $ringPen = New-Object System.Drawing.Pen($ringBrush, $ringThickness)
    $ringPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $ringPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($ringPen, $ringMargin, $ringMargin, $ringSize, $ringSize, 38, 282)

    # Horizontal MCP crossbar inside the "G" (#58a6ff -> #2f81f7)
    $barPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 88, 166, 255), $ringThickness * 0.92)
    $barPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $barPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $cy = $s * 0.52
    $g.DrawLine($barPen, $s * 0.50, $cy, $s * 0.76, $cy)

    # Three small MCP aggregator satellite nodes (green #3fb950, yellow #e3b341, purple #bc8cff)
    $nodeR = [Math]::Max(1.5, $s * 0.068)
    $greenBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 63, 185, 80))
    $yellowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 227, 179, 65))
    $purpleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 188, 140, 255))

    # Top-right connected status node (green)
    $g.FillEllipse($greenBrush, ($s * 0.72) - $nodeR, ($s * 0.28) - $nodeR, $nodeR * 2.0, $nodeR * 2.0)
    # Center hub dot (white-blue)
    $hubR = [Math]::Max(1.2, $s * 0.052)
    $hubBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 230, 237, 243))
    $g.FillEllipse($hubBrush, ($s * 0.50) - $hubR, $cy - $hubR, $hubR * 2.0, $hubR * 2.0)

    # Small secondary accent dots along bottom-right arc (only at >= 32px for crispness)
    if ($Size -ge 32) {
        $smallR = [Math]::Max(1.2, $s * 0.042)
        $g.FillEllipse($yellowBrush, ($s * 0.76) - $smallR, ($s * 0.68) - $smallR, $smallR * 2.0, $smallR * 2.0)
        $g.FillEllipse($purpleBrush, ($s * 0.25) - $smallR, ($s * 0.52) - $smallR, $smallR * 2.0, $smallR * 2.0)
    }

    $hubBrush.Dispose()
    $purpleBrush.Dispose()
    $yellowBrush.Dispose()
    $greenBrush.Dispose()
    $barPen.Dispose()
    $ringPen.Dispose()
    $ringBrush.Dispose()
    $borderPen.Dispose()
    $glowBrush.Dispose()
    $glowPath.Dispose()
    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()

    return $bmp
}

function Save-MultiSizeIco {
    param(
        [int[]]$Sizes,
        [string]$OutputPath
    )

    $pngEntries = New-Object System.Collections.Generic.List[byte[]]
    foreach ($sz in $Sizes) {
        $bmp = New-GoogleMcpBitmap -Size $sz
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngEntries.Add($ms.ToArray())
        $ms.Dispose()
        $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($OutputPath)
    $bw = New-Object System.IO.BinaryWriter($fs)

    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$Sizes.Count)

    $offset = 6 + (16 * $Sizes.Count)
    for ($i = 0; $i -lt $Sizes.Count; $i++) {
        $sz = $Sizes[$i]
        $data = $pngEntries[$i]
        $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($dim)
        $bw.Write($dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$data.Length)
        $bw.Write([UInt32]$offset)
        $offset += $data.Length
    }

    for ($i = 0; $i -lt $Sizes.Count; $i++) {
        $bw.Write($pngEntries[$i])
    }

    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$pngPath = Join-Path $OutputDir 'appicon.png'
$icoPath = Join-Path $OutputDir 'icon.ico'

$mainBmp = New-GoogleMcpBitmap -Size 256
$mainBmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
$mainBmp.Dispose()

Save-MultiSizeIco -Sizes @(16, 24, 32, 48, 64, 128, 256) -OutputPath $icoPath

Write-Host 'Generated GoogleMCP icons:'
Write-Host "  PNG: $pngPath"
Write-Host "  ICO: $icoPath"
