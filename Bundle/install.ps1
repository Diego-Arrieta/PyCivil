#Requires -Version 7.0
param(
    [string]$Configuration = 'Release',
    [string]$Destination = (Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\PyCivil.bundle')
)

$ErrorActionPreference = 'Stop'

if (Get-Process -Name 'acad' -ErrorAction SilentlyContinue) {
    Write-Warning 'AutoCAD / Civil 3D is running. Close it before reinstalling: loaded DLLs cannot be overwritten.'
}

& (Join-Path $PSScriptRoot 'package.ps1') -Configuration $Configuration

$repoRoot = Split-Path -Parent $PSScriptRoot
$stagedBundle = Join-Path $repoRoot 'dist\PyCivil.bundle'

Write-Host "Installing bundle into $Destination ..."
$parent = Split-Path -Parent $Destination
if (-not (Test-Path -LiteralPath $parent)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
if (Test-Path -LiteralPath $Destination) {
    Remove-Item -LiteralPath $Destination -Recurse -Force
}
Copy-Item -LiteralPath $stagedBundle -Destination $Destination -Recurse -Force

Write-Host 'Done. Start Civil 3D 2025, 2026, or 2027 and check the "pyCivil" ribbon tab (core panels plus QA_QC, Datos, Civil3D and Seleccion tools).'
