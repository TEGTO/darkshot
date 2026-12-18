# Regenerates assets/icon.ico, assets/tray.ico and assets/splash.png.
# Dev-only (uses System.Drawing from Windows PowerShell); the app itself never loads System.Drawing.
# Usage: powershell -ExecutionPolicy Bypass -File tools/make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assets = Join-Path $PSScriptRoot '..\assets'
New-Item -ItemType Directory -Force $assets | Out-Null

$background = [System.Drawing.Color]::FromArgb(255, 0x1E, 0x1E, 0x24)
$accent = [System.Drawing.Color]::FromArgb(255, 0x8B, 0x5C, 0xF6)

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

# Logo: dark rounded square with two violet selection corners (top-left, bottom-right).
function Draw-Logo([System.Drawing.Graphics]$g, [float]$x, [float]$y, [float]$s) {
    $g.SmoothingMode = 'AntiAlias'
    $g.FillPath((New-Object System.Drawing.SolidBrush $background), (New-RoundedRect $x $y $s $s ($s * 0.22)))

    $stroke = [Math]::Max(2, $s * 0.11)
    $pen = New-Object System.Drawing.Pen $accent, $stroke
    $pen.StartCap = 'Square'; $pen.EndCap = 'Square'; $pen.LineJoin = 'Miter'
    $m = $s * 0.24; $arm = $s * 0.26
    $l = $x + $m; $t = $y + $m; $r = $x + $s - $m; $b = $y + $s - $m
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $l, ($t + $arm)), (New-Object System.Drawing.PointF $l, $t), (New-Object System.Drawing.PointF ($l + $arm), $t)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $r, ($b - $arm)), (New-Object System.Drawing.PointF $r, $b), (New-Object System.Drawing.PointF ($r - $arm), $b)))
}

function New-LogoPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    Draw-Logo $g 0 0 $size
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

# ICO container with PNG-compressed entries (supported since Vista).
function Write-Ico([string]$path, [int[]]$sizes) {
    $images = $sizes | ForEach-Object { , (New-LogoPng $_) }
    $fs = [System.IO.File]::Create($path)
    $w = New-Object System.IO.BinaryWriter $fs
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
        $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($img in $images) { $w.Write($img) }
    $w.Dispose()
}

Write-Ico (Join-Path $assets 'icon.ico') @(16, 20, 24, 32, 40, 48, 64, 128, 256)
Write-Ico (Join-Path $assets 'tray.ico') @(16, 20, 24, 32, 40, 48)

# Installer splash shown by Velopack Setup.exe while it installs.
$splash = New-Object System.Drawing.Bitmap 480, 300
$g = [System.Drawing.Graphics]::FromImage($splash)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.Color]::FromArgb(255, 0x14, 0x14, 0x18))
Draw-Logo $g 190 60 100
$font = New-Object System.Drawing.Font 'Segoe UI Semibold', 22
$format = New-Object System.Drawing.StringFormat
$format.Alignment = 'Center'
$g.DrawString('Darkshot', $font, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xE6, 0xE6, 0xEB))), (New-Object System.Drawing.RectangleF 0, 185, 480, 40), $format)
$g.Dispose()
$splash.Save((Join-Path $assets 'splash.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$splash.Dispose()

Write-Host "Icons written to $((Resolve-Path $assets).Path)"