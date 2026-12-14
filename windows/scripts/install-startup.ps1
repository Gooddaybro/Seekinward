<#
.SYNOPSIS
Installs or removes the HKCU Windows Run startup entry for Seekinward.exe.
#>
param(
    [switch]$Uninstall,
    [string]$AppExe = (Join-Path $env:LOCALAPPDATA 'Seekinward\Seekinward.exe')
)

$ErrorActionPreference = 'Stop'

$runKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valueName = 'Seekinward'

if ($Uninstall) {
    if (Test-Path -LiteralPath $runKeyPath) {
        Remove-ItemProperty -LiteralPath $runKeyPath -Name $valueName -ErrorAction SilentlyContinue
    }
    Write-Host "Removed startup entry '$valueName' from $runKeyPath."
    return
}

if (-not (Test-Path -LiteralPath $AppExe -PathType Leaf)) {
    throw "Seekinward executable not found at '$AppExe'. Run .\windows\scripts\build-app.ps1 first."
}
$resolvedAppExe = (Resolve-Path -LiteralPath $AppExe).ProviderPath

if (-not (Test-Path -LiteralPath $runKeyPath)) {
    New-Item -Path $runKeyPath -Force | Out-Null
}

$quotedCommand = "`"$resolvedAppExe`""
Set-ItemProperty -LiteralPath $runKeyPath -Name $valueName -Value $quotedCommand -Type String
Write-Host "Installed startup entry '$valueName' -> $quotedCommand"
