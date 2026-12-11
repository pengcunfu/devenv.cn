param(
    [ValidateSet("music", "image", "video", "note")]
    [string]$App = "music",
    [string]$ExePath = "",
    [string]$IconsDir = "",
    [switch]$Unregister,
    [switch]$OpenSettings,
    [switch]$SetDefaultWhereUnset,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$Apps = @{
    music = @{
        AppName = "WxMusic"
        AppExeName = "WxMusic.exe"
        AppDescription = "WxMusic 本地音乐播放器"
        PerceivedType = "audio"
        CapabilitiesRoot = "HKCU:\Software\WxMusic\Capabilities"
        RegisteredPath = "Software\WxMusic\Capabilities"
        AppIconRel = "app\wxmusic.ico"
        Formats = @(
            @{ Ext = ".mp3";  ProgId = "WxMusic.mp3";  Name = "MP3 音频文件";  Mime = "audio/mpeg";      IconFile = "mp3";  IconIndex = 2 },
            @{ Ext = ".wav";  ProgId = "WxMusic.wav";  Name = "WAV 音频文件";  Mime = "audio/wav";       IconFile = "wav";  IconIndex = 3 },
            @{ Ext = ".flac"; ProgId = "WxMusic.flac"; Name = "FLAC 音频文件"; Mime = "audio/flac";      IconFile = "flac"; IconIndex = 4 },
            @{ Ext = ".m4a";  ProgId = "WxMusic.m4a";  Name = "M4A 音频文件";  Mime = "audio/mp4";       IconFile = "m4a";  IconIndex = 5 },
            @{ Ext = ".aac";  ProgId = "WxMusic.aac";  Name = "AAC 音频文件";  Mime = "audio/aac";       IconFile = "aac";  IconIndex = 6 },
            @{ Ext = ".wma";  ProgId = "WxMusic.wma";  Name = "WMA 音频文件";  Mime = "audio/x-ms-wma";  IconFile = "wma";  IconIndex = 7 },
            @{ Ext = ".ogg";  ProgId = "WxMusic.ogg";  Name = "OGG 音频文件";  Mime = "audio/ogg";       IconFile = "ogg";  IconIndex = 8 }
        )
    }
    image = @{
        AppName = "WxImage"
        AppExeName = "WxImage.exe"
        AppDescription = "WxImage 图片查看器"
        PerceivedType = "image"
        CapabilitiesRoot = "HKCU:\Software\WxImage\Capabilities"
        RegisteredPath = "Software\WxImage\Capabilities"
        AppIconRel = "image\wximage.ico"
        Formats = @(
            @{ Ext = ".jpg";  ProgId = "WxImage.jpg";  Name = "JPEG 图像"; Mime = "image/jpeg";   IconFile = "jpg";  IconIndex = 2 },
            @{ Ext = ".jpeg"; ProgId = "WxImage.jpeg"; Name = "JPEG 图像"; Mime = "image/jpeg";   IconFile = "jpg";  IconIndex = 2 },
            @{ Ext = ".jfif"; ProgId = "WxImage.jfif"; Name = "JPEG 图像"; Mime = "image/jpeg";   IconFile = "jpg";  IconIndex = 2 },
            @{ Ext = ".png";  ProgId = "WxImage.png";  Name = "PNG 图像";  Mime = "image/png";    IconFile = "png";  IconIndex = 3 },
            @{ Ext = ".bmp";  ProgId = "WxImage.bmp";  Name = "BMP 图像";  Mime = "image/bmp";    IconFile = "bmp";  IconIndex = 5 },
            @{ Ext = ".gif";  ProgId = "WxImage.gif";  Name = "GIF 图像";  Mime = "image/gif";    IconFile = "gif";  IconIndex = 4 },
            @{ Ext = ".tif";  ProgId = "WxImage.tif";  Name = "TIFF 图像"; Mime = "image/tiff";   IconFile = "tif";  IconIndex = 7 },
            @{ Ext = ".tiff"; ProgId = "WxImage.tiff"; Name = "TIFF 图像"; Mime = "image/tiff";   IconFile = "tif";  IconIndex = 7 },
            @{ Ext = ".webp"; ProgId = "WxImage.webp"; Name = "WebP 图像"; Mime = "image/webp";   IconFile = "webp"; IconIndex = 6 },
            @{ Ext = ".ico";  ProgId = "WxImage.ico";  Name = "图标文件";  Mime = "image/x-icon"; IconFile = "ico";  IconIndex = 8 }
        )
    }
    video = @{
        AppName = "WxVideo"
        AppExeName = "WxVideo.exe"
        AppDescription = "WxVideo 视频播放器"
        PerceivedType = "video"
        CapabilitiesRoot = "HKCU:\Software\WxVideo\Capabilities"
        RegisteredPath = "Software\WxVideo\Capabilities"
        AppIconRel = "video\wxvideo.ico"
        Formats = @(
            @{ Ext = ".mp4"; ProgId = "WxVideo.mp4"; Name = "MP4 视频文件"; Mime = "video/mp4";        IconFile = "mp4"; IconIndex = 2 },
            @{ Ext = ".m4v"; ProgId = "WxVideo.m4v"; Name = "M4V 视频文件"; Mime = "video/x-m4v";      IconFile = "mp4"; IconIndex = 2 },
            @{ Ext = ".mov"; ProgId = "WxVideo.mov"; Name = "MOV 视频文件"; Mime = "video/quicktime";  IconFile = "mov"; IconIndex = 3 },
            @{ Ext = ".avi"; ProgId = "WxVideo.avi"; Name = "AVI 视频文件"; Mime = "video/x-msvideo";  IconFile = "avi"; IconIndex = 4 },
            @{ Ext = ".wmv"; ProgId = "WxVideo.wmv"; Name = "WMV 视频文件"; Mime = "video/x-ms-wmv";   IconFile = "wmv"; IconIndex = 5 },
            @{ Ext = ".mkv"; ProgId = "WxVideo.mkv"; Name = "MKV 视频文件"; Mime = "video/x-matroska"; IconFile = "mkv"; IconIndex = 6 }
        )
    }
    note = @{
        AppName = "WxNote"
        AppExeName = "WxNote.exe"
        AppDescription = "WxNote 记事本"
        PerceivedType = "text"
        CapabilitiesRoot = "HKCU:\Software\WxNote\Capabilities"
        RegisteredPath = "Software\WxNote\Capabilities"
        AppIconRel = "note\wxnote.ico"
        Formats = @(
            @{ Ext = ".txt"; ProgId = "WxNote.txt"; Name = "文本文档";     Mime = "text/plain";    IconFile = "txt"; IconIndex = 2 },
            @{ Ext = ".log"; ProgId = "WxNote.log"; Name = "日志文件";     Mime = "text/plain";    IconFile = "log"; IconIndex = 3 },
            @{ Ext = ".ini"; ProgId = "WxNote.ini"; Name = "配置文件";     Mime = "text/plain";    IconFile = "ini"; IconIndex = 4 },
            @{ Ext = ".md";  ProgId = "WxNote.md";  Name = "Markdown 文档"; Mime = "text/markdown"; IconFile = "md";  IconIndex = 5 }
        )
    }
}

$config = $Apps[$App]
$AppName = $config.AppName
$AppExeName = $config.AppExeName
$AppDescription = $config.AppDescription
$PerceivedType = $config.PerceivedType
$Formats = $config.Formats

if (-not $Unregister) {
    if ([string]::IsNullOrWhiteSpace($ExePath)) {
        throw "请通过 -ExePath 指定 $AppExeName 的路径。"
    }
    if (-not (Test-Path -LiteralPath $ExePath)) {
        throw "找不到可执行文件：$ExePath"
    }
    $ExePath = (Resolve-Path -LiteralPath $ExePath).Path
}

if (-not [string]::IsNullOrWhiteSpace($IconsDir)) {
    if (-not (Test-Path -LiteralPath $IconsDir)) {
        throw "找不到图标目录：$IconsDir"
    }
    $IconsDir = (Resolve-Path -LiteralPath $IconsDir).Path
}

function Ensure-Key([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) {
        New-Item -Path $Path -Force | Out-Null
    }
}

function Set-Default([string]$Path, [string]$Value) {
    if ($DryRun) { Write-Host "[dry-run] default $Path = $Value"; return }
    Ensure-Key $Path
    Set-ItemProperty -Path $Path -Name "(Default)" -Value $Value
}

function Set-Value([string]$Path, [string]$Name, [string]$Value) {
    if ($DryRun) { Write-Host "[dry-run] $Path\$Name = $Value"; return }
    Ensure-Key $Path
    New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType String -Force | Out-Null
}

function Remove-Key([string]$Path) {
    if ($DryRun) { Write-Host "[dry-run] remove key $Path"; return }
    if (Test-Path -LiteralPath $Path) {
        Remove-Item -LiteralPath $Path -Recurse -Force
    }
}

function Remove-Value([string]$Path, [string]$Name) {
    if ($DryRun) { Write-Host "[dry-run] remove value $Path\$Name"; return }
    if (Test-Path -LiteralPath $Path) {
        Remove-ItemProperty -Path $Path -Name $Name -Force -ErrorAction SilentlyContinue
    }
}

function Get-DefaultIcon([string]$IconFile, [int]$IconIndex) {
    if (-not [string]::IsNullOrWhiteSpace($IconsDir)) {
        $ico = Join-Path $IconsDir "$IconFile.ico"
        if (Test-Path -LiteralPath $ico) {
            return '"' + $ico + '"'
        }
    }
    return '"' + $ExePath + '",-' + $IconIndex
}

function Get-AppIcon() {
    if (-not [string]::IsNullOrWhiteSpace($IconsDir)) {
        $candidate = Join-Path (Split-Path $IconsDir -Parent) $config.AppIconRel
        if (Test-Path -LiteralPath $candidate) {
            return '"' + $candidate + '"'
        }
        $local = Join-Path $IconsDir (($AppExeName -replace '\.exe$','') + ".ico").ToLower()
        if (Test-Path -LiteralPath $local) {
            return '"' + $local + '"'
        }
    }
    return '"' + $ExePath + '",-1'
}

function Get-OpenCommand() {
    return '"' + $ExePath + '" "%1"'
}

function Update-Shell {
    if ($DryRun) { Write-Host "[dry-run] SHChangeNotify(SHCNE_ASSOCCHANGED)"; return }
    if (-not ("WxMediaShellNotify" -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WxMediaShellNotify {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
"@
    }
    [WxMediaShellNotify]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
}

$classes = "HKCU:\Software\Classes"

if ($Unregister) {
    foreach ($fmt in $Formats) {
        Remove-Key (Join-Path $classes $fmt.ProgId)
        Remove-Value (Join-Path $classes ($fmt.Ext + "\OpenWithProgids")) $fmt.ProgId

        $extKeyPath = "Software\Classes\$($fmt.Ext)"
        if ($DryRun) {
            Write-Host "[dry-run] cleanup default $extKeyPath if it points to $($fmt.ProgId)"
        } else {
            $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($extKeyPath, $true)
            if ($null -ne $key) {
                if ($key.GetValue("") -eq $fmt.ProgId) {
                    $key.DeleteValue("", $false)
                }
                $key.Close()
            }
        }
    }
    Remove-Key (Join-Path $classes ("Applications\" + $AppExeName))
    Remove-Key $config.CapabilitiesRoot
    Remove-Value "HKCU:\Software\RegisteredApplications" $AppName
    Update-Shell
    Write-Host "已移除 $AppName 的文件关联注册。Windows 不会自动恢复旧默认应用。"
    exit 0
}

foreach ($fmt in $Formats) {
    $progId = Join-Path $classes $fmt.ProgId
    Set-Default $progId $fmt.Name
    Set-Value $progId "FriendlyTypeName" $fmt.Name
    Set-Value $progId "PerceivedType" $PerceivedType
    Set-Value $progId "Content Type" $fmt.Mime
    Set-Default (Join-Path $progId "DefaultIcon") (Get-DefaultIcon $fmt.IconFile $fmt.IconIndex)
    Set-Default (Join-Path $progId "shell\open\command") (Get-OpenCommand)
    if ($PerceivedType -eq "audio" -or $PerceivedType -eq "video") {
        Set-Default (Join-Path $progId "shell\play\command") (Get-OpenCommand)
    }

    $openWith = Join-Path $classes ($fmt.Ext + "\OpenWithProgids")
    Set-Value $openWith $fmt.ProgId ""
}

$appKey = Join-Path $classes ("Applications\" + $AppExeName)
Set-Default $appKey $AppName
Set-Value $appKey "FriendlyAppName" $AppName
Set-Default (Join-Path $appKey "DefaultIcon") (Get-AppIcon)
Set-Default (Join-Path $appKey "shell\open\command") (Get-OpenCommand)

foreach ($fmt in $Formats) {
    Set-Value (Join-Path $appKey "SupportedTypes") $fmt.Ext ""
}

$cap = $config.CapabilitiesRoot
Set-Value $cap "ApplicationName" $AppName
Set-Value $cap "ApplicationDescription" $AppDescription
Set-Value $cap "ApplicationIcon" (Get-AppIcon)
foreach ($fmt in $Formats) {
    Set-Value (Join-Path $cap "FileAssociations") $fmt.Ext $fmt.ProgId
}
Set-Value "HKCU:\Software\RegisteredApplications" $AppName $config.RegisteredPath

Update-Shell

if ($SetDefaultWhereUnset) {
    Write-Host ""
    Write-Host "尝试为未指定默认程序的格式设置 $AppName："
    foreach ($fmt in $Formats) {
        $userChoice = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\$($fmt.Ext)\UserChoice"
        if (Test-Path -LiteralPath $userChoice) {
            Write-Host ("  {0}: 已有用户选择，跳过" -f $fmt.Ext)
        } else {
            Set-Default (Join-Path $classes $fmt.Ext) $fmt.ProgId
            Write-Host ("  {0}: 已设为 {1}" -f $fmt.Ext, $fmt.ProgId)
        }
    }
    Update-Shell
}

Write-Host ""
Write-Host "$AppName 文件关联候选已注册："
$Formats | ForEach-Object { Write-Host ("  {0}  ->  {1}" -f $_.Ext, $_.ProgId) }
Write-Host ""
Write-Host "注意：Windows 10/11 不允许程序静默把自己设为默认应用。"
Write-Host "可加 -SetDefaultWhereUnset，仅对尚未产生 UserChoice 的格式写入默认 ProgID。"
Write-Host "已有用户选择的格式不会被覆盖；请在 设置 > 应用 > 默认应用 中手动选择。"
Write-Host "也可以运行：Start-Process 'ms-settings:defaultapps'"

if ($OpenSettings) {
    Start-Process "ms-settings:defaultapps"
}

