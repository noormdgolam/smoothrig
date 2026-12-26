<div align="center">

# SmoothRig

Keep your Windows PC running smoothly.

[![Latest release](https://img.shields.io/github/v/release/noormdgolam/smoothrig)](https://github.com/noormdgolam/smoothrig/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Build](https://github.com/noormdgolam/smoothrig/actions/workflows/build.yml/badge.svg)](https://github.com/noormdgolam/smoothrig/actions/workflows/build.yml)
[![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6.svg)](#requirements)

[Download SmoothRig.exe from the latest release](https://github.com/noormdgolam/smoothrig/releases/latest)

![A tour of the 13 pages of SmoothRig](docs/tour.gif)

</div>

SmoothRig ("rig" means your PC) is a single portable Windows executable well under 1 MB. There is no installer, no account, no ads, and no telemetry. The program makes no network calls on its own; network access only happens when you ask for it: Windows Update and `winget` for updates and tools, GitHub if you download OmniDL from the Toolbox, and `adb` for an Android phone on your Wi-Fi.

## Requirements

- Windows 10 or Windows 11 with .NET Framework 4 (already built into Windows).
- Administrator rights, which SmoothRig requests at start because cleaning Windows folders, managing Windows services, and running built-in repair tools require them.

`SmoothRig.exe` is not code-signed, so Microsoft Defender SmartScreen may warn you about an unrecognized app on first start. You can verify the downloaded file against `SHA256SUMS.txt` on the [latest release page](https://github.com/noormdgolam/smoothrig/releases/latest) by running `Get-FileHash .\SmoothRig.exe -Algorithm SHA256` in PowerShell, or you can [build it yourself](#build-and-test).

## What it does

| Page | Purpose |
| --- | --- |
| PC Health | Shows Windows edition and build, processor, memory usage, uptime, disk health and temperature when reported, drive free space warnings under 10%, and battery wear when a battery exists. |
| Clean & Optimize | Opening page. Runs your ticked Custom Clean items and Performance optimizations in one click, with options for a restore point and a weekly schedule. |
| Custom Clean | Lets you analyze and clean Windows, browser, application, privacy, and advanced caches one item at a time. |
| Performance | Applies or undoes Windows settings (such as startup delay, menu delay, suggestions and ads, Game DVR recording, telemetry service, background apps, visual effects, SysMain, search indexing, and hibernation) plus one-time RAM and drive actions. |
| Startup Manager | Lists programs that run at sign-in from the Registry and Startup folders so you can enable, disable, delete, or open their file location. |
| Uninstaller | Lists installed desktop programs and launches each program's own uninstaller. |
| Software Updater | Uses `winget` (`App Installer`) to check for and install newer versions of your installed programs. |
| Driver Updater | Searches Windows Update for signed driver updates and installs the ones you select. |
| Disk Space | Read-only scanner for a drive or folder that shows the 200 largest files and the largest folders with size and share. |
| Duplicate Finder | Compares files by size and MD5 content hash to find identical files, then moves the extra copies you select to the Recycle Bin. |
| Repair | Runs built-in Windows repair commands (`sfc`, `DISM`, `chkdsk /scan`, `ipconfig /flushdns`, `netsh` network reset, and restarting Explorer) one at a time after confirmation. |
| Phone Cleaner | Uses Android Debug Bridge (`adb`, installed separately) over USB or Wi-Fi to clear app caches and close background apps on an Android phone without uninstalling apps. |
| Toolbox | Lists 11 open-source programs you can inspect, install through `winget`, or in the case of OmniDL download from its GitHub release, when you choose. |

## What it will not do

- **Never cleans the registry.** SmoothRig has no registry cleaner. Only **Performance** updates specific Windows settings, **Startup Manager** changes startup entries, and **Custom Clean** clears the Win+R Run box history if you tick it.
- **Never follows junctions or symbolic links.** **Custom Clean**, **Duplicate Finder**, and **Disk Space** skip reparse points so they never follow links out of the folder you are cleaning or scanning.
- **Refuses to empty protected folders.** Before emptying any directory, `SafePaths` checks the path and blocks drive roots, network share roots, relative paths, `..` segments, wildcards, `C:\Users`, profile folders, and standard folders such as `Windows`, `System32`, `Program Files`, `Documents`, `Desktop`, and `Downloads`.
- **Leaves the Recycle Bin alone in the weekly clean.** The Recycle Bin item is skipped when running automatically (`/auto`) and only empties when you clean manually with it ticked.
- **Disk Space page never deletes.** It is strictly read-only and has no delete button.
- **Tweaks can be undone.** Every change on the **Performance** page can be reverted with **Undo checked**, except the two one-time actions (**Free up RAM** and **Optimize drives**).

## First run

1. **Download and start SmoothRig.** Download `SmoothRig.exe` from the [latest release](https://github.com/noormdgolam/smoothrig/releases/latest), compare its SHA256 hash with `SHA256SUMS.txt` if you want to verify the file, and open it. Approve the administrator prompt (and the SmartScreen prompt if shown).
2. **Press Analyze first on Custom Clean.** Open **Custom Clean** in the sidebar and click **Analyze** before deleting anything. Check the file counts and sizes and adjust the checkboxes so only the items you want removed are ticked.
3. **Create a restore point and clean.** Go back to **Clean & Optimize**, confirm that **Create a restore point first** is ticked (it is on by default, though System Restore must be turned on in Windows for Windows to save one), and press **Clean & Optimize**.
4. **Review the results.** Read the summary cards and log output when the run finishes. If you want to adjust startup apps or undo any optimization afterwards, use **Startup Manager** or **Performance**.

## Items off by default

Items that sign you out, clear browsing or file history, or affect system caches are unchecked by default on **Custom Clean**:

- **Browser cookies, history, and open sessions:** **Cookies** ("Signs you out of websites") and **Last session** ("Tabs reopened at startup") are off by default for Google Chrome, Microsoft Edge, Brave, Vivaldi, Opera, Opera GX, and Mozilla Firefox. **History** ("Visited pages and download list") is also off by default for the Chromium-based browsers.
- **Windows privacy:** **Recent documents list**, **Jump lists** (which removes pinned jump list items), **Run box history**, and **Clipboard** are all off by default.
- **Optional app and advanced items:** **Spotify cache**, **VS Code cache**, **npm cache**, **pip cache**, **DirectX shader cache**, **Windows Update downloads**, **Font cache**, **Old Prefetch data**, **Windows event logs**, and **Component store cleanup (DISM)** are also off by default.

## Weekly clean

On **Clean & Optimize**, ticking **Clean automatically every week (Sunday 12:00)** creates a Windows Scheduled Task named `SmoothRig Weekly` that runs every Sunday at 12:00 with highest privileges.

Because the task runs with administrator rights, SmoothRig copies `SmoothRig.exe` into `%ProgramFiles%\SmoothRig\SmoothRig.exe` and points the scheduled task there so other non-administrator programs cannot replace the file that runs elevated. Each scheduled run invokes `SmoothRig.exe /auto`, cleans your ticked **Custom Clean** items (excluding the Recycle Bin), skips **Performance** tweaks and restore points, and writes a log to `%APPDATA%\SmoothRig\last-auto-clean.log`.

Unticking the checkbox deletes the scheduled task and removes `%ProgramFiles%\SmoothRig\SmoothRig.exe` (and the folder if empty).

## Toolbox

The programs below are separate from SmoothRig, keep their own licences, and are not bundled with it. They are installed through Windows Package Manager (`winget`, from the `winget` source) only when you press **Install** and confirm.

[OmniDL](https://github.com/noormdgolam/OmniDL), a video and file downloader by the author of SmoothRig, is not in `winget`. **Download** fetches it from its official GitHub release, checks the size and SHA-256 published by GitHub, saves it to `%LOCALAPPDATA%\Programs\OmniDL`, and deletes the file if the check fails. **Open** starts it without administrator rights.

| Tool | What it is for | Winget ID | Licence | Project |
| --- | --- | --- | --- | --- |
| OmniDL | Downloads videos and files from many sites | GitHub release | GPL-3.0 | [noormdgolam/OmniDL](https://github.com/noormdgolam/OmniDL) |
| Bulk Crap Uninstaller | Removes many programs at once, with leftovers | `Klocman.BulkCrapUninstaller` | Apache-2.0 | [BCUninstaller/Bulk-Crap-Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) |
| UniGetUI | Installs and updates programs from many sources | `Devolutions.UniGetUI` | MIT | [Devolutions/UniGetUI](https://github.com/Devolutions/UniGetUI) |
| WinDirStat | Shows what fills a drive as a map | `WinDirStat.WinDirStat` | GPL-3.0 | [windirstat/windirstat](https://github.com/windirstat/windirstat) |
| Krokiet (Czkawka) | Finds duplicates, similar pictures and empty folders | `qarmin.krokiet` | see project | [qarmin/czkawka](https://github.com/qarmin/czkawka) |
| CrystalDiskInfo | Reads the full SMART data of a disk | `CrystalDewWorld.CrystalDiskInfo` | MIT | [hiyohiyo/CrystalDiskInfo](https://github.com/hiyohiyo/CrystalDiskInfo) |
| LibreHardwareMonitor | Temperatures, fans, voltages and loads | `LibreHardwareMonitor.LibreHardwareMonitor` | MPL-2.0 | [LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) |
| System Informer | A deeper Task Manager | `WinsiderSS.SystemInformer` | MIT | [winsiderss/systeminformer](https://github.com/winsiderss/systeminformer) |
| Driver Store Explorer | Lists and removes old driver packages | `lostindark.DriverStoreExplorer` | GPL-2.0 | [lostindark/DriverStoreExplorer](https://github.com/lostindark/DriverStoreExplorer) |
| BleachBit | Cleans many more programs than this one | `BleachBit.BleachBit` | GPL-3.0 | [bleachbit/bleachbit](https://github.com/bleachbit/bleachbit) |
| PowerToys | Microsoft's own tools for power users | `Microsoft.PowerToys` | MIT | [microsoft/PowerToys](https://github.com/microsoft/PowerToys) |

## Settings and complete removal

SmoothRig stores your checked options and preferences in `%APPDATA%\SmoothRig\settings.ini` (and weekly run logs in `%APPDATA%\SmoothRig\last-auto-clean.log`).

To remove SmoothRig completely from your PC:

1. If you applied changes on the **Performance** page and want Windows defaults back, tick those items and click **Undo checked** (the two one-time actions do not need undoing).
2. If you enabled the weekly schedule, untick **Clean automatically every week (Sunday 12:00)** on **Clean & Optimize** to remove the scheduled task and `%ProgramFiles%\SmoothRig\SmoothRig.exe`.
3. Delete the `%APPDATA%\SmoothRig` folder.
4. Delete `SmoothRig.exe` from the folder where you saved it.

## Command line

- `SmoothRig.exe /auto` - Runs the automatic clean without opening a window, cleans ticked **Custom Clean** items (except Recycle Bin), and writes `%APPDATA%\SmoothRig\last-auto-clean.log`.
- `SmoothRig.exe /page N` - Opens the window on zero-based page index `N` (`0` for PC Health through `12` for Toolbox; out-of-range values are clamped).

## Build and test

Build `SmoothRig.exe` on Windows using the C# compiler included with .NET Framework 4 (no SDK required):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Run the Pester 5 test suite against the built executable:

```powershell
$env:APP_EXE = (Resolve-Path .\SmoothRig.exe).Path
Import-Module Pester -MinimumVersion 5.0
Invoke-Pester -Path tests -Output Detailed
```

## Known limits

- **Unsigned executable:** Because `SmoothRig.exe` is not code-signed, SmartScreen may warn on first launch. Verify `SHA256SUMS.txt` or build from source if you prefer.
- **Administrator access in user-writable folders:** Cleaning runs as administrator in folders such as `%TEMP%` and browser caches where ordinary programs can also write. Reparse points are skipped, though a race condition remains between checking a path and deleting it.
- **Files in use:** Open programs lock their cache files; locked files are skipped and reported so you can close the program and run again.
- **System Restore limits:** Windows skips creating a restore point if one was created in the last 24 hours, or if System Protection is disabled for your system drive.
- **External tools:** **Software Updater** and **Toolbox** require `winget` (`App Installer`), **Driver Updater** only finds drivers offered through Windows Update, and **Phone Cleaner** requires Android `platform-tools` (`adb.exe`) with USB debugging enabled (Android forgets wireless ADB after a phone restart).
- **Hardware reporting:** On **PC Health**, disk temperature, wear, and power-on hours show "not reported" when Windows does not expose those fields through WMI.
- **Duplicate Finder cap:** Shows up to 1,500 duplicate groups (largest wasted space first) and skips hidden and system files.
- **Sign-out tweaks:** Changes on **Performance** such as menu delay and visual effects take effect after you sign out and back in.

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request, and see [SECURITY.md](SECURITY.md) for reporting vulnerabilities and [CHANGELOG.md](CHANGELOG.md) for release notes.

## Licence

SmoothRig is released under the [MIT Licence](LICENSE).
