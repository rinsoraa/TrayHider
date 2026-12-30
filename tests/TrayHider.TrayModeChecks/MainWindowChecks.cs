using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrayHider;
using TrayHider.Converters;
using TrayHider.Interop;
using TrayHider.Models;
using TrayHider.Services;
using TrayHider.ViewModels;
using CheckBox = System.Windows.Controls.CheckBox;
using Button = System.Windows.Controls.Button;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;

// 只启动 WPF 消息循环，不调用 App.OnStartup（用户配置、单实例、热键和托盘）。
internal sealed class MainWindowChecks : App
{
    protected override void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/TrayHider;component/Themes/Win11.xaml", UriKind.Relative)
        });
        Resources["BoolToVisibility"] = new BoolToVisibilityConverter();
        Resources["BoolToVisibilityInverse"] = new BoolToVisibilityInverseConverter();

        Config.Language = Loc.Chinese;
        using var tray = new MainViewModel(Config, new TrayIconReader($@"Software\TrayHider.UI-{Guid.NewGuid():N}"));
        using var windows = new WindowListViewModel(Config, tray);
        // 禁止显示窗口或切换分区时枚举真实窗口。所有测试条目的 HWND 都为零。
        typeof(WindowListViewModel).GetField("_isRefreshing", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(windows, true);
        // 合成条目不走系统枚举，补上 UpsertEntry 对选中状态的监听。
        var updateSelection = typeof(MainViewModel).GetMethod("OnItemPropertyChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<System.ComponentModel.PropertyChangedEventHandler>(tray);
        for (var i = 0; i < 150; i++)
        {
            var icon = new TrayIconItem { DisplayName = $"Test {i}", SubKeyName = $"id{i}", IsRunning = true };
            icon.PropertyChanged += updateSelection;
            tray.Icons.Add(icon);
            windows.Windows.Add(new WindowItem { Title = $"Window {i}" });
        }

        var view = new MainWindow(tray, windows) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        view.Width = view.MinWidth;
        view.Height = view.MinHeight;
        view.Show();
        tray.Stop();
        windows.Stop();
        Flush();
        Check(view, tray, windows);
        CheckShortcuts(view, tray, windows, Config);
        view.Hide();
        Shutdown();
    }

    private static void Check(MainWindow view, MainViewModel tray, WindowListViewModel windows)
    {
        var icon = tray.Icons[0];
        var row = Part<FrameworkElement>(view.IconList, "Row");
        var action = Part<Button>(view.IconList, "RowActionButton");
        var box = Part<CheckBox>(view.IconList, "RowCheckBox");
        Verify(view.BatchButton.IsVisible && view.ShowAllButton.IsVisible && view.HideAllButton.IsVisible &&
            !view.SelectAllButton.IsVisible && !box.IsVisible && action.IsVisible, "default toolbar and row");
        Verify(view.IconList.ItemContainerGenerator.ContainerFromIndex(149) == null, "tray rows are virtualized");
        Verify(Equals(action.Content, "隐藏"), "visible icon offers Hide");
        icon.IsHidden = true;
        Flush();
        Verify(Equals(action.Content, "显示"), "hidden icon offers Show");
        icon.IsHidden = false;
        Flush();

        // 空 HWND 会进入真实的定位失败分支，既能确认按钮/双击指向同一项，又不会操作 Shell。
        var failed = Loc.T("Core.Hide.LocateFailed", icon.DisplayName);
        Click(action);
        Verify(tray.StatusText == failed && !icon.IsSelected, "row action reaches its icon without selecting it");
        Verify(MouseDown(Part<Button>(view.IconList, "RowActionButton", 1), 2, UIElement.PreviewMouseLeftButtonDownEvent),
            "second button press is consumed before a reordered neighbour can be toggled");
        tray.StatusText = "";
        MouseDown(row, 1);
        Verify(!icon.IsSelected && tray.StatusText == "", "single click does not select in normal mode");
        MouseDown(row, 2);
        Verify(tray.StatusText == failed && !icon.IsSelected, "double click reaches the same icon");
        tray.StatusText = "";
        MouseDown(row, 1);
        MouseDown(Part<FrameworkElement>(view.IconList, "Row", 1), 2);
        Verify(tray.StatusText == "", "double click spanning two items does not toggle either item");

        Click(view.BatchButton);
        Verify(!action.IsVisible && box.IsVisible && !view.BatchButton.IsVisible &&
            !view.ShowAllButton.IsVisible && !view.HideAllButton.IsVisible, "batch controls replace individual actions");
        Verify(!view.ShowSelectedButton.IsEnabled && !view.HideSelectedButton.IsEnabled, "selection actions start disabled");
        tray.StatusText = "";
        MouseDown(row, 1);
        Verify(icon.IsSelected && box.IsChecked == true && tray.SelectedCount == 1 &&
            view.HideSelectedButton.IsEnabled, "single click enables batch actions immediately");
        MouseDown(row, 2);
        Verify(!icon.IsSelected && tray.StatusText == failed, "batch double click cancels the transient selection");
        Click(box);
        Verify(icon.IsSelected && tray.SelectedCount == 1, "checkbox updates the model and count");
        MouseDown(row, 1);
        MouseDown(row, 2);
        Verify(icon.IsSelected && tray.SelectedCount == 1, "double-click preserves an existing selection");
        // 恢复旧记录时可能在操作结束前处理新的输入。用同步通知模拟中途取消勾选。
        tray.StatusText = "";
        void ClearDuringToggle(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(tray.StatusText)) tray.ClearSelection();
        }
        tray.PropertyChanged += ClearDuringToggle;
        MouseDown(row, 1);
        MouseDown(row, 2);
        tray.PropertyChanged -= ClearDuringToggle;
        Verify(tray.StatusText == failed && !icon.IsSelected && tray.SelectedCount == 0,
            "a selection change during a toggle takes precedence over the previous selection");
        Click(box);
        Click(view.InvertButton);
        Verify(!icon.IsSelected && tray.SelectedCount == 149, "invert includes virtualized items");
        Click(view.ClearSelectionButton);
        Verify(tray.SelectedCount == 0, "clear selection");
        Click(view.SelectAllButton);
        Verify(tray.SelectedCount == 150 && view.SelectionSummary.Text == tray.SelectionSummary, "select all and count");
        Click(view.DoneButton);
        Verify(tray.SelectedCount == 0 && !box.IsVisible && action.IsVisible, "Done clears selection");
        CheckRecycling(view, tray);

        Loc.ApplyLanguage(Loc.English);
        Flush();
        action = Part<Button>(view.IconList, "RowActionButton");
        Verify(Equals(action.Content, "Hide"), "row action switches language");
        Click(view.BatchButton);
        Click(view.SelectAllButton);
        Verify(new[] { view.SelectAllButton, view.InvertButton, view.ClearSelectionButton, view.ShowSelectedButton,
            view.HideSelectedButton, view.DoneButton }.All(button =>
            {
                var left = button.TranslatePoint(default, view).X;
                return button.IsVisible && button.ActualWidth > 0 && left >= 0 &&
                    left + button.ActualWidth <= view.ActualWidth + 1;
            }), "English batch toolbar fits the minimum window width");
        Click(view.HideSelectedButton);
        Verify(tray.SelectedCount == 0 && !tray.Icons.Any(i => i.IsHidden), "invalid tray handles stay visible after batch hide");
        Click(view.SelectAllButton);
        Click(view.WindowSectionButton);
        Verify(view.BatchButton.IsVisible && tray.SelectedCount == 0 && view.WindowList.IsVisible &&
            !view.IconList.IsVisible, "changing sections leaves batch mode");
        Verify(view.WindowList.ItemContainerGenerator.ContainerFromIndex(149) == null, "window rows are virtualized");
        var item = windows.Windows[0];
        item.IsHidden = true;
        Flush();
        var restore = Part<Button>(view.WindowList, "RowActionButton");
        Verify(Equals(restore.Content, "Restore"), "hidden window offers Restore");
        Click(restore);
        Verify(!item.IsHidden, "restore targets the synthetic window");
        Click(view.BatchButton);
        Click(Part<CheckBox>(view.WindowList, "RowCheckBox"));
        Verify(windows.SelectedCount == 1 && view.SelectionSummary.Text == windows.SelectionSummary, "window checkbox updates count");
        item.IsHidden = true;
        var windowRow = Part<FrameworkElement>(view.WindowList, "Row");
        MouseDown(windowRow, 1);
        MouseDown(windowRow, 2);
        Verify(!item.IsHidden && item.IsSelected && windows.SelectedCount == 1, "double-click restores a window without clearing its selection");
        item.IsHidden = true;
        Click(view.ShowSelectedButton);
        Verify(!item.IsHidden && windows.SelectedCount == 0, "restore selected uses the window list");
        Click(view.SelectAllButton);
        var escape = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view),
            Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
        view.RaiseEvent(escape);
        Flush();
        Verify(escape.Handled && view.BatchButton.IsVisible && windows.SelectedCount == 0, "Escape exits batch mode");
        Click(view.BatchButton);
        Click(view.SelectAllButton);
        Verify(windows.SelectedCount == 150 && tray.SelectedCount == 0, "selection stays within the active section");
        Click(view.TraySectionButton);
        Verify(windows.SelectedCount == 0 && view.BatchButton.IsVisible, "returning to tray clears window selection");
    }

    private static void CheckShortcuts(MainWindow view, MainViewModel tray, WindowListViewModel windows, AppConfig config)
    {
        static HotkeyBinding Bind(Key key, int modifiers = HotkeyCapture.ModAlt | HotkeyCapture.ModShift)
            => new() { Modifiers = modifiers, VirtualKey = KeyInterop.VirtualKeyFromKey(key) };
        var list = view.ShortcutList;
        var summary = view.ShortcutSummary;
        Verify(list.Items.Count == 0 && list.ActualWidth == 0 && !summary.IsVisible,
            "unassigned tray shortcuts leave the status bar clear");
        config.Hotkeys[HotkeyActions.ToggleTrayIcons] = Bind(Key.I);
        tray.NotifyHotkeyChanged();
        Flush();
        Verify(list.Items.Count == 1 && list.Items[0] is FooterHotkeys.Shortcut { Label: "Toggle tray icons", Keys: "Alt+Shift+I" },
            "only assigned tray actions appear");
        config.Hotkeys[HotkeyActions.ShowMain] = Bind(Key.T);
        tray.NotifyHotkeyChanged();
        Flush();
        Verify(list.Items.Count == 2 && list.Items[0] is FooterHotkeys.Shortcut { Label: "Show main window", Keys: "Alt+Shift+T" },
            "show main window and toggle tray icons have distinct labels");
        Click(view.WindowSectionButton);
        Verify(list.Items.Count == 0 && !summary.IsVisible, "window hints exclude tray shortcuts");

        config.Hotkeys[HotkeyActions.ToggleHideWindow] = Bind(Key.D);
        config.Hotkeys[HotkeyActions.HideAllWindows] = Bind(Key.C);
        config.Hotkeys[HotkeyActions.RestoreAllWindows] = Bind(Key.X);
        windows.NotifyHotkeyChanged();
        foreach (var language in new[] { Loc.English, Loc.Chinese })
        {
            Loc.ApplyLanguage(language);
            windows.StatusText = Loc.T("Core.Window.Summary", 2, 0);
            Flush();
            var bottom = list.TranslatePoint(default, view).Y + list.ActualHeight;
            var right = list.TranslatePoint(default, view).X + list.ActualWidth;
            Verify(list.IsVisible && !summary.IsVisible && list.ActualHeight is > 0 and < 32 &&
                list.Items.Count == 3 && bottom <= view.ActualHeight && right <= view.ActualWidth &&
                view.StatusLabel.ActualWidth >= 200 &&
                ((FooterHotkeys.Shortcut)list.Items[0]).Label == Loc.T("Core.Hotkey.ToggleHideWindow"),
                $"{language} shortcuts fit on one line at minimum width alongside the status");
        }

        config.Hotkeys[HotkeyActions.ToggleHideWindow] = Bind(Key.MediaNextTrack, HotkeyCapture.AllModifiers);
        config.Hotkeys[HotkeyActions.HideAllWindows] = Bind(Key.MediaPreviousTrack, HotkeyCapture.AllModifiers);
        windows.NotifyHotkeyChanged();
        Flush();
        Verify(!list.IsVisible && summary.IsVisible && summary.Text == Loc.T("Core.Hotkey.Summary", 3) &&
            summary.ToolTip is string tip && tip.Contains("MediaPreviousTrack") && tip.Contains("Alt+Shift+X"),
            "long chords fold into a summary with all bindings in the tooltip");
        view.Width = 1150;
        Flush();
        Verify(list.IsVisible && !summary.IsVisible, "widening restores the full shortcut list");
        config.Hotkeys.Clear();
        windows.NotifyHotkeyChanged();
        Flush();
        Verify(list.Items.Count == 0 && list.ActualWidth == 0 && !summary.IsVisible,
            "clearing shortcuts immediately releases the entire footer");
    }

    private static void CheckRecycling(MainWindow view, MainViewModel tray)
    {
        var list = view.IconList;
        var scroller = (ScrollViewer)list.Template.FindName("ListScroller", list);
        var last = tray.Icons.Count - 1;
        tray.Icons[last].IsHidden = true;
        Click(view.BatchButton);
        Click(Part<CheckBox>(list, "RowCheckBox"));
        scroller.ScrollToBottom();
        Flush();
        var box = Part<CheckBox>(list, "RowCheckBox", last);
        Verify(list.ItemContainerGenerator.ContainerFromIndex(0) == null && box.IsChecked == false &&
            box.DataContext == tray.Icons[last], "recycled rows reflect the new item, not a previous checkmark");
        Click(box);
        Verify(tray.SelectedCount == 2 && tray.Icons[0].IsSelected && tray.Icons[last].IsSelected,
            "off-screen selections survive scrolling");
        Click(view.DoneButton);
        Verify(tray.SelectedCount == 0 && Equals(Part<Button>(list, "RowActionButton", last).Content, "显示"),
            "the last row shows its own action when leaving batch mode");
        tray.Icons[last].IsHidden = false;
        scroller.ScrollToTop();
        Flush();
        Verify(Equals(Part<Button>(list, "RowActionButton").Content, "隐藏") && !tray.Icons[0].IsSelected,
            "scrolling back restores the correct label and cleared selection");
    }

    private static T Part<T>(ItemsControl list, string name, int index = 0) where T : FrameworkElement
    {
        var container = (ContentPresenter)list.ItemContainerGenerator.ContainerFromIndex(index);
        return (T)container.ContentTemplate.FindName(name, container);
    }

    private static void Click(ButtonBase button)
    {
        if (!button.IsVisible || !button.IsEnabled) throw new Exception($"Unavailable button: {button.Name}");
        // 调用控件本身的点击逻辑（含 RadioButton/CheckBox 状态切换），不发送桌面输入。
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);
        Flush();
    }

    private static bool MouseDown(FrameworkElement row, int count, RoutedEvent? mouseEvent = null)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = mouseEvent ?? UIElement.MouseLeftButtonDownEvent };
        typeof(MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, count);
        row.RaiseEvent(args);
        Flush();
        return args.Handled;
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Verify(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
}
