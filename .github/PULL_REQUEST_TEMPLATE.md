## Summary

Describe what this pull request changes and why.

## Checklist

- [ ] Code uses C# 5 syntax only (compiles with .NET Framework 4 `csc.exe` via `build.ps1`).
- [ ] Any new or changed deletion path goes through `SafePaths.IsSafeTarget` (`src/SafePaths.cs`).
- [ ] Any change that deletes files or folders includes a Pester 5 test using `$TestDrive` (never touching the real machine).
- [ ] Tested on Windows 10 or Windows 11 with `Invoke-Pester -Path tests -Output Detailed` (state below what was run).

## Test results

Describe what you ran and observed on Windows.
