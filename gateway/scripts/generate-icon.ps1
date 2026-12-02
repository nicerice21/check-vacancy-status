param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\Assets\gateway.ico")
)

# タスクトレイ／EXE 用アイコン（鍵穴モチーフ）を生成する。
# 生成物 (gateway/Assets/gateway.ico) はコミット済みのため、通常は実行不要。

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing.Common

function New-IconBitmap([int]$size) {
    # 4 倍で描画して縮小し、小さいサイズでも輪郭を滑らかにする。
    $scale = 4
    $canvasSize = $size * $scale
    $canvas = [System.Drawing.Bitmap]::new($canvasSize, $canvasSize, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($canvas)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $margin = [Math]::Max(1, [int]($canvasSize * 0.04))
    $rect = [System.Drawing.RectangleF]::new($margin, $margin, $canvasSize - 2 * $margin, $canvasSize - 2 * $margin)
    $radius = $rect.Width * 0.22
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 21, 102, 79))
    $g.FillPath($background, $path)

    # 鍵穴（円 + 末広がりの軸）。
    $cx = $canvasSize * 0.5
    $cy = $canvasSize * 0.40
    $r = $canvasSize * 0.15
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $g.FillEllipse($white, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $stem = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new($cx - $r * 0.60, $cy + $r * 0.55),
        [System.Drawing.PointF]::new($cx + $r * 0.60, $cy + $r * 0.55),
        [System.Drawing.PointF]::new($cx + $r * 1.05, $canvasSize * 0.76),
        [System.Drawing.PointF]::new($cx - $r * 1.05, $canvasSize * 0.76)
    )
    $g.FillPolygon($white, $stem)

    $white.Dispose()
    $background.Dispose()
    $path.Dispose()
    $g.Dispose()

    $result = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($result)
    $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g2.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g2.DrawImage($canvas, 0, 0, $size, $size)
    $g2.Dispose()
    $canvas.Dispose()
    return $result
}

function Get-DibBytes([System.Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)

    # BITMAPINFOHEADER（高さは XOR + AND マスクの 2 倍）。
    $writer.Write([UInt32]40)
    $writer.Write([Int32]$size)
    $writer.Write([Int32]($size * 2))
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]0)
    $writer.Write([UInt32]0)
    $writer.Write([Int32]0)
    $writer.Write([Int32]0)
    $writer.Write([UInt32]0)
    $writer.Write([UInt32]0)

    # ピクセル（BGRA、下から上）。
    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bitmap.GetPixel($x, $y)
            $writer.Write([byte]$c.B)
            $writer.Write([byte]$c.G)
            $writer.Write([byte]$c.R)
            $writer.Write([byte]$c.A)
        }
    }

    # AND マスク（1bpp、行は 4 バイト境界）。アルファで透過するため全 0。
    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
    $writer.Write([byte[]]::new($maskStride * $size))

    $writer.Flush()
    $bytes = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()
    return $bytes
}

function Get-PngBytes([System.Drawing.Bitmap]$bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return $bytes
}

$sizes = @(16, 24, 32, 48, 64, 256)
$images = foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $data = if ($size -ge 256) {
        Get-PngBytes $bitmap
    } else {
        Get-DibBytes $bitmap
    }
    $bitmap.Dispose()
    [pscustomobject]@{ Size = $size; Data = [byte[]]$data }
}

$output = [System.IO.Path]::GetFullPath($OutputPath)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($output)) | Out-Null

$stream = [System.IO.File]::Create($output)
$writer = [System.IO.BinaryWriter]::new($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$images.Count)

$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $dimension = if ($image.Size -ge 256) { 0 } else { $image.Size }
    $writer.Write([byte]$dimension)
    $writer.Write([byte]$dimension)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$image.Data.Length)
    $writer.Write([UInt32]$offset)
    $offset += $image.Data.Length
}

foreach ($image in $images) {
    $writer.Write([byte[]]$image.Data)
}

$writer.Dispose()
$stream.Dispose()

Write-Host "アイコンを生成しました: $output ($([Math]::Round((Get-Item $output).Length / 1KB, 1)) KB)"
