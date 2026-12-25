using System.Windows;
using System.Windows.Controls;
using YCompress.Models;
using YCompress.Services;

namespace YCompress.Views;

public sealed record SettingsOption(string Value, string Label);

public sealed record SettingsEncodingOption(NameEncoding Value, string Label);

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<SettingsOption> _themes;
    private readonly List<SettingsOption> _targetModes;
    private readonly List<OverwriteOption> _overwriteOptions;
    private readonly List<SettingsEncodingOption> _encodings;
    private readonly List<CreateFormatOption> _formats;
    private readonly List<CompressionLevelOption> _levels;
    private readonly List<SettingsOption> _logLevels;
    private bool _initializing = true;

    public SettingsWindow(AppSettings settings, Window? owner = null)
    {
        InitializeComponent();
        _settings = settings.Clone();

        if (owner != null && !ReferenceEquals(owner, this))
            Owner = owner;

        _themes = new List<SettingsOption>
        {
            new("System", "跟随系统"),
            new("Light", "浅色"),
            new("Dark", "深色")
        };
        _targetModes = new List<SettingsOption>
        {
            new(nameof(TargetMode.CurrentFolder), "当前文件夹"),
            new(nameof(TargetMode.SameNameFolder), "同名文件夹"),
            new(nameof(TargetMode.Custom), "指定文件夹（记住上次）")
        };
        _overwriteOptions = Enum.GetValues<OverwritePolicy>()
            .Select(p => new OverwriteOption(p, p.DisplayName()))
            .ToList();
        _encodings = Enum.GetValues<NameEncoding>()
            .Select(e => new SettingsEncodingOption(e, e.DisplayName()))
            .ToList();
        _formats = new List<CreateFormatOption>
        {
            new(ArchiveFormat.Zip, "ZIP（兼容性最好）", ".zip"),
            new(ArchiveFormat.Yzp, "YZP（Y压缩专属）", ".yzp"),
            new(ArchiveFormat.SevenZip, "7Z（压缩率更高）", ".7z"),
            new(ArchiveFormat.Tar, "TAR（仅打包）", ".tar"),
            new(ArchiveFormat.TarGz, "TAR.GZ（Linux 常用）", ".tar.gz")
        };
        _levels = new List<CompressionLevelOption>
        {
            new(0, "0 · 仅存储"),
            new(1, "1 · 极速"),
            new(3, "3 · 快速"),
            new(5, "5 · 标准"),
            new(7, "7 · 较高"),
            new(9, "9 · 极限")
        };
        _logLevels = new List<SettingsOption>
        {
            new("Debug", "调试（记录最详细）"),
            new("Info", "信息（推荐）"),
            new("Warn", "警告"),
            new("Error", "错误")
        };

        ThemeCombo.ItemsSource = _themes;
        ThemeCombo.SelectedItem = _themes.FirstOrDefault(o =>
            string.Equals(o.Value, _settings.Theme, StringComparison.OrdinalIgnoreCase)) ?? _themes[0];

        TargetModeCombo.ItemsSource = _targetModes;
        TargetModeCombo.SelectedItem = _targetModes.FirstOrDefault(o =>
            string.Equals(o.Value, _settings.DefaultTarget, StringComparison.OrdinalIgnoreCase)) ?? _targetModes[1];

        OverwriteCombo.ItemsSource = _overwriteOptions;
        OverwriteCombo.SelectedItem = _overwriteOptions.FirstOrDefault(o =>
            o.Value == _settings.DefaultOverwritePolicy) ?? _overwriteOptions[0];

        EncodingCombo.ItemsSource = _encodings;
        EncodingCombo.SelectedItem = _encodings.FirstOrDefault(o =>
            o.Value == _settings.DefaultNameEncoding) ?? _encodings[0];

        CreateFormatCombo.ItemsSource = _formats;
        CreateFormatCombo.SelectedItem = _formats.FirstOrDefault(o =>
            o.Value == _settings.DefaultCreateArchiveFormat) ?? _formats[0];

        LevelCombo.ItemsSource = _levels;
        LevelCombo.SelectedItem = _levels.FirstOrDefault(o =>
            o.Value == _settings.DefaultLevel) ?? _levels.First(o => o.Value == 5);

        LogLevelCombo.ItemsSource = _logLevels;
        LogLevelCombo.SelectedItem = _logLevels.FirstOrDefault(o =>
            string.Equals(o.Value, _settings.LogLevel, StringComparison.OrdinalIgnoreCase)) ?? _logLevels[1];

        ShowInfoPanelCheck.IsChecked = _settings.ShowInfoPanel;
        SingleInstanceCheck.IsChecked = _settings.SingleInstance;
        OpenFolderAfterCheck.IsChecked = _settings.OpenFolderAfterExtract;
        DeleteSourceCheck.IsChecked = _settings.DeleteSourceAfterCreate;

        ContextMenuCheck.IsChecked = ShellIntegration.IsContextMenuRegistered();
        FileAssociationCheck.IsChecked = _settings.FileAssociations && ContextMenuCheck.IsChecked == true;

        _initializing = false;
    }

    public AppSettings SavedSettings => _settings;

    private void ContextMenu_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (ContextMenuCheck.IsChecked != true)
            FileAssociationCheck.IsChecked = false;
    }

    private void FileAssociation_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (FileAssociationCheck.IsChecked == true)
            ContextMenuCheck.IsChecked = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        var theme = (ThemeCombo.SelectedItem as SettingsOption)?.Value ?? "System";
        var target = (TargetModeCombo.SelectedItem as SettingsOption)?.Value ?? nameof(TargetMode.SameNameFolder);
        var overwrite = OverwriteCombo.SelectedItem is OverwriteOption overwriteOption
            ? overwriteOption.Value
            : OverwritePolicy.Ask;
        var encoding = EncodingCombo.SelectedItem is SettingsEncodingOption encodingOption
            ? encodingOption.Value
            : NameEncoding.Auto;
        var format = CreateFormatCombo.SelectedItem is CreateFormatOption formatOption
            ? formatOption.Value
            : ArchiveFormat.Zip;
        var level = (LevelCombo.SelectedItem as CompressionLevelOption)?.Value ?? 5;
        var logLevel = (LogLevelCombo.SelectedItem as SettingsOption)?.Value ?? "Info";

        bool contextMenu = ContextMenuCheck.IsChecked == true;
        bool fileAssociations = FileAssociationCheck.IsChecked == true;

        try
        {
            if (contextMenu)
                ShellIntegration.Register(fileAssociations);
            else
                ShellIntegration.Unregister(true);
        }
        catch (Exception ex)
        {
            Logger.Error("更新资源管理器集成失败", ex);
            ShowError("更新右键菜单失败：" + ex.Message);
            return;
        }

        _settings.Theme = theme;
        _settings.DefaultTarget = target;
        _settings.Overwrite = overwrite.ToString();
        _settings.Encoding = encoding.ToString();
        _settings.DefaultCreateFormat = format.ToString();
        _settings.DefaultLevel = level;
        _settings.LogLevel = logLevel;
        _settings.ShowInfoPanel = ShowInfoPanelCheck.IsChecked == true;
        _settings.SingleInstance = SingleInstanceCheck.IsChecked == true;
        _settings.OpenFolderAfterExtract = OpenFolderAfterCheck.IsChecked == true;
        _settings.DeleteSourceAfterCreate = DeleteSourceCheck.IsChecked == true;
        _settings.ContextMenuRegistered = contextMenu;
        _settings.FileAssociations = fileAssociations;

        DialogResult = true;
        Close();
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        Logger.OpenLogFolder();
    }

    private void ClearRecent_Click(object sender, RoutedEventArgs e)
    {
        _settings.Recent.Clear();
        if (sender is Button button)
            button.Content = "已清空";
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var window = new AboutWindow { Owner = this };
        window.ShowDialog();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
