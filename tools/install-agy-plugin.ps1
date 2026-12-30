#Requires -Version 7.0
param(
    [string]$Configuration = 'Release',
    [string]$InstallBinDir = (Join-Path $env:LOCALAPPDATA 'PyCivil\bin'),
    [string]$AgyPluginDir = (Join-Path $env:USERPROFILE '.gemini\config\plugins\pycivil-cli'),
    [switch]$SkipPathUpdate
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$cliProject = Join-Path $repoRoot 'src\PyCivil.CLI\PyCivil.CLI.csproj'
$pluginSource = Join-Path $repoRoot 'integrations\agy-plugin\pycivil-cli'

Write-Host "[1/4] Publishing PyCivil.CLI ($Configuration) to $InstallBinDir ..."
if (-not (Test-Path -LiteralPath $InstallBinDir)) {
    New-Item -ItemType Directory -Path $InstallBinDir -Force | Out-Null
}
dotnet publish $cliProject -c $Configuration -o $InstallBinDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$pycivilExe = Join-Path $InstallBinDir 'pycivil.exe'
if (-not (Test-Path -LiteralPath $pycivilExe)) {
    throw "Expected published executable not found: $pycivilExe"
}

Write-Host '[2/4] Updating User PATH ...'
if (-not $SkipPathUpdate) {
    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User') ?? ''
    $entries = $userPath.Split(';', [StringSplitOptions]::RemoveEmptyEntries)
    if (-not ($entries | Where-Object { $_.TrimEnd('\') -ieq $InstallBinDir.TrimEnd('\') })) {
        $newPath = if ([string]::IsNullOrWhiteSpace($userPath)) { $InstallBinDir } else { "$userPath;$InstallBinDir" }
        [Environment]::SetEnvironmentVariable('Path', $newPath, 'User')
        Write-Host "Added '$InstallBinDir' to User PATH."
    } else {
        Write-Host "User PATH already contains '$InstallBinDir'."
    }
}

Write-Host "[3/4] Installing Antigravity plugin to $AgyPluginDir ..."
if (Test-Path -LiteralPath $AgyPluginDir) {
    Remove-Item -LiteralPath $AgyPluginDir -Recurse -Force
}
Copy-Item -LiteralPath $pluginSource -Destination $AgyPluginDir -Recurse -Force

# Write mcp_config.json with absolute path so agy can launch pycivil.exe without shell restart.
$mcpConfig = @{
    mcpServers = @{
        pycivil = @{
            command = $pycivilExe
            args = @('mcp')
        }
    }
} | ConvertTo-Json -Depth 5
$mcpConfigPath = Join-Path $AgyPluginDir 'mcp_config.json'
[System.IO.File]::WriteAllText($mcpConfigPath, $mcpConfig + "`n", [System.Text.UTF8Encoding]::new($false))

Write-Host '[4/4] Done!'
Write-Host "  CLI    : $pycivilExe"
Write-Host "  Plugin : $AgyPluginDir"
Write-Host 'Next: run `agy plugin list` or `/mcp` in Antigravity to verify and activate.'
