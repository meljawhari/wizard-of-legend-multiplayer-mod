# Draws thunderstore\icon.png, the picture of the package for mod managers: our own work, nothing of the game's art. 256x256, as Thunderstore demands.
# Usage: .\scripts\draw-icon.ps1 [-Out <file>] [-Size 512]; docs\icon.png, the picture at the top of README.md, is the same one in 512x512
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.
param([string]$Out = (Join-Path (Split-Path -Parent $PSScriptRoot) "thunderstore\icon.png"), [int]$Size = 256)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$side = 256   # what everything below is measured in
$picture = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($picture)
function Color([string]$hex) { return [System.Drawing.ColorTranslator]::FromHtml($hex) }
function Point($x, $y) { return New-Object System.Drawing.PointF ([single]$x), ([single]$y) }
try {
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($Size / 256.0, $Size / 256.0)
    $all = New-Object System.Drawing.Rectangle 0, 0, $side, $side
    $night = New-Object System.Drawing.Drawing2D.LinearGradientBrush $all, (Color '#2B1B4D'), (Color '#0E0B1F'), 90
    $g.FillRectangle($night, $all)
    $g.DrawRectangle((New-Object System.Drawing.Pen (Color '#8E6BD8'), 8), 4, 4, $side - 8, $side - 8)
    # Four wizards, joined with each other.
    $wizards = @(@(72, 84, '#F0563C'), @(184, 84, '#3FA9F5'), @(72, 192, '#5BC46B'), @(184, 192, '#F6C445'))
    $line = New-Object System.Drawing.Pen (Color '#B9A3EE'), 7
    foreach ($a in $wizards) { foreach ($b in $wizards) { $g.DrawLine($line, (Point $a[0] $a[1]), (Point $b[0] $b[1])) } }
    $light = New-Object System.Drawing.SolidBrush (Color '#FFFFFF')
    $g.FillEllipse($light, 114, 124, 28, 28)
    $dark = New-Object System.Drawing.SolidBrush (Color '#17102B')
    foreach ($w in $wizards) {
        $x = $w[0]; $y = $w[1]
        $own = New-Object System.Drawing.SolidBrush (Color $w[2])
        $g.FillEllipse($dark, $x - 46, $y - 50, 92, 92)
        $g.FillEllipse($own, $x - 24, $y - 12, 48, 44)                                           # the face
        $g.FillPolygon($own, [System.Drawing.PointF[]]@((Point ($x - 30) ($y - 2)), (Point ($x + 8) ($y - 46)), (Point ($x + 30) ($y - 2))))   # the hat
        $g.FillEllipse($dark, $x - 38, $y - 10, 76, 17)
        $g.FillEllipse($own, $x - 35, $y - 8, 70, 12)                                            # its brim
        $g.FillEllipse($dark, $x - 13, $y + 10, 8, 11)
        $g.FillEllipse($dark, $x + 5, $y + 10, 8, 11)
    }
    $picture.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally { $g.Dispose(); $picture.Dispose() }
Write-Host "[icon] $Out"
