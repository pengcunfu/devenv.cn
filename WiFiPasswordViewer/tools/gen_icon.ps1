param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\src\resources\icon.ico')
)

Add-Type -AssemblyName System.Drawing

function New-WifiBitmap {
    param([int]$Size)

    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $scale = $Size / 256.0
    $bgColor = [System.Drawing.Color]::FromArgb(255, 30, 41, 59)       # slate-800
    $accent  = [System.Drawing.Color]::FromArgb(255, 96, 165, 250)     # blue-400

    # Rounded-square background
    $rx = 8 * $scale
    $ry = 8 * $scale
    $rw = 240 * $scale
    $rh = 240 * $scale
    $rect = [System.Drawing.RectangleF]::new($rx, $ry, $rw, $rh)
    $radius = 56 * $scale
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($rect.X, $rect.Y, $radius, $radius, 180, 90)
    $path.AddArc($rect.Right - $radius, $rect.Y, $radius, $radius, 270, 90)
    $path.AddArc($rect.Right - $radius, $rect.Bottom - $radius, $radius, $radius, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $radius, $radius, $radius, 90, 90)
    $path.CloseFigure()
    $bgBrush = [System.Drawing.SolidBrush]::new($bgColor)
    $g.FillPath($bgBrush, $path)

    # WiFi arcs (bulge upward: start 200, sweep 140 => passes 270/12 o'clock)
    $pen = [System.Drawing.Pen]::new($accent, 18 * $scale)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $cx = 128.0 * $scale
    $cy = 168.0 * $scale
    foreach ($radius in @(58, 82, 106)) {
        $r = $radius * $scale
        $g.DrawArc($pen, $cx - $r, $cy - $r, 2 * $r, 2 * $r, 200, 140)
    }

    # Connection dot
    $dotBrush = [System.Drawing.SolidBrush]::new($accent)
    $dotR = 13.0 * $scale
    $g.FillEllipse($dotBrush, $cx - $dotR, $cy - $dotR, 2 * $dotR, 2 * $dotR)

    $g.Dispose()
    return $bmp
}

function ConvertTo-Bmp32Ico {
    param([System.Drawing.Bitmap]$bmp)

    $w = $bmp.Width
    $h = $bmp.Height
    $rect = [System.Drawing.Rectangle]::new(0, 0, $w, $h)
    $data = $bmp.LockBits(
        $rect,
        [System.Drawing.Imaging.ImageLockMode]::ReadOnly,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $pixels = New-Object byte[] ($stride * $h)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length)
    $bmp.UnlockBits($data)

    # ICO expects bottom-up rows; LockBits returns top-down, so flip.
    $rowBytes = New-Object byte[] $stride
    for ($y = 0; $y -lt [int]($h / 2); $y++) {
        [Array]::Copy($pixels, $y * $stride, $rowBytes, 0, $stride)
        [Array]::Copy($pixels, ($h - 1 - $y) * $stride, $pixels, $y * $stride, $stride)
        [Array]::Copy($rowBytes, 0, $pixels, ($h - 1 - $y) * $stride, $stride)
    }

    # Monochrome AND mask, all zeros => fully opaque (alpha channel handles transparency)
    $maskStride = [Math]::Ceiling($w / 32.0) * 4
    $mask = New-Object byte[] ($maskStride * $h)

    $ms = [System.IO.MemoryStream]::new()
    $bw = [System.IO.BinaryWriter]::new($ms)
    $bw.Write([uint32]40)
    $bw.Write([int32]$w)
    $bw.Write([int32]($h * 2))
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]0)
    $bw.Write([uint32]($pixels.Length + $mask.Length))
    $bw.Write([int32]0)
    $bw.Write([int32]0)
    $bw.Write([uint32]0)
    $bw.Write([uint32]0)
    $bw.Write($pixels)
    $bw.Write($mask)
    $bw.Flush()
    $out = $ms.ToArray()
    $ms.Dispose()
    return ,$out
}

function Write-IconFile {
    param(
        [string]$Path,
        [int[]]$Sizes
    )

    $png = $null
    $entries = @()
    foreach ($size in $Sizes) {
        $bmp = New-WifiBitmap -Size $size
        if ($size -eq 256) {
            $ms = [System.IO.MemoryStream]::new()
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $png = $ms.ToArray()
        } else {
            $entries += , @{ Size = $size; Data = (ConvertTo-Bmp32Ico -bmp $bmp) }
        }
        $bmp.Dispose()
    }

    $count = $Sizes.Count
    $offset = 6 + 16 * $count
    $fs = [System.IO.File]::Create($Path)
    $bw = [System.IO.BinaryWriter]::new($fs)
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$count)

    foreach ($size in $Sizes) {
        if ($size -eq 256) {
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$png.Length)
            $bw.Write([uint32]$offset)
            $offset += $png.Length
        } else {
            $entry = $entries | Where-Object { $_.Size -eq $size } | Select-Object -First 1
            $bw.Write([byte]$size)
            $bw.Write([byte]$size)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$entry.Data.Length)
            $bw.Write([uint32]$offset)
            $offset += $entry.Data.Length
        }
    }

    foreach ($size in $Sizes) {
        if ($size -eq 256) {
            $bw.Write($png)
        } else {
            $entry = $entries | Where-Object { $_.Size -eq $size } | Select-Object -First 1
            $bw.Write($entry.Data)
        }
    }

    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

$resolved = [System.IO.Path]::GetFullPath($OutFile)
$dir = [System.IO.Path]::GetDirectoryName($resolved)
if (-not (Test-Path $dir)) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
}
Write-IconFile -Path $resolved -Sizes @(16, 24, 32, 48, 256)
Write-Host "icon written: $resolved"
