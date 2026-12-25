using System.Windows;
using Microsoft.Win32;

namespace YCompress.Services;

public static class ThemeManager
{
    public static string CurrentTheme { get; private set; } = "Light";

    public static void Apply(string theme)
    {
        var actual = ResolveTheme(theme);
        CurrentTheme = actual;
        var app = Application.Current;
        if (app == null) return;

        var dicts = app.Resources.MergedDictionaries;
        ResourceDictionary? old = null;
        foreach (var d in dicts)
        {
            var src = d.Source?.OriginalString ?? "";
            if (src.Contains("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                src.Contains("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                old = d;
                break;
            }
        }

        var replacement = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{actual}.xaml", UriKind.Absolute)
        };

        if (old != null)
        {
            int index = dicts.IndexOf(old);
            dicts[index] = replacement;
        }
        else
        {
            dicts.Insert(0, replacement);
        }

        WindowThemeHelper.ApplyToAllWindows();
    }

    public static string ResolveTheme(string theme)
    {
        if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)) return "Light";
        if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase)) return "Dark";
        return IsSystemDark() ? "Dark" : "Light";
    }

    public static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i == 0;
        }
        catch
        {
            // ignore
        }
        return false;
    }
}
