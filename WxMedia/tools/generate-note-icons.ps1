param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\assets\icons\note")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$AppColor = "#0067C0"
$AppName = "wxnote"
$Sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

$Formats = @(
    @{ Label = "TXT"; File = "txt"; Color = "#0067C0" },
    @{ Label = "LOG"; File = "log"; Color = "#0F7B6C" },
    @{ Label = "INI"; File = "ini"; Color = "#7A4DBF" },
    @{ Label = "MD";  File = "md";  Color = "#C2410C" }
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

function Add-FoldedDocument(
    [System.Drawing.Graphics]$Graphics,
    [float]$Size,
    [float]$DocX,
    [float]$DocY,
    [float]$DocW,
    [float]$DocH,
    [float]$Radius,
    [System.Drawing.Color]$LineColor) {

    $doc = New-RoundedPath $DocX $DocY $DocW $DocH $Radius
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $Graphics.FillPath($white, $doc)
    $border = [System.Drawing.Pen]::new((New-Color "#D0D0D0"), [float]([Math]::Max(1.0, $Size * 0.012)))
    $Graphics.DrawPath($border, $doc)

    $fold = [float]($Size * 0.20)
    $foldPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($DocX + $DocW - $fold), $DocY),
        [System.Drawing.PointF]::new([float]($DocX + $DocW), [float]($DocY + $fold)),
        [System.Drawing.PointF]::new([float]($DocX + $DocW - $fold), [float]($DocY + $fold))
    )
    $foldBrush = [System.Drawing.SolidBrush]::new((New-Color "#DCDCDC"))
    $Graphics.FillPolygon($foldBrush, $foldPoints)
    $foldBrush.Dispose()

    $lineBrush = [System.Drawing.SolidBrush]::new($LineColor)
    $lineX = [float]($DocX + $DocW * 0.14)
    $lineW = [float]($DocW * 0.72)
    $lineH = [float]([Math]::Max(1.0, $Size * 0.035))
    for ($i = 0; $i -lt 4; $i++) {
        $lineY = [float]($DocY + $DocH * 0.26 + $i * $DocH * 0.14)
        if ($i -eq 3) { $lineW = [float]($DocW * 0.50) }
        $Graphics.FillRectangle($lineBrush, $lineX, $lineY, $lineW, $lineH)
    }

    $lineBrush.Dispose()
    $border.Dispose()
    $white.Dispose()
    $doc.Dispose()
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

    Add-FoldedDocument $g $Size ([float]($Size * 0.24)) ([float]($Size * 0.11)) ([float]($Size * 0.52)) ([float]($Size * 0.78)) ([float]($Size * 0.05)) (New-Color $AppColor)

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
    $doc = New-RoundedPath $docX $docY $docW $docH ([float]($Size * 0.06))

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

    $lineBrush = [System.Drawing.SolidBrush]::new($accent)
    $lineX = [float]($docX + $docW * 0.14)
    $lineW = [float]($docW * 0.72)
    $lineH = [float]([Math]::Max(1.0, $Size * 0.035))
    for ($i = 0; $i -lt 4; $i++) {
        $lineY = [float]($docY + $docH * 0.20 + $i * $docH * 0.12)
        if ($i -eq 3) { $lineW = [float]($docW * 0.50) }
        $g.FillRectangle($lineBrush, $lineX, $lineY, $lineW, $lineH)
    }
    $lineBrush.Dispose()

    $bandTop = [float]($docY + $docH * 0.76)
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
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxNote">
  <rect x="10" y="10" width="236" height="236" rx="52" fill="$AppColor"/>
  <rect x="61" y="28" width="134" height="200" rx="13" fill="#FFFFFF"/>
  <path d="M156 28 L195 67 L156 67 Z" fill="#DCDCDC" stroke="#C8C8C8" stroke-width="2"/>
  <rect x="80" y="80" width="96" height="9" rx="4" fill="$AppColor"/>
  <rect x="80" y="108" width="96" height="9" rx="4" fill="$AppColor"/>
  <rect x="80" y="136" width="96" height="9" rx="4" fill="$AppColor"/>
  <rect x="80" y="164" width="66" height="9" rx="4" fill="$AppColor"/>
</svg>
"@
    [System.IO.File]::WriteAllText($Path, $svg, [System.Text.UTF8Encoding]::new($false))
}

function Write-FileSvg([string]$Path, [string]$Label, [string]$ColorHex) {
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxNote file">
  <defs><clipPath id="doc"><rect x="44" y="14" width="168" height="228" rx="14"/></clipPath></defs>
  <rect x="44" y="14" width="168" height="228" rx="14" fill="#FFFFFF" stroke="#D0D0D0" stroke-width="3"/>
  <path d="M164 14 L212 62 L164 62 Z" fill="#DCDCDC" stroke="#C8C8C8" stroke-width="2"/>
  <rect x="67" y="73" width="122" height="10" rx="4" fill="$ColorHex"/>
  <rect x="67" y="100" width="122" height="10" rx="4" fill="$ColorHex"/>
  <rect x="67" y="127" width="122" height="10" rx="4" fill="$ColorHex"/>
  <rect x="67" y="154" width="84" height="10" rx="4" fill="$ColorHex"/>
  <path d="M44 187 L212 187 L212 242 L44 242 Z" fill="$ColorHex" clip-path="url(#doc)"/>
  <text x="128" y="224" text-anchor="middle" font-family="Segoe UI, Microsoft YaHei UI, sans-serif" font-size="26" font-weight="700" fill="#FFFFFF">$Label</text>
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

Write-Host "Note icons generated:"
Get-ChildItem -File $OutDir | Sort-Object Name | ForEach-Object { Write-Host "  $($_.Name)" }
