# Pester 5 tests for the cleaner engine, catalog flags, and duplicate finder via reflection on the built exe.
BeforeAll {
  $exe = $env:APP_EXE
  if (-not $exe) {
    $exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'SmoothRig.exe'
  }
  if (-not (Test-Path -LiteralPath $exe)) {
    throw "Built exe not found at '$exe'. Set APP_EXE before running Engine.Tests.ps1."
  }

  $script:Asm = [Reflection.Assembly]::LoadFile([System.IO.Path]::GetFullPath($exe))
  $script:CleanEngineType = $script:Asm.GetType('SmoothRig.CleanEngine', $true)
  $script:CleanItemType = $script:Asm.GetType('SmoothRig.CleanItem', $true)
  $script:TargetType = $script:Asm.GetType('SmoothRig.Target', $true)
  $script:CleanCatalogType = $script:Asm.GetType('SmoothRig.CleanCatalog', $true)
  $script:DuplicateFinderType = $script:Asm.GetType('SmoothRig.DuplicateFinder', $true)
  $script:SafePathsType = $script:Asm.GetType('SmoothRig.SafePaths', $true)

  function New-TestDir {
    $p = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $p | Out-Null
    return $p
  }

  function New-TestCleanItem {
    param(
      [string]$Path,
      [string]$Pattern = '*',
      [bool]$Recursive = $true,
      [int]$MinAgeHours = 0
    )
    $target = [Activator]::CreateInstance($script:TargetType, [object[]]@($Path, $Pattern, $Recursive))
    $item = [Activator]::CreateInstance($script:CleanItemType, $true)
    $script:CleanItemType.GetField('Group').SetValue($item, 'Test')
    $script:CleanItemType.GetField('Name').SetValue($item, 'TestItem')
    $script:CleanItemType.GetField('MinAgeHours').SetValue($item, $MinAgeHours)
    $targets = $script:CleanItemType.GetField('Targets').GetValue($item)
    $targets.GetType().GetMethod('Add').Invoke($targets, [object[]]@($target)) | Out-Null
    return $item
  }

  function Invoke-EngineClean {
    param($Item)
    $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
    return $script:CleanEngineType.GetMethod('Clean', $flags).Invoke($null, [object[]]@($Item))
  }
}

Describe 'CleanEngine' {
  It 'deletes old files and keeps files newer than MinAgeHours' {
    $dir = New-TestDir
    $oldFile = Join-Path $dir 'old.log'
    $newFile = Join-Path $dir 'new.log'
    Set-Content -LiteralPath $oldFile -Value 'old' -Encoding ascii
    Set-Content -LiteralPath $newFile -Value 'new' -Encoding ascii
    [System.IO.File]::SetLastWriteTime($oldFile, (Get-Date).AddHours(-48))
    [System.IO.File]::SetCreationTime($oldFile, (Get-Date).AddHours(-48))
    [System.IO.File]::SetLastWriteTime($newFile, (Get-Date).AddHours(-1))

    $item = New-TestCleanItem -Path $dir -MinAgeHours 24
    $stats = Invoke-EngineClean -Item $item

    Test-Path -LiteralPath $oldFile | Should -BeFalse
    Test-Path -LiteralPath $newFile | Should -BeTrue
    $stats.GetType().GetField('Files').GetValue($stats) | Should -Be 1
  }

  It 'keeps a file that was unpacked just now although its write time is old' {
    $dir = New-TestDir
    $unpacked = Join-Path $dir 'setup.dll'
    Set-Content -LiteralPath $unpacked -Value 'from an archive' -Encoding ascii
    [System.IO.File]::SetLastWriteTime($unpacked, (Get-Date).AddYears(-1))

    $item = New-TestCleanItem -Path $dir -MinAgeHours 24
    Invoke-EngineClean -Item $item | Out-Null

    Test-Path -LiteralPath $unpacked | Should -BeTrue
  }

  It 'deletes a read-only file' {
    $dir = New-TestDir
    $roFile = Join-Path $dir 'readonly.txt'
    Set-Content -LiteralPath $roFile -Value 'locked-attr' -Encoding ascii
    [System.IO.File]::SetAttributes($roFile, [System.IO.FileAttributes]::ReadOnly)

    $item = New-TestCleanItem -Path $dir -MinAgeHours 0
    $stats = Invoke-EngineClean -Item $item

    Test-Path -LiteralPath $roFile | Should -BeFalse
    $stats.GetType().GetField('Files').GetValue($stats) | Should -Be 1
  }

  It 'does not follow a junction inside the folder and leaves its target file intact' {
    $work = New-TestDir
    $cleanDir = Join-Path $work 'clean'
    $outsideDir = Join-Path $work 'outside'
    New-Item -ItemType Directory -Path $cleanDir, $outsideDir | Out-Null
    $targetFile = Join-Path $outsideDir 'keep.txt'
    Set-Content -LiteralPath $targetFile -Value 'survive' -Encoding ascii
    $junction = Join-Path $cleanDir 'link'
    New-Item -ItemType Junction -Path $junction -Target $outsideDir | Out-Null

    $item = New-TestCleanItem -Path $cleanDir -MinAgeHours 0
    Invoke-EngineClean -Item $item | Out-Null

    Test-Path -LiteralPath $targetFile | Should -BeTrue
  }

  It 'refuses an unsafe target such as a drive root' {
    $root = [System.IO.Path]::GetPathRoot($TestDrive)
    $isSafe = $script:SafePathsType.GetMethod('IsSafeTarget', [type[]]@([string])).Invoke($null, [object[]]@($root))
    $isSafe | Should -BeFalse

    # Analyze only counts files. Never call Clean on a real drive root: if the guard ever broke, the test would wipe the drive.
    $item = New-TestCleanItem -Path $root -Recursive $false
    $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
    $stats = $script:CleanEngineType.GetMethod('Analyze', $flags).Invoke($null, [object[]]@($item))
    $stats.GetType().GetField('Files').GetValue($stats) | Should -Be 0
  }

  It 'removes empty subfolders' {
    $dir = New-TestDir
    $nested = Join-Path $dir 'a\b'
    New-Item -ItemType Directory -Path $nested | Out-Null

    $item = New-TestCleanItem -Path $dir -MinAgeHours 0
    Invoke-EngineClean -Item $item | Out-Null

    Test-Path -LiteralPath (Join-Path $dir 'a') | Should -BeFalse
  }
}

Describe 'CleanCatalog' {
  It 'marks the Recycle Bin item with SkipInAuto = true' {
    $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
    $items = $script:CleanCatalogType.GetMethod('Build', $flags).Invoke($null, $null)
    $nameField = $script:CleanItemType.GetField('Name')
    $skipField = $script:CleanItemType.GetField('SkipInAuto')

    $rb = $items | Where-Object { $nameField.GetValue($_) -eq 'Recycle Bin' } | Select-Object -First 1
    $rb | Should -Not -BeNullOrEmpty
    $skipField.GetValue($rb) | Should -BeTrue
  }
}

Describe 'DuplicateFinder' {
  It 'finds two equal files and not two different files of the same size' {
    $dir = New-TestDir
    $eqBytes = [byte[]](1..128)
    $diffBytes1 = [byte[]](10..137)
    $diffBytes2 = [byte[]](20..147)

    [System.IO.File]::WriteAllBytes((Join-Path $dir 'eq1.bin'), $eqBytes)
    [System.IO.File]::WriteAllBytes((Join-Path $dir 'eq2.bin'), $eqBytes)
    [System.IO.File]::WriteAllBytes((Join-Path $dir 'diff1.bin'), $diffBytes1)
    [System.IO.File]::WriteAllBytes((Join-Path $dir 'diff2.bin'), $diffBytes2)

    $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
    $findMethod = $script:DuplicateFinderType.GetMethod('Find', $flags)
    $noop = [Action[string]]{ param($s) }
    $ct = [System.Threading.CancellationToken]::None

    $groups = $findMethod.Invoke($null, [object[]]@([string]$dir, [long]1, $noop, $ct))
    $groups.Count | Should -Be 1

    $files = $groups[0].GetType().GetField('Files').GetValue($groups[0])
    $names = @($files | ForEach-Object { $_.Name })
    $names.Count | Should -Be 2
    $names | Should -Contain 'eq1.bin'
    $names | Should -Contain 'eq2.bin'
    $names | Should -Not -Contain 'diff1.bin'
    $names | Should -Not -Contain 'diff2.bin'
  }
}
