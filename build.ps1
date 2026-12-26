# Builds SmoothRig.exe with the C# compiler that ships with Windows (.NET Framework 4.x). No SDK needed.
param(
  [string]$Out = (Join-Path $PSScriptRoot 'SmoothRig.exe'),
  [string]$Manifest = (Join-Path $PSScriptRoot 'app.manifest')
)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$icon = Join-Path $PSScriptRoot 'app.ico'

if (-not (Test-Path $icon)) {
  # Blue rounded square with a white sparkle, stored as PNG frames inside an .ico
  Add-Type -AssemblyName System.Drawing
  function Star($g, $brush, [float]$cx, [float]$cy, [float]$outer, [float]$inner) {
    $pts = for ($i = 0; $i -lt 8; $i++) {
      $a = [Math]::PI / 4 * $i - [Math]::PI / 2
      $r = if ($i % 2 -eq 0) { $outer } else { $inner }
      New-Object System.Drawing.PointF ([float]($cx + $r * [Math]::Cos($a))), ([float]($cy + $r * [Math]::Sin($a)))
    }
    $g.FillPolygon($brush, [System.Drawing.PointF[]]$pts)
  }
  $frames = foreach ($s in 256, 48, 32, 16) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $d = [float]($s * 0.44); $m = [float]($s * 0.04); $w = [float]($s - 2 * $m)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $d, $d, 180, 90); $path.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90); $path.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF $m, $m, $w, $w
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(74, 134, 255)), ([System.Drawing.Color]::FromArgb(30, 78, 216)), 45
    $g.FillPath($grad, $path)
    $white = [System.Drawing.Brushes]::White
    Star $g $white ($s * 0.45) ($s * 0.55) ($s * 0.30) ($s * 0.075)
    if ($s -ge 32) { Star $g $white ($s * 0.72) ($s * 0.28) ($s * 0.13) ($s * 0.035) }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [pscustomobject]@{ Size = $s; Bytes = $ms.ToArray() }
  }
  $fs = [System.IO.File]::Create($icon)
  $bw = New-Object System.IO.BinaryWriter $fs
  $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$frames.Count)
  $offset = 6 + 16 * $frames.Count
  foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$f.Bytes.Length); $bw.Write([uint32]$offset)
    $offset += $f.Bytes.Length
  }
  foreach ($f in $frames) { $bw.Write($f.Bytes) }
  $bw.Close()
}

$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Management.dll', 'System.Windows.Forms.dll', 'System.ServiceProcess.dll', 'System.Web.Extensions.dll', 'Microsoft.CSharp.dll', 'Microsoft.VisualBasic.dll' | ForEach-Object { "/r:$_" }
$sources = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$Out" "/win32icon:$icon" "/win32manifest:$Manifest" $refs $sources
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $Out"
