using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using YCompress.Models;
using YCompress.Services;

namespace YCompress.Views;

public sealed record CreateFormatOption(ArchiveFormat Value, string Label, string Extension);

public sealed record CompressionLevelOption(int Value, string Label);

public sealed record VolumeOption(long? Bytes, string Label, bool IsCustom = false);

public sealed class SourceItem
{
    public string FullPath { get; init; } = "";
    public bool IsDirectory { get; init; }
    public long Size { get; init; }

    public string Name
    {
        get
        {
            var name = Path.GetFileName(FullPath.TrimEnd('\\', '/'));
            return string.IsNullOrWhiteSpace(name) ? FullPath : name;
        }
    }
    public string IconGlyph => IsDirectory ? "\uE8B7" : "\uE8A5";
    public string SizeText => IsDirectory ? "文件夹" : FormatUtil.FormatSize(Size);

    public static SourceItem FromPath(string path)
    {
        bool isDirectory = Directory.Exists(path);
        long size = 0;
        if (!isDirectory)
        {
            try { size = new FileInfo(path).Length; } catch { }
        }
        return new SourceItem { FullPath = path, IsDirectory = isDirectory, Size = size };
    }
}

public partial class CreateDialog : Window
{
    private static readonly string[] KnownExtensions =
    {
        ".tar.gz", ".tar.bz2", ".tar.xz", ".tgz", ".tbz2", ".txz",
        ".zip", ".yzp", ".7z", ".tar", ".gz", ".xz", ".bz2"
    };

    private readonly AppSettings _settings;
    private readonly ObservableCollection<SourceItem> _sources = new();
    private bool _updatingOutput;
    private bool _outputUserEdited;
    private int _summaryVersion;

    public CreateDialog(IReadOnlyList<string> sources, AppSettings settings, Window? owner = null)
    {
        InitializeComponent();
        _settings = settings;

        if (owner != null && !ReferenceEquals(owner, this))
            Owner = owner;

        SourcesList.ItemsSource = _sources;

        FormatCombo.ItemsSource = new List<CreateFormatOption>
        {
            new(ArchiveFormat.Zip, "ZIP（兼容性最好）", ".zip"),
            new(ArchiveFormat.Yzp, "YZP（Y压缩专属）", ".yzp"),
            new(ArchiveFormat.SevenZip, "7Z（压缩率更高）", ".7z"),
            new(ArchiveFormat.Tar, "TAR（仅打包，不压缩）", ".tar"),
            new(ArchiveFormat.TarGz, "TAR.GZ（Linux 常用）", ".tar.gz")
        };
        FormatCombo.SelectedValuePath = nameof(CreateFormatOption.Value);
        FormatCombo.SelectedValue = settings.DefaultCreateArchiveFormat;
        if (FormatCombo.SelectedItem == null) FormatCombo.SelectedIndex = 0;

        LevelCombo.ItemsSource = new List<CompressionLevelOption>
        {
            new(0, "0 · 仅存储"),
            new(1, "1 · 极速"),
            new(3, "3 · 快速"),
            new(5, "5 · 标准"),
            new(7, "7 · 较高"),
            new(9, "9 · 极限")
        };
        LevelCombo.SelectedItem = LevelCombo.Items.Cast<CompressionLevelOption>()
            .FirstOrDefault(l => l.Value == settings.DefaultLevel)
            ?? LevelCombo.Items.Cast<CompressionLevelOption>().First(l => l.Value == 5);

        VolumeCombo.ItemsSource = new List<VolumeOption>
        {
            new(null, "不分卷"),
            new(10L * 1024 * 1024, "10 MB"),
            new(50L * 1024 * 1024, "50 MB"),
            new(100L * 1024 * 1024, "100 MB"),
            new(200L * 1024 * 1024, "200 MB"),
            new(500L * 1024 * 1024, "500 MB"),
            new(1L * 1024 * 1024 * 1024, "1 GB"),
            new(2L * 1024 * 1024 * 1024, "2 GB"),
            new(4L * 1024 * 1024 * 1024, "4 GB"),
            new(null, "自定义…", true)
        };
        VolumeCombo.SelectedIndex = 0;
        DeleteSourceCheck.IsChecked = settings.DeleteSourceAfterCreate;

        foreach (var path in sources)
            AddSource(path, refresh: false);

        _updatingOutput = true;
        OutputBox.Text = BuildDefaultOutput(CurrentFormat);
        _updatingOutput = false;

        RefreshSources();
        UpdateFormatUi();
        Loaded += async (_, _) =>
        {
            await UpdateSourceSummaryAsync();
            OutputBox.Focus();
            OutputBox.CaretIndex = 0;
        };
    }

    public CreateOptions Options { get; private set; } = new();

    private CreateFormatOption? CurrentFormatOption =>
        FormatCombo.SelectedItem as CreateFormatOption;

    private ArchiveFormat CurrentFormat => CurrentFormatOption?.Value ?? ArchiveFormat.Zip;

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要压缩的文件",
            Multiselect = true,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames)
            AddSource(file);
    }

    private void AddFolders_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择要压缩的文件夹",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var folder in dialog.FolderNames)
            AddSource(folder);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = SourcesList.SelectedItems.Cast<SourceItem>().ToList();
        if (selected.Count == 0) return;
        foreach (var item in selected)
            _sources.Remove(item);
        RefreshSources();
    }

    private void SourcesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RemoveButton.IsEnabled = SourcesList.SelectedItems.Count > 0;
    }

    private void SourcesList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void SourcesList_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        foreach (var path in paths)
            AddSource(path);
        e.Handled = true;
    }

    private void AddSource(string path, bool refresh = true)
    {
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(full) && !Directory.Exists(full)) return;
            if (_sources.Any(s => string.Equals(s.FullPath, full, StringComparison.OrdinalIgnoreCase)))
                return;
            _sources.Add(SourceItem.FromPath(full));
            if (refresh)
            {
                RefreshSources();
                if (!_outputUserEdited)
                {
                    _updatingOutput = true;
                    OutputBox.Text = BuildDefaultOutput(CurrentFormat);
                    _updatingOutput = false;
                }
            }
        }
        catch
        {
            // ignore invalid paths
        }
    }

    private void RefreshSources()
    {
        SourceCountText.Text = $"{_sources.Count:N0} 项";
        EmptySourcesPanel.Visibility = _sources.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = SourcesList.SelectedItems.Count > 0;
        _ = UpdateSourceSummaryAsync();
    }

    private async Task UpdateSourceSummaryAsync()
    {
        int version = ++_summaryVersion;
        var paths = _sources.Select(s => s.FullPath).ToList();
        if (paths.Count == 0)
        {
            SourceSummaryText.Text = "尚未添加内容";
            return;
        }

        SourceSummaryText.Text = $"{paths.Count:N0} 项 · 正在计算大小…";
        var total = await Task.Run(() =>
        {
            long sum = 0;
            foreach (var path in paths)
            {
                sum += FormatUtil.GetPathSize(path);
                if (sum < 0) return 0;
            }
            return sum;
        });

        if (version != _summaryVersion) return;
        SourceSummaryText.Text = $"{paths.Count:N0} 项 · 原始大小约 {FormatUtil.FormatSize(total)}";
    }

    private string BuildDefaultOutput(ArchiveFormat format)
    {
        var extension = ExtensionOf(format);
        if (_sources.Count == 0)
        {
            var baseDir = string.IsNullOrWhiteSpace(_settings.LastOutputDir) || !Directory.Exists(_settings.LastOutputDir)
                ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                : _settings.LastOutputDir;
            return Path.Combine(baseDir, "新建压缩包" + extension);
        }

        if (_sources.Count == 1)
        {
            var source = _sources[0];
            var parent = source.IsDirectory
                ? Path.GetDirectoryName(source.FullPath.TrimEnd('\\', '/')) ?? Environment.CurrentDirectory
                : Path.GetDirectoryName(source.FullPath) ?? Environment.CurrentDirectory;
            var name = source.IsDirectory
                ? Path.GetFileName(source.FullPath.TrimEnd('\\', '/'))
                : Path.GetFileNameWithoutExtension(source.FullPath);
            if (string.IsNullOrWhiteSpace(name)) name = "压缩包";
            return Path.Combine(parent, name + extension);
        }

        var common = FormatUtil.GetCommonParent(_sources.Select(s => s.FullPath).ToList());
        var directory = !string.IsNullOrWhiteSpace(common) && Directory.Exists(common)
            ? common
            : Path.GetDirectoryName(_sources[0].FullPath) ?? Environment.CurrentDirectory;
        return Path.Combine(directory, "压缩包" + extension);
    }

    private void Format_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingOutput)
        {
            var current = OutputBox.Text;
            if (!string.IsNullOrWhiteSpace(current))
            {
                _updatingOutput = true;
                OutputBox.Text = ReplaceExtension(current, ExtensionOf(CurrentFormat));
                _updatingOutput = false;
            }
        }
        UpdateFormatUi();
    }

    private void UpdateFormatUi()
    {
        bool supportsPassword = CurrentFormat.SupportsPassword();
        bool supportsVolumes = CurrentFormat.SupportsVolumes();

        PasswordBox.IsEnabled = supportsPassword;
        ConfirmPasswordBox.IsEnabled = supportsPassword;
        PasswordHintText.Text = supportsPassword
            ? CurrentFormat switch
            {
                ArchiveFormat.SevenZip => "7Z 会同时加密文件名，安全性更高。",
                ArchiveFormat.Yzp => "YZP 是 Y压缩专属格式，仅 Y压缩可压缩和解压；设置密码后将同时加密文件名与数据。",
                _ => "ZIP 使用 AES-256 加密，部分老旧软件可能不兼容。"
            }
            : "TAR / TAR.GZ 不支持加密，密码设置将被忽略。";

        VolumeCombo.IsEnabled = supportsVolumes;
        if (!supportsVolumes)
        {
            VolumeCombo.SelectedIndex = 0;
            CustomVolumeBox.Visibility = Visibility.Collapsed;
            VolumeHintText.Text = "该格式不支持分卷。";
        }
        else
        {
            VolumeHintText.Text = "选择“自定义…”时可输入，例如 100m、1g。";
            UpdateCustomVolumeVisibility();
        }
    }

    private void Volume_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateCustomVolumeVisibility();
    }

    private void UpdateCustomVolumeVisibility()
    {
        var option = VolumeCombo.SelectedItem as VolumeOption;
        bool show = CurrentFormat.SupportsVolumes() && option?.IsCustom == true;
        if (CustomVolumeBox != null)
            CustomVolumeBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OutputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_updatingOutput)
            _outputUserEdited = true;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var option = CurrentFormatOption ?? new CreateFormatOption(ArchiveFormat.Zip, "ZIP", ".zip");
        var current = OutputBox.Text.Trim();
        var dialog = new SaveFileDialog
        {
            Title = "选择输出文件",
            Filter = $"{option.Label}|*{option.Extension}|所有文件|*.*",
            DefaultExt = option.Extension,
            AddExtension = true,
            OverwritePrompt = true
        };

        try
        {
            var dir = Path.GetDirectoryName(FormatUtil.CleanPath(current));
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                dialog.InitialDirectory = dir;
            if (!string.IsNullOrWhiteSpace(current))
                dialog.FileName = Path.GetFileName(current);
        }
        catch
        {
            // ignore
        }

        if (dialog.ShowDialog(this) != true) return;
        _updatingOutput = true;
        OutputBox.Text = dialog.FileName;
        _updatingOutput = false;
        _outputUserEdited = true;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (_sources.Count == 0)
        {
            ShowError("请先添加要压缩的文件或文件夹。");
            return;
        }

        var outputText = OutputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(outputText))
        {
            ShowError("请指定输出文件路径。");
            return;
        }

        string output;
        try
        {
            output = Path.GetFullPath(outputText);
        }
        catch (Exception ex)
        {
            ShowError("输出路径无效：" + ex.Message);
            return;
        }

        if (Directory.Exists(output))
        {
            ShowError("输出路径是一个文件夹，请指定文件名。");
            return;
        }

        foreach (var source in _sources)
        {
            if (string.Equals(source.FullPath.TrimEnd('\\'), output.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                ShowError("输出文件不能与要压缩的文件相同。");
                return;
            }

            if (source.IsDirectory && PathGuard.IsUnderRoot(source.FullPath, output))
            {
                ShowError($"输出文件不能放在要压缩的文件夹内部：{source.Name}");
                return;
            }
        }

        if (File.Exists(output))
        {
            var answer = MessageBox.Show(
                this,
                $"输出文件已存在：\n{output}\n\n是否覆盖？",
                "Y压缩",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }

        var password = PasswordBox.Password;
        var confirm = ConfirmPasswordBox.Password;
        if (!string.Equals(password, confirm, StringComparison.Ordinal))
        {
            ShowError("两次输入的密码不一致。");
            return;
        }

        long? volume = null;
        if (CurrentFormat.SupportsVolumes() && VolumeCombo.SelectedItem is VolumeOption volumeOption)
        {
            if (volumeOption.IsCustom)
            {
                var parsed = ParseVolume(CustomVolumeBox.Text);
                if (parsed <= 0)
                {
                    ShowError("分卷大小格式不正确，例如 100m、1g。");
                    return;
                }
                volume = parsed;
            }
            else
            {
                volume = volumeOption.Bytes;
            }
        }

        var deleteSources = DeleteSourceCheck.IsChecked == true;
        if (deleteSources)
        {
            var answer = MessageBox.Show(
                this,
                $"压缩完成后将删除 {_sources.Count:N0} 个源文件/文件夹。\n此操作无法恢复，确定继续吗？",
                "Y压缩",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
        }

        var level = (LevelCombo.SelectedItem as CompressionLevelOption)?.Value ?? 5;
        var excludes = ExcludeBox.Text
            .Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToList();

        Options = new CreateOptions
        {
            Sources = _sources.Select(s => s.FullPath).ToList(),
            OutputPath = output,
            Format = CurrentFormat,
            Level = level,
            VolumeSize = volume,
            Password = CurrentFormat.SupportsPassword() && !string.IsNullOrEmpty(password) ? password : null,
            ExcludePatterns = excludes,
            DeleteSourcesAfter = deleteSources
        };

        DialogResult = true;
        Close();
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

    private static string ExtensionOf(ArchiveFormat format) => format.PrimaryExtension();

    private static string ReplaceExtension(string path, string extension)
    {
        var lower = path.ToLowerInvariant();
        foreach (var known in KnownExtensions)
        {
            if (lower.EndsWith(known, StringComparison.Ordinal))
                return path[..^known.Length] + extension;
        }
        return path + extension;
    }

    private static long ParseVolume(string text)
    {
        text = text.Trim().ToLowerInvariant().Replace(" ", "");
        if (text.Length == 0 || text.Contains("不分卷")) return 0;

        long multiplier = 1;
        if (text.EndsWith("k")) { multiplier = 1024L; text = text[..^1]; }
        else if (text.EndsWith("m")) { multiplier = 1024L * 1024; text = text[..^1]; }
        else if (text.EndsWith("g")) { multiplier = 1024L * 1024 * 1024; text = text[..^1]; }
        else if (text.EndsWith("b")) { text = text[..^1]; }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value <= 0)
            return 0;

        if (multiplier == 1) multiplier = 1024L * 1024;
        return (long)(value * multiplier);
    }
}
