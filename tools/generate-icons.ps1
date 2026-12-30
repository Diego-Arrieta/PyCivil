#Requires -Version 7.0
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

# Palette mapping by semantic button name -> (hex color, monogram/symbol)
$iconSpecs = @{
    'Reload'               = @('#0E7A5F', 'RL')
    'Search'               = @('#0078D4', 'SR')
    'RunScript'            = @('#2563EB', 'PY')
    'PythonShell'          = @('#1D4ED8', '>_')
    'Extensions'           = @('#7C3AED', 'EX')
    'Settings'             = @('#475569', 'CF')
    'Inspector'            = @('#0891B2', 'IN')
    'Logs'                 = @('#64748B', 'LG')
    'Diagnostics'          = @('#0D9488', 'DG')
    'About'                = @('#2563EB', 'i')
    'Hooks'                = @('#D97706', 'HK')
    'Update'               = @('#059669', 'UP')
    'Docs'                 = @('#4F46E5', 'DC')
    'CivilReport'          = @('#0284C7', 'CR')
    'PreflightQA'          = @('#16A34A', 'QA')
    'FeatureLineAudit'     = @('#CA8A04', 'FL')
    'StyleInventory'       = @('#9333EA', 'ST')
    'ExportCogoCSV'        = @('#0D9488', 'E+')
    'ImportCogoCSV'        = @('#0F766E', 'I+')
    'ExportAlignmentsCSV'  = @('#0369A1', 'AL')
    'AuditDrawing'         = @('#EA580C', 'AU')
    'ParcelsReport'        = @('#65A30D', 'PA')
    'PressurePipesReport'  = @('#0E7490', 'PP')
    'RebuildCorridors'     = @('#DC2626', 'CO')
    'SelectByLayer'        = @('#4F46E5', 'SL')
    'SelectByType'         = @('#7E22CE', 'ST')
    'BatchLayerRename'     = @('#B45309', 'RN')
    'ResumenDibujo'        = @('#0284C7', 'RD')
    'Reportes'             = @('#2563EB', 'RP')
    'ReporteHTML'          = @('#0EA5E9', 'HT')
    'ReporteSuperficies'   = @('#059669', 'SF')
    'ReporteAlineamientos' = @('#1D4ED8', 'AL')
    'ReporteCapas'         = @('#475569', 'CP')
    'ExportarCOGO'         = @('#0D9488', 'CG')
    'ContarEntidades'      = @('#6366F1', '#')
    'CrearCapa'            = @('#16A34A', '+L')
}

$fallbackColors = @('#0284C7', '#0E7A5F', '#7C3AED', '#D97706', '#2563EB', '#475569')

function Convert-HexToColor {
    param([string]$Hex)
    return [System.Windows.Media.ColorConverter]::ConvertFromString($Hex)
}

function Save-IconPng {
    param(
        [string]$OutputPath,
        [string]$AccentHex,
        [string]$Label,
        [bool]$DarkTheme
    )

    $size = 32
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()

    $accentColor = Convert-HexToColor $AccentHex
    $bgBrush = if ($DarkTheme) {
        New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(255, [byte]($accentColor.R * 0.85), [byte]($accentColor.G * 0.85), [byte]($accentColor.B * 0.85)))
    } else {
        New-Object System.Windows.Media.SolidColorBrush $accentColor
    }
    $borderColor = if ($DarkTheme) {
        [System.Windows.Media.Color]::FromArgb(210, 235, 240, 248)
    } else {
        [System.Windows.Media.Color]::FromArgb(220, 255, 255, 255)
    }
    $borderPen = New-Object System.Windows.Media.Pen (New-Object System.Windows.Media.SolidColorBrush $borderColor), 1.4
    $rect = New-Object System.Windows.Rect 2, 2, 28, 28
    $dc.DrawRoundedRectangle($bgBrush, $borderPen, $rect, 6, 6)

    # Subtle top highlight band
    $hiBrush = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(38, 255, 255, 255))
    $dc.DrawRoundedRectangle($hiBrush, $null, (New-Object System.Windows.Rect 3, 3, 26, 11), 5, 5)

    $fontSize = if ($Label.Length -ge 2) { 12.5 } else { 15.0 }
    $fontFamily = [System.Windows.Media.FontFamily]::new('Segoe UI')
    $typeface = [System.Windows.Media.Typeface]::new(
        $fontFamily,
        [System.Windows.FontStyles]::Normal,
        [System.Windows.FontWeights]::Bold,
        [System.Windows.FontStretches]::Normal
    )
    $textBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Colors]::White)
    $formatted = [System.Windows.Media.FormattedText]::new(
        $Label,
        [System.Globalization.CultureInfo]::InvariantCulture,
        [System.Windows.FlowDirection]::LeftToRight,
        $typeface,
        $fontSize,
        $textBrush,
        1.0
    )

    $x = ($size - $formatted.Width) / 2.0
    $y = ($size - $formatted.Height) / 2.0 - 0.5
    $dc.DrawText($formatted, (New-Object System.Windows.Point $x, $y))
    $dc.Close()

    $bmp = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)

    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))

    $stream = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create)
    try {
        $encoder.Save($stream)
    }
    finally {
        $stream.Dispose()
    }
}

$roots = @(
    (Join-Path $RepoRoot 'extensions\PyCivilCore.extension'),
    (Join-Path $RepoRoot 'extensions\PyCivilTools.extension'),
    (Join-Path $RepoRoot 'examples\PyCivilExamples.extension')
)

$count = 0
foreach ($root in $roots) {
    if (-not (Test-Path -LiteralPath $root)) { continue }

    $bundleDirs = Get-ChildItem -LiteralPath $root -Recurse -Directory |
        Where-Object { $_.Name -match '\.(pushbutton|linkbutton|urlbutton|smartbutton|pulldown)$' } |
        Sort-Object FullName

    foreach ($dir in $bundleDirs) {
        $cleanName = $dir.Name -replace '\.(pushbutton|linkbutton|urlbutton|smartbutton|pulldown)$', ''
        if ($iconSpecs.ContainsKey($cleanName)) {
            $color = $iconSpecs[$cleanName][0]
            $label = $iconSpecs[$cleanName][1]
        } else {
            $idx = [Math]::Abs($cleanName.GetHashCode()) % $fallbackColors.Count
            $color = $fallbackColors[$idx]
            $label = ($cleanName.Substring(0, [Math]::Min(2, $cleanName.Length))).ToUpperInvariant()
        }

        Save-IconPng -OutputPath (Join-Path $dir.FullName 'icon.png') -AccentHex $color -Label $label -DarkTheme $false
        Save-IconPng -OutputPath (Join-Path $dir.FullName 'icon.dark.png') -AccentHex $color -Label $label -DarkTheme $true
        $count += 2
    }
}

Write-Output "Generated $count PNG icons (light + dark pairs)."
