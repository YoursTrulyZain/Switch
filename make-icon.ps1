# Rasterize the two straight-sided paths from the Switch header at Windows icon sizes.
using namespace System.Drawing
using namespace System.Drawing.Drawing2D
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$svg = [regex]::Match((Get-Content "$PSScriptRoot/src/ui/index.html" -Raw),'<path d="([^"]+)" fill="(#ad97ff)"')
$mark=[SolidBrush]::new([ColorTranslator]::FromHtml($svg.Groups[2].Value))
$paths=foreach($polygon in $svg.Groups[1].Value.Split('Z',[StringSplitOptions]::RemoveEmptyEntries)){
    $x=0
    $points=foreach($cmd in [regex]::Matches($polygon,'([MLH])(\d+)(?: (\d+))?')){
        $x=[int]$cmd.Groups[2].Value
        if($cmd.Groups[1].Value -ne 'H'){$y=[int]$cmd.Groups[3].Value}
        [PointF]::new($x,$y)
    }
    ,([PointF[]]$points)
}
$base=[GraphicsPath]::new()
$base.AddArc(0,0,14,14,180,90)
$base.AddArc(18,0,14,14,270,90)
$base.AddArc(18,18,14,14,0,90)
$base.AddArc(0,18,14,14,90,90)
$base.CloseFigure()
$bg=[SolidBrush]::new([ColorTranslator]::FromHtml('#201b33'))
$sizes=16,20,24,32,40,48,64,96,128,256
$offset=6+16*$sizes.Count
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot/src/Switch.ico"))
try{
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $images=foreach($s in $sizes){
        $bitmap=[Bitmap]::new($s,$s)
        $g=[Graphics]::FromImage($bitmap)
        $g.SmoothingMode=[SmoothingMode]::AntiAlias
        $g.PixelOffsetMode=[PixelOffsetMode]::Half
        $g.ScaleTransform($s/32,$s/32)
        $g.FillPath($bg,$base)
        foreach($shape in $paths){$g.FillPolygon($mark,$shape)}
        $mem=[IO.MemoryStream]::new()
        $bitmap.Save($mem,[Imaging.ImageFormat]::Png)
        $writer.Write([byte]($s%256));$writer.Write([byte]($s%256))
        $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([uint32]$mem.Length);$writer.Write([uint32]$offset)
        $offset+=$mem.Length
        ,$mem.ToArray()
        $mem.Dispose();$g.Dispose();$bitmap.Dispose()
    }
    foreach($bytes in $images){$writer.Write([byte[]]$bytes)}
}finally{$writer.Dispose();$mark.Dispose();$base.Dispose();$bg.Dispose()}
