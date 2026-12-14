# Regenerates src/CozyDesk/Assets/*.ico from vector shapes. Only needed when changing the icon.
Add-Type -AssemblyName PresentationCore, WindowsBase
$assets = Join-Path $PSScriptRoot '..\src\CozyDesk\Assets'

function New-Png([int]$size, [string]$top, [string]$bottom, [string]$ink) {
    $c = [Windows.Media.ColorConverter]
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 64), ($size / 64)))
    $bg = New-Object Windows.Media.LinearGradientBrush ($c::ConvertFromString($top)), ($c::ConvertFromString($bottom)), 90
    $dc.DrawRoundedRectangle($bg, $null, (New-Object Windows.Rect 2, 2, 60, 60), 16, 16)
    $brush = New-Object Windows.Media.SolidColorBrush ($c::ConvertFromString($ink))
    $width = if ($size -le 20) { 5.5 } else { 4 }
    $pen = New-Object Windows.Media.Pen $brush, $width
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    for ($i = 0; $i -lt 6; $i++) {
        $dc.PushTransform((New-Object Windows.Media.RotateTransform (60 * $i), 32, 32))
        $dc.DrawLine($pen, (New-Object Windows.Point 32, 32), (New-Object Windows.Point 32, 12))
        if ($size -gt 20) {
            $dc.DrawLine($pen, (New-Object Windows.Point 32, 21), (New-Object Windows.Point 26, 15))
            $dc.DrawLine($pen, (New-Object Windows.Point 32, 21), (New-Object Windows.Point 38, 15))
        }
        $dc.Pop()
    }
    $dc.Pop(); $dc.Close()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    return , $ms.ToArray()
}

function Write-Ico([string]$name, [string]$top, [string]$bottom, [string]$ink) {
    $sizes = 16, 20, 24, 32, 48, 64, 256
    $images = foreach ($s in $sizes) { , (New-Png $s $top $bottom $ink) }
    $ms = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $ms
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $d = [byte]($sizes[$i] % 256)
        $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($img in $images) { $w.Write([byte[]]$img) }
    [IO.File]::WriteAllBytes((Join-Path (Resolve-Path $assets) $name), $ms.ToArray())
}

Write-Ico 'cozy.ico' '#F2A65A' '#C8643C' '#FFF8EC'
Write-Ico 'cozy-off.ico' '#8C8580' '#5F5955' '#D8D2CC'
