# Contributing to SmoothRig

Thank you for helping improve SmoothRig. Keep changes focused, small, and easy to verify on Windows.

## C# 5 only

`build.ps1` compiles with the C# compiler that ships with Windows inside .NET Framework 4 (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) so anyone can build the program without installing an SDK or Visual Studio. That compiler only understands C# 5.

Do not use C# 6 or newer syntax:

- No interpolated strings (`$"..."`); use `string.Format` or `+`.
- No null-conditional operators (`?.` or `?[]`).
- No `nameof(...)`.
- No expression-bodied methods or properties (`=>`).
- No inline `out var` declarations.
- No C# 7 value tuple syntax (`(int a, string b)`).

## Safety rule for deletions

One rule sits above everything else: any change that deletes files or folders must go through `SafePaths.IsSafeTarget` (`src/SafePaths.cs`) and must include a Pester test.

Tests must never touch the real machine. Put temporary test files and folders inside Pester's `$TestDrive`, never invoke `CleanEngine.Clean` on a real drive or user folder, never run system repairs, and never install packages or change Windows settings during tests.

## Adding a clean item

Clean items are defined in `CleanCatalog.Build()` in [src/Cleaning.cs](src/Cleaning.cs) using the `Files(...)` and `T(...)` helpers. For example:

```csharp
L.Add(Files(W, "Temporary files (Windows)", true, "Files older than 24 hours", 24, T(C(win, "Temp"))));
```

When adding an item:

1. Pass `false` for `default` (`def`) if cleaning it signs the user out, clears history, or removes caches that take noticeable time to rebuild.
2. Set `minAge` (in hours) when recent files may still be in use (for example `24` for temporary files or logs).
3. Set `Processes` if an open application locks those files, and set `Services` if Windows services must be stopped and restarted around the clean.
4. Set `SkipInAuto = true` if the item should be left alone during the automatic weekly clean (`/auto`).
5. Add a Pester test covering the new path or behaviour without deleting anything outside `$TestDrive`.

## Running the Pester 5 tests

Build the executable first on Windows, then run the suite in `tests/`:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
$env:APP_EXE = (Resolve-Path .\SmoothRig.exe).Path
Import-Module Pester -MinimumVersion 5.0
Invoke-Pester -Path tests -Output Detailed
```

`tests/SafePaths.Tests.ps1` also compiles `src/SafePaths.cs` with `/langversion:5` to catch newer C# syntax early.
