<#
.SYNOPSIS
Builds and publishes Seekinward.App and Seekinward.Hook to the local Windows install directory.
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Seekinward')
)

$ErrorActionPreference = 'Stop'

$windowsDir = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $windowsDir 'src\Seekinward.App\Seekinward.App.csproj'
$hookProj = Join-Path $windowsDir 'src\Seekinward.Hook\Seekinward.Hook.csproj'

if (-not (Test-Path -LiteralPath $appProj)) {
    throw "Seekinward.App project not found at '$appProj'."
}
if (-not (Test-Path -LiteralPath $hookProj)) {
    throw "Seekinward.Hook project not found at '$hookProj'."
}

if (-not (Test-Path -LiteralPath $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}

$runningApp = Get-Process -Name 'Seekinward' -ErrorAction SilentlyContinue
if ($runningApp) {
    Write-Host '==> Stopping running Seekinward process...'
    $runningApp | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

Write-Host "==> Publishing Seekinward.App (Release) to $InstallDir..."
& dotnet publish $appProj -c Release -o $InstallDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish Seekinward.App failed with exit code $LASTEXITCODE."
}

Write-Host "==> Publishing Seekinward.Hook (Release) to $InstallDir..."
& dotnet publish $hookProj -c Release -o $InstallDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish Seekinward.Hook failed with exit code $LASTEXITCODE."
}

$appExe = Join-Path $InstallDir 'Seekinward.exe'
$hookExe = Join-Path $InstallDir 'seekinward-hook.exe'

if (-not (Test-Path -LiteralPath $appExe) -or -not (Test-Path -LiteralPath $hookExe)) {
    throw "Expected binaries (Seekinward.exe / seekinward-hook.exe) not found in '$InstallDir'."
}

Write-Host '==> Done!'
Write-Host "App:  $appExe"
Write-Host "Hook: $hookExe"
