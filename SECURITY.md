# Security Policy

## Reporting a vulnerability

Report security vulnerabilities privately using GitHub's **Report a vulnerability** button on the **Security** tab of `https://github.com/noormdgolam/smoothrig`. Please do not open a public issue or pull request for an unpatched security problem.

Include the SmoothRig version, Windows version, steps to reproduce, and what a local or remote attacker could achieve.

## What counts as a vulnerability

- A bypass of `SafePaths.IsSafeTarget` (`src/SafePaths.cs`) that allows cleaning a protected system folder, user folder, or drive root.
- Traversal through a junction, mount point, or symbolic link during cleaning, duplicate scanning, or disk space scanning.
- Command injection or unsafe argument handling when calling external tools (`winget.exe`, `adb.exe`, `schtasks.exe`, `powercfg.exe`, or Windows repair utilities).
- Privilege escalation through the weekly scheduled task, executable placement, or settings handling.

## Known architectural limit

SmoothRig requests administrator rights at startup (`requireAdministrator` in `app.manifest`) so it can clean Windows folders, manage services, and run system repairs. Some folders it cleans, such as `%TEMP%` and browser or application caches, are writable by ordinary non-elevated programs.

What the code does to limit risk:

- `SafePaths.IsSafeTarget` rejects drive roots, network share roots, relative paths, `..` traversal, wildcards, `C:\Users`, profile roots, and protected system and personal folders.
- `CleanEngine`, `DuplicateFinder`, and `DiskSpace` check `FileAttributes.ReparsePoint` and skip junctions and symbolic links rather than entering them.
- When the weekly scheduled clean is enabled, `Util.SetWeeklyTask` copies `SmoothRig.exe` into `%ProgramFiles%\SmoothRig\SmoothRig.exe` so non-administrator programs cannot overwrite the executable invoked with highest privileges.

What remains:

- There is an inherent time-of-check to time-of-use (TOCTOU) race between checking whether a path is safe or a reparse point and deleting files or empty directories inside it. A local program running on the same account could alter a folder or create a link in that brief window. This is a known limitation of user-mode cleaning running with administrator privileges.
