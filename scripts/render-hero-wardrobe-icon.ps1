param([string]$SvgPath = '', [string]$PngPath = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName PresentationCore
$taskRoot = Split-Path $PSScriptRoot -Parent
$source = if ($SvgPath) { $SvgPath } else { Join-Path $taskRoot 'docs/artwork/hero-wardrobe-icon.svg' }
$target = if ($PngPath) { $PngPath } else { Join-Path $taskRoot 'addon/Resources/RoleIcons/HeroWardrobe.png' }
[xml]$svg = [IO.File]::ReadAllText($source)
$bitmap = New-Object Drawing.Bitmap 1024,1024,([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$graphics.Clear([Drawing.Color]::Transparent)
$graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
# Honor source SVG coordinates so native-proportion studies can use their own units.
$taskViewBox = $svg.DocumentElement.GetAttribute('viewBox') -split '[,\s]+' | Where-Object { $_ -ne '' }
if ($taskViewBox.Count -ne 4) { throw 'Expected a four-number SVG viewBox.' }
$taskBox = @($taskViewBox | ForEach-Object { [single]::Parse($_,[Globalization.CultureInfo]::InvariantCulture) })
if ($taskBox[2] -le 0 -or $taskBox[3] -le 0) { throw 'SVG viewBox must have positive dimensions.' }
$graphics.ScaleTransform((1024/$taskBox[2]),(1024/$taskBox[3]))
$graphics.TranslateTransform(-$taskBox[0],-$taskBox[1])
try {
    foreach ($element in $svg.DocumentElement.ChildNodes) {
        if ($element.NodeType -ne [Xml.XmlNodeType]::Element) { continue }
        if ($element.LocalName -eq 'image') {
            $taskImagePath = [IO.Path]::GetFullPath((Join-Path (Split-Path $source -Parent) $element.GetAttribute('href')))
            if ([IO.Path]::GetDirectoryName($taskImagePath) -ne [IO.Path]::GetFullPath((Split-Path $source -Parent))) { throw 'SVG images must be local artwork siblings.' }
            $taskX = [single]::Parse($element.x,[Globalization.CultureInfo]::InvariantCulture)
            $taskY = [single]::Parse($element.y,[Globalization.CultureInfo]::InvariantCulture)
            $taskW = [single]::Parse($element.width,[Globalization.CultureInfo]::InvariantCulture)
            $taskH = [single]::Parse($element.height,[Globalization.CultureInfo]::InvariantCulture)
            [Drawing.PointF[]]$taskDest = @((New-Object Drawing.PointF $taskX,$taskY),(New-Object Drawing.PointF ($taskX+$taskW),$taskY),(New-Object Drawing.PointF $taskX,($taskY+$taskH)))
            if ($element.HasAttribute('transform')) {
                if ($element.transform -notmatch '^matrix\(([^)]+)\)$') { throw 'Unsupported SVG image transform.' }
                $taskValues = @($Matches[1] -split '[,\s]+' | Where-Object { $_ -ne '' } | ForEach-Object { [single]::Parse($_,[Globalization.CultureInfo]::InvariantCulture) })
                if ($taskValues.Count -ne 6) { throw 'Expected six SVG image matrix values.' }
                $taskMatrix = New-Object Drawing.Drawing2D.Matrix $taskValues[0],$taskValues[1],$taskValues[2],$taskValues[3],$taskValues[4],$taskValues[5]
                try { $taskMatrix.TransformPoints($taskDest) } finally { $taskMatrix.Dispose() }
            }
            $taskHandImage = [Drawing.Image]::FromFile($taskImagePath)
            try {
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($taskHandImage,$taskDest)
            } finally { $taskHandImage.Dispose() }
            continue
        }
        $path = New-Object Drawing.Drawing2D.GraphicsPath
        try {
            if ($element.LocalName -eq 'ellipse') {
                $cx = [single]$element.cx; $cy = [single]$element.cy; $rx = [single]$element.rx; $ry = [single]$element.ry
                $path.AddEllipse(($cx-$rx),($cy-$ry),(2*$rx),(2*$ry))
            } elseif ($element.LocalName -eq 'path') {
                $geometry = [Windows.Media.PathGeometry]::CreateFromGeometry([Windows.Media.Geometry]::Parse($element.d))
                foreach ($figure in $geometry.Figures) {
                    $point = $figure.StartPoint; $path.StartFigure()
                    foreach ($segment in $figure.Segments) {
                        if ($segment -is [Windows.Media.LineSegment]) {
                            $path.AddLine([single]$point.X,[single]$point.Y,[single]$segment.Point.X,[single]$segment.Point.Y)
                            $point = $segment.Point
                        } elseif ($segment -is [Windows.Media.BezierSegment]) {
                            $path.AddBezier([single]$point.X,[single]$point.Y,[single]$segment.Point1.X,[single]$segment.Point1.Y,[single]$segment.Point2.X,[single]$segment.Point2.Y,[single]$segment.Point3.X,[single]$segment.Point3.Y)
                            $point = $segment.Point3
                        } elseif ($segment -is [Windows.Media.PolyLineSegment]) {
                            foreach ($end in $segment.Points) { $path.AddLine([single]$point.X,[single]$point.Y,[single]$end.X,[single]$end.Y); $point = $end }
                        } elseif ($segment -is [Windows.Media.PolyBezierSegment]) {
                            for ($i=0; $i -lt $segment.Points.Count; $i+=3) {
                                $a=$segment.Points[$i]; $b=$segment.Points[$i+1]; $c=$segment.Points[$i+2]
                                $path.AddBezier([single]$point.X,[single]$point.Y,[single]$a.X,[single]$a.Y,[single]$b.X,[single]$b.Y,[single]$c.X,[single]$c.Y); $point=$c
                            }
                        } else { throw "Unsupported vector segment: $($segment.GetType().Name)" }
                    }
                    if ($figure.IsClosed) { $path.CloseFigure() }
                }
            } else { throw "Unsupported vector element: $($element.LocalName)" }
            if ($element.HasAttribute('transform')) {
                if ($element.transform -notmatch '^translate\(([-0-9.]+)[ ,]+([-0-9.]+)\)$') { throw 'Unsupported SVG transform.' }
                $dx = [single]::Parse($Matches[1],[Globalization.CultureInfo]::InvariantCulture)
                $dy = [single]::Parse($Matches[2],[Globalization.CultureInfo]::InvariantCulture)
                $matrix = New-Object Drawing.Drawing2D.Matrix 1,0,0,1,$dx,$dy
                try { $path.Transform($matrix) } finally { $matrix.Dispose() }
            }
            if ($element.fill -and $element.fill -ne 'none') {
                $brush = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($element.fill))
                try { $graphics.FillPath($brush,$path) } finally { $brush.Dispose() }
            }
            if ($element.stroke -and $element.stroke -ne 'none') {
                $pen = New-Object Drawing.Pen ([Drawing.ColorTranslator]::FromHtml($element.stroke)),([single]$element.'stroke-width')
                $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
                $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round; $pen.EndCap=$pen.StartCap
                try { $graphics.DrawPath($pen,$path) } finally { $pen.Dispose() }
            }
        } finally { $path.Dispose() }
    }
    # The wide team plates specify an export size. Square icons default to 256 px.
    $width = if ($svg.DocumentElement.HasAttribute('data-width')) { [int]$svg.DocumentElement.GetAttribute('data-width') } else { 256 }
    $height = if ($svg.DocumentElement.HasAttribute('data-height')) { [int]$svg.DocumentElement.GetAttribute('data-height') } else { 256 }
    $small = New-Object Drawing.Bitmap $width,$height,([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $resize = [Drawing.Graphics]::FromImage($small)
    try {
        $resize.Clear([Drawing.Color]::Transparent)
        $resize.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $resize.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $resize.DrawImage($bitmap,0,0,$width,$height)
        $small.Save($target,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $resize.Dispose(); $small.Dispose() }
} finally { $graphics.Dispose(); $bitmap.Dispose() }
Get-Item -LiteralPath $target | Select-Object FullName,Length
