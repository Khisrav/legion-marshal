param([string]$OutIco)
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $f = $s / 256.0

    # Shield
    $shield = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        [System.Drawing.PointF]::new(128*$f, 12*$f),
        [System.Drawing.PointF]::new(228*$f, 48*$f),
        [System.Drawing.PointF]::new(220*$f, 140*$f),
        [System.Drawing.PointF]::new(128*$f, 244*$f),
        [System.Drawing.PointF]::new(36*$f, 140*$f),
        [System.Drawing.PointF]::new(28*$f, 48*$f)
    )
    $shield.AddPolygon($pts)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $s, $s
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 255, 120, 30)), ([System.Drawing.Color]::FromArgb(255, 200, 40, 20)), 90.0
    $g.FillPath($brush, $shield)

    # Two chevrons
    $penWidth = [Math]::Max(1.5, 26*$f)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $penWidth
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    foreach ($y in @(92, 148)) {
        $g.DrawLines($pen, @(
            [System.Drawing.PointF]::new(78*$f, $y*$f),
            [System.Drawing.PointF]::new(128*$f, ($y+40)*$f),
            [System.Drawing.PointF]::new(178*$f, $y*$f)))
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { ,(New-IconPng $s) }

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $data = $images[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$data.Length); $w.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $w.Write($data) }
$w.Flush()
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
"wrote $OutIco ($($out.Length) bytes)"
