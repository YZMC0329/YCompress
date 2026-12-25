using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YCompress.Services;

public static class WindowThemeHelper
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int dark = string.Equals(ThemeManager.CurrentTheme, "Dark", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            int result = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            if (result != 0)
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
        }
        catch
        {
            // 旧版 Windows 不支持暗色标题栏时忽略
        }
    }

    public static void ApplyToAllWindows()
    {
        var app = Application.Current;
        if (app == null) return;
        foreach (Window window in app.Windows)
            Apply(window);
    }
}
