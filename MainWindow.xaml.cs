using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TrayHider.Models;
using TrayHider.Services;
using TrayHider.ViewModels;
using Application = System.Windows.Application;
using Size = System.Windows.Size;

namespace TrayHider;

public partial class MainWindow : Window
{
    private readonly MainViewModel _trayViewModel;
    private readonly WindowListViewModel _windowViewModel;

    public static readonly DependencyProperty IsBatchModeProperty =
        DependencyProperty.Register(nameof(IsBatchMode), typeof(bool), typeof(MainWindow));

    public bool IsBatchMode => (bool)GetValue(IsBatchModeProperty);

    private object? _firstClickItem;
    private bool _wasSelected;
    private SettingsWindow? _settingsWindow;
    private bool _reallyClosing;
    private bool _showingWindowSection;

    public MainWindow(MainViewModel trayViewModel, WindowListViewModel windowViewModel)
    {
        InitializeComponent();

        _trayViewModel = trayViewModel;
        _windowViewModel = windowViewModel;

        IconList.DataContext = trayViewModel;
        WindowList.DataContext = windowViewModel;
        SettingsButton.DataContext = (Application.Current as App)?.Updates;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        IsVisibleChanged += MainWindow_IsVisibleChanged;

        // 快捷键打到本软件自己的窗口上时，把主窗口收到托盘
        _windowViewModel.HideSelfRequested += (_, _) => MinimizeToTray();

        TraySectionButton.IsChecked = true;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        WindowChrome.Apply(this);
    }

    private void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) _firstClickItem = null;
        _trayViewModel.SetWindowVisible(IsVisible);
        _windowViewModel.SetWindowVisible(IsVisible);
    }

    // ---------------------------------------------------------------- 标题栏

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            return;
        }

        try
        {
            DragMove();
        }
        catch
        {
            // 快速双击时 DragMove 可能抛异常，忽略
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_reallyClosing) return;

        if (_trayViewModel.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            _trayViewModel.SetWindowVisible(false);
            _windowViewModel.SetWindowVisible(false);
            _trayViewModel.StatusText = Loc.T("Main.Status.MinimizedToTray");
            return;
        }

        RequestShutdown();
    }

    /// <summary>真正退出程序。</summary>
    public void RequestShutdown()
    {
        _reallyClosing = true;

        // 退出前把被隐藏的窗口恢复回去，绝不把用户的窗口留在隐藏态
        _windowViewModel.RestoreAllOnExit();
        _windowViewModel.Dispose();

        _trayViewModel.Dispose();
        Application.Current.Shutdown();
    }

    /// <summary>从托盘或快捷键唤出主窗口。</summary>
    public void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        if (_showingWindowSection)
        {
            _windowViewModel.Refresh();
        }
    }

    /// <summary>把主窗口收到系统托盘（程序与快捷键继续可用）。</summary>
    private void MinimizeToTray()
    {
        Hide();
        _trayViewModel.SetWindowVisible(false);
        _windowViewModel.SetWindowVisible(false);
        _trayViewModel.StatusText = Loc.T("Main.Status.MinimizedToTray");
    }

    // ---------------------------------------------------------------- 分区切换

    private void TraySection_Checked(object sender, RoutedEventArgs e) => ApplySection(showWindows: false);

    private void WindowSection_Checked(object sender, RoutedEventArgs e) => ApplySection(showWindows: true);

    private void ApplySection(bool showWindows)
    {
        if (showWindows != _showingWindowSection && IsBatchMode) SetBatchMode(false);
        _firstClickItem = null;
        _showingWindowSection = showWindows;
        DataContext = showWindows ? _windowViewModel : _trayViewModel;
        IconList.Visibility = showWindows ? Visibility.Collapsed : Visibility.Visible;
        WindowList.Visibility = showWindows ? Visibility.Visible : Visibility.Collapsed;
        if (showWindows) _windowViewModel.Refresh();
    }

    // ---------------------------------------------------------------- 批量管理

    private void Batch_Click(object sender, RoutedEventArgs e) => SetBatchMode(true);
    private void Done_Click(object sender, RoutedEventArgs e) => SetBatchMode(false);

    private void SetBatchMode(bool enabled)
    {
        var moveFocus = enabled ? BatchButton.IsKeyboardFocused : BatchBar.IsKeyboardFocusWithin;
        _firstClickItem = null;
        if (!enabled) ClearSelection();

        SetValue(IsBatchModeProperty, enabled);
        NormalBar.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        BatchBar.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (moveFocus) (enabled ? SelectAllButton : BatchButton).Focus();
    }

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (IsBatchMode && e.Key == Key.Escape)
        {
            SetBatchMode(false);
            BatchButton.Focus();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_showingWindowSection) _windowViewModel.SelectAll();
        else _trayViewModel.SelectAll();
    }

    private void Invert_Click(object sender, RoutedEventArgs e)
    {
        if (_showingWindowSection) _windowViewModel.InvertSelection();
        else _trayViewModel.InvertSelection();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e) => ClearSelection();

    private void ClearSelection()
    {
        if (_showingWindowSection) _windowViewModel.ClearSelection();
        else _trayViewModel.ClearSelection();
    }

    private void HideSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_showingWindowSection) _windowViewModel.ApplySelected();
        else _trayViewModel.ApplySelected();
    }

    private void ShowSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_showingWindowSection) _windowViewModel.RestoreSelected();
        else _trayViewModel.RestoreSelected();
    }

    private void HideAll_Click(object sender, RoutedEventArgs e)
    {
        var message = _showingWindowSection ? "Main.Confirm.HideAllWindows.Text" : "Main.Confirm.HideAllTray.Text";
        var result = System.Windows.MessageBox.Show(this, Loc.T(message),
            Loc.T("Main.Confirm.HideAllTray.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != System.Windows.MessageBoxResult.Yes) return;

        if (_showingWindowSection) _windowViewModel.HideAllWindows();
        else _trayViewModel.HideAll();
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e)
    {
        if (_showingWindowSection) _windowViewModel.RestoreAllWindows();
        else _trayViewModel.RestoreAll();
    }

    // ---------------------------------------------------------------- 列表交互

    private void RowAction_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // 第一次操作可能让列表立即重排，避免连击误操作移到原位置的另一行。
        if (e.ClickCount > 1) e.Handled = true;
    }

    private void RowAction_Click(object sender, RoutedEventArgs e)
    {
        if (!IsBatchMode && sender is FrameworkElement row) ToggleItem(row.DataContext);
    }

    private void ToggleItem(object item)
    {
        if (item is TrayIconItem tray) _trayViewModel.ToggleItem(tray);
        else if (item is WindowItem window) _windowViewModel.ToggleItem(window);
    }

    private void RowCheckBox_Click(object sender, RoutedEventArgs e)
    {
        // CheckBox 已通过 TwoWay 更新条目；窗口列表没有托盘项的勾选监听。
        if (_showingWindowSection) _windowViewModel.UpdateCounters();
    }

    private void Row_Click(object sender, MouseButtonEventArgs e)
    {
        // Button 和 CheckBox 会消费自己的鼠标事件；行只处理其余区域。
        if (sender is not FrameworkElement { DataContext: TrayIconItem or WindowItem } row) return;
        var item = row.DataContext;
        e.Handled = true;

        if (e.ClickCount == 1)
        {
            _firstClickItem = item;
            if (!IsBatchMode) return;

            // 首击立即生效，紧接着按“隐藏所选”时不会漏掉最后一项。
            _wasSelected = item is TrayIconItem tray ? tray.IsSelected : ((WindowItem)item).IsSelected;
            SetSelected(item, !_wasSelected);
        }
        else if (e.ClickCount == 2 && ReferenceEquals(item, _firstClickItem))
        {
            _firstClickItem = null;
            // 旧图标恢复时可能处理新的输入，先撤销首击的勾选，避免覆盖后续操作。
            if (IsBatchMode) SetSelected(item, _wasSelected);
            ToggleItem(item);
        }
    }

    private void SetSelected(object item, bool selected)
    {
        if (item is TrayIconItem tray) tray.IsSelected = selected;
        else if (item is WindowItem window)
        {
            window.IsSelected = selected;
            _windowViewModel.UpdateCounters();
        }
    }

    // ---------------------------------------------------------------- 设置

    internal bool TryCaptureRegisteredHotkey(int modifiers, int virtualKey)
        => _settingsWindow?.TryCaptureRegisteredHotkey(modifiers, virtualKey) == true;

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_trayViewModel, this) { Owner = this };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (SettingsButton.DataContext is UpdateViewModel { ShowBadge: true }) _settingsWindow.ShowUpdates();
        if (_settingsWindow.IsLoaded) _settingsWindow.Activate();
        else _settingsWindow.Show();
    }
}

/// <summary>状态栏保留操作结果的空间。快捷键整行放不下时，切换到带完整提示的摘要。</summary>
internal sealed class FooterPanel : System.Windows.Controls.Panel
{
    private const double MinimumStatusWidth = 224;

    protected override Size MeasureOverride(Size available)
    {
        var status = InternalChildren[0];
        var shortcuts = InternalChildren[1];
        var summary = InternalChildren[2];
        shortcuts.Measure(new Size(double.PositiveInfinity, available.Height));
        var fits = shortcuts.DesiredSize.Width + MinimumStatusWidth <= available.Width;
        shortcuts.Visibility = fits ? Visibility.Visible : Visibility.Hidden;
        summary.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
        if (!fits) summary.Measure(available);
        var hint = fits ? shortcuts : summary;
        status.Measure(new Size(Math.Max(0, available.Width - hint.DesiredSize.Width), available.Height));
        return new Size(status.DesiredSize.Width + hint.DesiredSize.Width,
            Math.Max(status.DesiredSize.Height, hint.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var hint = InternalChildren[1].Visibility == Visibility.Visible ? InternalChildren[1] : InternalChildren[2];
        var left = Math.Max(0, size.Width - hint.DesiredSize.Width);
        InternalChildren[0].Arrange(new Rect(0, 0, left, size.Height));
        hint.Arrange(new Rect(left, 0, hint.DesiredSize.Width, size.Height));
        return size;
    }
}
