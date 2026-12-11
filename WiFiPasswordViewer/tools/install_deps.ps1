<#
.SYNOPSIS
    Install build dependencies for WiFiPasswordViewer on a new Windows PC.

.DESCRIPTION
    - Detects CMake (>= 3.22) on PATH; if missing, downloads a portable build.
    - Installs w64devkit (GCC + Ninja + windres) when not present.
    - Generates CMakeUserPresets.json with machine-specific tool paths so that
      `cmake --preset mingw-release` works out of the box.

.PARAMETER InstallRoot
    Directory used for tool installations. Defaults to D:\Tools\Env when it
    exists, otherwise %USERPROFILE%\Tools\Env.

.PARAMETER Force
    Re-download / re-extract tools even if already installed.

.PARAMETER SkipUserPreset
    Do not generate CMakeUserPresets.json.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\install_deps.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\install_deps.ps1 -InstallRoot D:\Dev\Tools
#>
param(
    [string]$InstallRoot = "",
    [switch]$Force,
    [switch]$SkipUserPreset
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Write-Step { param([string]$Message) Write-Host "==> $Message" }
function Write-Info { param([string]$Message) Write-Host "    $Message" }

# --- Resolve install root ---------------------------------------------------
if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
    if (Test-Path 'D:\Tools\Env') {
        $InstallRoot = 'D:\Tools\Env'
    } else {
        $InstallRoot = Join-Path $env:USERPROFILE 'Tools\Env'
    }
}
$InstallRoot = [System.IO.Path]::GetFullPath($InstallRoot)
New-Item -ItemType Directory -Force -Path $InstallRoot | Out-Null
Write-Step "工具安装目录: $InstallRoot"

$repoRoot = Split-Path -Parent $PSScriptRoot

# --- Helpers ----------------------------------------------------------------
function Get-LatestTag {
    param([string]$Repo)
    try {
        $release = Invoke-RestMethod `
            -Uri "https://api.github.com/repos/$Repo/releases/latest" `
            -Headers @{ 'User-Agent' = 'WiFiPasswordViewer-installer' } `
            -TimeoutSec 30
        return $release.tag_name
    } catch {
        Write-Info "GitHub API 不可用，使用内置版本号。"
        return $null
    }
}

# --- CMake ------------------------------------------------------------------
$cmakeExe = $null
$cmakeCmd = Get-Command cmake -ErrorAction SilentlyContinue
if ($cmakeCmd -and -not $Force) {
    $verLine = (& $cmakeCmd.Source --version) 2>$null | Select-Object -First 1
    if ($verLine -match '(\d+\.\d+(?:\.\d+)?)') {
        $ver = [version]$Matches[1]
        if ($ver -ge [version]'3.22.0') {
            $cmakeExe = $cmakeCmd.Source
            Write-Info "发现 CMake ${ver}: $cmakeExe"
        } else {
            Write-Info "PATH 中的 CMake 版本过低 ($ver)，将下载新版。"
        }
    }
}
if (-not $cmakeExe) {
    $existing = Get-ChildItem -Path $InstallRoot -Directory -Filter 'cmake-*' -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending | Select-Object -First 1
    if ($existing) {
        $candidate = Join-Path $existing.FullName 'bin\cmake.exe'
        if (Test-Path $candidate) {
            $cmakeExe = $candidate
            Write-Info "发现 CMake: $cmakeExe"
        }
    }
}
if (-not $cmakeExe) {
    $tag = Get-LatestTag 'Kitware/CMake'
    if (-not $tag) { $tag = 'v4.4.0' }
    $version = $tag.TrimStart('v')
    $dirName = "cmake-$version-windows-x86_64"
    $url = "https://github.com/Kitware/CMake/releases/download/$tag/$dirName.zip"
    $zip = Join-Path $InstallRoot "$dirName.zip"
    Write-Step "下载 CMake $version ..."
    Invoke-WebRequest -Uri $url -OutFile $zip
    Write-Step "解压 CMake ..."
    Expand-Archive -Path $zip -DestinationPath $InstallRoot -Force
    $cmakeExe = Join-Path $InstallRoot "$dirName\bin\cmake.exe"
    if (-not (Test-Path $cmakeExe)) {
        throw "CMake 解压失败，未找到 $cmakeExe"
    }
    Remove-Item -LiteralPath $zip -Force
}
Write-Info "CMake: $cmakeExe"

# --- MinGW-w64 (w64devkit) --------------------------------------------------
$w64Bin = Join-Path $InstallRoot 'w64devkit\w64devkit\bin'
$gccExe = Join-Path $w64Bin 'gcc.exe'
$ninjaExe = Join-Path $w64Bin 'ninja.exe'
if ((Test-Path $gccExe) -and -not $Force) {
    Write-Info "发现 w64devkit: $gccExe"
} else {
    $tag = Get-LatestTag 'skeeto/w64devkit'
    if (-not $tag) { $tag = 'v2.9.0' }
    $version = $tag.TrimStart('v')
    $sfxName = "w64devkit-x64-$version.7z.exe"
    $url = "https://github.com/skeeto/w64devkit/releases/download/$tag/$sfxName"
    $sfx = Join-Path $InstallRoot $sfxName
    Write-Step "下载 w64devkit $tag ..."
    Invoke-WebRequest -Uri $url -OutFile $sfx
    if ($Force -and (Test-Path (Join-Path $InstallRoot 'w64devkit'))) {
        Remove-Item -LiteralPath (Join-Path $InstallRoot 'w64devkit') -Recurse -Force
    }
    Write-Step "解压 w64devkit ..."
    & $sfx -y "-o$InstallRoot" | Out-Null
    # NOTE: the self-extractor can return a nonzero exit code even on success;
    # verify the result by checking the expected path instead.
    if (-not (Test-Path $gccExe)) {
        throw "w64devkit 解压失败，未找到 $gccExe"
    }
    Remove-Item -LiteralPath $sfx -Force
}
if (-not (Test-Path $ninjaExe)) {
    throw "w64devkit 中未找到 ninja.exe: $ninjaExe"
}

# --- Verify -----------------------------------------------------------------
Write-Step "工具链信息:"
Write-Host "  gcc   : $gccExe"
& $gccExe --version | Select-Object -First 1 | ForEach-Object { Write-Host "          $_" }
Write-Host "  ninja : $ninjaExe"
& $ninjaExe --version | Select-Object -First 1 | ForEach-Object { Write-Host "          $_" }
& $cmakeExe --version | Select-Object -First 1 | ForEach-Object { Write-Host "  cmake : $_" }

# --- Generate CMakeUserPresets.json -----------------------------------------
if (-not $SkipUserPreset) {
    $gccPath = $gccExe.Replace('\', '/')
    $gxxPath = (Join-Path $w64Bin 'g++.exe').Replace('\', '/')
    $ninjaPath = $ninjaExe.Replace('\', '/')
    $toolBin = $w64Bin.Replace('\', '/')

    $userPresets = @{
        version = 6
        configurePresets = @(
            @{
                name        = 'mingw-release-local'
                displayName = 'MinGW-w64 Release (local)'
                generator   = 'Ninja'
                binaryDir   = '${sourceDir}/build/release'
                cacheVariables = @{
                    CMAKE_BUILD_TYPE    = 'Release'
                    CMAKE_C_COMPILER    = $gccPath
                    CMAKE_CXX_COMPILER  = $gxxPath
                    CMAKE_MAKE_PROGRAM  = $ninjaPath
                    MINGW_TOOLCHAIN_BIN = $toolBin
                }
            },
            @{
                name        = 'mingw-debug-local'
                displayName = 'MinGW-w64 Debug (local)'
                generator   = 'Ninja'
                binaryDir   = '${sourceDir}/build/debug'
                cacheVariables = @{
                    CMAKE_BUILD_TYPE    = 'Debug'
                    CMAKE_C_COMPILER    = $gccPath
                    CMAKE_CXX_COMPILER  = $gxxPath
                    CMAKE_MAKE_PROGRAM  = $ninjaPath
                    MINGW_TOOLCHAIN_BIN = $toolBin
                }
            }
        )
        buildPresets = @(
            @{
                name            = 'mingw-release-local'
                configurePreset = 'mingw-release-local'
            },
            @{
                name            = 'mingw-debug-local'
                configurePreset = 'mingw-debug-local'
            }
        )
    }

    $userPresetPath = Join-Path $repoRoot 'CMakeUserPresets.json'
    $userPresets | ConvertTo-Json -Depth 6 | Set-Content -Path $userPresetPath -Encoding UTF8
    Write-Step "已生成 $userPresetPath"
}

# --- Done -------------------------------------------------------------------
Write-Step "依赖安装完成。构建命令:"
Write-Host "  cmake --preset mingw-release-local"
Write-Host "  cmake --build --preset mingw-release-local"
