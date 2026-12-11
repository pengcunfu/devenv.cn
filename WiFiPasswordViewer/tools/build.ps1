<#
.SYNOPSIS
    Build WiFiPasswordViewer (C++ / CMake / MinGW / Ninja).

.DESCRIPTION
    Finds CMake (PATH first, then the local install from install_deps.ps1),
    picks the right preset (mingw-release-local / mingw-debug-local when
    CMakeUserPresets.json exists, otherwise the plain built-in presets),
    configures and builds the project.

    The produced exe is build\<config>\bin\WiFiPasswordViewer.exe.

.PARAMETER Debug
    Build the Debug configuration instead of Release.

.PARAMETER Clean
    Delete the build\<config> directory before configuring.

.PARAMETER SkipConfigure
    Only run the build step (faster incremental rebuilds).

.PARAMETER Publish
    Copy the built exe to dist\WiFiPasswordViewer.exe.
    WARNING: this overwrites any existing file at that location.

.PARAMETER InstallDeps
    Run tools\install_deps.ps1 first when CMake cannot be found.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\build.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Debug

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Clean -Publish
#>
param(
    [switch]$Debug,
    [switch]$Clean,
    [switch]$SkipConfigure,
    [switch]$Publish,
    [switch]$InstallDeps
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptDir

function Write-Step { param([string]$Message) Write-Host "==> $Message" }
function Write-Info { param([string]$Message) Write-Host "    $Message" }

# --- CMake discovery --------------------------------------------------------
function Find-CMake {
    $cmd = Get-Command cmake -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $roots = @('D:\Tools\Env', (Join-Path $env:USERPROFILE 'Tools\Env'))
    foreach ($root in $roots) {
        if (-not (Test-Path $root)) { continue }
        $dir = Get-ChildItem -Path $root -Directory -Filter 'cmake-*' -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($dir) {
            $candidate = Join-Path $dir.FullName 'bin\cmake.exe'
            if (Test-Path $candidate) { return $candidate }
        }
    }
    return $null
}

$cmakeExe = Find-CMake
if (-not $cmakeExe) {
    if ($InstallDeps) {
        Write-Step "未找到 CMake，先运行 install_deps.ps1 安装工具链 ..."
        & (Join-Path $scriptDir 'install_deps.ps1')
        if ($LASTEXITCODE -ne 0) { throw "install_deps.ps1 执行失败 (exit $LASTEXITCODE)" }
        $cmakeExe = Find-CMake
    }
    if (-not $cmakeExe) {
        throw "未找到 CMake。请先运行 tools\install_deps.ps1，或把 CMake 加入 PATH 后重试。"
    }
}
Write-Info "CMake: $cmakeExe"

# --- Preset / config ---------------------------------------------------------
$hasUserPresets = Test-Path (Join-Path $repoRoot 'CMakeUserPresets.json')
$config = if ($Debug) { 'debug' } else { 'release' }
$preset = if ($hasUserPresets) { "mingw-$config-local" } else { "mingw-$config" }
$buildDir = Join-Path $repoRoot "build\$config"
$exePath = Join-Path $buildDir 'bin\WiFiPasswordViewer.exe'

Write-Step "配置: $config  预设: $preset"

# --- Clean ------------------------------------------------------------------
if ($Clean -and (Test-Path $buildDir)) {
    $full = [System.IO.Path]::GetFullPath($buildDir)
    $root = [System.IO.Path]::GetFullPath($repoRoot)
    if (-not $full.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝删除 build 目录之外的路径: $full"
    }
    Write-Step "清理 $full ..."
    Remove-Item -LiteralPath $full -Recurse -Force
}

# --- Configure & build (run from the repo root so CMakePresets.json is found) -
Push-Location $repoRoot
try {
    if (-not $SkipConfigure) {
        Write-Step "配置 $preset ..."
        & $cmakeExe --preset $preset
        if ($LASTEXITCODE -ne 0) { throw "cmake 配置失败 (exit $LASTEXITCODE)" }
    }

    Write-Step "构建 $preset ..."
    & $cmakeExe --build --preset $preset
    if ($LASTEXITCODE -ne 0) { throw "构建失败 (exit $LASTEXITCODE)" }
}
finally {
    Pop-Location
}

# --- Verify ------------------------------------------------------------------
if (-not (Test-Path $exePath)) {
    throw "未找到构建产物: $exePath"
}
$built = Get-Item $exePath
Write-Host ""
Write-Step "构建完成: $($built.FullName) ($([math]::Round($built.Length / 1MB, 2)) MB)"

# --- Publish -----------------------------------------------------------------
if ($Publish) {
    $distDir = Join-Path $repoRoot 'dist'
    New-Item -ItemType Directory -Force -Path $distDir | Out-Null
    $distExe = Join-Path $distDir 'WiFiPasswordViewer.exe'
    Copy-Item -LiteralPath $exePath -Destination $distExe -Force
    $published = Get-Item $distExe
    Write-Step "已发布: $($published.FullName) ($([math]::Round($published.Length / 1MB, 2)) MB)"
}
