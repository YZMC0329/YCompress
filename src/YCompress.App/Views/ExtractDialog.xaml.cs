using System.Windows;
using Microsoft.Win32;
using YCompress.Models;

namespace YCompress.Views;

public sealed record OverwriteOption(OverwritePolicy Value, string Label);

public partial class ExtractDialog : Window
{
    private readonly string _archivePath;
    private readonly string _archiveDirectory;
    private readonly string _sameNameTarget;
    private readonly ArchiveInfo _info;
    private readonly AppSettings _settings;
    private bool _initialized;

    public ExtractDialog(
        string archivePath,
        ArchiveInfo info,
        int selectedCount,
        int totalCount,
        AppSettings settings,
        Window? owner = null)
    {
        InitializeComponent();

        _archivePath = archivePath;
        _info = info;
        _settings = settings;
        _archiveDirectory = Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory;
        _sameNameTarget = Path.Combine(_archiveDirectory, FormatUtil.GetArchiveBaseName(archivePath));

        if (owner != null && !ReferenceEquals(owner, this))
            Owner = owner;

        ArchiveNameText.Text = Path.GetFileName(archivePath);
        CurrentFolderText.Text = _archiveDirectory;
        SameNameText.Text = _sameNameTarget;

        OverwriteCombo.ItemsSource = Enum.GetValues<OverwritePolicy>()
            .Select(p => new OverwriteOption(p, p.DisplayName()))
            .ToList();
        OverwriteCombo.SelectedValue = settings.DefaultOverwritePolicy;

        OpenFolderCheck.IsChecked = settings.OpenFolderAfterExtract;

        if (selectedCount > 0 && selectedCount < totalCount)
        {
            SelectedOnlyCheck.Visibility = Visibility.Visible;
            SelectedOnlyCheck.Content = $"仅解压选中的条目（{selectedCount:N0} / {totalCount:N0}）";
            SelectedOnlyCheck.IsChecked = true;
        }

        var targetMode = settings.DefaultTargetMode;
        var custom = string.IsNullOrWhiteSpace(settings.LastOutputDir)
            ? _archiveDirectory
            : settings.LastOutputDir;

        _initialized = false;
        switch (targetMode)
        {
            case TargetMode.CurrentFolder:
                CurrentFolderRadio.IsChecked = true;
                TargetBox.Text = _archiveDirectory;
                break;
            case TargetMode.Custom:
                CustomRadio.IsChecked = true;
                TargetBox.Text = custom;
                break;
            default:
                SameNameRadio.IsChecked = true;
                TargetBox.Text = _sameNameTarget;
                break;
        }
        _initialized = true;

        UpdateTargetEnabled();
        UpdateSummary(selectedCount, totalCount);
        Loaded += (_, _) =>
        {
            TargetBox.Focus();
            TargetBox.SelectAll();
        };
    }

    public ExtractOptions Options { get; private set; } = new();

    private void TargetMode_Checked(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;

        if (ReferenceEquals(sender, CurrentFolderRadio))
            TargetBox.Text = _archiveDirectory;
        else if (ReferenceEquals(sender, SameNameRadio))
            TargetBox.Text = _sameNameTarget;

        UpdateTargetEnabled();
        UpdatePreview();
    }

    private void UpdateTargetEnabled()
    {
        bool custom = CustomRadio.IsChecked == true;
        TargetBox.IsEnabled = custom;
        TargetBox.Opacity = custom ? 1 : 0.75;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择解压位置",
            Multiselect = false
        };

        try
        {
            var current = FormatUtil.CleanPath(TargetBox.Text);
            if (Directory.Exists(current)) dialog.InitialDirectory = current;
            else if (Directory.Exists(_archiveDirectory)) dialog.InitialDirectory = _archiveDirectory;
        }
        catch
        {
            // ignore
        }

        if (dialog.ShowDialog(this) != true) return;
        CustomRadio.IsChecked = true;
        TargetBox.Text = dialog.FolderName;
        UpdateTargetEnabled();
        UpdatePreview();
    }

    private void UpdateSummary(int selectedCount, int totalCount)
    {
        var selected = SelectedOnlyCheck.Visibility == Visibility.Visible && SelectedOnlyCheck.IsChecked == true
            ? $" · 仅解压 {selectedCount:N0} 项"
            : "";
        SummaryText.Text = $"{_info.EntryCount:N0} 个条目 · {_info.SizeText}{selected}";
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        try
        {
            var target = FormatUtil.CleanPath(TargetBox.Text);
            TargetPreviewText.Text = string.IsNullOrWhiteSpace(target) ? "" : "目标：" + target;
        }
        catch
        {
            TargetPreviewText.Text = "";
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        var target = TargetBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            ShowError("请选择解压位置。");
            return;
        }

        string full;
        try
        {
            full = Path.GetFullPath(target);
        }
        catch (Exception ex)
        {
            ShowError("解压位置无效：" + ex.Message);
            return;
        }

        if (File.Exists(full))
        {
            ShowError("目标路径是一个文件，请选择一个文件夹。");
            return;
        }

        if (string.Equals(full.TrimEnd('\\'), _archivePath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            ShowError("解压位置不能是压缩包本身。");
            return;
        }

        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) &&
            string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            ShowError("请不要直接解压到磁盘根目录，请新建或选择一个文件夹。");
            return;
        }

        var policy = OverwriteCombo.SelectedValue is OverwritePolicy p
            ? p
            : _settings.DefaultOverwritePolicy;

        Options = new ExtractOptions
        {
            TargetDirectory = full,
            Overwrite = policy,
            Password = string.IsNullOrEmpty(PasswordBox.Password) ? null : PasswordBox.Password,
            SelectedOnly = SelectedOnlyCheck.Visibility == Visibility.Visible &&
                           SelectedOnlyCheck.IsChecked == true,
            OpenFolderAfter = OpenFolderCheck.IsChecked == true
        };

        DialogResult = true;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
