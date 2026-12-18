# Render Glide's two wings in 36-unit coordinates at each Windows icon size.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-GlideIconFrame([int] $Size) {
    $side = $Size * 4
    $large = [Drawing.Bitmap]::new($side, $side)
    $canvas = [Drawing.Graphics]::FromImage($large)
    $outline = [Drawing.Drawing2D.GraphicsPath]::new()
    $ink = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#10232A'))
    $mint = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#5EF2BE'))
    $small = [Drawing.Bitmap]::new($Size, $Size)
    $result = [Drawing.Graphics]::FromImage($small)
    $bmp = [IO.MemoryStream]::new()
    try {
        $canvas.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $canvas.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
        $canvas.ScaleTransform($side / 36.0, $side / 36.0)
        $outline.AddArc(0, 0, 18, 18, 180, 90)
        $outline.AddArc(18, 0, 18, 18, 270, 90)
        $outline.AddArc(18, 18, 18, 18, 0, 90)
        $outline.AddArc(0, 18, 18, 18, 90, 90)
        $outline.CloseFigure()
        $canvas.FillPath($ink, $outline)
        $canvas.FillPolygon($mint, [Drawing.PointF[]]@(
            [Drawing.PointF]::new(3,27), [Drawing.PointF]::new(15,8)
            [Drawing.PointF]::new(24,8), [Drawing.PointF]::new(12,27)
        ))
        $canvas.FillPolygon($mint, [Drawing.PointF[]]@(
            [Drawing.PointF]::new(15,27), [Drawing.PointF]::new(27,8)
            [Drawing.PointF]::new(34,8), [Drawing.PointF]::new(22,27)
        ))

        $result.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
        $result.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
        $result.DrawImage($large, 0, 0, $Size, $Size)

        # Use 32-bit DIBs for compatibility with .NET Framework's Icon.ToBitmap.
        # Drop the BMP file header. The ICO height includes a 1-bit AND mask.
        $small.Save($bmp, [Drawing.Imaging.ImageFormat]::Bmp)
        $maskStart = [int]$bmp.Length - 14
        $maskStride = 4 * [int][Math]::Ceiling($Size / 32.0)
        $dib = [byte[]]::new($maskStart + $maskStride * $Size)
        [Array]::Copy($bmp.ToArray(), 14, $dib, 0, $maskStart)
        [BitConverter]::GetBytes([int]($Size * 2)).CopyTo($dib, 8)
        for ($y = 0; $y -lt $Size; $y++) {
            $row = $maskStart + $maskStride * $y
            for ($x = 0; $x -lt $Size; $x++) {
                if ($dib[43 + 4 * ($y * $Size + $x)] -eq 0) {
                    $i = $row + ($x -shr 3)
                    $dib[$i] = $dib[$i] -bor (128 -shr ($x % 8))
                }
            }
        }
        [PSCustomObject]@{ Size = $Size; Bytes = $dib }
    }
    finally {
        $bmp.Dispose()
        $result.Dispose()
        $small.Dispose()
        $mint.Dispose()
        $ink.Dispose()
        $outline.Dispose()
        $canvas.Dispose()
        $large.Dispose()
    }
}

# An ICO file starts with a six-byte header and a 16-byte entry per image.
$frames = foreach ($size in 16,32,48,64,128,256) { New-GlideIconFrame $size }
$buffer = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($buffer)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = [byte]($frame.Size % 256) # Zero encodes 256 pixels.
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
    $writer.Flush()
    [IO.File]::WriteAllBytes("$PSScriptRoot\Glide.ico", $buffer.ToArray())
}
finally {
    $writer.Dispose()
    $buffer.Dispose()
}
