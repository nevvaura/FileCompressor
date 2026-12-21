# Run on Windows to regenerate Logo.png and App.ico from the filled paths in App.svg.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore
[xml]$drawing = Get-Content -Raw -LiteralPath "$PSScriptRoot/App.svg"
function ConvertTo-IconPng([int]$Size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.PushTransform([Windows.Media.ScaleTransform]::new($Size / 160, $Size / 160))
    foreach ($shape in $drawing.svg.path) {
        $context.DrawGeometry([Windows.Media.Brush]$shape.fill, $null, [Windows.Media.Geometry]::Parse($shape.d))
    }
    $context.Pop()
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $png.Save($stream)
    return ,$stream.ToArray()
}

[IO.File]::WriteAllBytes("$PSScriptRoot/Logo.png", (ConvertTo-IconPng 150))
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($size in $sizes) { ConvertTo-IconPng $size }
$ico = [IO.BinaryWriter]::new([IO.MemoryStream]::new())
try {
    $ico.Write([uint16]0)
    $ico.Write([uint16]1)
    $ico.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = [byte]($sizes[$i] % 256)
        $ico.Write([byte[]]($dimension, $dimension, 0, 0))
        $ico.Write([uint16]1)
        $ico.Write([uint16]32)
        $ico.Write([int]$images[$i].Length)
        $ico.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $ico.Write([byte[]]$image) }
    [IO.File]::WriteAllBytes("$PSScriptRoot/App.ico", $ico.BaseStream.ToArray())
} finally { $ico.Dispose() }
