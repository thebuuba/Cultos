# Render the editable WPF vector with Windows' built-in renderer; no extra tools.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$assets = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Culto.Desktop\Assets'
$drawing = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $assets 'CultoStudio.Drawing.xaml')))
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
function Render-IconPng([int]$size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.DrawImage($drawing, [Windows.Rect]::new(0, 0, $size, $size))
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    try { $png.Save($stream); ,$stream.ToArray() } finally { $stream.Dispose() }
}
$images = foreach ($size in $sizes) { Render-IconPng $size }
$file = [IO.File]::Create((Join-Path $assets 'CultoStudio.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($pngBytes in $images) { $writer.Write([byte[]]$pngBytes) }
} finally { $writer.Dispose() }
[IO.File]::WriteAllBytes((Join-Path $assets 'CultoStudio.png'), $images[-1])
$pluginAssets = Join-Path (Split-Path -Parent $PSScriptRoot) 'integrations\streamdeck\assets'
New-Item -ItemType Directory -Path $pluginAssets -Force | Out-Null
foreach ($size in @(28, 56, 256, 512)) {
    [IO.File]::WriteAllBytes((Join-Path $pluginAssets "CultoPro-$size.png"), (Render-IconPng $size))
}
Write-Output 'Generated CultoStudio.ico (16-256 px) and CultoStudio.png.'
