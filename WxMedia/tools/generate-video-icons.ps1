param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\assets\icons\video")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$AppColor = "#0067C0"
$AppName = "wxvideo"
$Sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

# IconIndex：1=应用，2=mp4/m4v，3=mov，4=avi，5=wmv，6=mkv
$Formats = @(
    @{ Label = "MP4"; File = "mp4"; Color = "#0067C0" },
    @{ Label = "MOV"; File = "mov"; Color = "#0F7B6C" },
    @{ Label = "AVI"; File = "avi"; Color = "#7A4DBF" },
    @{ Label = "WMV"; File = "wmv"; Color = "#C2410C" },
    @{ Label = "MKV"; File = "mkv"; Color = "#B42318" }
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

    # Screen frame
    $frameX = [float]($Size * 0.22)
    $frameY = [float]($Size * 0.28)
    $frameW = [float]($Size * 0.56)
    $frameH = [float]($Size * 0.40)
    $frame = New-RoundedPath $frameX $frameY $frameW $frameH ([float]($Size * 0.05))
    $penW = [float]([Math]::Max(1.5, $Size * 0.045))
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, $penW)
    $g.DrawPath($pen, $frame)
    $pen.Dispose()
    $frame.Dispose()

    # Play triangle inside screen
    $points = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($Size * 0.40), [float]($Size * 0.36)),
        [System.Drawing.PointF]::new([float]($Size * 0.40), [float]($Size * 0.60)),
        [System.Drawing.PointF]::new([float]($Size * 0.62), [float]($Size * 0.48))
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

    $fold = [float]($Size * 0.20)
    $foldPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), $docY),
        [System.Drawing.PointF]::new([float]($docX + $docW), [float]($docY + $fold)),
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), [float]($docY + $fold))
    )
    $foldBrush = [System.Drawing.SolidBrush]::new((New-Color "#DCDCDC"))
    $g.FillPolygon($foldBrush, $foldPoints)
    $foldBrush.Dispose()

    # Screen + play
    $screenX = [float]($Size * 0.26)
    $screenY = [float]($Size * 0.20)
    $screenW = [float]($Size * 0.48)
    $screenH = [float]($Size * 0.36)
    $screen = New-RoundedPath $screenX $screenY $screenW $screenH ([float]($Size * 0.03))
    $accentBrush = [System.Drawing.SolidBrush]::new($accent)
    $g.FillPath($accentBrush, $screen)

    $playWhite = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $cx = $screenX + $screenW * 0.48
    $cy = $screenY + $screenH * 0.50
    $halfW = $Size * 0.07
    $halfH = $Size * 0.10
    $playPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($cx - $halfW), [float]($cy - $halfH)),
        [System.Drawing.PointF]::new([float]($cx - $halfW), [float]($cy + $halfH)),
        [System.Drawing.PointF]::new([float]($cx + $halfW * 1.15), [float]$cy)
    )
    $g.FillPolygon($playWhite, $playPoints)
    $playWhite.Dispose()
    $screen.Dispose()

    $bandTop = [float]($docY + $docH * 0.74)
    $g.SetClip($doc)
    $g.FillRectangle($accentBrush, [float]$docX, $bandTop, [float]$docW, [float]($docY + $docH - $bandTop))
    $g.ResetClip()
    $accentBrush.Dispose()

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
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxVideo">
  <rect x="10" y="10" width="236" height="236" rx="52" fill="$AppColor"/>
  <rect x="56" y="72" width="144" height="102" rx="14" fill="none" stroke="#FFFFFF" stroke-width="12"/>
  <path d="M102 92 L102 154 L158 123 Z" fill="#FFFFFF"/>
</svg>
"@
    [System.IO.File]::WriteAllText($Path, $svg, [System.Text.UTF8Encoding]::new($false))
}

function Write-FileSvg([string]$Path, [string]$Label, [string]$ColorHex) {
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxVideo file">
  <defs><clipPath id="doc"><rect x="44" y="14" width="168" height="228" rx="14"/></clipPath></defs>
  <rect x="44" y="14" width="168" height="228" rx="14" fill="#FFFFFF" stroke="#D0D0D0" stroke-width="3"/>
  <path d="M164 14 L212 62 L164 62 Z" fill="#DCDCDC" stroke="#C8C8C8" stroke-width="2"/>
  <rect x="66" y="50" width="124" height="92" rx="8" fill="$ColorHex"/>
  <path d="M108 72 L108 120 L150 96 Z" fill="#FFFFFF"/>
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

Write-Host "Video icons generated:"
Get-ChildItem -File $OutDir | Sort-Object Name | ForEach-Object { Write-Host "  $($_.Name)" }
