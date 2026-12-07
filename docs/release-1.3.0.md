# 托盘图标管家 v1.3.0 / TrayHider v1.3.0

## 简体中文

- 修复后台运行时托盘图标显示／隐藏快捷键可能失效的问题。切换前刷新图标列表；读取不完整时保留原有隐藏状态。[#3](https://github.com/rinsoraa/TrayHider/issues/3)
- 修复部分托盘图标无法隐藏或隐藏后重新出现的问题。已验证 MrRSS 1.3.45 和 Intel Driver & Support Assistant 26.2.0.7 恢复后的原生右键菜单。个别程序自行重显时仍可能短暂闪现。[#4](https://github.com/rinsoraa/TrayHider/issues/4)
- 新增「启动时收起到托盘」，默认关闭，独立于开机自启。开启后不显示主窗口；可通过托盘图标、主窗口快捷键或再次启动唤回。命令行 --minimized 和 --apply-once 保持可用。[#5](https://github.com/rinsoraa/TrayHider/issues/5)

**下载（Windows x64）**：Portable 自带运行时；Lite 需要 x64 .NET 8 桌面运行时。升级前请先退出旧版。最终包短测在 Windows 11 24H2 沙盒完成；本轮未复测 Intel 实机在线更新提示和多显示器。

## English

- Fixed the tray-icon hotkey becoming unresponsive in the background. The app refreshes its icon list before toggling and leaves hidden icons unchanged if the scan is incomplete. [#3](https://github.com/rinsoraa/TrayHider/issues/3)
- Fixed some tray icons staying visible or reappearing after being hidden. Native context menus after restore were verified with MrRSS 1.3.45 and Intel Driver & Support Assistant 26.2.0.7. Apps that make their icons visible again may still flash briefly. [#4](https://github.com/rinsoraa/TrayHider/issues/4)
- Added **Start minimized to tray**, off by default and independent of Windows autostart. Open the main window using the tray icon, its hotkey, or a second launch. The --minimized and --apply-once flags still work. [#5](https://github.com/rinsoraa/TrayHider/issues/5)

**Downloads (Windows x64):** Portable bundles the runtime; Lite requires the x64 .NET 8 Desktop Runtime. Quit the old version before upgrading. The final ZIP smoke tests used Windows 11 24H2 Sandbox. Intel update notifications on physical hardware and multiple displays were not retested.
