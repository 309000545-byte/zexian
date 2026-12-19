param([string]$OutputFile=(Join-Path $PSScriptRoot 'logo.ico'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$sizes = @(16,20,24,32,40,48,64,128,256)
$frames=New-Object 'System.Collections.Generic.List[byte[]]'
foreach($size in $sizes) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $drawing = $visual.RenderOpen()
    $drawing.PushTransform([System.Windows.Media.ScaleTransform]::new(($size / 34), ($size / 34)))
    $bg = [System.Windows.Media.LinearGradientBrush]::new([System.Windows.Media.Color]::FromRgb(57,124,255),[System.Windows.Media.Color]::FromRgb(23,72,204),45.0)
    $drawing.DrawRoundedRectangle($bg,$null,[System.Windows.Rect]::new(0,0,34,34),9.8,9.8)
    $drawing.PushTransform([System.Windows.Media.TranslateTransform]::new(3.0,3.0))
    $drawing.DrawGeometry([System.Windows.Media.Brushes]::White,$null,[System.Windows.Media.Geometry]::Parse('M 2,12.8 L 25.8,2.5 17.6,26 13.5,16 20.1,8.1 11.2,14.5 Z'))
    $mint = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(128,241,241))
    $drawing.DrawGeometry($mint,$null,[System.Windows.Media.Geometry]::Parse('M 4.5,23.8 L 9.8,16.7 12.3,17.7 7.6,23.8 Z'))
    $drawing.Pop()
    $drawing.Pop()
    $drawing.Close()
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $mem = [System.IO.MemoryStream]::new()
    $png.Save($mem)
    $frames.Add($mem.ToArray())
    $mem.Dispose()
}
$writer = [System.IO.BinaryWriter]::new([System.IO.File]::Create($OutputFile))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6+16*$sizes.Count
    for($i=0; $i -lt $sizes.Count; $i++) {
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally { $writer.Dispose() }
