using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TrayHider.Services;

// #7：窗口句柄和 WPF 视觉树都可能正常，必须在 DWM 合成之后检查实际颜色。
internal static class WindowChromeChecks
{
    public static void Run()
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Width = 160, Height = 100,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            Background = System.Windows.Media.Brushes.White
        };
        window.Loaded += (_, _) => WindowChrome.Apply(window);
        try
        {
            CheckClient(window, "initial show");
            window.Hide();
            CheckClient(window, "restore");
        }
        finally { window.Close(); }
    }

    private static void CheckClient(Window window, string stage)
    {
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var hwnd = new WindowInteropHelper(window).Handle;
        var origin = window.PointToScreen(new System.Windows.Point());
        const int x = 60, y = 40;
        const int blue = 0xB85F00; // COLORREF 采用 0x00BBGGRR，对应浅色主题的 #005FB8。
        var client = GetDC(hwnd);
        var screen = GetDC(IntPtr.Zero);
        try
        {
            if (client == IntPtr.Zero || screen == IntPtr.Zero)
                throw new Exception("Window checks require an interactive Windows desktop.");

            // 显示动画和恢复时的 WPF 重绘都可能覆盖测试像素，给合成器留出几帧时间。
            var deadline = Environment.TickCount64 + 1500;
            int actual;
            do
            {
                // GDI 只写 RGB，模拟客户区的 alpha 通道丢失。整窗玻璃会让背景色叠加到蓝色上。
                if (SetPixel(client, x, y, blue) != blue)
                    throw new Exception("Could not draw the test pixel.");
                Marshal.ThrowExceptionForHR(DwmFlush());
                actual = GetPixel(screen, (int)origin.X + x, (int)origin.Y + y);
                if (actual == -1) throw new Exception("Could not read the desktop pixel.");
                if (GetPixel(client, x, y) == blue && MatchesColor(actual, blue))
                {
                    Console.WriteLine($"PASS {stage}: client RGB survives composition.");
                    return;
                }
            } while (Environment.TickCount64 < deadline);
            throw new Exception($"FAIL {stage}: expected COLORREF {blue:X6}, got {actual:X6}.");
        }
        finally
        {
            if (client != IntPtr.Zero) ReleaseDC(hwnd, client);
            if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
        }
    }

    // 允许显示器色彩管理产生小幅偏差。
    private static bool MatchesColor(int actual, int expected)
    {
        for (var shift = 0; shift < 24; shift += 8)
            if (Math.Abs(((actual >> shift) & 255) - ((expected >> shift) & 255)) > 8)
                return false;
        return true;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetPixel(IntPtr dc, int x, int y, int color);
    [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
