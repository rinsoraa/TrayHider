## 简体中文

这是针对 [#7 主窗口接近全白](https://github.com/rinsoraa/TrayHider/issues/7) 的测试版。若遇到窗口文字看不见、浅蓝色按钮仍可点击的情况，欢迎试用。

本版取消了覆盖整个窗口的玻璃边框扩展，保留系统圆角、深浅色主题和默认硬件加速。本地模拟透明度通道丢失时，旧版会出现白屏，本版的主窗口和设置页均可正常显示。仍需在受影响的电脑上确认。

1. 从托盘右键菜单退出正在运行的 TrayHider。
2. 下载任一 Windows x64 压缩包，解压到单独的目录，运行 `TrayHider.exe`。**Portable** 自带运行时，**Lite** 需要 x64 .NET 8 桌面运行时。测试版与正式版共用配置，无需清空配置或更改系统设置。
3. 检查首次打开、收起到托盘再打开、进入设置时文字和按钮是否清晰。设置页底部应显示 `v1.3.2-beta.1`。请在 [#7](https://github.com/rinsoraa/TrayHider/issues/7) 回复测试结果。

## English

This beta addresses the [nearly white window reported in #7](https://github.com/rinsoraa/TrayHider/issues/7), where faint blue buttons still respond to clicks.

TrayHider no longer extends the glass frame across the entire window. Rounded corners, system colors and default hardware acceleration are unchanged. Simulating a lost alpha channel reproduced the problem in the previous version. The main window and Settings stayed readable in this build. We still need confirmation on affected PCs.

1. Exit the running copy of TrayHider from its tray menu.
2. Extract either Windows x64 ZIP to a separate folder and run `TrayHider.exe`. **Portable** includes the runtime. **Lite** requires the x64 .NET 8 Desktop Runtime. Both builds share settings with the stable version. No reset or system changes are needed.
3. Check the text and buttons at startup, after restoring from the tray and in Settings. The Settings footer should show `v1.3.2-beta.1`. Please share your results in [#7](https://github.com/rinsoraa/TrayHider/issues/7).
