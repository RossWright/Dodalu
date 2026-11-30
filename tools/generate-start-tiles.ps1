# Win32 Start tile assets — same pattern as Oracle VirtualBox:
#   - large transparent PNGs (logo with alpha)
#   - VisualElementsManifest BackgroundColor = solid brand plate (required; not Start accent)
#
# Prime Video / Claude also use solid brand plates (blue / coral), not system transparency.
# VirtualBox uses BackgroundColor="#447aaa" + VirtualBox_150px.png with alpha.
#
# Usage:
#   .\tools\generate-start-tiles.ps1
#   .\tools\generate-start-tiles.ps1 -Background "#000000"
param(
    [string]$Background = "#1f6f6a"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$srcPath = Join-Path $root "art\logo.png"
$outDir = Join-Path $root "art\tiles"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

if ($Background -notmatch '^#?[0-9A-Fa-f]{6}$') {
    throw "Background must be #RRGGBB. Win32 rejects 'transparent' (manifest is ignored)."
}
$hex = $Background.TrimStart('#')

$src = [System.Drawing.Bitmap]::FromFile($srcPath)
function Test-ContentPixel([System.Drawing.Color]$px) {
    return ($px.A -ge 32) -and (([int]$px.R + $px.G + $px.B) -gt 40)
}
$rowN = New-Object int[] $src.Height
$colN = New-Object int[] $src.Width
for ($y = 0; $y -lt $src.Height; $y++) {
    for ($x = 0; $x -lt $src.Width; $x++) {
        if (Test-ContentPixel $src.GetPixel($x, $y)) {
            $rowN[$y]++
            $colN[$x]++
        }
    }
}
$thr = 12
$minY = 0; while ($minY -lt $src.Height -and $rowN[$minY] -lt $thr) { $minY++ }
$maxY = $src.Height - 1; while ($maxY -ge 0 -and $rowN[$maxY] -lt $thr) { $maxY-- }
$minX = 0; while ($minX -lt $src.Width -and $colN[$minX] -lt $thr) { $minX++ }
$maxX = $src.Width - 1; while ($maxX -ge 0 -and $colN[$maxX] -lt $thr) { $maxX-- }
$pad = 3
$minX = [Math]::Max(0, $minX - $pad)
$minY = [Math]::Max(0, $minY - $pad)
$maxX = [Math]::Min($src.Width - 1, $maxX + $pad)
$maxY = [Math]::Min($src.Height - 1, $maxY + $pad)
$cw = $maxX - $minX + 1
$ch = $maxY - $minY + 1

function Save-TransparentTile([int]$size, [string]$path, [double]$fill) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    $target = [int]([Math]::Floor($size * $fill))
    $scale = [Math]::Min($target / [double]$cw, $target / [double]$ch)
    $dw = [int][Math]::Round($cw * $scale)
    $dh = [int][Math]::Round($ch * $scale)
    $dx = [int](($size - $dw) / 2)
    $dy = [int](($size - $dh) / 2)
    $g.DrawImage(
        $src,
        (New-Object System.Drawing.Rectangle $dx, $dy, $dw, $dh),
        (New-Object System.Drawing.Rectangle $minX, $minY, $cw, $ch),
        [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Wrote $path"
}

Save-TransparentTile 150 (Join-Path $outDir "Dodalu_150px.png") 0.96
Save-TransparentTile 70 (Join-Path $outDir "Dodalu_70px.png") 0.96
$src.Dispose()

$manifest = @"
<Application xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
    <VisualElements
        BackgroundColor="#$hex"
        ShowNameOnSquare150x150Logo="off"
        ForegroundText="light"
        Square150x150Logo="Dodalu_150px.png"
        Square70x70Logo="Dodalu_70px.png" />
</Application>
"@
Set-Content -LiteralPath (Join-Path $outDir "Dodalu.VisualElementsManifest.xml") -Value $manifest -Encoding utf8
Write-Host "Wrote Dodalu.VisualElementsManifest.xml (BackgroundColor=#$hex)"
