# Opens every page of SmoothRig.exe and saves a picture of the window. Read only: it presses no button.
param([Parameter(Mandatory = $true)][string]$Exe, [string]$Out = 'screenshots', [int]$Pages = 13, [int]$Seconds = 9)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Shot {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
}
'@
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$failed = 0
# four windows at a time, so 13 pages take well under a minute
for ($first = 0; $first -lt $Pages; $first += 4) {
  $batch = foreach ($n in $first..([Math]::Min($first + 3, $Pages - 1))) {
    [pscustomobject]@{ Page = $n; Process = Start-Process -FilePath $Exe -ArgumentList "/page $n" -PassThru }
  }
  Start-Sleep -Seconds $Seconds
  foreach ($b in $batch) {
    $b.Process.Refresh()
    $h = $b.Process.MainWindowHandle
    if ($b.Process.HasExited -or $h -eq [IntPtr]::Zero) { Write-Host "page $($b.Page): NO WINDOW"; $failed++; continue }
    $r = New-Object Shot+RECT
    [void][Shot]::GetWindowRect($h, [ref]$r)
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc(); [void][Shot]::PrintWindow($h, $dc, 2); $g.ReleaseHdc($dc); $g.Dispose()
    # the invisible resize border around a window comes out black
    $edge = 8
    $cut = $bmp.Clone((New-Object System.Drawing.Rectangle $edge, 0, ($bmp.Width - 2 * $edge), ($bmp.Height - $edge)), $bmp.PixelFormat)
    $bmp.Dispose(); $bmp = $cut
    $bmp.Save((Join-Path (Resolve-Path $Out) ('page-{0:00}.png' -f $b.Page)), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "page $($b.Page): $($b.Process.MainWindowTitle), answers: $($b.Process.Responding)"
    if (-not $b.Process.Responding) { $failed++ }
  }
  $batch | ForEach-Object { if (-not $_.Process.HasExited) { $_.Process.Kill() } }
}
if ($failed) { exit 1 }
