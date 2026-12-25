using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using YCompress.Models;
using YCompress.Services;
using YCompress.Views;

namespace YCompress.ViewModels;

public sealed record EncodingOption(NameEncoding Value, string Label);

public sealed class MainViewModel : ObservableObject
{
    private readonly SettingsStore _store = new();
    private SevenZipEngine? _engine;
    private List<ArchiveEntry> _entries = new();
    private ICollectionView? _entriesView;
    private ArchiveInfo? _archiveInfo;
    private ArchiveEntry? _selectedEntry;
    private string? _archivePath;
    private string? _password;
    private string _searchText = "";
    private NameEncoding _encodingMode;
    private EncodingOption _selectedEncodingOption;
    private bool _suppressEncoding;
    private bool _suppressSelectionEvents;
    private bool _isBusy;
    private bool _isProgressIndeterminate;
    private double _progressValue;
    private string _statusText = "就绪";
    private string _speedText = "";
    private string _remainingText = "";
    private bool _isInfoPanelVisible;
    private int _selectedCount;
    private CancellationTokenSource? _cts;
    private readonly DispatcherTimer _searchTimer;
    private DateTime _operationStart;
    private DateTime _lastSpeedUpdate;
    private long _operationTotalBytes;
    private bool _hasArchive;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        _encodingMode = settings.DefaultNameEncoding;
        EncodingOptions = Enum.GetValues<NameEncoding>()
            .Select(v => new EncodingOption(v, v.DisplayName()))
            .ToList();
        _selectedEncodingOption = EncodingOptions.First(o => o.Value == _encodingMode);
        _isInfoPanelVisible = settings.ShowInfoPanel;
        RefreshRecentFiles();

        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            EntriesView?.Refresh();
        };

        InitializeCommands();
    }

    public AppSettings Settings { get; private set; }

    public IReadOnlyList<EncodingOption> EncodingOptions { get; }

    public ObservableCollection<string> RecentFiles { get; } = new();

    public bool HasRecent => RecentFiles.Count > 0;

    public SevenZipEngine Engine => _engine ??= new SevenZipEngine();

    public ICollectionView? EntriesView
    {
        get => _entriesView;
        private set => SetProperty(ref _entriesView, value);
    }

    public bool HasArchive
    {
        get => _hasArchive;
        private set
        {
            if (SetProperty(ref _hasArchive, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(WindowTitle));
                OnPropertyChanged(nameof(ShowInfoPanel));
                RefreshCommands();
            }
        }
    }

    public bool IsEmpty => !HasArchive;

    public bool ShowInfoPanel => IsInfoPanelVisible && HasArchive;

    public string WindowTitle => HasArchive ? $"{ArchiveName} - Y压缩" : "Y压缩";

    public string ArchiveName =>
        string.IsNullOrEmpty(_archivePath) ? "" : Path.GetFileName(_archivePath);

    public string ArchiveFullPath => _archivePath ?? "";

    public string ArchiveFormatText => _archiveInfo?.FormatText ?? "";

    public string ArchiveSummary => HasArchive
        ? $"{EntryCount:N0} 个条目 · {TotalSizeText}"
        : "未打开压缩包";

    public int EntryCount => _archiveInfo?.EntryCount ?? 0;

    public string EntryCountText => $"{EntryCount:N0} 个条目";

    public string FileCountText => $"{_archiveInfo?.FileCount ?? 0:N0} 个文件";

    public string FolderCountText => $"{_archiveInfo?.FolderCount ?? 0:N0} 个文件夹";

    public string TotalSizeText => _archiveInfo?.SizeText ?? "—";

    public string TotalPackedText => _archiveInfo?.PackedText ?? "—";

    public string ArchiveRatioText => _archiveInfo?.RatioText ?? "—";

    public string ArchivePhysicalText => _archiveInfo?.PhysicalText ?? "—";

    public string ArchiveMethodText =>
        string.IsNullOrWhiteSpace(_archiveInfo?.Method) ? "—" : _archiveInfo!.Method;

    public bool IsArchiveEncrypted => _archiveInfo?.IsEncrypted == true;

    public string ArchiveEncryptedText => _archiveInfo?.IsEncrypted == true ? "是" : "否";

    public ArchiveEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                NotifySelectedEntry();
                CopyPathCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string SelectedEntryPath => SelectedEntry?.FullPath ?? "";
    public string SelectedEntrySizeText => SelectedEntry?.SizeText ?? "—";
    public string SelectedEntryPackedText => SelectedEntry?.PackedText ?? "—";
    public string SelectedEntryRatioText => SelectedEntry?.RatioText ?? "—";
    public string SelectedEntryModifiedText => SelectedEntry?.ModifiedText ?? "—";
    public string SelectedEntryCrcText => SelectedEntry?.CrcText ?? "—";
    public string SelectedEntryMethodText => SelectedEntry?.TypeText ?? "—";
    public string SelectedEntryEncryptedText => SelectedEntry?.EncryptedText ?? "—";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? ""))
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            }
        }
    }

    public EncodingOption SelectedEncodingOption
    {
        get => _selectedEncodingOption;
        set
        {
            if (value == null) return;
            if (SetProperty(ref _selectedEncodingOption, value))
            {
                _encodingMode = value.Value;
                if (!_suppressEncoding && HasArchive && !IsBusy)
                    _ = ReloadForEncodingAsync();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanCancel));
                RefreshCommands();
            }
        }
    }

    public bool CanCancel => IsBusy;

    public bool IsProgressIndeterminate
    {
        get => _isProgressIndeterminate;
        private set => SetProperty(ref _isProgressIndeterminate, value);
    }

    public double ProgressValue
    {
        get => _progressValue;
        private set
        {
            if (SetProperty(ref _progressValue, value))
                OnPropertyChanged(nameof(ProgressText));
        }
    }

    public string ProgressText => IsBusy && !IsProgressIndeterminate ? $"{ProgressValue:0}%" : "";

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string SpeedText
    {
        get => _speedText;
        private set => SetProperty(ref _speedText, value);
    }

    public string RemainingText
    {
        get => _remainingText;
        private set => SetProperty(ref _remainingText, value);
    }

    public bool IsInfoPanelVisible
    {
        get => _isInfoPanelVisible;
        set
        {
            if (SetProperty(ref _isInfoPanelVisible, value))
            {
                Settings.ShowInfoPanel = value;
                _store.Save(Settings);
                OnPropertyChanged(nameof(ShowInfoPanel));
            }
        }
    }

    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (SetProperty(ref _selectedCount, value))
            {
                OnPropertyChanged(nameof(SelectedCountText));
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    public string SelectedCountText => $"{SelectedCount:N0} 项已选择";
    public bool HasSelection => SelectedCount > 0;

    public RelayCommand OpenCommand { get; private set; } = null!;
    public AsyncRelayCommand ExtractCommand { get; private set; } = null!;
    public AsyncRelayCommand ExtractHereCommand { get; private set; } = null!;
    public AsyncRelayCommand TestCommand { get; private set; } = null!;
    public AsyncRelayCommand CreateCommand { get; private set; } = null!;
    public RelayCommand SettingsCommand { get; private set; } = null!;
    public RelayCommand CancelCommand { get; private set; } = null!;
    public RelayCommand SelectAllCommand { get; private set; } = null!;
    public RelayCommand SelectNoneCommand { get; private set; } = null!;
    public RelayCommand CopyPathCommand { get; private set; } = null!;
    public RelayCommand CloseArchiveCommand { get; private set; } = null!;
    public RelayCommand ToggleInfoPanelCommand { get; private set; } = null!;
    public RelayCommand OpenLogFolderCommand { get; private set; } = null!;
    public RelayCommand AboutCommand { get; private set; } = null!;
    public RelayCommand RegisterShellCommand { get; private set; } = null!;
    public RelayCommand<string> OpenRecentCommand { get; private set; } = null!;

    private void InitializeCommands()
    {
        OpenCommand = new RelayCommand(OpenArchiveDialog, () => !IsBusy);
        ExtractCommand = new AsyncRelayCommand(ExtractAsync, () => HasArchive && !IsBusy);
        ExtractHereCommand = new AsyncRelayCommand(ExtractHereAsync, () => HasArchive && !IsBusy);
        TestCommand = new AsyncRelayCommand(TestAsync, () => HasArchive && !IsBusy);
        CreateCommand = new AsyncRelayCommand(() => OpenCreateDialogAsync(Array.Empty<string>()), () => !IsBusy);
        SettingsCommand = new RelayCommand(OpenSettings, () => !IsBusy);
        CancelCommand = new RelayCommand(() =>
        {
            _cts?.Cancel();
            StatusText = "正在取消…";
        }, () => IsBusy);
        SelectAllCommand = new RelayCommand(SelectAll, () => HasArchive && !IsBusy);
        SelectNoneCommand = new RelayCommand(SelectNone, () => HasArchive && !IsBusy);
        CopyPathCommand = new RelayCommand(CopyPath, () => SelectedEntry != null);
        CloseArchiveCommand = new RelayCommand(CloseArchive, () => HasArchive && !IsBusy);
        ToggleInfoPanelCommand = new RelayCommand(() => IsInfoPanelVisible = !IsInfoPanelVisible);
        OpenLogFolderCommand = new RelayCommand(Logger.OpenLogFolder);
        AboutCommand = new RelayCommand(() =>
        {
            var window = new AboutWindow { Owner = Owner };
            window.ShowDialog();
        });
        RegisterShellCommand = new RelayCommand(ToggleShellRegistration, () => !IsBusy);
        OpenRecentCommand = new RelayCommand<string>(path =>
        {
            if (!string.IsNullOrWhiteSpace(path))
                _ = LoadArchiveAsync(path);
        }, _ => !IsBusy);
    }

    public void RefreshRecentFiles()
    {
        Settings.Recent ??= new List<string>();
        RecentFiles.Clear();
        foreach (var path in Settings.Recent.Where(File.Exists).Take(6))
            RecentFiles.Add(path);
        OnPropertyChanged(nameof(HasRecent));
    }

    private static Window? Owner => Application.Current?.MainWindow;

    public async Task HandleStartupAsync(CommandLineOptions options)
    {
        if (options.ParseError != null)
        {
            ShowError(options.ParseError);
            return;
        }

        switch (options.Mode)
        {
            case CliMode.Open:
                if (!string.IsNullOrWhiteSpace(options.Archive))
                    await LoadArchiveAsync(options.Archive);
                break;

            case CliMode.Extract:
                if (string.IsNullOrWhiteSpace(options.Archive))
                {
                    ShowError("缺少要解压的压缩包路径。");
                    return;
                }
                await LoadArchiveAsync(options.Archive);
                if (!HasArchive) return;
                if (options.Output != null || options.ExtractHere)
                {
                    var target = options.ExtractHere
                        ? Path.GetDirectoryName(_archivePath) ?? Environment.CurrentDirectory
                        : FormatUtil.CleanPath(options.Output!);
                    var extractOptions = new ExtractOptions
                    {
                        TargetDirectory = target,
                        Overwrite = options.Overwrite == OverwritePolicy.Ask
                            ? Settings.DefaultOverwritePolicy
                            : options.Overwrite,
                        Password = options.Password,
                        SelectedOnly = false,
                        OpenFolderAfter = Settings.OpenFolderAfterExtract
                    };
                    await RunExtractAsync(extractOptions);
                }
                else
                {
                    ExtractCommand.Execute(null);
                }
                break;

            case CliMode.Test:
                if (string.IsNullOrWhiteSpace(options.Archive))
                {
                    ShowError("缺少要测试的压缩包路径。");
                    return;
                }
                await LoadArchiveAsync(options.Archive);
                if (HasArchive) TestCommand.Execute(null);
                break;

            case CliMode.Create:
                await OpenCreateDialogAsync(options.Sources);
                break;
        }
    }

    public async Task LoadArchiveAsync(string path)
    {
        if (IsBusy)
        {
            ShowMessage("当前有任务正在进行，请稍后再试。");
            return;
        }

        var full = FormatUtil.CleanPath(path);
        if (!File.Exists(full))
        {
            ShowError("文件不存在或已被移动：\n" + full);
            return;
        }

        var format = FormatDetector.Detect(full);
        if (format == ArchiveFormat.Unknown)
        {
            ShowError("暂不支持该格式，或文件不是有效的压缩包。");
            return;
        }

        SetBusy(true, "正在读取压缩包…", true);
        _cts = new CancellationTokenSource();
        string? password = string.Equals(_archivePath, full, StringComparison.OrdinalIgnoreCase) ? _password : null;

        try
        {
            ArchiveInfo? info = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    info = await Engine.ListAsync(full, password, _encodingMode, _cts.Token);
                    break;
                }
                catch (ArchiveException ex) when (ex.Kind == ArchiveErrorKind.Password)
                {
                    password = PromptPassword(attempt == 0
                        ? "该压缩包已加密，请输入密码。"
                        : "密码不正确，请重新输入。");
                    if (password == null)
                    {
                        StatusText = "已取消";
                        return;
                    }
                }
            }

            if (info == null) return;
            ApplyArchive(full, info, password);
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消";
        }
        catch (ArchiveException ex)
        {
            Logger.Error($"打开压缩包失败：{full}", ex);
            ShowError(ex.Message);
            StatusText = "打开失败";
        }
        catch (Exception ex)
        {
            Logger.Error($"打开压缩包异常：{full}", ex);
            ShowError("打开压缩包失败：" + ex.Message);
            StatusText = "打开失败";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void ApplyArchive(string path, ArchiveInfo info, string? password)
    {
        UnsubscribeEntries();
        _archivePath = path;
        _archiveInfo = info;
        _password = password;
        _entries = info.Entries;
        foreach (var entry in _entries)
            entry.PropertyChanged += Entry_PropertyChanged;

        _selectedCount = _entries.Count(e => e.IsSelected);
        _selectedEntry = null;
        OnPropertyChanged(nameof(SelectedEntry));
        NotifySelectedEntry();

        _searchText = "";
        OnPropertyChanged(nameof(SearchText));

        var view = new ListCollectionView(_entries) { Filter = FilterEntry };
        EntriesView = view;

        _suppressEncoding = true;
        var option = EncodingOptions.FirstOrDefault(o => o.Value == _encodingMode);
        if (option != null) SelectedEncodingOption = option;
        _suppressEncoding = false;

        Settings.AddRecent(path);
        _store.Save(Settings);
        RefreshRecentFiles();

        HasArchive = true;
        NotifyArchiveChanged();
        NotifySelection();

        StatusText = $"{ArchiveName} · {EntryCount:N0} 个条目";
        var unsafeEntries = PathGuard.FindUnsafeEntries(_entries);
        if (unsafeEntries.Count > 0)
        {
            StatusText += $" · {unsafeEntries.Count} 个不安全条目已标记";
            Logger.Warn($"压缩包包含 {unsafeEntries.Count} 个不安全路径条目：{path}");
        }
    }

    private void NotifyArchiveChanged()
    {
        OnPropertyChanged(nameof(ArchiveName));
        OnPropertyChanged(nameof(ArchiveFullPath));
        OnPropertyChanged(nameof(ArchiveFormatText));
        OnPropertyChanged(nameof(ArchiveSummary));
        OnPropertyChanged(nameof(EntryCount));
        OnPropertyChanged(nameof(EntryCountText));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(FolderCountText));
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(TotalPackedText));
        OnPropertyChanged(nameof(ArchiveRatioText));
        OnPropertyChanged(nameof(ArchivePhysicalText));
        OnPropertyChanged(nameof(ArchiveMethodText));
        OnPropertyChanged(nameof(IsArchiveEncrypted));
        OnPropertyChanged(nameof(ArchiveEncryptedText));
        OnPropertyChanged(nameof(WindowTitle));
        RefreshCommands();
    }

    private void NotifySelectedEntry()
    {
        OnPropertyChanged(nameof(SelectedEntryPath));
        OnPropertyChanged(nameof(SelectedEntrySizeText));
        OnPropertyChanged(nameof(SelectedEntryPackedText));
        OnPropertyChanged(nameof(SelectedEntryRatioText));
        OnPropertyChanged(nameof(SelectedEntryModifiedText));
        OnPropertyChanged(nameof(SelectedEntryCrcText));
        OnPropertyChanged(nameof(SelectedEntryMethodText));
        OnPropertyChanged(nameof(SelectedEntryEncryptedText));
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(HasSelection));
    }

    private bool FilterEntry(object item)
    {
        if (item is not ArchiveEntry entry) return false;
        if (string.IsNullOrWhiteSpace(_searchText)) return true;
        return entry.FullPath.Contains(_searchText.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void Entry_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_suppressSelectionEvents) return;
        if (e.PropertyName != nameof(ArchiveEntry.IsSelected) || sender is not ArchiveEntry entry) return;

        _selectedCount += entry.IsSelected ? 1 : -1;
        _selectedCount = Math.Clamp(_selectedCount, 0, _entries.Count);
        NotifySelection();
    }

    public void RefreshSelectionCount()
    {
        SelectedCount = _entries.Count(e => e.IsSelected);
    }

    private void SelectAll()
    {
        _suppressSelectionEvents = true;
        foreach (var entry in _entries) entry.IsSelected = true;
        _suppressSelectionEvents = false;
        SelectedCount = _entries.Count;
        NotifySelection();
    }

    private void SelectNone()
    {
        _suppressSelectionEvents = true;
        foreach (var entry in _entries) entry.IsSelected = false;
        _suppressSelectionEvents = false;
        SelectedCount = 0;
        NotifySelection();
    }

    private void CopyPath()
    {
        if (SelectedEntry == null) return;
        try { Clipboard.SetText(SelectedEntry.FullPath); }
        catch { }
    }

    private void CloseArchive()
    {
        if (IsBusy) return;
        UnsubscribeEntries();
        _entries = new List<ArchiveEntry>();
        _archiveInfo = null;
        _archivePath = null;
        _password = null;
        _selectedEntry = null;
        OnPropertyChanged(nameof(SelectedEntry));
        NotifySelectedEntry();
        EntriesView = null;
        _searchText = "";
        OnPropertyChanged(nameof(SearchText));
        HasArchive = false;
        SelectedCount = 0;
        NotifyArchiveChanged();
        StatusText = "就绪";
    }

    private void UnsubscribeEntries()
    {
        foreach (var entry in _entries)
            entry.PropertyChanged -= Entry_PropertyChanged;
    }

    private void OpenArchiveDialog()
    {
        var dialog = new OpenFileDialog
        {
            Title = "打开压缩包",
            CheckFileExists = true,
            Multiselect = false,
            Filter = "压缩包|*.yzp;*.zip;*.7z;*.rar;*.tar;*.tar.gz;*.tgz;*.tar.bz2;*.tar.xz;*.gz;*.xz;*.bz2;*.iso;*.cab;*.001;*.z01|YZP 专属格式|*.yzp|所有文件|*.*"
        };
        if (dialog.ShowDialog(Owner) == true)
            _ = LoadArchiveAsync(dialog.FileName);
    }

    private async Task ExtractAsync()
    {
        if (!HasArchive || _archiveInfo == null || _archivePath == null) return;

        var dialog = new ExtractDialog(
            _archivePath,
            _archiveInfo,
            SelectedCount,
            _entries.Count,
            Settings,
            Owner);
        if (dialog.ShowDialog() != true) return;
        await RunExtractAsync(dialog.Options);
    }

    private async Task ExtractHereAsync()
    {
        if (!HasArchive || _archivePath == null) return;
        var target = Path.GetDirectoryName(_archivePath) ?? Environment.CurrentDirectory;
        await RunExtractAsync(new ExtractOptions
        {
            TargetDirectory = target,
            Overwrite = Settings.DefaultOverwritePolicy,
            Password = _password,
            SelectedOnly = false,
            OpenFolderAfter = false
        });
    }

    private async Task RunExtractAsync(ExtractOptions options)
    {
        if (IsBusy || _archiveInfo == null || _archivePath == null) return;

        SetBusy(true, "正在准备解压…", true);
        _cts = new CancellationTokenSource();
        _operationStart = DateTime.Now;
        _lastSpeedUpdate = DateTime.MinValue;
        _operationTotalBytes = _archiveInfo.TotalSize;
        Logger.Info($"开始解压：{_archivePath} -> {options.TargetDirectory}（仅选中={options.SelectedOnly}，覆盖策略={options.Overwrite}）");

        string? staging = null;
        OperationResult? result = null;
        string? error = null;
        var warnings = new List<string>();

        try
        {
            var target = Path.GetFullPath(options.TargetDirectory);
            Directory.CreateDirectory(target);

            var root = Path.GetPathRoot(target);
            if (!string.IsNullOrEmpty(root) && _operationTotalBytes > 0)
            {
                try
                {
                    var drive = new DriveInfo(root);
                    var required = _operationTotalBytes + 64L * 1024 * 1024;
                    if (drive.AvailableFreeSpace > 0 && drive.AvailableFreeSpace < required)
                        throw new ArchiveException(
                            ArchiveErrorKind.DiskFull,
                            $"目标磁盘剩余空间不足，需要约 {FormatUtil.FormatSize(required)}。");
                }
                catch (ArgumentException)
                {
                    // ignore invalid drive root
                }
            }

            List<string>? includes = null;
            if (options.SelectedOnly)
            {
                var selected = _entries.Where(e => e.IsSelected).ToList();
                if (selected.Count == 0)
                {
                    ShowMessage("请先勾选要解压的条目。");
                    return;
                }
                if (selected.Count < _entries.Count)
                    includes = selected.Select(e => e.FullPath).ToList();
            }

            var unsafeEntries = PathGuard.FindUnsafeEntries(_entries);
            if (unsafeEntries.Count > 0)
            {
                warnings.Add($"已跳过 {unsafeEntries.Count} 个包含不安全路径的条目。");
                if (includes == null)
                {
                    var safe = _entries.Where(e => PathGuard.IsSafeRelativePath(e.FullPath)).ToList();
                    if (safe.Count == 0)
                        throw new ArchiveException(ArchiveErrorKind.Unsupported, "压缩包内没有可安全解压的条目。");
                    includes = safe.Select(e => e.FullPath).ToList();
                }
                else
                {
                    includes = includes.Where(PathGuard.IsSafeRelativePath).ToList();
                    if (includes.Count == 0)
                        throw new ArchiveException(ArchiveErrorKind.Unsupported, "选中的条目都包含不安全路径。");
                }
            }

            staging = Path.Combine(target, ".ycompress-tmp-" + Guid.NewGuid().ToString("N"));
            var progress = new Progress<ProgressInfo>(p =>
            {
                ProgressValue = Math.Clamp(p.Percent * 0.85, 0, 85);
                StatusText = p.Status;
                UpdateSpeed(p.Percent);
            });

            var password = options.Password ?? _password;
            StagingResult stagingResult;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    stagingResult = await Engine.ExtractToStagingAsync(
                        _archivePath, staging, includes, password, _encodingMode, progress, _cts.Token);
                    break;
                }
                catch (ArchiveException ex) when (ex.Kind == ArchiveErrorKind.Password)
                {
                    if (attempt >= 2) throw;
                    var entered = PromptPassword(attempt == 0
                        ? "该压缩包已加密，请输入密码。"
                        : "密码不正确，请重新输入。");
                    if (entered == null) throw new OperationCanceledException();
                    password = entered;
                }
            }

            Logger.Info($"暂存区解压完成：{stagingResult.FileCount} 个文件，{stagingResult.TotalSize} 字节，失败 {stagingResult.Failures.Count}");

            if (!string.IsNullOrEmpty(password)) _password = password;

            var policy = options.Overwrite;
            if (policy == OverwritePolicy.Ask)
            {
                var conflicts = FileMerger.FindConflicts(staging, target);
                if (conflicts.Count > 0)
                {
                    var chosen = ConflictDialog.Ask(Owner, conflicts);
                    if (chosen == null) throw new OperationCanceledException();
                    policy = chosen.Value;
                }
                else
                {
                    policy = OverwritePolicy.Overwrite;
                }
            }

            var mergeProgress = new Progress<ProgressInfo>(p =>
            {
                ProgressValue = 85 + p.Percent * 0.15;
                StatusText = p.Status;
                UpdateSpeed(85 + p.Percent * 0.15);
            });

            var merge = await FileMerger.MergeAsync(
                staging, target, policy, mergeProgress, _cts.Token);

            Logger.Info($"写入目标目录完成：写入 {merge.ExtractedFiles}，覆盖 {merge.OverwrittenFiles}，跳过 {merge.SkippedFiles}，重命名 {merge.RenamedFiles}，失败 {merge.Failures.Count}");

            ProgressValue = 100;
            StatusText = "解压完成";

            warnings.AddRange(stagingResult.Warnings);
            warnings.AddRange(merge.Warnings);

            var failures = new List<string>();
            failures.AddRange(stagingResult.Failures);
            failures.AddRange(merge.Failures);

            bool anyExtracted = merge.ExtractedFiles > 0 || stagingResult.FileCount > 0;
            result = new OperationResult
            {
                Success = failures.Count == 0,
                Partial = failures.Count > 0 && anyExtracted,
                Message = failures.Count == 0
                    ? "解压完成。"
                    : anyExtracted ? "解压完成，但部分条目失败。" : "解压失败，条目已损坏或无法读取。",
                TargetDirectory = target,
                ExtractedFiles = merge.ExtractedFiles,
                SkippedFiles = merge.SkippedFiles,
                RenamedFiles = merge.RenamedFiles,
                OverwrittenFiles = merge.OverwrittenFiles,
                CreatedFolders = merge.CreatedFolders,
                Failures = failures,
                Warnings = warnings,
                Details = stagingResult.Output
            };

            if (_archivePath != null)
            {
                Settings.AddRecent(_archivePath);
                _store.Save(Settings);
            }
        }
        catch (OperationCanceledException)
        {
            Logger.Warn("解压已取消");
            StatusText = "已取消";
        }
        catch (ArchiveException ex)
        {
            Logger.Error("解压失败：" + (_archivePath ?? ""), ex);
            error = ex.Message;
            StatusText = "解压失败";
        }
        catch (Exception ex)
        {
            Logger.Error("解压异常：" + (_archivePath ?? ""), ex);
            error = "解压失败：" + ex.Message;
            StatusText = "解压失败";
        }
        finally
        {
            FileMerger.CleanupStaging(staging);
            _cts?.Dispose();
            _cts = null;
            SetBusy(false);
            ProgressValue = 0;
            Logger.Info("解压流程收尾");
        }

        if (result != null)
        {
            Logger.Info("显示解压结果对话框");
            ResultDialog.Show(Owner, result);
            Logger.Info("解压结果对话框已关闭");
            if (result.Success && options.OpenFolderAfter && result.TargetDirectory != null)
                OpenFolder(result.TargetDirectory);
        }
        else if (error != null)
        {
            ShowError(error);
        }
    }

    private async Task TestAsync()
    {
        if (!HasArchive || _archivePath == null) return;

        SetBusy(true, "正在测试压缩包…", true);
        _cts = new CancellationTokenSource();
        _operationStart = DateTime.Now;
        _lastSpeedUpdate = DateTime.MinValue;
        _operationTotalBytes = _archiveInfo?.TotalSize ?? 0;
        OperationResult? result = null;
        string? error = null;

        try
        {
            var progress = new Progress<ProgressInfo>(p =>
            {
                ProgressValue = p.Percent;
                StatusText = p.Status;
                UpdateSpeed(p.Percent);
            });

            var password = _password;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    result = await Engine.TestAsync(
                        _archivePath, password, _encodingMode, progress, _cts.Token);
                    break;
                }
                catch (ArchiveException ex) when (ex.Kind == ArchiveErrorKind.Password)
                {
                    if (attempt >= 2) throw;
                    var entered = PromptPassword(attempt == 0
                        ? "该压缩包已加密，请输入密码。"
                        : "密码不正确，请重新输入。");
                    if (entered == null) throw new OperationCanceledException();
                    password = entered;
                }
            }

            if (!string.IsNullOrEmpty(password)) _password = password;
            StatusText = result?.Success == true ? "测试完成" : "测试发现问题";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消";
        }
        catch (ArchiveException ex)
        {
            Logger.Error("测试失败：" + _archivePath, ex);
            error = ex.Message;
            StatusText = "测试失败";
        }
        catch (Exception ex)
        {
            Logger.Error("测试异常：" + _archivePath, ex);
            error = "测试失败：" + ex.Message;
            StatusText = "测试失败";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            ProgressValue = 0;
        }

        if (result != null)
            ResultDialog.Show(Owner, result);
        else if (error != null)
            ShowError(error);
    }

    public async Task OpenCreateDialogAsync(IEnumerable<string> sources)
    {
        if (IsBusy)
        {
            ShowMessage("当前有任务正在进行，请稍后再试。");
            return;
        }

        var dialog = new CreateDialog(sources.ToList(), Settings, Owner);
        if (dialog.ShowDialog() != true) return;
        await RunCreateAsync(dialog.Options);
    }

    private async Task RunCreateAsync(CreateOptions options)
    {
        if (IsBusy) return;

        SetBusy(true, "正在准备压缩…", true);
        _cts = new CancellationTokenSource();
        _operationStart = DateTime.Now;
        _lastSpeedUpdate = DateTime.MinValue;

        OperationResult? result = null;
        string? error = null;

        try
        {
            _operationTotalBytes = await Task.Run(
                () => options.Sources.Sum(s => FormatUtil.GetPathSize(s, _cts.Token)),
                _cts.Token);

            var progress = new Progress<ProgressInfo>(p =>
            {
                ProgressValue = p.Percent;
                StatusText = p.Status;
                UpdateSpeed(p.Percent);
            });

            result = await Engine.CreateAsync(options, progress, _cts.Token);
            ProgressValue = 100;
            StatusText = "压缩完成";

            if (options.DeleteSourcesAfter)
            {
                var failures = DeleteSources(options.Sources);
                if (failures.Count > 0)
                {
                    result.Warnings.AddRange(failures);
                    result.Message += " 部分源文件未能删除。";
                }
            }

            if (!string.IsNullOrEmpty(result.OutputPath))
            {
                Settings.LastOutputDir = Path.GetDirectoryName(result.OutputPath) ?? "";
                Settings.AddRecent(result.OutputPath);
                _store.Save(Settings);
                RefreshRecentFiles();
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消";
        }
        catch (ArchiveException ex)
        {
            Logger.Error("压缩失败", ex);
            error = ex.Message;
            StatusText = "压缩失败";
        }
        catch (Exception ex)
        {
            Logger.Error("压缩异常", ex);
            error = "压缩失败：" + ex.Message;
            StatusText = "压缩失败";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            ProgressValue = 0;
        }

        if (result != null)
            ResultDialog.Show(Owner, result);
        else if (error != null)
            ShowError(error);
    }

    private static List<string> DeleteSources(IEnumerable<string> sources)
    {
        var failures = new List<string>();
        foreach (var source in sources)
        {
            try
            {
                if (File.Exists(source)) File.Delete(source);
                else if (Directory.Exists(source)) Directory.Delete(source, true);
            }
            catch (Exception ex)
            {
                failures.Add($"无法删除源文件 {source}：{ex.Message}");
            }
        }
        return failures;
    }

    private async Task ReloadForEncodingAsync()
    {
        if (_archivePath == null || IsBusy) return;

        SetBusy(true, "正在按新编码重新读取…", true);
        _cts = new CancellationTokenSource();
        try
        {
            var info = await Engine.ListAsync(_archivePath, _password, _encodingMode, _cts.Token);
            ApplyArchive(_archivePath, info, _password);
            StatusText = $"编码已切换为 {_encodingMode.DisplayName()}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消";
        }
        catch (ArchiveException ex)
        {
            Logger.Error("切换编码失败", ex);
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            Logger.Error("切换编码异常", ex);
            ShowError("切换编码失败：" + ex.Message);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void OpenSettings()
    {
        var dialog = new SettingsWindow(Settings, Owner);
        if (dialog.ShowDialog() != true) return;

        Settings = dialog.SavedSettings;
        _store.Save(Settings);
        ThemeManager.Apply(Settings.Theme);
        Logger.SetLevel(Settings.LogLevel);
        IsInfoPanelVisible = Settings.ShowInfoPanel;
        RefreshRecentFiles();
        RefreshCommands();
        StatusText = "设置已保存";
    }

    private void ToggleShellRegistration()
    {
        try
        {
            if (ShellIntegration.IsContextMenuRegistered())
            {
                ShellIntegration.Unregister(Settings.FileAssociations);
                Settings.ContextMenuRegistered = false;
                Settings.FileAssociations = false;
                ShowMessage("已注销右键菜单。");
            }
            else
            {
                ShellIntegration.Register(Settings.FileAssociations);
                Settings.ContextMenuRegistered = true;
                ShowMessage("已注册右键菜单。Windows 11 中可在「显示更多选项」里找到。");
            }
            _store.Save(Settings);
        }
        catch (Exception ex)
        {
            Logger.Error("注册右键菜单失败", ex);
            ShowError("注册右键菜单失败：" + ex.Message);
        }
    }

    public void HandleDrop(string[] paths)
    {
        if (IsBusy)
        {
            ShowMessage("当前有任务正在进行，请稍后再试。");
            return;
        }

        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (existing.Count == 0) return;

        if (existing.Count == 1 && File.Exists(existing[0]) && FormatDetector.IsArchiveFile(existing[0]))
        {
            _ = LoadArchiveAsync(existing[0]);
            return;
        }

        _ = OpenCreateDialogAsync(existing);
    }

    public void SaveWindowState(double width, double height, bool maximized)
    {
        Settings.WindowWidth = Math.Max(820, width);
        Settings.WindowHeight = Math.Max(520, height);
        Settings.WindowMaximized = maximized;
        _store.Save(Settings);
    }

    private void SetBusy(bool busy, string? status = null, bool indeterminate = false)
    {
        IsBusy = busy;
        IsProgressIndeterminate = busy && indeterminate;
        if (status != null) StatusText = status;
        if (!busy)
        {
            SpeedText = "";
            RemainingText = "";
        }
        OnPropertyChanged(nameof(ProgressText));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        ExtractCommand.RaiseCanExecuteChanged();
        ExtractHereCommand.RaiseCanExecuteChanged();
        TestCommand.RaiseCanExecuteChanged();
        CreateCommand.RaiseCanExecuteChanged();
        SettingsCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        SelectAllCommand.RaiseCanExecuteChanged();
        SelectNoneCommand.RaiseCanExecuteChanged();
        CopyPathCommand.RaiseCanExecuteChanged();
        CloseArchiveCommand.RaiseCanExecuteChanged();
        RegisterShellCommand.RaiseCanExecuteChanged();
        OpenRecentCommand.RaiseCanExecuteChanged();
    }

    private void UpdateSpeed(double percent)
    {
        if (_operationTotalBytes <= 0) return;
        var now = DateTime.Now;
        if ((now - _lastSpeedUpdate).TotalMilliseconds < 500 && percent < 99.9) return;
        _lastSpeedUpdate = now;

        var elapsed = (now - _operationStart).TotalSeconds;
        if (elapsed < 0.3) return;

        var processed = _operationTotalBytes * Math.Clamp(percent, 0, 100) / 100.0;
        var speed = processed / elapsed;
        if (speed <= 0) return;

        SpeedText = FormatUtil.FormatSpeed(speed);
        var remaining = (_operationTotalBytes - processed) / speed;
        RemainingText = remaining > 0
            ? "剩余 " + FormatUtil.FormatDuration(TimeSpan.FromSeconds(remaining))
            : "";
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // ignore
        }
    }

    private string? PromptPassword(string message)
    {
        var dialog = new PasswordDialog(message) { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Password : null;
    }

    private static void ShowMessage(string message)
    {
        if (Owner != null)
            MessageBox.Show(Owner, message, "Y压缩", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(message, "Y压缩", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void ShowError(string message)
    {
        if (Owner != null)
            MessageBox.Show(Owner, message, "Y压缩", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            MessageBox.Show(message, "Y压缩", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
