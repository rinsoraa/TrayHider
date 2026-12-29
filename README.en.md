# TrayHider

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)
[![Latest release](https://img.shields.io/github/v/release/rinsoraa/TrayHider)](https://github.com/rinsoraa/TrayHider/releases/latest)

**English** · [简体中文](README.md) · [Release history](https://github.com/rinsoraa/TrayHider/releases)

Manage notification-area icons and tuck running windows into the Windows system tray. TrayHider hides icons without deleting their original registrations, so the owning apps still handle clicks after the icons are restored.

## Download and upgrade

1. From the [latest release](https://github.com/rinsoraa/TrayHider/releases/latest), choose **Portable** (runtime included) or **Lite** (requires the x64 .NET 8 Desktop Runtime).
2. Extract the ZIP to a permanent folder and run `TrayHider.exe`. Switch between **Tray icons** and **Windows** on the left, or open Settings at the top right.
3. **To upgrade**, exit the old instance from its tray menu before replacing the executable in the same folder. If you move the executable, turn **Start with Windows** off and back on in the new copy so Windows uses the new path.

Settings and hidden-icon records live in `%AppData%\TrayHider\config.json`, separate from the executable. `config.json.bak` in the same folder holds the previous save.

## Features

- **Tray icons:** Hide and restore icons individually, by selection, or in bulk. The main window, tray menu, and hotkey apply the same bulk-hide checks. Verified duplicate registrations appear once; icons whose ownership cannot be confirmed are not forcibly hidden.
- **Windows:** Tuck windows into the tray and restore their positions, sizes, and maximized state. Optionally hide the app's own tray icon at the same time or restore hidden windows when TrayHider exits.
- **Global hotkeys:** Show the main window, toggle the current window, hide all windows, restore all windows, or toggle tray icons. Edit or clear bindings individually, or reset them together. Use **Add Win** when recording a shortcut. Pressing the tray hotkey again restores only the icons hidden during that hotkey cycle.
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
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --window-chrome
~~~

The last command briefly opens a test window and simulates a lost alpha channel. It checks the on-screen color at startup and after hiding and restoring the window.

Before packaging, use the [startup smoke test](scripts/smoke-test.ps1) to verify the actual executable.

## Feedback and contributions

[Issues](https://github.com/rinsoraa/TrayHider/issues) and pull requests are welcome. Bug reports should include the Windows and TrayHider versions, steps to reproduce, and the app that owns the affected icon. For display-related issues, include the monitor layout and scaling. Update both [language resources](Services/Localization) when adding text.

[MIT License](LICENSE)
