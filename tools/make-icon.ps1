# assets/streamfall.svg 와 같은 그림을 그려 src/StreamFall.App/streamfall.ico 를 만든다.
# Windows에는 SVG를 ico로 바꾸는 기본 도구가 없어서, 같은 좌표를 WPF로 그려 크기별 PNG를 ico에 담는다.
# SVG를 고치면 아래 좌표도 똑같이 고친 뒤 실행한다:  powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
param([string]$Preview)
Add-Type -AssemblyName PresentationCore, WindowsBase

$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'src\StreamFall.App\streamfall.ico'

function New-Pen([double]$opacity) {
    $brush = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Colors]::White)
    $brush.Opacity = $opacity
    $pen = New-Object Windows.Media.Pen $brush, 22
    $pen.StartLineCap = $pen.EndLineCap = [Windows.Media.PenLineCap]::Round
    $pen.LineJoin = [Windows.Media.PenLineJoin]::Round
    $pen
}

function Render([int]$size) {
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 256), ($size / 256)))
    $bg = New-Object Windows.Media.LinearGradientBrush ([Windows.Media.ColorConverter]::ConvertFromString('#378ADD')), ([Windows.Media.ColorConverter]::ConvertFromString('#0C447C')), 45
    $dc.DrawRoundedRectangle($bg, $null, (New-Object Windows.Rect 16, 16, 224, 224), 52, 52)
    $dim = New-Pen 0.6
    $solid = New-Pen 1
    $dc.DrawGeometry($null, $dim, [Windows.Media.Geometry]::Parse('M 76 60 L 76 100'))
    $dc.DrawGeometry($null, $dim, [Windows.Media.Geometry]::Parse('M 180 60 L 180 100'))
    $dc.DrawGeometry($null, $solid, [Windows.Media.Geometry]::Parse('M 128 56 L 128 164'))
    $dc.DrawGeometry($null, $solid, [Windows.Media.Geometry]::Parse('M 88 126 L 128 166 L 168 126'))
    $dc.DrawGeometry($null, $solid, [Windows.Media.Geometry]::Parse('M 72 204 L 184 204'))
    $dc.Close()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()
}

# ico 형식: 머리 6바이트 + 항목당 16바이트 목록 + PNG 본문들
$sizes = 16, 24, 32, 48, 64, 256
$pngs = $sizes | ForEach-Object { , (Render $_) }
$fs = [IO.File]::Create($out)
$w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }   # 256은 0으로 적는 것이 규칙
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Close()
"만듦: $out ($((Get-Item $out).Length) 바이트)"
if ($Preview) { [IO.File]::WriteAllBytes($Preview, $pngs[-1]) }
