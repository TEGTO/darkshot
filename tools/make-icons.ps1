# Regenerates assets/icon.ico, assets/tray.ico and assets/splash.png from assets/logo.svg.
# Dev-only: Edge renders the SVG (Windows ships no SVG rasterizer), System.Drawing scales it; the app loads neither.
# Usage: powershell -ExecutionPolicy Bypass -File tools/make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assets = (Resolve-Path (Join-Path $PSScriptRoot '..\assets')).Path
$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge is needed to render assets/logo.svg' }

# Rendered once, large, then scaled down: Edge's own small renders snap thin strokes unevenly.
$work = Join-Path ([System.IO.Path]::GetTempPath()) "darkshot-icons-$PID"
New-Item -ItemType Directory -Force $work | Out-Null
$svgUrl = ([System.Uri](Join-Path $assets 'logo.svg')).AbsoluteUri
$page = Join-Path $work 'logo.html'
Set-Content $page "<!DOCTYPE html><html><body style=`"margin:0;background:transparent`"><img src=`"$svgUrl`" width=`"1024`" height=`"1024`" style=`"display:block`"></body></html>"
$render = Join-Path $work 'logo.png'
# Its own process: Edge reports on stderr, which Windows PowerShell would turn into a terminating error.
Start-Process $edge -Wait -WindowStyle Hidden -ArgumentList @(
    '--headless=new', '--disable-gpu', '--hide-scrollbars', '--default-background-color=00000000', '--window-size=1024,1024',
    "`"--user-data-dir=$(Join-Path $work 'profile')`"", "`"--screenshot=$render`"", ([System.Uri]$page).AbsoluteUri)
if (-not (Test-Path $render)) { throw 'Edge did not render assets/logo.svg' }
$logo = [System.Drawing.Image]::FromFile($render)

function Draw-Logo([System.Drawing.Graphics]$g, [float]$x, [float]$y, [float]$s) {
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.SmoothingMode = 'AntiAlias'
    $g.DrawImage($logo, $x, $y, $s, $s)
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
$g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.Color]::FromArgb(255, 0x14, 0x14, 0x18))
Draw-Logo $g 190 60 100
$font = New-Object System.Drawing.Font 'Segoe UI Semibold', 22
$format = New-Object System.Drawing.StringFormat
$format.Alignment = 'Center'
$g.DrawString('Darkshot', $font, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xE6, 0xE6, 0xEB))), (New-Object System.Drawing.RectangleF 0, 185, 480, 40), $format)
$g.Dispose()
$splash.Save((Join-Path $assets 'splash.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$splash.Dispose()

$logo.Dispose()
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Write-Host "Icons written to $assets"