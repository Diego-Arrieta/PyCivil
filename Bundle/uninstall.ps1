#Requires -Version 7.0
param(
    [string]$Destination = (Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\PyCivil.bundle')
)

$ErrorActionPreference = 'Stop'

if (Test-Path -LiteralPath $Destination) {
    Remove-Item -LiteralPath $Destination -Recurse -Force
    Write-Host "Removed pyCivil bundle from $Destination"
} else {
    Write-Host "pyCivil bundle is not installed at $Destination"
}
