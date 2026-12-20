$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
Add-Type -AssemblyName System.Drawing
# Multi-size icon, drawn at each native resolution.
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'Zenara.ico'))
$writer=[IO.BinaryWriter]::new($stream)
$sizes=@(16,20,24,28,32,40,48,56,64,96,128,256)
$images=@()
foreach($s in $sizes) {
    $bitmap=[Drawing.Bitmap]::new($s,$s)
    $g=[Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(($s/64.0),($s/64.0))
    function Write-IconFacet($color,$coords) {
        $points = for ($j=0; $j -lt $coords.Length; $j+=2) {
            [Drawing.PointF]::new($coords[$j],$coords[$j+1])
        }
        $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
        $g.FillPolygon($brush,[Drawing.PointF[]]$points)
        $brush.Dispose()
    }
    $tile=[Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(1,1,26,26,180,90)
    $tile.AddArc(37,1,26,26,270,90)
    $tile.AddArc(37,37,26,26,0,90)
    $tile.AddArc(1,37,26,26,90,90)
    $tile.CloseFigure()
    $night=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(3,0),[Drawing.Point]::new(60,64),[Drawing.ColorTranslator]::FromHtml('#213D62'),[Drawing.ColorTranslator]::FromHtml('#091628'))
    $rim=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#467399'),1.5)
    $g.FillPath($night,$tile)
    $g.DrawPath($rim,$tile)
    $tile.Dispose()
    $rim.Dispose()
    $night.Dispose()
    # A continuous folded Z and a pair of short, opposing meter ticks.
    Write-IconFacet '#58CBFF' @(15,12,54,12,51,21,27,43,53,43,50,52,10,52,13,43,37,21,12,21)
    Write-IconFacet '#9AF5F8' @(15,12,54,12,37,21,12,21)
    Write-IconFacet '#419BFF' @(10,52,27,43,53,43,50,52)
    if($s -ge 20){
        Write-IconFacet '#5EF0B3' @(13,26,25,26,19,31,11,31)
        Write-IconFacet '#5EF0B3' @(45,33,53,33,51,38,39,38)
    }
    $buffer=[IO.MemoryStream]::new()
    $bitmap.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
    $images+=,($buffer.ToArray())
    $buffer.Dispose()
    $g.Dispose()
    $bitmap.Dispose()
}
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
for($i=0; $i -lt $sizes.Count; $i++) {
    $writer.Write([byte]($sizes[$i]%256))
    $writer.Write([byte]($sizes[$i]%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([int]$images[$i].Length)
    $writer.Write([int]$offset)
    $offset+=$images[$i].Length
}
foreach($b in $images) { $writer.Write([byte[]]$b) }
$writer.Dispose()
$refs = @("WPF\PresentationCore","WPF\PresentationFramework","WPF\WindowsBase","System.Xaml","System.Web.Extensions","System.Windows.Forms","System.Drawing","Microsoft.CSharp","System.Core","System") | ForEach-Object { "/reference:$fw\$_.dll" }
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:Zenara.ico /win32manifest:app.manifest /resource:Theme.xaml,Theme.xaml /out:ZenaraUsageMonitor.exe @refs *.cs
if($LASTEXITCODE) { throw "Manager build failed." }
} finally { Pop-Location }
