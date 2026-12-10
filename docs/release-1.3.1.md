## 简体中文

- 统一主窗口「全部隐藏」、托盘菜单和全局快捷键的扫描、核验与隐藏流程。
- 修复批量操作后列表保留过期状态、同一枚图标重复显示或重复备份的问题；不同图标即使同名也不会合并，无法确认时显示「状态待核验」。
- 快捷键第二次按下只恢复本轮由快捷键隐藏的图标，不动其他隐藏记录。

关联 [#6](https://github.com/rinsoraa/TrayHider/issues/6)。已验证真实 Sunshine 和重复登记场景；尚未在原报告者的 Windows 环境复测。

下载：Windows x64 **Portable** 自带运行时；**Lite** 需要 x64 .NET 8 Desktop Runtime。升级前请退出正在运行的旧实例。

## English

- Use the same fresh scan, identity check, and hide flow for the main-window button, tray menu, and global hotkey.
- Reconcile stale list state after bulk operations and collapse verified duplicate registrations. Different icons with the same name stay separate, and uncertain rows are labelled instead of guessed.
- Pressing the hotkey again restores only the icons hidden during that hotkey cycle.

Related: [#6](https://github.com/rinsoraa/TrayHider/issues/6). Verified with Sunshine and duplicate-registration test cases; the original reporter’s Windows environment has not been retested.

Downloads: Windows x64 **Portable** bundles the runtime. **Lite** requires the x64 .NET 8 Desktop Runtime. Exit the old instance before upgrading.
