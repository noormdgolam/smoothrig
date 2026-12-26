# Changelog

All notable changes to SmoothRig are documented in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-26

First public release of SmoothRig, a portable single-executable Windows 10 and 11 PC management tool built with .NET Framework 4 and C# 5.

### Added

- **PC Health:** Read-only overview of Windows edition and build, processor, memory usage, system uptime, physical disk type, size, health, temperature, wear, and power-on hours (via WMI when reported), volume free-space warnings below 10%, and battery wear when a battery is present.
- **Clean & Optimize:** One-click runner for ticked Custom Clean items and Performance tweaks, with optional System Restore point creation and a Sunday 12:00 weekly scheduled clean (`/auto`) using a copy in `%ProgramFiles%\SmoothRig\SmoothRig.exe`.
- **Custom Clean:** Grouped cleanup for Windows caches, logs, memory dumps, Delivery Optimization, DNS cache, Recycle Bin, Chromium and Firefox browser data, application caches, Windows privacy items, and advanced system caches, with separate Analyze and Run Cleaner steps and `SafePaths` protection.
- **Performance:** Reversible Windows tweaks (power plan, startup delay, menu delay, tips/ads, Game DVR recording, telemetry service, background apps, visual effects, SysMain, Windows Search indexing, and hibernation) plus one-time RAM trimming and drive optimization.
- **Startup Manager:** Lists Registry Run keys and Startup folder entries with enable, disable, delete, and open file location actions.
- **Uninstaller:** Lists installed programs from the Windows Uninstall registry keys and launches each program's own uninstaller.
- **Software Updater:** Lists and installs available program upgrades through `winget`.
- **Driver Updater:** Searches Microsoft Windows Update for driver updates and installs selected drivers.
- **Disk Space:** Read-only drive and folder scanner showing the 200 largest files and largest folders with size and percentage share, skipping reparse points and counting unreadable folders.
- **Duplicate Finder:** Content-based duplicate file finder (size, 64 KB MD5, then full MD5) that skips hidden/system entries and moves selected extra copies to the Recycle Bin.
- **Repair:** Runs built-in Windows repair commands (`sfc /scannow`, `DISM /RestoreHealth`, `chkdsk /scan`, `ipconfig /flushdns`, `netsh` Winsock and IP reset, and restarting Explorer) one at a time after confirmation.
- **Phone Cleaner:** Cleans Android app caches and closes background apps over ADB (USB or Wi-Fi) when Android `platform-tools` is present.
- **Toolbox:** Lists 10 third-party open-source tools with installation status detection and optional installation through `winget`, and OmniDL with a checksum-verified download from its GitHub release.
- **CLI, build, and tests:** `/auto` and `/page N` arguments, settings persistence in `%APPDATA%\SmoothRig\settings.ini`, SDK-free `build.ps1`, Pester 5 test suite, and GitHub Actions build and release workflows with `SHA256SUMS.txt`.
