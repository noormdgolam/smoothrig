# Real run of SmoothRig.exe on a disposable GitHub Actions machine: a real automatic clean and the weekly schedule.
# It changes the machine it runs on, so it refuses to start anywhere else. The normal tests are tests\*.Tests.ps1.
param([Parameter(Mandatory = $true)][string]$Exe)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'smoke.ps1 changes the machine it runs on. It only runs on GitHub Actions.' }
$Exe = (Resolve-Path $Exe).Path
$script:bad = 0
function Check([string]$what, [bool]$ok) {
  if ($ok) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what"; $script:bad++ }
}

Write-Host '1. Automatic clean'
$temp = (Get-Item $env:TEMP).FullName
$work = Join-Path $temp 'smoothrig-smoke'
$outside = Join-Path $env:PUBLIC 'smoothrig-outside'
New-Item -ItemType Directory -Force -Path $work, $outside | Out-Null
$old = Join-Path $work 'old.tmp'; $new = Join-Path $work 'new.tmp'; $keep = Join-Path $outside 'keep.txt'
foreach ($f in $old, $new, $keep) { Set-Content -LiteralPath $f -Value 'smoke' }
foreach ($f in $old, $keep) { [IO.File]::SetLastWriteTime($f, (Get-Date).AddDays(-3)); [IO.File]::SetCreationTime($f, (Get-Date).AddDays(-3)) }
New-Item -ItemType Junction -Path (Join-Path $work 'link') -Target $outside | Out-Null
$binned = Join-Path $env:PUBLIC 'smoothrig-binned.txt'
Set-Content -LiteralPath $binned -Value 'must stay in the Recycle Bin'
Add-Type -AssemblyName Microsoft.VisualBasic
[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($binned, 'OnlyErrorDialogs', 'SendToRecycleBin')
$bin = (New-Object -ComObject Shell.Application).Namespace(10)
$before = @($bin.Items()).Count

$p = Start-Process -FilePath $Exe -ArgumentList '/auto' -PassThru
if (-not $p.WaitForExit(240000)) { $p.Kill(); throw 'The automatic clean did not finish in 4 minutes.' }
Check "exit code 0 (was $($p.ExitCode))" ($p.ExitCode -eq 0)
Check 'a 3 day old temp file is gone' (-not (Test-Path -LiteralPath $old))
Check 'a new temp file is kept' (Test-Path -LiteralPath $new)
Check 'a file behind a junction is kept' (Test-Path -LiteralPath $keep)
Check "the Recycle Bin is left alone ($before before)" ($before -gt 0 -and @($bin.Items()).Count -eq $before)
$log = Join-Path $env:APPDATA 'SmoothRig\last-auto-clean.log'
Check 'the log is written and says Finished' ((Test-Path $log) -and ((Get-Content $log -Raw) -match 'Finished\.'))
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | Select-Object -First 40 | ForEach-Object { Write-Host "        $_" } }

Write-Host '2. Weekly schedule'
$util = [Reflection.Assembly]::LoadFile($Exe).GetType('SmoothRig.Util', $true)
$set = $util.GetMethod('SetWeeklyTask', [Reflection.BindingFlags]'Public,NonPublic,Static')
$copy = Join-Path $env:ProgramFiles 'SmoothRig\SmoothRig.exe'
$err = $set.Invoke($null, [object[]]@($true))
Check "switching on works $err" ([string]::IsNullOrEmpty($err))
Check 'the copy is in Program Files' (Test-Path -LiteralPath $copy)
$task = Get-ScheduledTask -TaskName 'SmoothRig Weekly' -ErrorAction SilentlyContinue
Check 'the task runs that copy' ($task -and $task.Actions[0].Execute.Trim('"') -eq $copy)
$err = $set.Invoke($null, [object[]]@($false))
Check "switching off works $err" ([string]::IsNullOrEmpty($err))
Check 'the task is gone' (-not (Get-ScheduledTask -TaskName 'SmoothRig Weekly' -ErrorAction SilentlyContinue))
Check 'the copy and its folder are gone' (-not (Test-Path -LiteralPath (Split-Path $copy)))

Write-Host '3. Toolbox download from GitHub'
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
$gh = [Reflection.Assembly]::LoadFile($Exe).GetType('SmoothRig.GitHubDownload', $true)
$none = [Threading.CancellationToken]::None
$asset = $gh.GetMethod('GetLatestAsset', $flags).Invoke($null, [object[]]@('noormdgolam/OmniDL', 'OmniDL-Pro.exe', $none))
$target = Join-Path $env:PUBLIC 'smoothrig-download\OmniDL-Pro.exe'
$gh.GetMethod('DownloadAsset', $flags).Invoke($null, [object[]]@($asset, [string]$target, $null, $none))
$hash = $asset.GetType().GetField('Sha256').GetValue($asset)
Check "the file is there and its SHA-256 is right ($($hash.Substring(0, 12))...)" ((Test-Path $target) -and (Get-FileHash $target).Hash -eq $hash)
$asset.GetType().GetField('Sha256').SetValue($asset, [string]('0' * 64))
$refused = $false
try { $gh.GetMethod('DownloadAsset', $flags).Invoke($null, [object[]]@($asset, [string]$target, $null, $none)) } catch { $refused = $_.Exception.ToString() -match 'SHA-256' }
Check 'a file with a wrong checksum is refused' $refused
Check 'the good file is still there, no half file is left' ((Get-FileHash $target).Hash -eq $hash -and -not (Test-Path "$target.part"))

if ($script:bad) { Write-Host "$script:bad check(s) failed"; exit 1 }
Write-Host 'All smoke checks passed'
