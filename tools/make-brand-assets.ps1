# Mechanical Windows icon conversion; no artistic changes to the user's PNG.
param([string]$SourcePng = "", [string]$PreviewPath = "", [string]$OutputIco = "",
      [ValidateRange(1.0, 1.25)][double]$IconScale = 1.12)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$brandPng = Join-Path $projectRoot 'macrotouch-logo.png'
$brandIco = if ($OutputIco) { [IO.Path]::GetFullPath($OutputIco) } else { Join-Path $projectRoot 'macrotouch.ico' }
if ($SourcePng) {
    $brandInput = [IO.Path]::GetFullPath($SourcePng)
    if ($brandInput -ne $brandPng) { Copy-Item -LiteralPath $brandInput -Destination $brandPng }
}
if (-not (Test-Path -LiteralPath $brandPng -PathType Leaf)) { throw 'PNG da marca ausente.' }
$sourceImage = [Drawing.Image]::FromFile($brandPng)
$frames = [Collections.Generic.List[object]]::new()
$sizes = @(16, 20, 24, 32, 48, 256)
try {
    if ($sourceImage.Width -ne $sourceImage.Height) { throw 'A marca deve ser quadrada; não deformar o original.' }
    # Enlarge the Windows icon by using a centered viewport of the same PNG.
    # At 1254 px and 1.12x this is (67,67,1120,1120); the visible border/glow
    # stays inside it. The embedded app logo and original PNG are untouched.
    $sourceSide = [int][Math]::Round($sourceImage.Width / $IconScale)
    $sourceOffset = [int][Math]::Floor(($sourceImage.Width - $sourceSide) / 2.0)
    foreach ($side in $sizes) {
        $frame = [Drawing.Bitmap]::new($side, $side, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [Drawing.Graphics]::FromImage($frame)
        $attrs = [Drawing.Imaging.ImageAttributes]::new()
        $pngStream = [IO.MemoryStream]::new()
        try {
            $attrs.SetWrapMode([Drawing.Drawing2D.WrapMode]::TileFlipXY)
            $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
            $graphics.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $graphics.DrawImage($sourceImage, [Drawing.Rectangle]::new(0, 0, $side, $side), $sourceOffset, $sourceOffset,
                $sourceSide, $sourceSide, [Drawing.GraphicsUnit]::Pixel, $attrs)
            $frame.Save($pngStream, [Drawing.Imaging.ImageFormat]::Png)
            $frames.Add([pscustomobject]@{ Size = $side; Bytes = $pngStream.ToArray() })
        }
        finally { $pngStream.Dispose(); $attrs.Dispose(); $graphics.Dispose(); $frame.Dispose() }
    }
    $iconStream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($iconStream)
    try {
        $writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$frames.Count)
        $offset = 6 + 16 * $frames.Count
        foreach ($item in $frames) {
            $byteSize = if ($item.Size -eq 256) { 0 } else { $item.Size }
            $writer.Write([byte]$byteSize); $writer.Write([byte]$byteSize)
            $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([UInt16]1); $writer.Write([UInt16]32)
            $writer.Write([UInt32]$item.Bytes.Length); $writer.Write([UInt32]$offset)
            $offset += $item.Bytes.Length
        }
        foreach ($item in $frames) { $writer.Write([byte[]]$item.Bytes) }
        $writer.Flush()
        [IO.File]::WriteAllBytes($brandIco, $iconStream.ToArray())
    }
    finally { $writer.Dispose(); $iconStream.Dispose() }
    if ($PreviewPath) {
        $sheet = [Drawing.Bitmap]::new(760, 680)
        $g = [Drawing.Graphics]::FromImage($sheet)
        $font = [Drawing.Font]::new('Segoe UI', 10)
        try {
            $g.Clear([Drawing.Color]::FromArgb(20, 23, 31))
            $g.DrawString('Antes', $font, [Drawing.Brushes]::White, 20, 12)
            $g.DrawString(('Depois: +' + [Math]::Round(($IconScale - 1) * 100) + '%'), $font, [Drawing.Brushes]::White, 20, 346)
            $x = 20
            foreach ($item in $frames) {
                $stream = [IO.MemoryStream]::new([byte[]]$item.Bytes)
                $im = [Drawing.Image]::FromStream($stream)
                try {
                    $g.DrawImage($sourceImage, [Drawing.Rectangle]::new($x, 58, $item.Size, $item.Size),
                        0, 0, $sourceImage.Width, $sourceImage.Height, [Drawing.GraphicsUnit]::Pixel)
                    $g.DrawImageUnscaled($im, $x, 392)
                    $g.DrawString([string]$item.Size, $font, [Drawing.Brushes]::White, $x, 35)
                    $g.DrawString([string]$item.Size, $font, [Drawing.Brushes]::White, $x, 369)
                    $x += [Math]::Max(70, $item.Size + 20)
                } finally { $im.Dispose(); $stream.Dispose() }
            }
            $sheet.Save([IO.Path]::GetFullPath($PreviewPath), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $font.Dispose(); $g.Dispose(); $sheet.Dispose() }
    }
    Write-Output ('Marca gerada: PNG preservado; ICO 16, 20, 24, 32, 48 e 256 px; escala ' + $IconScale + 'x; viewport ' + $sourceOffset + ',' + $sourceOffset + ',' + $sourceSide + ',' + $sourceSide + '.')
}
finally { $sourceImage.Dispose() }
