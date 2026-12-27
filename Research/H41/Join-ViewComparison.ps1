param(
    [Parameter(Mandatory)][string]$Campaign,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [int]$Seed = 123456,
    [ValidateSet('normal','audit')][string]$Kind = 'normal'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing.Common
$variants = [ordered]@{
    T0 = 'A  Native L7'
    T_RENDER_DOWN = 'B  Native L6'
    T_H4_C = 'C  Interpolated L7'
    T_H4_D = 'D  Refined L7'
}
$campaignRoot = (Resolve-Path -LiteralPath $Campaign).Path
$variantsRoot = Join-Path $campaignRoot 'experiments'
$views = [ordered]@{}
foreach ($variant in $variants.Keys) {
    $views[$variant] = Join-Path $variantsRoot "$Seed-$variant/views"
}
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$font = [Drawing.Font]::new('Segoe UI', 16)
try {
    foreach ($reference in (Get-ChildItem -LiteralPath $views['T0'] -Filter "*-$Kind.png" | Sort-Object Name)) {
        $canvas = [Drawing.Bitmap]::new(2560, 520)
        $drawing = [Drawing.Graphics]::FromImage($canvas)
        try {
            $drawing.Clear([Drawing.Color]::FromArgb(26, 30, 34))
            $x = 0
            foreach ($variant in $variants.Keys) {
                $path = Join-Path $views[$variant] $reference.Name
                $image = [Drawing.Image]::FromFile($path)
                try {
                    if ($image.Width -ne 640 -or $image.Height -ne 480) { throw "Unexpected dimensions in $path" }
                    $drawing.DrawString($variants[$variant], $font, [Drawing.Brushes]::White, ($x + 12), 6)
                    $drawing.DrawImageUnscaled($image, $x, 40)
                } finally { $image.Dispose() }
                $x += 640
            }
            $canvas.Save((Join-Path $OutputDirectory $reference.Name), [Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $drawing.Dispose()
            $canvas.Dispose()
        }
    }
} finally { $font.Dispose() }
