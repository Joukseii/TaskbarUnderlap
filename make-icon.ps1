# Draws app.ico, the program's icon: the same blue window with a white bar as its tray icon.
# The icon file holds one 256x256 PNG image, which Windows scales down for shortcuts and lists.
Add-Type -AssemblyName System.Drawing
$size = 256
$image = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($image)
$g.SmoothingMode = 'AntiAlias'
$s = $size / 32
$window = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(76, 160, 255))
$bar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
$g.FillRectangle($window, 2 * $s, 3 * $s, 28 * $s, 26 * $s)
$g.FillRectangle($bar, 6 * $s, 21 * $s, 20 * $s, 5 * $s)
$g.Dispose()

$png = New-Object System.IO.MemoryStream
$image.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
$image.Dispose()
$bytes = $png.ToArray()

$out = New-Object System.IO.BinaryWriter ([System.IO.File]::Create((Join-Path $PSScriptRoot 'app.ico')))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]1)    # icon file with one image
$out.Write([byte]0); $out.Write([byte]0)                                 # 0 means 256 wide and high
$out.Write([byte]0); $out.Write([byte]0)                                 # no palette
$out.Write([uint16]1); $out.Write([uint16]32)                            # planes, bits per pixel
$out.Write([uint32]$bytes.Length); $out.Write([uint32]22)                # image size, where it starts
$out.Write($bytes)
$out.Close()
