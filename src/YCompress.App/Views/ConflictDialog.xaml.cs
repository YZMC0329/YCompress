using System.Windows;
using YCompress.Models;
using YCompress.Services;

namespace YCompress.Views;

public partial class ConflictDialog : Window
{
    public ConflictDialog(ConflictScanResult conflicts)
    {
        InitializeComponent();

        SummaryText.Text = $"目标文件夹中已有 {conflicts.Count:N0} 个同名文件或文件夹。请选择处理方式：";

        var samples = new List<string>(conflicts.Samples);
        if (conflicts.Truncated)
            samples.Add($"… 还有更多（共 {conflicts.Count:N0} 个）");
        ConflictList.ItemsSource = samples;

        RenameRadio.IsChecked = true;
    }

    public OverwritePolicy Policy { get; private set; } = OverwritePolicy.Rename;

    public static OverwritePolicy? Ask(Window? owner, ConflictScanResult conflicts)
    {
        var dialog = new ConflictDialog(conflicts);
        if (owner != null && !ReferenceEquals(owner, dialog))
            dialog.Owner = owner;
        return dialog.ShowDialog() == true ? dialog.Policy : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (OverwriteRadio.IsChecked == true) Policy = OverwritePolicy.Overwrite;
        else if (SkipRadio.IsChecked == true) Policy = OverwritePolicy.Skip;
        else Policy = OverwritePolicy.Rename;

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
