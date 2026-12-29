# 托盘图标管家 / TrayHider

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)
[![最新版本](https://img.shields.io/github/v/release/rinsoraa/TrayHider)](https://github.com/rinsoraa/TrayHider/releases/latest)

**简体中文** · [English](README.en.md) · [版本更新记录](https://github.com/rinsoraa/TrayHider/releases)

管理 Windows 通知区域（系统托盘）的图标，也可以把运行中的窗口收进托盘。隐藏托盘图标时不删除程序的原始注册，恢复后仍由原程序响应点击。

## 下载和升级

1. 在 [最新发布](https://github.com/rinsoraa/TrayHider/releases/latest) 选择 **Portable 便携版**（自带运行时）或 **Lite 精简版**（需要 x64 .NET 8 桌面运行时）。
2. 解压到固定目录，运行 `TrayHider.exe`。左侧切换「托盘图标」和「窗口」，右上角打开设置。
3. **升级前**先从托盘菜单退出旧实例，再在原目录替换程序。如果换了解压目录，请在新副本里关闭再打开「开机自动启动」，避免 Windows 仍然启动旧路径。

配置和隐藏记录保存在 `%AppData%\TrayHider\config.json`，不随程序文件一起替换。同目录的 `config.json.bak` 是上次保存的备份。

## 功能

- **托盘图标**：可单独、按勾选或批量隐藏与恢复。主窗口、托盘菜单和全局快捷键的批量隐藏共用核验流程；确认是同一枚图标的重复登记只显示一条，归属不明的图标不会被强行隐藏。
- **窗口**：将窗口收进托盘，恢复时保留位置、尺寸和最大化状态。可选择同时隐藏该程序原有的托盘图标，或在退出 TrayHider 时恢复隐藏的窗口。
- **全局快捷键**：支持唤出主窗口、隐藏或恢复当前窗口、隐藏全部窗口、显示全部窗口、隐藏或恢复托盘图标。可逐项修改、清空或重置；录入时也可用「附加 Win」。托盘快捷键第二次按下，只恢复本轮由快捷键隐藏的图标。
- **启动选项**：「启动时收起到托盘」默认关闭，独立于「开机自动启动」。开启后可通过托盘图标、唤出快捷键或再次运行程序打开主窗口。
- **不常驻模式**：配合开机自启，在登录后应用已有的托盘隐藏记录并退出。可以开启周期轮询，每 10 分钟补一次晚启动的图标；不常驻模式不能维持窗口隐藏。运行记录在 `%AppData%\TrayHider\runonce-stats.json`。
- **界面**：简体中文与 English 可即时切换，深浅色跟随系统。

## 系统要求和限制

- **Windows 11 x64** 是主要开发和验证环境。Windows 10 22H2 x64 可以运行，但未完整验证；暂无 ARM64 构建。
- 支持多显示器与不同屏幕缩放；RDP 和运行期间变更缩放的场景未完整测试。
- 默认无需管理员权限。不安装服务、不注入进程、不修改系统文件。需要管理提权程序时，可选「以管理员身份重启」。
- 部分程序会自行重建托盘图标，图标可能短暂重现。如果旧版曾删除某程序的托盘注册，或列表提示「等待原图标恢复」，请先重启对应程序。
- 不常驻模式最多等待 10 分钟。仍未启动的程序会在下一次轮询（若开启）或下次登录时处理。

| 命令行参数 | 作用 |
| --- | --- |
| 无 | 正常常驻启动 |
| `--minimized` | 启动时收起到托盘 |
| `--apply-once` | 应用一次托盘隐藏记录后退出 |
| `--wait-instance` | 等待旧实例退出后接管，用于提权重启 |

## 从源码构建

~~~powershell
git clone https://github.com/rinsoraa/TrayHider.git
cd TrayHider
dotnet build TrayHider.csproj -c Release
dotnet publish TrayHider.csproj -c Release -r win-x64 -p:PublishProfile=portable-win-x64
dotnet publish TrayHider.csproj -c Release -r win-x64 -p:PublishProfile=lite-win-x64
~~~

运行回归检查；托盘检查需要交互式 Windows 桌面：

~~~powershell
dotnet run -c Release --project tests/TrayHider.Checks
dotnet run -c Release --project tests/TrayHider.TrayModeChecks
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --window-chrome
~~~

最后一条命令会短暂显示一个测试窗口，模拟透明度通道丢失，检查首次显示和隐藏后恢复时屏幕上的颜色。

发包前可用 [启动冒烟脚本](scripts/smoke-test.ps1) 验证实际构建出的可执行文件。

## 反馈与贡献

欢迎提交 [Issue](https://github.com/rinsoraa/TrayHider/issues) 或 Pull Request。报告问题时请附上 Windows 版本、TrayHider 版本、复现步骤和相关托盘图标的程序名；与显示器相关时，请附数量和缩放设置。新增文案请同时更新 [中英文资源](Services/Localization)。

[MIT License](LICENSE)
