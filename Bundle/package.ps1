#Requires -Version 7.0
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$extDir = Join-Path $repoRoot 'extensions'
$stageDir = Join-Path $repoRoot 'dist'
$bundleDir = Join-Path $stageDir 'PyCivil.bundle'
$contentsDir = Join-Path $bundleDir 'Contents'
$zipPath = Join-Path $stageDir 'PyCivil.zip'

$targets = @(
    @{ Subdir = 'R25'; Tfm = 'net8.0-windows' },
    @{ Subdir = 'R26'; Tfm = 'net10.0-windows' }
)

Write-Host "[1/5] Building PyCivil.Civil3D ($Configuration: R25 net8.0 + R26 net10.0)..."
dotnet build (Join-Path $repoRoot 'src\PyCivil.Civil3D\PyCivil.Civil3D.csproj') -c $Configuration
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

Write-Host "[2/5] Staging multi-version bundle in $bundleDir ..."
if (Test-Path -LiteralPath $bundleDir) {
    Remove-Item -LiteralPath $bundleDir -Recurse -Force
}
New-Item -ItemType Directory -Path $contentsDir -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PyCivil.bundle\PackageContents.xml') -Destination $bundleDir -Force

foreach ($target in $targets) {
    $outDir = Join-Path $repoRoot "src\PyCivil.Civil3D\bin\$Configuration\$($target.Tfm)"
    $targetDir = Join-Path $contentsDir $target.Subdir
    New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    Copy-Item -Path (Join-Path $outDir '*.dll') -Destination $targetDir -Force
    Copy-Item -LiteralPath (Join-Path $outDir 'PyCivil.Civil3D.deps.json') -Destination $targetDir -Force

    $webViewLoader = Join-Path $outDir 'runtimes\win-x64\native\WebView2Loader.dll'
    if (Test-Path -LiteralPath $webViewLoader) {
        $nativeDir = Join-Path $targetDir 'runtimes\win-x64\native'
        New-Item -ItemType Directory -Path $nativeDir -Force | Out-Null
        Copy-Item -LiteralPath $webViewLoader -Destination $nativeDir -Force
        Copy-Item -LiteralPath $webViewLoader -Destination $targetDir -Force
    }
}

Write-Host '[3/5] Copying shared stdlib, pycivillib, and extensions ...'
$sharedOut = Join-Path $repoRoot "src\PyCivil.Civil3D\bin\$Configuration\net8.0-windows"
foreach ($folder in @('lib', 'pycivillib')) {
    $src = Join-Path $sharedOut $folder
    if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $contentsDir $folder) -Recurse -Force
    }
}
if (Test-Path -LiteralPath $extDir) {
    Copy-Item -LiteralPath $extDir -Destination (Join-Path $contentsDir 'extensions') -Recurse -Force
}

Write-Host "[4/5] Creating zip package $zipPath ..."
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path $bundleDir -DestinationPath $zipPath

Write-Host "[5/5] Done. Package ready at $zipPath"
