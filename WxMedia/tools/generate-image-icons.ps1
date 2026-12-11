param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\assets\icons\image")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$AppColor = "#0067C0"
$AppName = "wximage"
$Sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

$Formats = @(
    @{ Label = "JPG";  File = "jpg";  Color = "#0067C0" },
    @{ Label = "PNG";  File = "png";  Color = "#0F7B6C" },
    @{ Label = "GIF";  File = "gif";  Color = "#7A4DBF" },
    @{ Label = "BMP";  File = "bmp";  Color = "#C2410C" },
    @{ Label = "WEBP"; File = "webp"; Color = "#B42318" },
    @{ Label = "TIF";  File = "tif";  Color = "#2E7D32" },
    @{ Label = "ICO";  File = "ico";  Color = "#8A6D00" }
)

function New-Color([string]$Hex) {
    return [System.Drawing.ColorTranslator]::FromHtml($Hex)
}

function New-RoundedPath([float]$X, [float]$Y, [float]$W, [float]$H, [float]$R) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $R * 2.0
    if ($d -gt $W) { $d = $W }
    if ($d -gt $H) { $d = $H }
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-Graphics([System.Drawing.Bitmap]$Bitmap) {
    $g = [System.Drawing.Graphics]::FromImage($Bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)
    return $g
}

function New-AppBitmap([int]$Size) {
    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = New-Graphics $bmp

    $margin = [float]($Size * 0.04)
    $radius = [float]($Size * 0.22)
    $path = New-RoundedPath $margin $margin ([float]($Size - 2 * $margin)) ([float]($Size - 2 * $margin)) $radius
    $bg = [System.Drawing.SolidBrush]::new((New-Color $AppColor))
    $g.FillPath($bg, $path)
    $bg.Dispose()
    $path.Dispose()

    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)

    # Sun
    $sunX = [float]($Size * 0.62)
    $sunY = [float]($Size * 0.33)
    $sunR = [float]($Size * 0.085)
    $g.FillEllipse($white, $sunX - $sunR, $sunY - $sunR, $sunR * 2, $sunR * 2)

    # Mountains
    $points = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($Size * 0.20), [float]($Size * 0.74)),
        [System.Drawing.PointF]::new([float]($Size * 0.40), [float]($Size * 0.47)),
        [System.Drawing.PointF]::new([float]($Size * 0.54), [float]($Size * 0.62)),
        [System.Drawing.PointF]::new([float]($Size * 0.66), [float]($Size * 0.50)),
        [System.Drawing.PointF]::new([float]($Size * 0.82), [float]($Size * 0.74))
    )
    $g.FillPolygon($white, $points)
    $white.Dispose()

    $g.Dispose()
    return $bmp
}

function New-FileBitmap([int]$Size, [string]$Label, [string]$ColorHex) {
    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = New-Graphics $bmp

    $accent = New-Color $ColorHex
    $docX = [float]($Size * 0.17)
    $docY = [float]($Size * 0.05)
    $docW = [float]($Size * 0.66)
    $docH = [float]($Size * 0.90)
    $radius = [float]($Size * 0.06)
    $doc = New-RoundedPath $docX $docY $docW $docH $radius

    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $g.FillPath($white, $doc)
    $border = [System.Drawing.Pen]::new((New-Color "#D0D0D0"), [float]([Math]::Max(1.0, $Size * 0.012)))
    $g.DrawPath($border, $doc)

    # Folded corner
    $fold = [float]($Size * 0.20)
    $foldPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), $docY),
        [System.Drawing.PointF]::new([float]($docX + $docW), [float]($docY + $fold)),
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), [float]($docY + $fold))
    )
    $foldBrush = [System.Drawing.SolidBrush]::new((New-Color "#DCDCDC"))
    $g.FillPolygon($foldBrush, $foldPoints)
    $foldBrush.Dispose()

    # Photo area
    $photoX = [float]($Size * 0.23)
    $photoY = [float]($Size * 0.16)
    $photoW = [float]($Size * 0.54)
    $photoH = [float]($Size * 0.50)
    $photoPath = New-RoundedPath $photoX $photoY $photoW $photoH ([float]($Size * 0.03))
    $photoBrush = [System.Drawing.SolidBrush]::new($accent)
    $g.FillPath($photoBrush, $photoPath)

    $photoWhite = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $sunR = [float]($Size * 0.045)
    $g.FillEllipse($photoWhite, [float]($photoX + $photoW * 0.62), [float]($photoY + $photoH * 0.18), $sunR * 2, $sunR * 2)
    $mountainPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($photoX + $photoW * 0.08), [float]($photoY + $photoH * 0.85)),
        [System.Drawing.PointF]::new([float]($photoX + $photoW * 0.36), [float]($photoY + $photoH * 0.40)),
        [System.Drawing.PointF]::new([float]($photoX + $photoW * 0.52), [float]($photoY + $photoH * 0.65)),
        [System.Drawing.PointF]::new([float]($photoX + $photoW * 0.66), [float]($photoY + $photoH * 0.48)),
        [System.Drawing.PointF]::new([float]($photoX + $photoW * 0.92), [float]($photoY + $photoH * 0.85))
    )
    $g.FillPolygon($photoWhite, $mountainPoints)
    $photoWhite.Dispose()
    $photoBrush.Dispose()
    $photoPath.Dispose()

    # Bottom band + format label
    $bandTop = [float]($docY + $docH * 0.74)
    $g.SetClip($doc)
    $bandBrush = [System.Drawing.SolidBrush]::new($accent)
    $g.FillRectangle($bandBrush, [float]$docX, $bandTop, [float]$docW, [float]($docY + $docH - $bandTop))
    $bandBrush.Dispose()
    $g.ResetClip()

    if ($Size -ge 48 -and $Label.Length -gt 0) {
        $fontSize = [float]([Math]::Max(8.0, $Size * 0.12))
        $font = [System.Drawing.Font]::new("Segoe UI", $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $textBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
        $format = [System.Drawing.StringFormat]::new()
        $format.Alignment = [System.Drawing.StringAlignment]::Center
        $format.LineAlignment = [System.Drawing.StringAlignment]::Center
        $rect = [System.Drawing.RectangleF]::new([float]$docX, $bandTop, [float]$docW, [float]($docY + $docH - $bandTop))
        $g.DrawString($Label, $font, $textBrush, $rect, $format)
        $format.Dispose()
        $textBrush.Dispose()
        $font.Dispose()
    }

    $border.Dispose()
    $white.Dispose()
    $doc.Dispose()
    $g.Dispose()
    return $bmp
}

function Get-PngBytes([System.Drawing.Bitmap]$Bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return ,$bytes
}

function Write-Ico([string]$Path, [System.Collections.Generic.List[byte[]]]$Pngs, [int[]]$Sizes) {
    $stream = [System.IO.File]::Create($Path)
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$Pngs.Count)
        $offset = 6 + 16 * $Pngs.Count
        for ($i = 0; $i -lt $Pngs.Count; $i++) {
            $size = $Sizes[$i]
            $dim = if ($size -ge 256) { 0 } else { $size }
            $writer.Write([byte]$dim)
            $writer.Write([byte]$dim)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$Pngs[$i].Length)
            $writer.Write([UInt32]$offset)
            $offset += $Pngs[$i].Length
        }
        foreach ($png in $Pngs) {
            $writer.Write([byte[]]$png)
        }
    } finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

function Write-AppSvg([string]$Path) {
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxImage">
  <rect x="10" y="10" width="236" height="236" rx="52" fill="$AppColor"/>
  <circle cx="159" cy="84" r="22" fill="#FFFFFF"/>
  <path d="M51 190 L102 120 L138 159 L169 128 L210 190 Z" fill="#FFFFFF"/>
</svg>
"@
    [System.IO.File]::WriteAllText($Path, $svg, [System.Text.UTF8Encoding]::new($false))
}

function Write-FileSvg([string]$Path, [string]$Label, [string]$ColorHex) {
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxImage file">
  <defs><clipPath id="doc"><rect x="44" y="14" width="168" height="228" rx="14"/></clipPath></defs>
  <rect x="44" y="14" width="168" height="228" rx="14" fill="#FFFFFF" stroke="#D0D0D0" stroke-width="3"/>
  <path d="M164 14 L212 62 L164 62 Z" fill="#DCDCDC" stroke="#C8C8C8" stroke-width="2"/>
  <rect x="59" y="41" width="138" height="128" rx="8" fill="$ColorHex"/>
  <circle cx="151" cy="71" r="11" fill="#FFFFFF"/>
  <path d="M70 156 L115 92 L146 127 L173 101 L201 156 Z" fill="#FFFFFF"/>
  <path d="M44 183 L212 183 L212 242 L44 242 Z" fill="$ColorHex" clip-path="url(#doc)"/>
  <text x="128" y="221" text-anchor="middle" font-family="Segoe UI, Microsoft YaHei UI, sans-serif" font-size="26" font-weight="700" fill="#FFFFFF">$Label</text>
</svg>
"@
    [System.IO.File]::WriteAllText($Path, $svg, [System.Text.UTF8Encoding]::new($false))
}

function Export-IconSet([string]$Dir, [string]$Name, [scriptblock]$BitmapFactory, [scriptblock]$SvgFactory) {
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
    $pngs = [System.Collections.Generic.List[byte[]]]::new()
    foreach ($size in $Sizes) {
        $bmp = & $BitmapFactory $size
        $pngs.Add((Get-PngBytes $bmp))
        if ($size -eq 256) {
            $bmp.Save((Join-Path $Dir "$Name-256.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        $bmp.Dispose()
    }
    Write-Ico (Join-Path $Dir "$Name.ico") $pngs $Sizes
    & $SvgFactory (Join-Path $Dir "$Name.svg")
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Export-IconSet $OutDir $AppName { param($s) New-AppBitmap $s } { param($p) Write-AppSvg $p }
foreach ($fmt in $Formats) {
    $f = $fmt
    Export-IconSet $OutDir $f.File { param($s) New-FileBitmap $s $f.Label $f.Color } { param($p) Write-FileSvg $p $f.Label $f.Color }
}

$master = New-AppBitmap 1024
$master.Save((Join-Path $OutDir "$AppName-1024.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$master.Dispose()

Write-Host "Image icons generated:"
Get-ChildItem -File $OutDir | Sort-Object Name | ForEach-Object { Write-Host "  $($_.Name)" }
