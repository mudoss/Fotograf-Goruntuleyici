param([string]$Out)
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 256, 256
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$g.Clear([System.Drawing.Color]::Transparent)
$frame = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 40, 44))
$sky   = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(24, 60, 92))
$sun   = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 205, 90))
$hill1 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(76, 194, 255))
$hill2 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 120, 170))
$edge  = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(120, 120, 126)), 6
$g.FillRectangle($frame, 24, 44, 208, 168)
$g.DrawRectangle($edge, 24, 44, 208, 168)
$g.FillRectangle($sky, 38, 58, 180, 140)
$g.FillEllipse($sun, 150, 72, 36, 36)
$g.SetClip((New-Object System.Drawing.Rectangle 38, 58, 180, 140))
$g.FillPolygon($hill2, [System.Drawing.Point[]]@((New-Object System.Drawing.Point 80,198), (New-Object System.Drawing.Point 150,110), (New-Object System.Drawing.Point 230,198)))
$g.FillPolygon($hill1, [System.Drawing.Point[]]@((New-Object System.Drawing.Point 30,198), (New-Object System.Drawing.Point 100,128), (New-Object System.Drawing.Point 170,198)))
$g.Dispose()
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
$bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
$bw.Write([uint16]1); $bw.Write([uint16]32)
$bw.Write([uint32]$png.Length); $bw.Write([uint32]22)
$bw.Write($png)
$bw.Close(); $bmp.Dispose()
Write-Host "Icon created: $Out"
