# Render the multi-resolution Windows app icon from its two vector ribbons.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$pngs = foreach ($size in 16,20,24,32,40,48,64,96,128,256) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size / 100, $size / 100))
    $a = [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#7FFFE2'),[Windows.Media.ColorConverter]::ConvertFromString('#14D4BE'),65)
    $b = [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#4D8AFF'),[Windows.Media.ColorConverter]::ConvertFromString('#28D7EA'),10)
    $dc.DrawGeometry($b,$null,[Windows.Media.Geometry]::Parse('M15,14 Q12,18 12,24 L12,78 Q12,98 31,89 L84,59 Q94,53 88,44 L69,37 L32,59 L32,24 Z'))
    $dc.DrawGeometry($a,$null,[Windows.Media.Geometry]::Parse('M12,63 L12,22 Q12,2 31,11 L84,41 Q93,46 89,53 Q80,46 66,54 L32,35 L32,51 Z'))
    $dc.Pop()
    $dc.Close()
    $img = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $img.Render($visual)
    $enc = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($img))
    $buf = [IO.MemoryStream]::new()
    $enc.Save($buf)
    [pscustomobject]@{ Size=$size; Data=$buf.ToArray() }
    $buf.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'Player.ico')))
try {
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]$pngs.Count)
    $offset = 6 + 16*$pngs.Count
    foreach ($png in $pngs) {
        $writer.Write([byte]($png.Size % 256))
        $writer.Write([byte]($png.Size % 256))
        $writer.Write([int16]0)
        $writer.Write([int16]1)
        $writer.Write([int16]32)
        $writer.Write([int]$png.Data.Length)
        $writer.Write([int]$offset)
        $offset += $png.Data.Length
    }
    foreach ($png in $pngs) { $writer.Write([byte[]]$png.Data) }
} finally { $writer.Dispose() }
