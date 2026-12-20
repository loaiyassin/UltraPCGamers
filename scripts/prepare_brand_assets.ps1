$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$assetsDir = Join-Path $root 'assets'
if (-not (Test-Path $assetsDir)) { New-Item -ItemType Directory -Path $assetsDir | Out-Null }

$circleSrc = Join-Path $root 'Ultra Logo\cropped_circle_image.png'
$emblemSrc = Join-Path $root 'Ultra Logo\UAE Draft\LOGO.png'
$bgSrc     = Join-Path $root 'Ultra Logo\Email Signature\email_signature.png'

function Resize-Png {
    param([string]$src, [string]$dst, [int]$maxW, [int]$maxH)
    $img = [System.Drawing.Image]::FromFile($src)
    try {
        $ratio = [Math]::Min($maxW / $img.Width, $maxH / $img.Height)
        $w = [Math]::Max(1, [int][Math]::Round($img.Width * $ratio))
        $h = [Math]::Max(1, [int][Math]::Round($img.Height * $ratio))
        $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.Clear([System.Drawing.Color]::Transparent)
            $g.DrawImage($img, 0, 0, $w, $h)
            $g.Dispose()
            $bmp.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $bmp.Dispose()
        }
    } finally {
        $img.Dispose()
    }
}

function Create-MultiSizeIco {
    param([string]$srcPng, [string]$dstIco)
    $sizes = @(16, 32, 48, 64, 128, 256)
    $img = [System.Drawing.Image]::FromFile($srcPng)
    $pngStreams = @()
    try {
        foreach ($sz in $sizes) {
            $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.Clear([System.Drawing.Color]::Transparent)
            $g.DrawImage($img, 0, 0, $sz, $sz)
            $g.Dispose()
            $ms = New-Object System.IO.MemoryStream
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $bmp.Dispose()
            $pngStreams += ,($sz, $ms.ToArray())
            $ms.Dispose()
        }
    } finally {
        $img.Dispose()
    }

    $fs = [System.IO.File]::Create($dstIco)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        # ICONDIR header
        $bw.Write([UInt16]0)                   # Reserved
        $bw.Write([UInt16]1)                   # Type = ICO
        $bw.Write([UInt16]$pngStreams.Count)   # Count

        $offset = 6 + (16 * $pngStreams.Count)
        foreach ($entry in $pngStreams) {
            $sz = $entry[0]
            $bytes = $entry[1]
            $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
            $bw.Write($dimByte)                # Width
            $bw.Write($dimByte)                # Height
            $bw.Write([byte]0)                 # ColorCount
            $bw.Write([byte]0)                 # Reserved
            $bw.Write([UInt16]1)               # Planes
            $bw.Write([UInt16]32)              # BitCount
            $bw.Write([UInt32]$bytes.Length)   # BytesInRes
            $bw.Write([UInt32]$offset)         # ImageOffset
            $offset += $bytes.Length
        }
        foreach ($entry in $pngStreams) {
            $bw.Write($entry[1])
        }
    } finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}

function Create-WinPeWallpaper {
    param([string]$logoPath, [string]$dstJpg)
    $w = 1920; $h = 1080
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

        # Deep Obsidian to Dark Teal Radial-like Linear Gradient
        $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(10, 14, 20), [System.Drawing.Color]::FromArgb(9, 32, 42), 45)
        $g.FillRectangle($brush, $rect)
        $brush.Dispose()

        # Subtle glowing cyan accent bar at top & bottom
        $barBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, $w, 6)), [System.Drawing.Color]::FromArgb(22, 220, 204), [System.Drawing.Color]::FromArgb(0, 130, 168), 0)
        $g.FillRectangle($barBrush, 0, 0, $w, 6)
        $g.FillRectangle($barBrush, 0, $h - 6, $w, 6)
        $barBrush.Dispose()

        # Draw centered Ultra PC Gamers circular emblem
        if (Test-Path $logoPath) {
            $logo = [System.Drawing.Image]::FromFile($logoPath)
            try {
                $logoSz = 220
                $g.DrawImage($logo, [int](($w - $logoSz) / 2), 290, $logoSz, $logoSz)
            } finally {
                $logo.Dispose()
            }
        }

        $sf = New-Object System.Drawing.StringFormat
        $sf.Alignment = [System.Drawing.StringAlignment]::Center

        $fTitle = New-Object System.Drawing.Font('Segoe UI', 42, [System.Drawing.FontStyle]::Bold)
        $fSub   = New-Object System.Drawing.Font('Segoe UI', 20, [System.Drawing.FontStyle]::Regular)
        $fInfo  = New-Object System.Drawing.Font('Segoe UI', 14, [System.Drawing.FontStyle]::Regular)

        $bCyan = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(22, 220, 204))
        $bWhite = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(238, 244, 248))
        $bMuted = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(148, 163, 184))

        $g.DrawString('ULTRA PC GAMERS', $fTitle, $bWhite, ($w / 2), 545, $sf)
        $g.DrawString('BOOTABLE RESCUE & BSOD DIAGNOSTIC SUITE', $fSub, $bCyan, ($w / 2), 625, $sf)
        $g.DrawString('www.ultrapcgamers.com   |   +971 56 510 4010', $fInfo, $bMuted, ($w / 2), 680, $sf)

        $fTitle.Dispose(); $fSub.Dispose(); $fInfo.Dispose()
        $bCyan.Dispose(); $bWhite.Dispose(); $bMuted.Dispose(); $sf.Dispose()
        $g.Dispose()

        $bmp.Save($dstJpg, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    } finally {
        $bmp.Dispose()
    }
}

Write-Host "Generating Ultra PC Gamers brand assets..." -ForegroundColor Cyan
Create-MultiSizeIco -srcPng $circleSrc -dstIco (Join-Path $assetsDir 'ultra_icon.ico')
Resize-Png -src $circleSrc -dst (Join-Path $assetsDir 'ultra_logo_mark.png') -maxW 180 -maxH 180
Resize-Png -src $emblemSrc -dst (Join-Path $assetsDir 'ultra_emblem.png') -maxW 140 -maxH 180
Create-WinPeWallpaper -logoPath $circleSrc -dstJpg (Join-Path $assetsDir 'winpe_wallpaper.jpg')

Get-ChildItem $assetsDir | Select-Object Name, Length | Format-Table -AutoSize
