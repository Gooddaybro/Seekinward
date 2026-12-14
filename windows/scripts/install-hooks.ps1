<#
.SYNOPSIS
Idempotently installs Seekinward hook integrations for Antigravity, Claude Code, and Codex on Windows.
#>
param(
    [switch]$All,
    [switch]$Antigravity,
    [switch]$Claude,
    [switch]$Codex,
    [string]$HookExe = (Join-Path $env:LOCALAPPDATA 'Seekinward\seekinward-hook.exe'),
    [string]$UserHome = $env:USERPROFILE
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $HookExe -PathType Leaf)) {
    throw "Hook binary not found at '$HookExe'. Run .\windows\scripts\build-app.ps1 first."
}
$resolvedHookExe = (Resolve-Path -LiteralPath $HookExe).ProviderPath
$resolvedUserHome = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($UserHome)

$doAgy = [bool]$Antigravity
$doClaude = [bool]$Claude
$doCodex = [bool]$Codex

if ($All) {
    $doAgy = $true
    $doClaude = $true
    $doCodex = $true
}
elseif (-not ($doAgy -or $doClaude -or $doCodex)) {
    $doAgy = $true
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'

function Backup-ConfigFile {
    param([string]$Path)
    if (Test-Path -LiteralPath $Path) {
        $backupPath = "$Path.bak-$timestamp"
        Copy-Item -LiteralPath $Path -Destination $backupPath -Force
        Write-Host "  Backed up $Path -> $backupPath"
    }
}

function ConvertTo-OrderedData {
    param([object]$Value)
    if ($null -eq $Value) {
        return $null
    }
    if ($Value -is [System.Management.Automation.PSCustomObject]) {
        $map = [ordered]@{}
        foreach ($prop in $Value.PSObject.Properties) {
            $map[$prop.Name] = ConvertTo-OrderedData -Value $prop.Value
        }
        return $map
    }
    if ($Value -is [System.Collections.IDictionary]) {
        $map = [ordered]@{}
        foreach ($key in $Value.Keys) {
            $map[$key] = ConvertTo-OrderedData -Value $Value[$key]
        }
        return $map
    }
    if (($Value -is [System.Collections.IEnumerable]) -and -not ($Value -is [string])) {
        $list = New-Object System.Collections.Generic.List[object]
        foreach ($item in $Value) {
            $list.Add((ConvertTo-OrderedData -Value $item))
        }
        # Unary comma keeps single-element and empty arrays from unwrapping in PowerShell 5.1.
        return ,([object[]]$list.ToArray())
    }
    return $Value
}

function Read-JsonObject {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) {
        return [ordered]@{}
    }
    $raw = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    if ([string]::IsNullOrWhiteSpace($raw)) {
        return [ordered]@{}
    }
    $parsed = $raw | ConvertFrom-Json
    $converted = ConvertTo-OrderedData -Value $parsed
    if ($null -eq $converted) {
        return [ordered]@{}
    }
    if (-not ($converted -is [System.Collections.IDictionary])) {
        throw "Expected JSON object at root of '$Path'."
    }
    return $converted
}

function Write-JsonFile {
    param(
        [string]$Path,
        [System.Collections.IDictionary]$Data
    )
    $parent = Split-Path -Parent $Path
    if (-not [string]::IsNullOrEmpty($parent) -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }

    $json = ($Data | ConvertTo-Json -Depth 16) + "`n"
    $tempPath = Join-Path $parent (".{0}.{1}.tmp" -f (Split-Path -Leaf $Path), ([System.Guid]::NewGuid().ToString('N')))
    try {
        [System.IO.File]::WriteAllText($tempPath, $json, $utf8NoBom)
        Move-Item -LiteralPath $tempPath -Destination $Path -Force
    }
    finally {
        if (Test-Path -LiteralPath $tempPath) {
            Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue
        }
    }
}

function Has-SeekinwardMarker {
    param([object]$Entry)
    if (-not ($Entry -is [System.Collections.IDictionary])) {
        return $false
    }
    if (-not $Entry.Contains('hooks')) {
        return $false
    }
    $innerHooks = $Entry['hooks']
    if ($null -eq $innerHooks -or ($innerHooks -is [string]) -or -not ($innerHooks -is [System.Collections.IEnumerable])) {
        return $false
    }
    foreach ($hookItem in $innerHooks) {
        if ($hookItem -is [System.Collections.IDictionary] -and $hookItem.Contains('command')) {
            $cmd = [string]$hookItem['command']
            if ($cmd -match 'seekinward-hook|agentbuddy-hook') {
                return $true
            }
        }
    }
    return $false
}

function Get-OrCreateHooksMap {
    param([System.Collections.IDictionary]$RootData)
    if ($RootData.Contains('hooks') -and ($RootData['hooks'] -is [System.Collections.IDictionary])) {
        return $RootData['hooks']
    }
    $hooksMap = [ordered]@{}
    $RootData['hooks'] = $hooksMap
    return $hooksMap
}

function Set-IdempotentHookEvent {
    param(
        [System.Collections.IDictionary]$HooksMap,
        [string]$EventName,
        [System.Collections.IDictionary]$NewEntry
    )
    $existingEntries = @()
    if ($HooksMap.Contains($EventName)) {
        $candidate = $HooksMap[$EventName]
        if (($null -ne $candidate) -and -not ($candidate -is [string]) -and -not ($candidate -is [System.Collections.IDictionary]) -and ($candidate -is [System.Collections.IEnumerable])) {
            $existingEntries = $candidate
        }
    }

    $cleaned = New-Object System.Collections.Generic.List[object]
    foreach ($entry in $existingEntries) {
        if (-not (Has-SeekinwardMarker -Entry $entry)) {
            $cleaned.Add($entry)
        }
    }
    $cleaned.Add($NewEntry)
    $HooksMap[$EventName] = [object[]]$cleaned.ToArray()
}

# 1. Antigravity (~/.gemini/config/hooks.json)
# Deliberately omits PreToolUse so permission gating is never altered.
if ($doAgy) {
    $agyPath = Join-Path $resolvedUserHome '.gemini\config\hooks.json'
    Write-Host "==> Configuring Antigravity hooks at $agyPath"
    $data = Read-JsonObject -Path $agyPath
    Backup-ConfigFile -Path $agyPath
    if ($data.Contains('agentbuddy')) {
        $data.Remove('agentbuddy')
    }

    $cmdBase = "`"$resolvedHookExe`" --source antigravity"
    $data['seekinward'] = [ordered]@{
        enabled       = $true
        SessionStart  = @(
            [ordered]@{ type = 'command'; command = "$cmdBase --event SessionStart"; timeout = 5 }
        )
        PreInvocation = @(
            [ordered]@{ type = 'command'; command = "$cmdBase --event PreInvocation"; timeout = 5 }
        )
        PostToolUse   = @(
            [ordered]@{
                matcher = '*'
                hooks   = @(
                    [ordered]@{ type = 'command'; command = "$cmdBase --event PostToolUse"; timeout = 5 }
                )
            }
        )
        Stop          = @(
            [ordered]@{ type = 'command'; command = "$cmdBase --event Stop"; timeout = 5 }
        )
    }

    Write-JsonFile -Path $agyPath -Data $data
    Write-Host "  Installed 'seekinward' hook group for Antigravity."
}

# 2. Claude Code (~/.claude/settings.json)
if ($doClaude) {
    $claudePath = Join-Path $resolvedUserHome '.claude\settings.json'
    Write-Host "==> Configuring Claude Code hooks at $claudePath"
    $data = Read-JsonObject -Path $claudePath
    Backup-ConfigFile -Path $claudePath
    $hooks = Get-OrCreateHooksMap -RootData $data

    $claudeEvents = @(
        @{ Name = 'UserPromptSubmit'; WithMatcher = $false },
        @{ Name = 'PostToolUse';      WithMatcher = $true  },
        @{ Name = 'Notification';     WithMatcher = $false },
        @{ Name = 'Stop';             WithMatcher = $false }
    )

    foreach ($evt in $claudeEvents) {
        $newEntry = [ordered]@{}
        if ($evt.WithMatcher) {
            $newEntry['matcher'] = '*'
        }
        $newEntry['hooks'] = @(
            [ordered]@{
                type    = 'command'
                command = "`"$resolvedHookExe`" --source claude --event $($evt.Name)"
                timeout = 5
            }
        )
        Set-IdempotentHookEvent -HooksMap $hooks -EventName $evt.Name -NewEntry $newEntry
    }

    Write-JsonFile -Path $claudePath -Data $data
    Write-Host '  Merged Seekinward hooks into Claude Code settings.json.'
}

# 3. Codex (~/.codex/hooks.json)
if ($doCodex) {
    $codexHooksPath = Join-Path $resolvedUserHome '.codex\hooks.json'
    Write-Host "==> Configuring Codex hooks at $codexHooksPath"
    $data = Read-JsonObject -Path $codexHooksPath
    Backup-ConfigFile -Path $codexHooksPath
    $hooks = Get-OrCreateHooksMap -RootData $data

    $codexStopEntry = [ordered]@{
        hooks = @(
            [ordered]@{
                type          = 'command'
                command       = "`"$resolvedHookExe`" --source codex --event Stop"
                statusMessage = 'Notifying Seekinward'
            }
        )
    }
    Set-IdempotentHookEvent -HooksMap $hooks -EventName 'Stop' -NewEntry $codexStopEntry

    Write-JsonFile -Path $codexHooksPath -Data $data
    Write-Host '  Merged Seekinward hooks into Codex hooks.json.'

    $codexConfigPath = Join-Path $resolvedUserHome '.codex\config.toml'
    $hasCodexHooks = $false
    if (Test-Path -LiteralPath $codexConfigPath) {
        $tomlText = [System.IO.File]::ReadAllText($codexConfigPath, [System.Text.Encoding]::UTF8)
        if ($tomlText -match '(?m)^\s*codex_hooks\s*=\s*true\b') {
            $hasCodexHooks = $true
        }
    }
    if (-not $hasCodexHooks) {
        Write-Host "  Note: ensure '[features] codex_hooks = true' is enabled in $codexConfigPath if using Codex CLI hooks."
    }
}
