# 托盘图标管家 / TrayHider

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)
[![最新版本](https://img.shields.io/github/v/release/rinsoraa/TrayHider)](https://github.com/rinsoraa/TrayHider/releases/latest)

**简体中文** · [English](README.en.md) · [版本更新记录](https://github.com/rinsoraa/TrayHider/releases)

管理 Windows 通知区域（系统托盘）的图标，也可以把运行中的窗口收进托盘。隐藏托盘图标时不删除程序的原始注册，恢复后仍由原程序响应点击。

## 下载和升级

1. 在 [最新发布](https://github.com/rinsoraa/TrayHider/releases/latest) 选择 **Portable 便携版**（自带运行时）或 **Lite 精简版**（需要 x64 .NET 8 桌面运行时）。
2. 解压到固定目录，运行 `TrayHider.exe`。在顶部切换「托盘图标」和「窗口」，右上角打开设置。
3. **手动升级**时先自行恢复或关闭收进托盘的窗口，再从托盘菜单退出旧实例，替换原目录中的程序。换目录后请在新副本里关闭再打开「开机自动启动」，避免 Windows 仍然启动旧路径。

配置和隐藏记录保存在 `%AppData%\TrayHider\config.json`，不随程序文件一起替换。同目录的 `config.json.bak` 是上次保存的备份。

### 应用内更新

从 v1.3.3 开始，内置更新公钥的单文件版本支持在「设置 → 高级 → 软件更新」检查 GitHub Releases。请保留文件名 `TrayHider.exe`，并放在自己可写的目录。旧版用户需先手动升级一次。

- 默认只检查正式版。启动约 45 秒后自动检查，24 小时内不重复自动检查。可关闭自动检查，或主动开启「接收测试版」。不常驻任务不会检查更新。
- 「设置」旁的蓝点表示有新版本。点击「下载更新」才会下载相同类型的 Lite 或 Portable 包。可随时取消下载。「稍后再说」仅收起本次提醒，「跳过此版本」不影响手动检查。
- **仍有窗口藏在托盘里时可以下载，不能重启更新。** 已下载的包会保留到本次程序退出。自行恢复或关闭这些窗口后，再点击「重启并更新」。即使准备重启期间又隐藏了窗口，程序也会中止交接。
- 应用验证清单签名和文件摘要，在原路径替换程序。新进程未显示首帧就退出时会尝试回退。若因断电或占用中断，可在退出程序后手动下载原版本替换。更新期间的临时目录为 `.TrayHider-update-*`，成功后会清理。

## 管理图标和窗口

点击行尾的「隐藏」「显示」或「恢复」即可操作单项，也可以直接双击这一行。要一次处理整个列表，可用上方的全部操作按钮。

点击「批量管理」后，单击行或复选框即可勾选，也可以全选、反选或取消勾选。双击仍可单独隐藏或恢复一项，不改变原来的勾选。点击「完成」、按 `Esc` 或切换分区都会退出批量管理并清空勾选。

## 功能

- **托盘图标**：可单独、按勾选或批量隐藏与恢复。主窗口、托盘菜单和全局快捷键的批量隐藏共用核验流程；确认是同一枚图标的重复登记只显示一条，归属不明的图标不会被强行隐藏。
- **窗口**：将窗口收进托盘，恢复时保留位置、尺寸和最大化状态。可选择同时隐藏该程序原有的托盘图标，或在退出 TrayHider 时恢复隐藏的窗口。
- **全局快捷键**：首次安装不注册快捷键，升级保留已保存的绑定。在「设置 → 快捷键」点击「点击设置快捷键」，按下组合键即可保存。点击已有组合可修改，按 `Esc` 取消录入，悬停后点击右侧的 × 可清除。再次按下托盘快捷键只会恢复本轮隐藏的图标。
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

普通开发构建不包含更新公钥。需要生成支持应用内更新的双版本 ZIP 和签名时，请参阅[本地制作更新包](docs/update-packaging.md)。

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
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --main-window
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --settings-window
dotnet run -c Release --project tests/TrayHider.TrayModeChecks -- --window-chrome
~~~

`--main-window` 使用模拟数据检查列表交互和底栏快捷键排版。`--settings-window` 使用内存配置和模拟注册器检查快捷键录入、冲突和清除。`--window-chrome` 会短暂显示一个测试窗口，模拟透明度通道丢失，检查首次显示和隐藏后恢复时屏幕上的颜色。

发包前可用 [启动冒烟脚本](scripts/smoke-test.ps1) 验证实际构建出的可执行文件。

## 反馈与贡献

欢迎提交 [Issue](https://github.com/rinsoraa/TrayHider/issues) 或 Pull Request。报告问题时请附上 Windows 版本、TrayHider 版本、复现步骤和相关托盘图标的程序名；与显示器相关时，请附数量和缩放设置。新增文案请同时更新 [中英文资源](Services/Localization)。

[MIT License](LICENSE)
