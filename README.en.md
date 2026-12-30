# TrayHider

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)
[![Latest release](https://img.shields.io/github/v/release/rinsoraa/TrayHider)](https://github.com/rinsoraa/TrayHider/releases/latest)

**English** · [简体中文](README.md) · [Release history](https://github.com/rinsoraa/TrayHider/releases)

Manage notification-area icons and tuck running windows into the Windows system tray. TrayHider hides icons without deleting their original registrations, so the owning apps still handle clicks after the icons are restored.

## Download and upgrade

1. From the [latest release](https://github.com/rinsoraa/TrayHider/releases/latest), choose **Portable** (runtime included) or **Lite** (requires the x64 .NET 8 Desktop Runtime).
2. Extract the ZIP to a permanent folder and run `TrayHider.exe`. Switch between **Tray icons** and **Windows** at the top, or open Settings at the top right.
3. **For a manual upgrade**, restore or close any windows hidden in the tray, then quit from the tray menu and replace the executable in the same folder. If you move it, turn **Start with Windows** off and back on so Windows uses the new path.

Settings and hidden-icon records live in `%AppData%\TrayHider\config.json`, separate from the executable. `config.json.bak` in the same folder holds the previous save.

### In-app updates

Starting with v1.3.3, single-file builds with an embedded update key can check GitHub Releases in **Settings → Advanced → Software updates**. Keep the name `TrayHider.exe` and use a writable folder. Upgrade older versions manually once.

- Automatic checks run about 45 seconds after startup, at most once every 24 hours. You can turn them off or opt into preview releases. Non-resident tasks skip these checks.
- A blue dot beside Settings indicates an available update. Select **Download update** to get the matching Lite or Portable package. You can cancel the download. **Later** dismisses the current reminder. **Skip this version** still lets you check manually.
- **While windows are hidden in the tray, downloads work and installation waits.** The download is kept until you quit. Restore or close the hidden windows yourself, then select **Restart and update**. If another window is hidden during preparation, installation stops.
- TrayHider verifies the manifest signature and file hashes, then replaces the executable in place. If the new process exits before rendering its first frame, TrayHider attempts to restore the previous version. If power loss or file locks interrupt the update, quit and download the previous release manually. Temporary `.TrayHider-update-*` files are removed after a successful update.

## Manage icons and windows

Click **Hide**, **Show**, or **Restore** at the end of a row, or double-click the row. Use the toolbar to act on the whole list.

Choose **Batch actions** to select rows by clicking a row or its checkbox. You can also select all, invert the selection, or clear it. Double-clicking a row still toggles its visibility and keeps your selection intact. Choose **Done**, press `Esc`, or switch tabs to leave batch mode and clear the selection.

## Features

- **Tray icons:** Hide and restore icons individually, by selection, or in bulk. The main window, tray menu, and hotkey apply the same bulk-hide checks. Verified duplicate registrations appear once; icons whose ownership cannot be confirmed are not forcibly hidden.
- **Windows:** Tuck windows into the tray and restore their positions, sizes, and maximized state. Optionally hide the app's own tray icon at the same time or restore hidden windows when TrayHider exits.
- **Global shortcuts** are unassigned on a fresh install. Upgrades keep saved shortcuts. In **Settings → Shortcuts**, click a field and press a key combination to save it. Click an existing combination to edit it, press `Esc` to cancel, or hover and click × to clear it. Pressing the tray shortcut again restores only the icons hidden during that cycle.
- **Startup:** **Start minimized to tray** is off by default and independent of **Start with Windows**. Reopen the main window using the tray icon, the configured shortcut, or by running TrayHider again.
- **Non-resident mode:** With Windows autostart, apply saved tray hide rules at sign-in and then exit. Optional polling runs every 10 minutes to catch apps that start later. This mode does not keep windows hidden. Run statistics are written to `%AppData%\TrayHider\runonce-stats.json`.
- **Interface:** Switch between English and Simplified Chinese at any time. Light and dark modes follow Windows.

## Requirements and limitations

- **Windows 11 x64** is the primary development and validation environment. Windows 10 22H2 x64 runs but has not been fully validated. There is no ARM64 build.
- Multi-monitor and per-monitor DPI are supported. RDP and scaling changes while the app is running have not been fully tested.
- Administrator rights are not required by default. TrayHider does not install a service, inject code, or modify system files. Use **Restart as administrator** if you need to manage elevated apps.
- Some apps recreate their tray icons and may briefly reappear. If an older version deleted a registration, or TrayHider says it is waiting for the original icon, restart the app that owns the icon.
- Non-resident mode waits up to 10 minutes. Apps that haven't started yet are handled by the next poll (if enabled) or at the next sign-in.

| Command-line argument | Purpose |
| --- | --- |
| None | Start in resident mode |
| `--minimized` | Start minimized to the tray |
| `--apply-once` | Apply saved tray hide rules once, then exit |
| `--wait-instance` | Wait for the old instance to exit before taking over, for elevated restart |

## Build from source

Development builds omit the update key. See the [local packaging guide](docs/update-packaging.md) for signing the update manifest and building both single-file ZIPs.

~~~powershell
git clone https://github.com/rinsoraa/TrayHider.git
cd TrayHider
dotnet build TrayHider.csproj -c Release
dotnet publish TrayHider.csproj -c Release -r win-x64 -p:PublishProfile=portable-win-x64
dotnet publish TrayHider.csproj -c Release -r win-x64 -p:PublishProfile=lite-win-x64
~~~

Run the regression checks. The tray checks need an interactive Windows desktop:

~~~powershell
dotnet run -c Release --project tests/TrayHider.Checks
dotnet run -c Release --project tests/TrayHider.TrayModeChecks
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --main-window
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --settings-window
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --window-chrome
~~~

`--main-window` checks list interactions and shortcut layout with simulated data. `--settings-window` checks shortcut editing, conflicts and clearing with an in-memory configuration and simulated registrations. `--window-chrome` briefly opens a test window and simulates a lost alpha channel. It checks the on-screen color at startup and after hiding and restoring the window.

Before packaging, use the [startup smoke test](scripts/smoke-test.ps1) to verify the actual executable.

## Feedback and contributions

[Issues](https://github.com/rinsoraa/TrayHider/issues) and pull requests are welcome. Bug reports should include the Windows and TrayHider versions, steps to reproduce, and the app that owns the affected icon. For display-related issues, include the monitor layout and scaling. Update both [language resources](Services/Localization) when adding text.

[MIT License](LICENSE)
