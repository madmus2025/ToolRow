param([string]$Out = "$PSScriptRoot\src\app.ico")
# Draws the QuickDock icon (gradient tile with four white squares) and writes a multi-size .ico
Add-Type -AssemblyName System.Drawing

function New-RoundPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min($r * 2, [Math]::Min($w, $h))
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $m = [single]($s * 0.04)
    $rect = New-Object System.Drawing.RectangleF $m, $m, ([single]($s - 2 * $m)), ([single]($s - 2 * $m))
    $bg = New-RoundPath $rect.X $rect.Y $rect.Width $rect.Height ([single]($s * 0.22))
    $c1 = [System.Drawing.Color]::FromArgb(255, 0, 120, 215)
    $c2 = [System.Drawing.Color]::FromArgb(255, 124, 77, 255)
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $c1, $c2, ([single]45)
    $g.FillPath($br, $bg)
    $pad = $s * 0.24; $gap = $s * 0.09
    $tile = ($s - 2 * $pad - $gap) / 2
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(245, 255, 255, 255))
    $soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 255, 255, 255))
    for ($i = 0; $i -lt 4; $i++) {
        $x = $pad + ($i % 2) * ($tile + $gap)
        $y = $pad + [Math]::Floor($i / 2) * ($tile + $gap)
        $tp = New-RoundPath ([single]$x) ([single]$y) ([single]$tile) ([single]$tile) ([single]($tile * 0.3))
        if ($i -eq 3) { $g.FillPath($soft, $tp) } else { $g.FillPath($white, $tp) }
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = New-Object System.Collections.ArrayList
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    if ($s -ge 256) {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    } else {
        $bw = New-Object System.IO.BinaryWriter $ms
        $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
        $bw.Write([int]40); $bw.Write([int]$s); $bw.Write([int]($s * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
        $bw.Write([int]0); $bw.Write([int]($s * $s * 4 + $maskRow * $s)); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
        for ($y = $s - 1; $y -ge 0; $y--) {
            for ($x = 0; $x -lt $s; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
            }
        }
        $bw.Write((New-Object byte[] ($maskRow * $s)))
        $bw.Flush()
    }
    [void]$images.Add(@($s, $ms.ToArray()))
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($im in $images) {
    $s = $im[0]; $b = [byte[]]$im[1]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$b.Length); $w.Write([int]$offset)
    $offset += $b.Length
}
foreach ($im in $images) { $w.Write([byte[]]$im[1]) }
$w.Close()
Write-Output "Icon written: $Out"
