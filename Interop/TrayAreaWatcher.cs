using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Threading;

namespace TrayHider.Interop;

/// <summary>监听 Explorer 任务栏和溢出面板的新增项。UI Automation 的订阅和退订在同一个 MTA 线程完成。</summary>
internal sealed class TrayAreaWatcher(Dispatcher dispatcher, Action iconsAdded) : IDisposable
{
    private readonly object _gate = new();
    private bool _updateRequested;
    private Thread? _worker;
    private volatile bool _enabled;
    private volatile bool _disposed;
    private int _queued;

    // 在 UI 线程调用。沿用现有刷新/守护时机，以便 Explorer 重启后换到新的窗口。
    public void Update(bool enabled)
    {
        if (_disposed || (!enabled && !_enabled)) return;
        _enabled = enabled;
        if (_worker == null)
        {
            _worker = new Thread(Watch) { IsBackground = true, Name = "TrayHider.TrayAreaWatcher" };
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
        }
        lock (_gate)
        {
            _updateRequested = true;
            Monitor.Pulse(_gate);
        }
    }

    private void Watch()
    {
        var subscriptions = new Dictionary<IntPtr, AutomationElement>();
        try
        {
            while (true)
            {
                lock (_gate)
                {
                    while (!_updateRequested && !_disposed) Monitor.Wait(_gate);
                    if (_disposed) break;
                    _updateRequested = false;
                }
                var taskbar = _enabled ? NativeMethods.FindWindow("Shell_TrayWnd", null) : IntPtr.Zero;
                var overflow = taskbar == IntPtr.Zero ? IntPtr.Zero : NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
                if (overflow != IntPtr.Zero && TrayIconController.GetWindowProcessId(overflow) != TrayIconController.GetWindowProcessId(taskbar))
                    overflow = IntPtr.Zero;

                foreach (var hwnd in subscriptions.Keys.ToArray())
                {
                    if (hwnd == taskbar || hwnd == overflow) continue;
                    Unsubscribe(subscriptions[hwnd]);
                    subscriptions.Remove(hwnd);
                }

                foreach (var hwnd in new[] { taskbar, overflow })
                {
                    if (hwnd == IntPtr.Zero || subscriptions.ContainsKey(hwnd)) continue;
                    try
                    {
                        var root = AutomationElement.FromHandle(hwnd);
                        Automation.AddStructureChangedEventHandler(root, TreeScope.Subtree, OnStructureChanged);
                        subscriptions.Add(hwnd, root);
                    }
                    catch (Exception ex) when (IsUnavailable(ex)) { } // Shell 换窗口时由现有守护重试
                }
            }
        }
        finally
        {
            foreach (var root in subscriptions.Values) Unsubscribe(root);
        }
    }

    private void Unsubscribe(AutomationElement root)
    {
        try { Automation.RemoveStructureChangedEventHandler(root, OnStructureChanged); }
        catch (Exception ex) when (IsUnavailable(ex)) { }
    }

    private static bool IsUnavailable(Exception ex) =>
        ex is ElementNotAvailableException or COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private void OnStructureChanged(object sender, StructureChangedEventArgs e)
    {
        if (!_enabled || _disposed || e.StructureChangeType is not (StructureChangeType.ChildAdded or StructureChangeType.ChildrenBulkAdded))
            return;
        if (Interlocked.Exchange(ref _queued, 1) != 0) return;
        dispatcher.InvokeAsync(() =>
        {
            Interlocked.Exchange(ref _queued, 0);
            if (_enabled && !_disposed) iconsAdded();
        }, DispatcherPriority.Background);
    }

    public void Dispose()
    {
        if (_disposed) return;
        lock (_gate)
        {
            _disposed = true;
            Monitor.Pulse(_gate);
        }
    }
}
