Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$mark = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Mark.xaml')))
$sizes = 16,20,24,32,40,48,64,128,256
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'ClearSpace.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $visual = [Windows.Media.DrawingVisual]::new()
        $ctx = $visual.RenderOpen()
        $ctx.DrawImage($mark,[Windows.Rect]::new(0,0,$size,$size))
        $ctx.Close()
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($visual)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $buffer = [IO.MemoryStream]::new()
        $encoder.Save($buffer)
        $writer.Write([byte]($size % 256))
        $writer.Write([byte]($size % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$buffer.Length)
        $writer.Write([uint32]$offset)
        $pos = $writer.BaseStream.Position
        $writer.BaseStream.Position = $offset
        $writer.Write($buffer.ToArray())
        $offset = $writer.BaseStream.Position
        $writer.BaseStream.Position = $pos
        $buffer.Dispose()
    }
} finally { $writer.Dispose() }
