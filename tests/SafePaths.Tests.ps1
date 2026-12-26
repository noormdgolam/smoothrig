# Tests for src/SafePaths.cs, the guard the cleaner app uses before emptying a folder. The file is compiled here with
# Add-Type as C# 5 (the language level build.ps1's csc.exe supports), so this also catches newer syntax.
BeforeAll {
  . (Join-Path $PSScriptRoot 'TestHelpers.ps1')
  if (-not ('SmoothRig.SafePaths' -as [type])) {
    # Windows PowerShell 5.1 compiles with the C# 5 compiler anyway; PowerShell 7 has to be told.
    $options = @{ Path = Join-Path (Join-Path $RepoRoot 'src') 'SafePaths.cs' }
    if ($PSVersionTable.PSVersion.Major -ge 6) { $options.CompilerOptions = '/langversion:5' }
    Add-Type @options
  }
  $Protected = [string[]]@('C:\Windows', 'C:\Windows\System32', 'C:\Program Files', 'C:\ProgramData', 'C:\Users\alice',
    'C:\Users\alice\AppData\Roaming', 'C:\Users\alice\AppData\Local', 'E:\Docs')
}

Describe 'SafePaths.IsSafeTarget' {
  It 'refuses <Path>' -ForEach @(
    @{ Path = $null }, @{ Path = '' }, @{ Path = 'C:\' }, @{ Path = 'C:' }, @{ Path = 'D:\' }, @{ Path = '\\nas\share\' },
    @{ Path = 'C:\Windows' }, @{ Path = 'c:\windows\system32\' }, @{ Path = 'C:\Program Files' }, @{ Path = 'C:\Users' },
    @{ Path = 'C:\Users\alice' }, @{ Path = 'C:\Users\alice\AppData\Local\' }, @{ Path = 'C:\Users\other\Documents' },
    @{ Path = 'C:\Users\other\Desktop' }, @{ Path = 'E:\Docs' }, @{ Path = 'Temp' }, @{ Path = '\Temp' },
    @{ Path = 'C:\Users\alice\AppData\Local\Temp\..\..' }, @{ Path = 'C:\Temp\*' }
  ) {
    [SmoothRig.SafePaths]::IsSafeTarget($Path, $Protected) | Should -BeFalse
  }

  It 'allows the folders the cleaner really empties: <Path>' -ForEach @(
    @{ Path = 'C:\Users\alice\AppData\Local\Temp\' }, @{ Path = 'C:\Windows\Temp' }, @{ Path = 'C:\Windows\MEMORY.DMP' },
    @{ Path = 'C:\Windows\SoftwareDistribution\Download' }, @{ Path = 'C:\Windows\Prefetch' },
    @{ Path = 'C:\Users\alice\AppData\Local\Microsoft\Windows\INetCache' },
    @{ Path = 'C:\Users\alice\AppData\Local\Google\Chrome\User Data\Default\Cache' },
    @{ Path = 'C:\Users\alice\AppData\Roaming\Microsoft\Windows\Recent' },
    @{ Path = 'C:\ProgramData\Microsoft\Windows\WER\ReportArchive' }
  ) {
    [SmoothRig.SafePaths]::IsSafeTarget($Path, $Protected) | Should -BeTrue
  }

  It 'refuses a drive root with the built-in protected list too' {
    [SmoothRig.SafePaths]::IsSafeTarget('C:\') | Should -BeFalse
    [SmoothRig.SafePaths]::IsSafeTarget('C:\Users\alice\AppData\Local\Temp') | Should -BeTrue
  }
}
