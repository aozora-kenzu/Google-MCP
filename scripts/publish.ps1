<#
.SYNOPSIS
    Runs unit tests and publishes GoogleMCP as a portable single-file self-contained win-x64 executable
    along with its SHA-256 checksum file.
#>
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '',
    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$rootDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$slnPath = Join-Path $rootDir 'GoogleMCP.slnx'
$appProj = Join-Path $rootDir 'src\GoogleMCP.App\GoogleMCP.App.csproj'
$distDir = Join-Path $rootDir "dist\$Runtime"
$exePath = Join-Path $distDir 'GoogleMCP.exe'
$shaPath = Join-Path $distDir 'GoogleMCP.exe.sha256'

$ver = $Version.Trim()
if ([string]::IsNullOrWhiteSpace($ver)) {
    [xml]$csproj = Get-Content -LiteralPath $appProj -Raw -Encoding UTF8
    $csprojVer = ($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($csprojVer)) {
        throw "Could not resolve <Version> from $appProj."
    }
    $ver = $csprojVer.Trim()
}

$ver = $ver.TrimStart('v', 'V')
if ($ver -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Invalid SemVer version '$ver'. Expected format like 1.0.0 or 1.1.0-beta.1."
}

$coreVer = ($ver -split '-', 2)[0]
$assemblyVer = "$coreVer.0"

Write-Host '============================================================'
Write-Host " GoogleMCP Portable Build & Publish (v$ver)"
Write-Host '============================================================'

if (-not $SkipTests) {
    Write-Host '[1/3] Running unit tests...'
    & dotnet test $slnPath -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Unit tests failed with exit code $LASTEXITCODE."
    }
}

Write-Host '[2/3] Publishing single-file self-contained win-x64 executable...'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
Get-ChildItem -Path $distDir -File | Remove-Item -Force

& dotnet publish $appProj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:Version=$ver `
    -p:AssemblyVersion=$assemblyVer `
    -p:FileVersion=$assemblyVer `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $distDir `
    --nologo

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $exePath)) {
    throw "Expected output binary not found: $exePath"
}

Get-ChildItem -Path $distDir -Filter '*.pdb' -File | Remove-Item -Force

Write-Host '[3/3] Generating SHA-256 checksum...'
$hashObj = Get-FileHash -Path $exePath -Algorithm SHA256
$hashHex = $hashObj.Hash.ToLowerInvariant()
$shaLine = "$hashHex  GoogleMCP.exe"
[System.IO.File]::WriteAllText($shaPath, "$shaLine`r`n", [System.Text.Encoding]::ASCII)

$sizeMb = [Math]::Round(((Get-Item $exePath).Length / 1MB), 2)
Write-Host ''
Write-Host 'Build & Publish Summary:'
Write-Host "  Version    : $ver (Assembly: $assemblyVer)"
Write-Host "  Executable : $exePath ($sizeMb MB)"
Write-Host "  SHA-256    : $hashHex"
Write-Host "  Checksum   : $shaPath"
Write-Host '============================================================'
