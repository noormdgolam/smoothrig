# Pester 5 tests for PC Health, Disk Space, Repair, and Toolbox via reflection on the built exe.
BeforeAll {
  $exe = $env:APP_EXE
  if (-not $exe) {
    $exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'SmoothRig.exe'
  }
  if (-not (Test-Path -LiteralPath $exe)) {
    throw "Built exe not found at '$exe'. Set APP_EXE before running Management.Tests.ps1."
  }

  $script:Asm = [Reflection.Assembly]::LoadFile([System.IO.Path]::GetFullPath($exe))
  $script:DiskSpaceType = $script:Asm.GetType('SmoothRig.DiskSpaceAnalyzer', $true)
  $script:ToolboxType = $script:Asm.GetType('SmoothRig.ToolboxCatalog', $true)
  $script:RepairType = $script:Asm.GetType('SmoothRig.RepairCatalog', $true)
  $script:PcHealthType = $script:Asm.GetType('SmoothRig.PcHealthReader', $true)
  $script:StaticFlags = [Reflection.BindingFlags]'Public,NonPublic,Static'

  function New-TestDir {
    $p = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $p | Out-Null
    return $p
  }
}

Describe 'DiskSpaceAnalyzer' {
  It 'computes exact total, orders files and folders descending, and does not enter a junction' {
    $work = New-TestDir
    $scanRoot = Join-Path $work 'scan'
    $outside = Join-Path $work 'outside'
    $bigDir = Join-Path $scanRoot 'big'
    $smallDir = Join-Path $scanRoot 'small'
    New-Item -ItemType Directory -Path $scanRoot, $outside, $bigDir, $smallDir | Out-Null

    [System.IO.File]::WriteAllBytes((Join-Path $outside 'outside.bin'), (New-Object byte[] 5000))
    $junction = Join-Path $scanRoot 'link'
    New-Item -ItemType Junction -Path $junction -Target $outside | Out-Null

    [System.IO.File]::WriteAllBytes((Join-Path $scanRoot 'root.bin'), (New-Object byte[] 100))
    [System.IO.File]::WriteAllBytes((Join-Path $smallDir 's.bin'), (New-Object byte[] 200))
    [System.IO.File]::WriteAllBytes((Join-Path $bigDir 'b1.bin'), (New-Object byte[] 1000))
    [System.IO.File]::WriteAllBytes((Join-Path $bigDir 'b2.bin'), (New-Object byte[] 400))

    $scanMethod = $script:DiskSpaceType.GetMethod('Scan', $script:StaticFlags)
    $noop = [Action[string]]{ param($s) }
    $ct = [System.Threading.CancellationToken]::None

    $res = $scanMethod.Invoke($null, [object[]]@([string]$scanRoot, $noop, $ct))
    $resType = $res.GetType()

    $resType.GetField('TotalBytes').GetValue($res) | Should -Be 1700
    $resType.GetField('TotalFiles').GetValue($res) | Should -Be 4

    $files = $resType.GetField('LargestFiles').GetValue($res)
    $files.Count | Should -Be 4
    $fileSizes = @($files | ForEach-Object { $_.GetType().GetField('SizeBytes').GetValue($_) })
    $fileSizes | Should -Be @(1000, 400, 200, 100)
    $fileNames = @($files | ForEach-Object { $_.GetType().GetField('Name').GetValue($_) })
    $fileNames | Should -Not -Contain 'outside.bin'

    $folders = $resType.GetField('LargestFolders').GetValue($res)
    $folders.Count | Should -Be 2
    $folders[0].GetType().GetField('Name').GetValue($folders[0]) | Should -Be 'big'
    $folders[0].GetType().GetField('SizeBytes').GetValue($folders[0]) | Should -Be 1400
    $folders[1].GetType().GetField('Name').GetValue($folders[1]) | Should -Be 'small'
    $folders[1].GetType().GetField('SizeBytes').GetValue($folders[1]) | Should -Be 200
  }
}

Describe 'ToolboxCatalog' {
  It 'has 10 entries with unique winget ids and GitHub HTTPS URLs' {
    $entries = $script:ToolboxType.GetMethod('Build', $script:StaticFlags).Invoke($null, $null)
    $entries.Count | Should -Be 10

    $entryType = $entries[0].GetType()
    $idField = $entryType.GetField('Id')
    $urlField = $entryType.GetField('Url')

    $ids = @($entries | ForEach-Object { $idField.GetValue($_) })
    (@($ids | Select-Object -Unique)).Count | Should -Be 10

    foreach ($e in $entries) {
      $url = [string]$urlField.GetValue($e)
      $url.StartsWith('https://github.com/') | Should -BeTrue
    }
  }

  It 'does not match WinDirStat.WinDirStat.Beta for WinDirStat.WinDirStat' {
    $matchMethod = $script:ToolboxType.GetMethod('ContainsPackageId', $script:StaticFlags)

    $betaOutput = "Name           Id                            Version  Source`r`nWinDirStat     WinDirStat.WinDirStat.Beta    2.0      winget"
    $exactOutput = "Name           Id                            Version  Source`r`nWinDirStat     WinDirStat.WinDirStat         1.1.2    winget"

    $matchMethod.Invoke($null, [object[]]@($betaOutput, 'WinDirStat.WinDirStat')) | Should -BeFalse
    $matchMethod.Invoke($null, [object[]]@('Other.WinDirStat.WinDirStat', 'WinDirStat.WinDirStat')) | Should -BeFalse
    $matchMethod.Invoke($null, [object[]]@($exactOutput, 'WinDirStat.WinDirStat')) | Should -BeTrue
    $matchMethod.Invoke($null, [object[]]@('WinDirStat.WinDirStat', 'WinDirStat.WinDirStat')) | Should -BeTrue
  }
}

Describe 'RepairCatalog' {
  It 'never uses /f, /r, or /x for chkdsk and uses System32 paths' {
    $tasks = $script:RepairType.GetMethod('Build', $script:StaticFlags).Invoke($null, $null)
    $tasks.Count | Should -Be 6

    $chkdskCount = 0
    foreach ($t in $tasks) {
      $steps = $t.GetType().GetField('Steps').GetValue($t)
      foreach ($s in $steps) {
        $exePath = [string]$s.GetType().GetField('Exe').GetValue($s)
        $argsText = [string]$s.GetType().GetField('Args').GetValue($s)

        ($exePath -match '\\System32\\[^\\]+\.exe$') | Should -BeTrue
        if ($exePath -match 'chkdsk\.exe$') {
          $chkdskCount++
          ($argsText -match '(?i)/scan\b') | Should -BeTrue
          ($argsText -match '(?i)/(f|r|x)\b') | Should -BeFalse
        }
      }
    }
    $chkdskCount | Should -Be 1
  }
}

Describe 'PcHealthReader' {
  It 'returns a report without throwing' {
    $report = $script:PcHealthType.GetMethod('Read', $script:StaticFlags).Invoke($null, $null)
    ($null -ne $report) | Should -BeTrue

    $t = $report.GetType()
    [string]$t.GetField('WindowsEdition').GetValue($report) | Should -Not -BeNullOrEmpty
    [string]$t.GetField('Processor').GetValue($report) | Should -Not -BeNullOrEmpty
    [string]$t.GetField('MemorySummary').GetValue($report) | Should -Not -BeNullOrEmpty
    [string]$t.GetField('Uptime').GetValue($report) | Should -Not -BeNullOrEmpty
    ($null -ne $t.GetField('Disks').GetValue($report)) | Should -BeTrue
    ($null -ne $t.GetField('Volumes').GetValue($report)) | Should -BeTrue
    ($null -ne $t.GetField('Batteries').GetValue($report)) | Should -BeTrue
  }
}
