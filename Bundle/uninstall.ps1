#Requires -Version 7.0
param(
    [string]$Destination = (Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\PyCivil.bundle')
)

$ErrorActionPreference = 'Stop'

if (Test-Path -LiteralPath $Destination) {
    Remove-Item -LiteralPath $Destination -Recurse -Force
    Write-Host "Removed PyCivil bundle from $Destination"
} else {
    Write-Host "PyCivil bundle is not installed at $Destination"
}
