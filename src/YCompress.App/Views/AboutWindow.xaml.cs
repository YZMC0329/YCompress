using System.Reflection;
using System.Windows;
using YCompress.Services;

namespace YCompress.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"版本 {version?.ToString(3) ?? "1.0.0"} · YZP 引擎 + 7-Zip 24.09";
        LicenseBox.Text = SevenZipLocator.LicenseText;
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        Logger.OpenLogFolder();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
