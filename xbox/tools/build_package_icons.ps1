param(
    [Parameter(Mandatory = $true)]
    [string] $SourceImage,

    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sourcePath = (Resolve-Path -LiteralPath $SourceImage).Path
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$source = [System.Drawing.Image]::FromFile($sourcePath)

try {
    if ($source.Width -ne $source.Height) {
        throw "A logo deve ser quadrada para manter o enquadramento: $($source.Width)x$($source.Height)"
    }

    function Save-LogoPng {
        param(
            [System.Drawing.Image] $Image,
            [string] $Path,
            [int] $Width,
            [int] $Height,
            [bool] $CenterOnBlack
        )

        $bitmap = [System.Drawing.Bitmap]::new($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            if ($CenterOnBlack) {
                $graphics.Clear([System.Drawing.Color]::Black)
            }
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

            $scale = [Math]::Min($Width / [double]$Image.Width, $Height / [double]$Image.Height)
            $drawWidth = [Math]::Max(1, [int][Math]::Round($Image.Width * $scale))
            $drawHeight = [Math]::Max(1, [int][Math]::Round($Image.Height * $scale))
            $left = [int][Math]::Floor(($Width - $drawWidth) / 2.0)
            $top = [int][Math]::Floor(($Height - $drawHeight) / 2.0)
            $graphics.DrawImage($Image, [System.Drawing.Rectangle]::new($left, $top, $drawWidth, $drawHeight))
            $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $graphics.Dispose()
            $bitmap.Dispose()
        }
    }

    Save-LogoPng $source (Join-Path $OutputDirectory 'Store.png') 50 50 $false
    Save-LogoPng $source (Join-Path $OutputDirectory 'Tile.png') 150 150 $false
    Save-LogoPng $source (Join-Path $OutputDirectory 'Small.png') 44 44 $false
    Save-LogoPng $source (Join-Path $OutputDirectory 'Splash.png') 620 300 $true
}
finally {
    $source.Dispose()
}

Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256 | Select-Object Path, Hash
Get-ChildItem -LiteralPath $OutputDirectory -Filter '*.png' |
    Select-Object Name, Length, FullName
