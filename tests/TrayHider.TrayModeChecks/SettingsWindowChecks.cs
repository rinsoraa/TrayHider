using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayHider;
using TrayHider.Converters;
using TrayHider.Interop;
using TrayHider.Services;
using TrayHider.Services.Updates;
using TrayHider.ViewModels;
using Button = System.Windows.Controls.Button;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;

// 不调用 App.OnStartup。配置只存在内存中，模拟 RegisterHotKey / UnregisterHotKey。
internal sealed class SettingsWindowChecks : App
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Dictionary<int, HotkeyBinding> _registered = new();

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
        // 用 B 模拟其他程序已占用的组合。
        var manager = new GlobalHotkeyManager((id, binding) => binding.VirtualKey != 'B' &&
            _registered.TryAdd(id, binding), _registered.Remove);
        typeof(App).GetField("_hotkeys", Private)!.SetValue(this, manager);
        Verify(manager.RegisterConfigured(Config).Count == 0 && _registered.Count == 0,
            "a fresh configuration does not register any global shortcut");

        using var tray = new MainViewModel(Config, new TrayIconReader($@"Software\TrayHider.UI-{Guid.NewGuid():N}"));
        using var windows = new WindowListViewModel(Config, tray);
        typeof(App).GetField("_windowViewModel", Private)!.SetValue(this, windows);
        var main = new MainWindow(tray, windows);
        var view = new SettingsWindow(tray, main)
        {
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = SystemParameters.VirtualScreenLeft - 1200, Top = SystemParameters.VirtualScreenTop
        };
        view.Show();
        Flush();
        Click(view.HotkeysTab);
        CheckEditor(view);
        CheckUpdates(main, view);
        view.Close();
        Shutdown();
    }

    // 只注入下载结果，不访问网络、不启动安装进程，也不隐藏或恢复桌面上的窗口。
    private void CheckUpdates(MainWindow main, SettingsWindow view)
    {
        var hidden = true;
        var attempts = 0;
        using var unsupported = new UpdateViewModel(Config, () => false, (_, _) => Task.FromResult(false),
            new UpdateBuild("1.3.3", "Dev", "", "test.exe"));
        view.UpdatesSection.DataContext = unsupported;
        view.UpdatesSection.Visibility = Visibility.Visible;
        view.ShowUpdates();
        Flush();
        Verify(!view.CheckUpdatesButton.IsEnabled && !view.AutoCheckUpdatesToggle.IsEnabled &&
            !view.IncludePrereleaseToggle.IsEnabled, "a development build disables all update controls");

        using var updates = new UpdateViewModel(Config, () => hidden, (_, _) => { attempts++; return Task.FromResult(false); },
            new UpdateBuild("1.3.3", "Lite", "test", "TrayHider.exe"), () => new HttpClient(new MissingRelease()));
        main.SettingsButton.DataContext = updates;
        view.UpdatesSection.DataContext = updates;
        Flush();
        Verify(view.AdvancedTab.IsChecked == true && view.CheckUpdatesButton.IsVisible &&
            Equals(view.CheckUpdatesButton.Content, "Check for updates") &&
            view.CurrentUpdateVersion.Text.Contains(updates.CurrentVersion) &&
            view.CurrentUpdateVersion.Text.Contains(updates.Flavor) && !view.UpdateOffer.IsVisible &&
            main.UpdateBadge.Visibility == Visibility.Collapsed, "the update card shows this build without a notification");
        var automatic = updates.AutoCheck;
        var preview = updates.IncludePrerelease;
        Click(view.AutoCheckUpdatesToggle);
        Click(view.IncludePrereleaseToggle);
        Verify(updates.AutoCheck != automatic && updates.IncludePrerelease != preview,
            "automatic checks and preview opt-in use the settings model");

        var notes = string.Join("\n", Enumerable.Repeat("本地测试说明 / Release notes", 20));
        var offer = new UpdateOffer("99.0.0", notes, "Lite", "test.zip", 1048576, "", [], []);
        SetState("_offer", offer);
        Verify(main.UpdateBadge.Visibility == Visibility.Visible && view.UpdateNotes.Text == notes &&
            view.OfferedUpdateVersion.Text.Contains("v99.0.0") && view.DownloadUpdateButton.IsVisible &&
            view.SkipUpdateButton.IsVisible && view.LaterUpdateButton.IsVisible &&
            !view.InstallUpdateButton.IsVisible && view.UpdateOffer.ActualHeight < 320,
            "a new version has a settings badge, bounded notes and an explicit download");
        SetState("_downloading", true);
        Verify(view.CancelUpdateButton.IsVisible && !view.DownloadUpdateButton.IsVisible &&
            !view.IncludePrereleaseToggle.IsEnabled && !view.InstallUpdateButton.IsVisible,
            "a download can be cancelled without changing the update channel");
        SetState("_downloading", false);
        SetState("_directory", System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        Verify(view.InstallUpdateButton.IsVisible && !view.InstallUpdateButton.IsEnabled &&
            view.UpdateBlockedHint.IsVisible && !view.CancelUpdateButton.IsVisible && attempts == 0,
            "a ready package cannot trigger a restart while a window is hidden");
        Loc.ApplyLanguage(Loc.Chinese);
        Flush();
        Verify(Equals(view.InstallUpdateButton.Content, "重启并更新") &&
            view.UpdateBlockedHint.Text.Contains("隐藏") && !view.InstallUpdateButton.IsEnabled,
            "switching languages preserves the blocked state and translates its explanation");
        hidden = false;
        updates.HiddenWindowsChanged();
        Flush();
        Verify(view.InstallUpdateButton.IsEnabled && !view.UpdateBlockedHint.IsVisible && attempts == 0,
            "restoring the last window enables installation without starting it");
        Click(view.InstallUpdateButton);
        Verify(attempts == 1 && view.InstallUpdateButton.IsEnabled && view.InstallUpdateButton.IsVisible,
            "a failed launch leaves an explicit retry available");
        Click(view.LaterUpdateButton);
        Verify(main.UpdateBadge.Visibility == Visibility.Collapsed && !view.LaterUpdateButton.IsVisible &&
            view.InstallUpdateButton.IsVisible, "Later dismisses only the reminder and keeps the downloaded package");
        Click(view.SkipUpdateButton);
        Verify(main.UpdateBadge.Visibility == Visibility.Collapsed && !view.UpdateOffer.IsVisible &&
            view.CheckUpdatesButton.IsVisible, "Skip dismisses the offer and leaves manual checking available");
        Click(view.CheckUpdatesButton);
        Verify(view.CheckUpdatesButton.IsEnabled && !view.UpdateOffer.IsVisible &&
            view.UpdateStatus.Text == Loc.T("UpdateStatus.CheckFailed") && !view.UpdateStatus.Text.StartsWith("UpdateStatus."),
            "an HTTP 404 shows a localized failure and allows another check");

        void SetState(string name, object value)
        {
            typeof(UpdateViewModel).GetField(name, Private)!.SetValue(updates, value);
            view.UpdatesSection.DataContext = main.SettingsButton.DataContext = null;
            view.UpdatesSection.DataContext = main.SettingsButton.DataContext = updates;
            Flush();
        }
    }

    private sealed class MissingRelease : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private void CheckEditor(SettingsWindow view)
    {
        const string empty = "点击设置快捷键";
        const string recording = "按键盘设置快捷键";
        var list = view.HotkeyList;
        Verify(list.Items.Count == HotkeyActions.All.Length && list.Items.Cast<HotkeyRowViewModel>()
            .Select(row => row.Action).SequenceEqual(HotkeyActions.All), "each action has one row");
        Verify(Enumerable.Range(0, list.Items.Count).All(i =>
            CountButtons(list.ItemContainerGenerator.ContainerFromIndex(i)) == 1 &&
            Equals(Editor(list, i).Content, empty)), "each unassigned row has a single setup button");

        var button = Editor(list, 0);
        var row = (HotkeyRowViewModel)button.DataContext;
        var clear = (Border)button.Template.FindName("ClearArea", button);
        var label = (TextBlock)button.Template.FindName("Label", button);
        Verify(!row.HasHotkey && !clear.IsVisible && label.Text == empty, "an empty editor only shows the setup prompt");
        Click(button);
        Verify(row.IsRecording && label.Text == recording && !clear.IsVisible,
            "the same button prompts for keyboard input");
        Apply(view, row, 0, 'A');
        Verify(!string.IsNullOrWhiteSpace(view.HotkeyError.Text) && !row.IsRecording &&
            label.Text == empty && _registered.Count == 0, "a lone letter does not take over a system key");
        Click(button);
        Apply(view, row, HotkeyCapture.ModCtrl | HotkeyCapture.ModAlt, 'A');
        Verify(!row.IsRecording && row.HasHotkey && !clear.IsVisible && Matches(button, "Ctrl+Alt+A") &&
            _registered.Count == 1 && _registered.Values.Single().VirtualKey == 'A',
            "the editor shows the saved shortcut and hides its clear affordance at rest");
        var clearLeft = clear.TranslatePoint(default, button).X;
        Verify(label.Text == row.ButtonText && label.ActualWidth > 0 && clear.ActualWidth > 0 &&
            label.TranslatePoint(default, button).X + label.ActualWidth <= clearLeft + 1 &&
            clearLeft + clear.ActualWidth <= button.ActualWidth + 1,
            "the shortcut label leaves space for the clear target inside the right edge");

        Click(button);
        Verify(row.IsRecording && Equals(button.Content, recording), "clicking a shortcut starts editing it");
        var escape = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view),
            Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        button.RaiseEvent(escape);
        Flush();
        Verify(escape.Handled && !row.IsRecording && Matches(button, "Ctrl+Alt+A") &&
            Config.GetHotkey(row.Action).VirtualKey == 'A', "Escape restores the previous shortcut");

        Click(button);
        Apply(view, row, HotkeyCapture.ModCtrl | HotkeyCapture.ModAlt, 'B');
        Verify(view.HotkeyError.IsVisible && !string.IsNullOrWhiteSpace(view.HotkeyError.Text) &&
            !row.IsRecording && Matches(button, "Ctrl+Alt+A") && Config.GetHotkey(row.Action).VirtualKey == 'A' &&
            _registered.Values.Single().VirtualKey == 'A', "a registration conflict preserves the previous shortcut");
        Click(button);
        Verify(string.IsNullOrEmpty(view.HotkeyError.Text), "a new recording dismisses the previous error");
        Apply(view, row, HotkeyCapture.ModAlt | HotkeyCapture.ModShift, 'D');
        Verify(Matches(button, "Alt+Shift+D") && _registered.Count == 1 &&
            _registered.Values.Single().VirtualKey == 'D', "editing replaces the previous registration");
        Click(button);
        var second = Editor(list, 1);
        Click(second);
        Verify(!row.IsRecording && Matches(button, "Alt+Shift+D") && Equals(second.Content, recording),
            "only one row can record at a time");
        Apply(view, (HotkeyRowViewModel)second.DataContext, HotkeyCapture.ModAlt | HotkeyCapture.ModShift, 'D');
        Verify(!string.IsNullOrWhiteSpace(view.HotkeyError.Text) && Equals(second.Content, empty) &&
            Matches(button, "Alt+Shift+D") && _registered.Count == 1, "duplicate shortcuts cannot replace another action");
        Click(second);
        Click(view.GeneralTab);
        Click(view.HotkeysTab);
        Verify(Equals(Editor(list, 1).Content, empty) && !view.TryCaptureRegisteredHotkey(
            HotkeyCapture.ModAlt | HotkeyCapture.ModShift, 'D'), "switching tabs cancels capture");

        button = Editor(list, 0);
        row = (HotkeyRowViewModel)button.DataContext;
        typeof(SettingsWindow).GetMethod("ClearHotkey", Private)!.Invoke(view, new object[] { row });
        Flush();
        Verify(Equals(button.Content, empty) && !row.HasHotkey && !row.IsRecording &&
            _registered.Count == 0 && Config.GetHotkey(row.Action).IsUnassigned,
            "clearing unregisters the shortcut and restores the setup prompt");
        Click(button);
        Apply(view, row, HotkeyCapture.ModCtrl | HotkeyCapture.ModWin, 'T');
        Loc.ApplyLanguage(Loc.English);
        Flush();
        Verify(Matches(Editor(list, 0), "Ctrl+Win+T") && _registered.Count == 1 &&
            Equals(Editor(list, 1).Content, Loc.T("Hotkey.Button.Set")) &&
            !Equals(Editor(list, 1).Content, empty), "language changes preserve existing Win combinations");
    }

    // 直接提供组合，不向桌面发送输入，仍走实际校验、注册、配置更新及绑定刷新。
    private static void Apply(SettingsWindow view, HotkeyRowViewModel row, int modifiers, int key)
    {
        typeof(SettingsWindow).GetMethod("TryApplyCandidate", Private)!.Invoke(view, new object[] { row, modifiers, key });
        Flush();
    }

    private static Button Editor(ItemsControl list, int index)
    {
        var container = (ContentPresenter)list.ItemContainerGenerator.ContainerFromIndex(index);
        return (Button)container.ContentTemplate.FindName("HotkeyButton", container);
    }

    private static int CountButtons(DependencyObject element)
    {
        var count = element is ButtonBase ? 1 : 0;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            count += CountButtons(VisualTreeHelper.GetChild(element, i));
        return count;
    }

    private static bool Matches(Button button, string shortcut) => button.Content?.ToString()?.Replace(" ", "") == shortcut;

    private static void Click(ButtonBase button)
    {
        if (!button.IsVisible || !button.IsEnabled) throw new Exception($"Unavailable button: {button.Name}");
        typeof(ButtonBase).GetMethod("OnClick", Private)!.Invoke(button, null);
        Flush();
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Verify(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
}
