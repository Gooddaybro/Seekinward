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

$resolvedInstallDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallDir)
if ($resolvedInstallDir -notmatch '^[A-Za-z]:\\$') {
    $resolvedInstallDir = $resolvedInstallDir.TrimEnd('\', '/')
}

if (-not (Test-Path -LiteralPath $resolvedInstallDir)) {
    New-Item -ItemType Directory -Path $resolvedInstallDir -Force | Out-Null
}

$runningApp = Get-Process -Name 'Seekinward' -ErrorAction SilentlyContinue
if ($runningApp) {
    Write-Host '==> Stopping running Seekinward process...'
    $runningApp | Stop-Process -Force -ErrorAction SilentlyContinue
    $runningApp | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 150
    $stillRunning = Get-Process -Name 'Seekinward' -ErrorAction SilentlyContinue
    if ($stillRunning) {
        throw 'Seekinward.exe is still running (likely started as Administrator). Please right-click the tray icon -> 退出小管家, then re-run build-app.ps1.'
    }
}

Write-Host "==> Publishing Seekinward.App (Release) to $resolvedInstallDir..."
& dotnet publish $appProj -c Release -o $resolvedInstallDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish Seekinward.App failed with exit code $LASTEXITCODE."
}

Write-Host "==> Publishing Seekinward.Hook (Release) to $resolvedInstallDir..."
& dotnet publish $hookProj -c Release -o $resolvedInstallDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish Seekinward.Hook failed with exit code $LASTEXITCODE."
}

$appExe = Join-Path $resolvedInstallDir 'Seekinward.exe'
$hookExe = Join-Path $resolvedInstallDir 'seekinward-hook.exe'

if (-not (Test-Path -LiteralPath $appExe) -or -not (Test-Path -LiteralPath $hookExe)) {
    throw "Expected binaries (Seekinward.exe / seekinward-hook.exe) not found in '$resolvedInstallDir'."
}

Write-Host '==> Done!'
Write-Host "App:  $appExe"
Write-Host "Hook: $hookExe"
