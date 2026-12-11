# Rebuild the standalone C++ tools that ship inside the DevEnv host exe.
# The built exes are copied to DevEnv/Resources/apps and embedded as bundled
# resources (see DevEnv.csproj + DevEnv.Core/BundledTools.cs).
#
# Usage: .\scripts\build-bundled-tools.ps1
# Requires: cmake and a MinGW toolchain (gcc, g++, mingw32-make, strip) on PATH.

param(
    [string]$Cmake = 'cmake',
    [string]$OutputDir = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDir) {
    $OutputDir = Join-Path $root 'DevEnv\Resources\apps'
}

# MinGW make cannot stat sources below a non-ASCII path (GBK / UTF-8 mismatch),
# so build through a temporary drive letter when the repository path is not ASCII.
$buildRoot = $root
$substDrive = $null
if ($root -match '[^\x00-\x7F]') {
    foreach ($letter in 'W', 'V', 'U', 'T', 'S', 'R') {
        $candidate = "${letter}:"
        if (-not (Test-Path $candidate)) {
            $substDrive = $candidate
            break
        }
    }
    if (-not $substDrive) {
        throw 'No free drive letter is available for an ASCII build path.'
    }
    & subst $substDrive $root
    if ($LASTEXITCODE -ne 0) {
        throw "subst failed: $substDrive -> $root"
    }
    $buildRoot = "$substDrive\"
}

$pairs = @(
    @{ Source = 'WxMedia\build-mingw\bin\WxImage.exe'; Name = 'WxImage.exe' },
    @{ Source = 'WxMedia\build-mingw\bin\WxMusic.exe'; Name = 'WxMusic.exe' },
    @{ Source = 'WxMedia\build-mingw\bin\WxVideo.exe'; Name = 'WxVideo.exe' },
    @{ Source = 'WxMedia\build-mingw\bin\WxNote.exe'; Name = 'WxNote.exe' },
    @{ Source = 'WiFiPasswordViewer\build\release\bin\WiFiPasswordViewer.exe'; Name = 'WiFiPasswordViewer.exe' }
)

Push-Location $root
try {
    Push-Location (Join-Path $buildRoot 'WxMedia')
    try {
        & $Cmake --preset mingw-release --fresh
        if ($LASTEXITCODE -ne 0) { throw 'WxMedia configure failed' }
        & $Cmake --build --preset mingw-release -j 8
        if ($LASTEXITCODE -ne 0) { throw 'WxMedia build failed' }
    }
    finally {
        Pop-Location
    }

    Push-Location (Join-Path $buildRoot 'WiFiPasswordViewer')
    try {
        & $Cmake -S . -B build/release -G 'MinGW Makefiles' -DCMAKE_BUILD_TYPE=Release
        if ($LASTEXITCODE -ne 0) { throw 'WiFiPasswordViewer configure failed' }
        & $Cmake --build build/release -j 8
        if ($LASTEXITCODE -ne 0) { throw 'WiFiPasswordViewer build failed' }
    }
    finally {
        Pop-Location
    }

    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
    $strip = Get-Command strip -ErrorAction SilentlyContinue
    foreach ($pair in $pairs) {
        $source = Join-Path $buildRoot $pair.Source
        if (-not (Test-Path $source)) {
            throw "Build output is missing: $source"
        }

        $target = Join-Path $OutputDir $pair.Name
        Copy-Item -Path $source -Destination $target -Force
        if ($strip) {
            & $strip.Source --strip-all $target
        }
        Write-Output "[ok] $($pair.Name) -> $target"
    }
}
finally {
    Pop-Location
    if ($substDrive) {
        & subst $substDrive /d
    }
}
