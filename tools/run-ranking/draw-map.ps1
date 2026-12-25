# Draws the maps for the reader's pages (pages.py writes the list): who holds which castle and town on one day.
param([Parameter(Mandatory)][string]$List)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$l = [IO.File]::ReadAllText($List, [Text.Encoding]::UTF8) | ConvertFrom-Json
$c = $l.crop; $s = [double]$l.scale; $w = [int](($c.x1 - $c.x0) * $s); $h = [int](($c.y1 - $c.y0) * $s)
$land = [Drawing.Image]::FromFile($l.picture)
$small = New-Object Drawing.Font('Segoe UI', 13, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
$big = New-Object Drawing.Font('Segoe UI', 26, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
$ink = [Drawing.Brushes]::Black; $edge = New-Object Drawing.Pen([Drawing.Color]::Black, 2); $veil = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(120, 255, 255, 255))
$paper = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(235, 255, 255, 255))
$fill = @{}; foreach ($k in $l.colours.PSObject.Properties) { $fill[$k.Name] = New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml($k.Value.colour)) }
function Mark($g, $kind, $who, [double]$x, [double]$y) {
    if ($kind -eq 'town') { $g.FillRectangle($fill[$who], [single]($x - 9), [single]($y - 9), 18, 18); $g.DrawRectangle($edge, [single]($x - 9), [single]($y - 9), 18, 18) }
    else { $g.FillEllipse($fill[$who], [single]($x - 7), [single]($y - 7), 14, 14); $g.DrawEllipse($edge, [single]($x - 7), [single]($y - 7), 14, 14) }
}
foreach ($m in $l.maps) {
    $b = New-Object Drawing.Bitmap($w, $h); $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'
    # the picture has north at the top and one point for each unit of the map
    $from = New-Object Drawing.RectangleF([single]($c.x0 - $l.west), [single]($l.north - $c.y1), [single]($c.x1 - $c.x0), [single]($c.y1 - $c.y0))
    $g.DrawImage($land, (New-Object Drawing.RectangleF(0, 0, $w, $h)), $from, [Drawing.GraphicsUnit]::Pixel); $g.FillRectangle($veil, 0, 0, $w, $h)
    foreach ($p in $m.places) { Mark $g $p.kind $p.who (($p.x - $c.x0) * $s) (($c.y1 - $p.y) * $s) }
    foreach ($p in $m.places) {
        $x = ($p.x - $c.x0) * $s + 11; $y = ($c.y1 - $p.y) * $s - 9; $z = $g.MeasureString($p.name, $small)
        if ($x + $z.Width -gt $w) { $x = $x - $z.Width - 22 }
        $g.FillRectangle($veil, [single]$x, [single]($y + 2), $z.Width - 3, 15); $g.DrawString($p.name, $small, $ink, [single]$x, [single]$y)
    }
    $n = $l.colours.PSObject.Properties | Measure-Object; $g.FillRectangle($paper, 0, 0, 430, 78 + 24 * $n.Count); $g.DrawString($m.title, $big, $ink, 10, 6); $y = 50
    foreach ($k in $l.colours.PSObject.Properties) { Mark $g 'castle' $k.Name 22 ($y + 9); $g.DrawString($k.Value.name, $small, $ink, 38, $y); $y += 24 }
    $g.DrawString('Squares are towns, circles are castles.', $small, $ink, 10, $y)
    $b.Save($m.out, [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose()
}
$land.Dispose()
