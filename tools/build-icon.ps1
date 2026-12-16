# Copyright (C) 2026 YYC8039 and PartsDesk contributors
# SPDX-License-Identifier: GPL-3.0-only
param([string]$Destination)
$ErrorActionPreference = 'Stop'
$base = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Destination)) { $Destination = Join-Path $base 'src\PartsDesk.ico' }
[xml]$svg = Get-Content -LiteralPath (Join-Path $base 'assets\PartsDesk-icon.svg') -Raw
$shapes = @($svg.DocumentElement.ChildNodes | Where-Object NodeType -eq Element)
if ($svg.DocumentElement.LocalName -ne 'svg' -or $svg.DocumentElement.GetAttribute('viewBox') -ne '0 0 64 64' -or -not $shapes.Count) { throw 'Unexpected icon view box.' }
$components = foreach ($r in $shapes) {
    if ($r.LocalName -ne 'rect' -or $r.GetAttribute('fill') -notmatch '^#[0-9a-fA-F]{6}$') { throw 'The icon generator supports solid RGB rectangles only.' }
    $obj = [ordered]@{}
    foreach ($name in @('x','y','width','height','rx')) {
        $obj[$name] = [float]::Parse($r.GetAttribute($name),[Globalization.CultureInfo]::InvariantCulture)
    }
    $obj['fill'] = $r.GetAttribute('fill')
    [pscustomobject]$obj
}
Add-Type -AssemblyName System.Drawing
$sizes = @(16,24,32,48,64,128,256)
$pictures = New-Object 'Collections.Generic.List[byte[]]'
foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $bmp.SetResolution(96,96)
        $g = [Drawing.Graphics]::FromImage($bmp)
        try {
            $g.Clear([Drawing.Color]::Transparent)
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.ScaleTransform([float]($size / 64.0),[float]($size / 64.0))
            foreach ($r in $components) {
                $shape = [Drawing.Drawing2D.GraphicsPath]::new()
                $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($r.fill))
                try {
                    $diameter = [float](2 * [Math]::Min([double]$r.rx,[Math]::Min($r.width,$r.height)/2))
                    if ($diameter -le 0) {
                        $shape.AddRectangle([Drawing.RectangleF]::new($r.x,$r.y,$r.width,$r.height))
                    } else {
                        $shape.AddArc([float]$r.x,[float]$r.y,$diameter,$diameter,180,90)
                        $shape.AddArc([float]($r.x+$r.width-$diameter),[float]$r.y,$diameter,$diameter,270,90)
                        $shape.AddArc([float]($r.x+$r.width-$diameter),[float]($r.y+$r.height-$diameter),$diameter,$diameter,0,90)
                        $shape.AddArc([float]$r.x,[float]($r.y+$r.height-$diameter),$diameter,$diameter,90,90)
                        $shape.CloseFigure()
                    }
                    $g.FillPath($brush,$shape)
                } finally { $brush.Dispose(); $shape.Dispose() }
            }
        } finally { $g.Dispose() }
        $stream = [IO.MemoryStream]::new()
        try { $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png); $pictures.Add($stream.ToArray()) }
        finally { $stream.Dispose() }
    } finally { $bmp.Dispose() }
}
$out = [IO.File]::Create([IO.Path]::GetFullPath($Destination))
$writer = [IO.BinaryWriter]::new($out)
try {
    $writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $side = [byte]($sizes[$i] % 256)
        $writer.Write($side); $writer.Write($side); $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([UInt16]1); $writer.Write([UInt16]32)
        $writer.Write([UInt32]$pictures[$i].Length); $writer.Write([UInt32]$offset)
        $offset += $pictures[$i].Length
    }
    foreach ($picture in $pictures) { $writer.Write($picture) }
} finally { $writer.Dispose() }
"Built Windows application file icon: $Destination"
