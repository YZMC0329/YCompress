using System.Windows;
using System.Windows.Threading;
using YCompress.Models;
using YCompress.Services;
using YCompress.Setup;
using YCompress.ViewModels;
using YCompress.Views;

namespace YCompress;

public partial class App : Application
{
    private readonly SettingsStore _settingsStore = new();
    private SingleInstanceManager? _singleInstance;
    private AppSettings _settings = new();
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private bool _setupMode;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnAnyWindowLoaded));
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (_setupMode) InstallerEngine.Log("未处理的安装程序异常：" + args.ExceptionObject);
            else Logger.Error("未处理的应用异常", args.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            if (_setupMode) InstallerEngine.Log("未观察的安装程序任务异常：" + args.Exception);
            else Logger.Error("未观察的任务异常", args.Exception);
            args.SetObserved();
        };

        // 内置安装 / 修复 / 卸载程序：所有界面与载荷都嵌入在当前 EXE 内
        if (BuiltInSetup.IsSetupInvocation(e.Args))
        {
            await RunBuiltInSetupAsync(e.Args);
            return;
        }

        var options = CommandLineOptions.Parse(e.Args);

        // 正常启动应用前检查安装目录的配套文件（CLI 操作与 -silent 模式除外）
        bool skipInstallCheck = options.Silent ||
                                options.Mode is CliMode.Register or CliMode.Unregister or CliMode.Help;
        if (!skipInstallCheck)
        {
            var missing = BuiltInSetup.GetMissingCompanionFiles(AppContext.BaseDirectory);
            if (missing.Count > 0)
            {
                RunForcedSetup(missing);
                return;
            }
        }

        _settings = _settingsStore.Load();
        Logger.Initialize(_settings.LogLevel);
        Logger.Info("命令行参数：" + Logger.RedactArguments(e.Args));
        ThemeManager.Apply(_settings.Theme);

        // 注册/注销资源管理器集成，不启动界面
        if (options.Mode is CliMode.Register or CliMode.Unregister)
        {
            int code = 0;
            try
            {
                if (options.Mode == CliMode.Register)
                {
                    ShellIntegration.Register(true);
                    _settings.ContextMenuRegistered = true;
                    _settings.FileAssociations = true;
                }
                else
                {
                    ShellIntegration.Unregister(true);
                    _settings.ContextMenuRegistered = false;
                    _settings.FileAssociations = false;
                }
                _settingsStore.Save(_settings);
                ConsoleHelper.WriteLine(options.Mode == CliMode.Register
                    ? "Y压缩 已注册右键菜单。"
                    : "Y压缩 已注销右键菜单。");
            }
            catch (Exception ex)
            {
                Logger.Error("更新资源管理器集成失败", ex);
                ConsoleHelper.WriteLine("操作失败：" + ex.Message);
                code = 1;
            }
            Shutdown(code);
            return;
        }

        if (options.Mode == CliMode.Help)
        {
            if (ConsoleHelper.Attach())
                ConsoleHelper.WriteLine(CliRunner.Usage);
            else
                MessageBox.Show(CliRunner.Usage, "Y压缩 命令行", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        // 纯命令行模式：不显示界面
        if (options.Silent)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = await CliRunner.RunAsync(options);
            Shutdown(code);
            return;
        }

        if (options.ParseError != null && options.Mode == CliMode.None)
        {
            MessageBox.Show(options.ParseError + Environment.NewLine + Environment.NewLine + CliRunner.Usage,
                "Y压缩", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
            return;
        }

        // 单实例：已有窗口时把参数转交给它
        if (_settings.SingleInstance)
        {
            _singleInstance = new SingleInstanceManager();
            if (!_singleInstance.TryAcquire())
            {
                _singleInstance.Dispose();
                _singleInstance = null;
                if (e.Args.Length > 0)
                    await SingleInstanceManager.SendToExistingAsync(e.Args);
                else
                    await SingleInstanceManager.SendToExistingAsync(Array.Empty<string>());
                Shutdown(0);
                return;
            }
        }

        _viewModel = new MainViewModel(_settings);
        _mainWindow = new MainWindow(_viewModel);
        MainWindow = _mainWindow;
        _mainWindow.Show();

        if (_singleInstance != null)
            _singleInstance.StartServer(HandleIncomingAsync, CancellationToken.None);

        if (options.Mode != CliMode.None || options.ParseError != null)
        {
            await Dispatcher.InvokeAsync(
                async () => await _viewModel.HandleStartupAsync(options),
                DispatcherPriority.ApplicationIdle);
        }
    }

    private async Task RunBuiltInSetupAsync(string[] args)
    {
        _setupMode = true;
        var setupOptions = SetupOptions.Parse(args);

        try
        {
            string exeName = Path.GetFileName(InstallerEngine.ExePath);
            if (string.Equals(exeName, "uninstall.exe", StringComparison.OrdinalIgnoreCase) && !setupOptions.Uninstall)
                setupOptions.Uninstall = true;
        }
        catch
        {
            // ignore
        }

        if (setupOptions.Silent)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = await Task.Run(() => BuiltInSetup.RunSilent(setupOptions, args));
            Shutdown(code);
            return;
        }

        if (setupOptions.Uninstall && !setupOptions.Elevated && InstallerEngine.NeedsElevationForUninstall(setupOptions))
        {
            if (BuiltInSetup.RelaunchElevated(args, false, true, out int exitCode))
                Shutdown(0);
            else
                Shutdown(exitCode == 0 ? 1 : exitCode);
            return;
        }

        ShutdownMode = ShutdownMode.OnLastWindowClose;
        var window = new SetupWindow(setupOptions);
        MainWindow = window;
        window.Show();
    }

    private void RunForcedSetup(List<string> missing)
    {
        _setupMode = true;
        var setupOptions = BuiltInSetup.CreateForcedOptions(missing);
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        var window = new SetupWindow(setupOptions);
        MainWindow = window;
        window.Show();
    }

    private async Task HandleIncomingAsync(string[] args)
    {
        await Dispatcher.InvokeAsync(() =>
        {
            if (_mainWindow != null)
            {
                if (_mainWindow.WindowState == WindowState.Minimized)
                    _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Show();
                _mainWindow.Activate();
                _mainWindow.Topmost = true;
                _mainWindow.Topmost = false;
            }

            if (_viewModel == null) return;
            if (args.Length == 0) return;

            var options = CommandLineOptions.Parse(args);
            switch (options.Mode)
            {
                case CliMode.Register:
                    try { ShellIntegration.Register(true); } catch (Exception ex) { Logger.Error("注册失败", ex); }
                    return;
                case CliMode.Unregister:
                    try { ShellIntegration.Unregister(true); } catch (Exception ex) { Logger.Error("注销失败", ex); }
                    return;
                case CliMode.Help:
                    return;
                case CliMode.None:
                    if (options.ParseError != null)
                        MessageBox.Show(_mainWindow, options.ParseError, "Y压缩",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
            }

            _ = _viewModel.HandleStartupAsync(options);
        });
    }

    private static void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window)
        {
            WindowThemeHelper.Apply(window);
            window.Activated -= OnWindowActivated;
            window.Activated += OnWindowActivated;
            window.Dispatcher.BeginInvoke(new Action(() => WindowThemeHelper.Apply(window)), DispatcherPriority.Loaded);
        }
    }

    private static void OnWindowActivated(object? sender, EventArgs e)
    {
        if (sender is Window window)
            WindowThemeHelper.Apply(window);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_setupMode) InstallerEngine.Log("安装程序界面线程未处理异常：" + e.Exception);
        else Logger.Error("界面线程未处理异常", e.Exception);
        try
        {
            MessageBox.Show(
                "发生未处理的错误：" + e.Exception.Message +
                Environment.NewLine + Environment.NewLine +
                "详细信息已写入日志。",
                "Y压缩",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // ignore
        }
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_setupMode)
            Logger.Info($"应用退出，退出码 {e.ApplicationExitCode}");
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }
}
