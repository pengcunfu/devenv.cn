param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\assets\icons")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

# ---------------------------------------------------------------------------
# 图标参数
# ---------------------------------------------------------------------------

$AppColor = "#0067C0"
$AppName  = "wxmusic"

# 顺序决定 exe 资源索引：1=应用，2..8=格式，9=通用音频文件
$Formats = @(
    @{ Label = "MP3";  File = "mp3";  Color = "#0067C0" },
    @{ Label = "WAV";  File = "wav";  Color = "#0F7B6C" },
    @{ Label = "FLAC"; File = "flac"; Color = "#7A4DBF" },
    @{ Label = "M4A";  File = "m4a";  Color = "#C2410C" },
    @{ Label = "AAC";  File = "aac";  Color = "#B42318" },
    @{ Label = "WMA";  File = "wma";  Color = "#2E7D32" },
    @{ Label = "OGG";  File = "ogg";  Color = "#8A6D00" }
)

$Generic = @{ Label = ""; File = "audio"; Color = $AppColor }

$Sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

# ---------------------------------------------------------------------------
# 基础绘图
# ---------------------------------------------------------------------------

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
    $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.TextRenderingHint  = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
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

    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $points = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($Size * 0.40), [float]($Size * 0.28)),
        [System.Drawing.PointF]::new([float]($Size * 0.40), [float]($Size * 0.72)),
        [System.Drawing.PointF]::new([float]($Size * 0.73), [float]($Size * 0.50))
    )
    $g.FillPolygon($white, $points)

    $white.Dispose()
    $bg.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bmp
}

function New-FileBitmap([int]$Size, [string]$Label, [string]$ColorHex, [bool]$WithBand) {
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

    $borderWidth = [float]([Math]::Max(1.0, $Size * 0.012))
    $border = [System.Drawing.Pen]::new((New-Color "#D0D0D0"), $borderWidth)
    $g.DrawPath($border, $doc)

    # 右上角折角
    $fold = [float]($Size * 0.20)
    $foldPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), $docY),
        [System.Drawing.PointF]::new([float]($docX + $docW), [float]($docY + $fold)),
        [System.Drawing.PointF]::new([float]($docX + $docW - $fold), [float]($docY + $fold))
    )
    $foldBrush = [System.Drawing.SolidBrush]::new((New-Color "#DCDCDC"))
    $g.FillPolygon($foldBrush, $foldPoints)
    $foldPen = [System.Drawing.Pen]::new((New-Color "#C8C8C8"), [float]([Math]::Max(1.0, $Size * 0.008)))
    $g.DrawLine($foldPen, [float]($docX + $docW - $fold), $docY, [float]($docX + $docW), [float]($docY + $fold))
    $foldPen.Dispose()

    # 播放三角
    $accentBrush = [System.Drawing.SolidBrush]::new($accent)
    if ($WithBand) {
        $cx = $docX + $docW * 0.50
        $cy = $docY + $docH * 0.38
        $halfW = $Size * 0.11
        $halfH = $Size * 0.15
    } else {
        $cx = $docX + $docW * 0.50
        $cy = $docY + $docH * 0.48
        $halfW = $Size * 0.13
        $halfH = $Size * 0.17
    }
    $playPoints = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([float]($cx - $halfW), [float]($cy - $halfH)),
        [System.Drawing.PointF]::new([float]($cx - $halfW), [float]($cy + $halfH)),
        [System.Drawing.PointF]::new([float]($cx + $halfW), [float]$cy)
    )
    $g.FillPolygon($accentBrush, $playPoints)

    # 底部色带 + 格式文字
    if ($WithBand) {
        $bandTop = [float]($docY + $docH * 0.68)
        $g.SetClip($doc)
        $g.FillRectangle($accentBrush, [float]$docX, $bandTop, [float]$docW, [float]($docY + $docH - $bandTop))
        $g.ResetClip()

        if ($Size -ge 48 -and $Label.Length -gt 0) {
            $fontSize = [float]([Math]::Max(8.0, $Size * 0.15))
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
    }

    $accentBrush.Dispose()
    $foldBrush.Dispose()
    $border.Dispose()
    $white.Dispose()
    $doc.Dispose()
    $g.Dispose()
    return $bmp
}

# ---------------------------------------------------------------------------
# PNG / ICO 输出
# ---------------------------------------------------------------------------

function Get-PngBytes([System.Drawing.Bitmap]$Bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return ,$bytes
}

function Save-Png([System.Drawing.Bitmap]$Bitmap, [string]$Path) {
    $Bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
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
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxMusic">
  <rect x="10" y="10" width="236" height="236" rx="52" fill="$AppColor"/>
  <path d="M103 72 L103 184 L187 128 Z" fill="#FFFFFF"/>
</svg>
"@
    [System.IO.File]::WriteAllText($Path, $svg, [System.Text.UTF8Encoding]::new($false))
}

function Write-FileSvg([string]$Path, [string]$Label, [string]$ColorHex, [bool]$WithBand) {
    if ($WithBand) {
        $play = '<path d="M112 71 L112 122 L154 96 Z" fill="' + $ColorHex + '"/>'
        $band = @"
  <g clip-path="url(#docclip)">
    <rect x="44" y="174" width="168" height="68" fill="$ColorHex"/>
  </g>
  <text x="128" y="215" text-anchor="middle" font-family="Segoe UI, Microsoft YaHei UI, sans-serif" font-size="28" font-weight="700" fill="#FFFFFF">$Label</text>
"@
    } else {
        $play = '<path d="M110 78 L110 134 L158 106 Z" fill="' + $ColorHex + '"/>'
        $band = ""
    }

    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="WxMusic audio file">
  <defs>
    <clipPath id="docclip">
      <rect x="44" y="14" width="168" height="228" rx="14"/>
    </clipPath>
  </defs>
  <rect x="44" y="14" width="168" height="228" rx="14" fill="#FFFFFF" stroke="#D0D0D0" stroke-width="3"/>
  <path d="M164 14 L212 62 L164 62 Z" fill="#DCDCDC" stroke="#C8C8C8" stroke-width="2"/>
  $play
$band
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
            Save-Png $bmp (Join-Path $Dir "$Name-256.png")
        }
        $bmp.Dispose()
    }

    Write-Ico (Join-Path $Dir "$Name.ico") $pngs $Sizes
    & $SvgFactory (Join-Path $Dir "$Name.svg")
}

function New-Preview([string]$Path) {
    $bmp = [System.Drawing.Bitmap]::new(1320, 340, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = New-Graphics $bmp
    $g.Clear([System.Drawing.Color]::White)

    $titleFont = [System.Drawing.Font]::new("Segoe UI", 18, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $labelFont = [System.Drawing.Font]::new("Segoe UI", 11, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $textBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 26, 26, 26))
    $secondary = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 107, 107, 107))
    $format = [System.Drawing.StringFormat]::new()
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center

    $g.DrawString("WxMusic icon set", $titleFont, $textBrush, 40, 24)

    # 应用图标
    $appLarge = New-AppBitmap 160
    $app32 = New-AppBitmap 32
    $app16 = New-AppBitmap 16
    $g.DrawImage($appLarge, 40, 70, 160, 160)
    $g.DrawImage($app32, 104, 240, 32, 32)
    $g.DrawImage($app16, 112, 288, 16, 16)
    $g.DrawString("WxMusic", $labelFont, $textBrush, [System.Drawing.RectangleF]::new(40, 190, 160, 24), $format)

    # 文件图标：96 / 32 / 16
    $items = @($Generic) + $Formats
    $x = 260
    foreach ($item in $items) {
        $i = $item
        if ($i.Label.Length -eq 0) {
            $large = New-FileBitmap 96 "" $i.Color $false
            $small = New-FileBitmap 32 "" $i.Color $false
            $tiny  = New-FileBitmap 16 "" $i.Color $false
            $name = "audio"
        } else {
            $large = New-FileBitmap 96 $i.Label $i.Color $true
            $small = New-FileBitmap 32 $i.Label $i.Color $true
            $tiny  = New-FileBitmap 16 $i.Label $i.Color $true
            $name = $i.Label
        }
        $g.DrawImage($large, $x, 90, 96, 96)
        $g.DrawImage($small, $x + 32, 220, 32, 32)
        $g.DrawImage($tiny, $x + 40, 288, 16, 16)
        $g.DrawString($name, $labelFont, $secondary, [System.Drawing.RectangleF]::new($x, 195, 96, 20), $format)
        $large.Dispose()
        $small.Dispose()
        $tiny.Dispose()
        $x += 120
    }

    $format.Dispose()
    $secondary.Dispose()
    $textBrush.Dispose()
    $labelFont.Dispose()
    $titleFont.Dispose()
    $appLarge.Dispose()
    $app32.Dispose()
    $app16.Dispose()
    $g.Dispose()

    $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

# ---------------------------------------------------------------------------
# 生成
# ---------------------------------------------------------------------------

$appDir = Join-Path $OutDir "app"
$fileDir = Join-Path $OutDir "files"
New-Item -ItemType Directory -Force -Path $appDir, $fileDir | Out-Null

Export-IconSet $appDir $AppName { param($s) New-AppBitmap $s } { param($p) Write-AppSvg $p }

Export-IconSet $fileDir $Generic.File { param($s) New-FileBitmap $s $Generic.Label $Generic.Color $false } { param($p) Write-FileSvg $p "" $Generic.Color $false }

foreach ($fmt in $Formats) {
    $f = $fmt
    Export-IconSet $fileDir $f.File { param($s) New-FileBitmap $s $f.Label $f.Color $true } { param($p) Write-FileSvg $p $f.Label $f.Color $true }
}

# 额外输出 1024 PNG，便于文档/商店展示
$master = New-AppBitmap 1024
Save-Png $master (Join-Path $appDir "$AppName-1024.png")
$master.Dispose()

New-Preview (Join-Path $OutDir "preview.png")

Write-Host "Icons generated:"
Get-ChildItem -Recurse -File $OutDir | Sort-Object FullName | ForEach-Object {
    $rel = $_.FullName.Substring((Resolve-Path $OutDir).Path.Length + 1)
    Write-Host "  $rel"
}
