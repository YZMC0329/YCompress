#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace YCompress.Setup
{
    public sealed class SetupWindow : Window
    {
        private readonly SetupOptions _options;
        private readonly bool _uninstallMode;
        private readonly FrameworkElement _ui;
        private readonly ResourceDictionary _res;
        private readonly FrameworkElement[] _installPages;
        private readonly FrameworkElement[] _uninstallPages;
        private readonly Border[] _stepBg = new Border[5];
        private readonly Border[] _stepDot = new Border[5];
        private readonly TextBlock[] _stepNum = new TextBlock[5];
        private readonly TextBlock[] _stepCheck = new TextBlock[5];
        private readonly TextBlock[] _stepLabel = new TextBlock[5];
        private readonly Grid[] _stages = new Grid[5];
        private readonly TextBlock[] _stageGlyph = new TextBlock[5];
        private readonly TextBlock[] _stageLabel = new TextBlock[5];

        private CheckBox _chkAgree;
        private CheckBox _chkDesktop;
        private CheckBox _chkContext;
        private CheckBox _chkLaunch;
        private TextBox _txtPath;
        private RadioButton _rbAll;
        private RadioButton _rbUser;
        private Button _btnPrimary;
        private Button _btnBack;
        private Button _btnSecondary;
        private Button _btnClose;
        private TextBlock _txtBusyFooter;
        private ProgressBar _progress;
        private TextBlock _txtPercent;
        private Border _installPulse;
        private TextBlock _titleBarText;

        private int _page;
        private bool _busy;
        private string _busyText = "";
        private bool _suppressMode;
        private bool _installDone;
        private bool _uninstallDone;
        private bool _launchAfter;
        private bool _elevatedLaunch;
        private bool _cleanupScheduled;
        private string _installDir = "";

        public SetupWindow(SetupOptions options)
        {
            _options = options ?? new SetupOptions();
            _uninstallMode = _options.Uninstall;

            Title = _uninstallMode ? "卸载 Y压缩" : "Y压缩 安装程序";
            Width = 952;
            Height = 652;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Icon = LoadWindowIcon();

            try
            {
                using (var stream = InstallerEngine.OpenResource("SetupUI.xaml"))
                {
                    _ui = (FrameworkElement)XamlReader.Load(stream);
                }
            }
            catch (Exception ex)
            {
                throw new InstallerException("界面资源加载失败：" + ex.Message, ex);
            }

            _res = _ui.Resources;
            Content = _ui;

            _installPages = new FrameworkElement[]
            {
                N<FrameworkElement>("PageWelcome"),
                N<FrameworkElement>("PageLocation"),
                N<FrameworkElement>("PageOptions"),
                N<FrameworkElement>("PageInstalling"),
                N<FrameworkElement>("PageFinish")
            };
            _uninstallPages = new FrameworkElement[]
            {
                N<FrameworkElement>("PageUninstallConfirm"),
                _installPages[3],
                _installPages[4]
            };

            for (int i = 0; i < 5; i++)
            {
                string p = "Step" + (i + 1);
                _stepBg[i] = N<Border>(p + "Bg");
                _stepDot[i] = N<Border>(p + "Dot");
                _stepNum[i] = N<TextBlock>(p + "Num");
                _stepCheck[i] = N<TextBlock>(p + "Check");
                _stepLabel[i] = N<TextBlock>(p + "Label");

                string s = "Stage" + (i + 1);
                _stages[i] = N<Grid>(s);
                _stageGlyph[i] = N<TextBlock>(s + "Glyph");
                _stageLabel[i] = N<TextBlock>(s + "Label");
            }

            _chkAgree = N<CheckBox>("ChkAgree");
            _chkDesktop = N<CheckBox>("ChkDesktop");
            _chkContext = N<CheckBox>("ChkContext");
            _chkLaunch = N<CheckBox>("ChkLaunch");
            _txtPath = N<TextBox>("TxtInstallPath");
            _rbAll = N<RadioButton>("RbAll");
            _rbUser = N<RadioButton>("RbUser");
            _btnPrimary = N<Button>("BtnPrimary");
            _btnBack = N<Button>("BtnBack");
            _btnSecondary = N<Button>("BtnSecondary");
            _btnClose = N<Button>("BtnClose");
            _txtBusyFooter = N<TextBlock>("TxtBusyFooter");
            _progress = N<ProgressBar>("InstallProgress");
            _txtPercent = N<TextBlock>("TxtProgressPercent");
            _installPulse = N<Border>("InstallPulse");
            _titleBarText = N<TextBlock>("TitleBarText");

            AttachEvents();
        }

        private T N<T>(string name) where T : class
        {
            var element = _ui.FindName(name) as T;
            if (element == null)
                throw new InstallerException("安装界面元素缺失：" + name);
            return element;
        }

        private static ImageSource LoadWindowIcon()
        {
            try
            {
                byte[] bytes = InstallerEngine.ReadResourceBytes("payload.app.ico");
                using (var ms = new MemoryStream(bytes))
                {
                    return BitmapFrame.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                }
            }
            catch
            {
                return null;
            }
        }

        private void AttachEvents()
        {
            N<Grid>("TitleBar").MouseLeftButtonDown += TitleBar_MouseLeftButtonDown;
            _btnClose.Click += delegate { Close(); };
            _chkAgree.Checked += delegate { UpdateFooter(); };
            _chkAgree.Unchecked += delegate { UpdateFooter(); };
            N<Button>("BtnViewLicense").Click += delegate { ShowLicenseDialog(); };
            N<Button>("BtnDotNetDownload").Click += delegate { InstallerEngine.OpenDownloadPage(); };
            N<Button>("BtnFinishDotNet").Click += delegate { InstallerEngine.OpenDownloadPage(); };

            _rbAll.Checked += Mode_Checked;
            _rbUser.Checked += Mode_Checked;
            _txtPath.TextChanged += TxtPath_TextChanged;
            N<Button>("BtnBrowse").Click += BtnBrowse_Click;

            _btnBack.Click += delegate { GoBack(); };
            _btnPrimary.Click += delegate { PrimaryAction(); };
            _btnSecondary.Click += delegate { SecondaryAction(); };

            Closing += SetupWindow_Closing;
            Loaded += SetupWindow_Loaded;
        }

        private void SetupWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_uninstallMode)
                InitializeUninstall();
            else
                InitializeInstall();
        }

        private void InitializeInstall()
        {
            UpdateRuntimeCard();

            if (_options.RepairMode)
            {
                N<TextBlock>("WelcomeTitle").Text = "修复安装 Y压缩";
                N<TextBlock>("WelcomeSubtitle").Text = "检测到安装目录缺少必要文件，请完成修复安装以继续使用。";
            }
            if (!string.IsNullOrWhiteSpace(_options.ForcedNotice))
            {
                N<Border>("ForcedNoticeCard").Visibility = Visibility.Visible;
                N<TextBlock>("TxtForcedNotice").Text = _options.ForcedNotice;
            }
            else
            {
                N<Border>("ForcedNoticeCard").Visibility = Visibility.Collapsed;
            }

            _chkAgree.IsChecked = false;
            _chkDesktop.IsChecked = _options.Desktop;
            _chkContext.IsChecked = _options.ContextMenu;
            _chkLaunch.IsChecked = _options.Launch;

            bool allUsers = _options.AllUsersSpecified ? _options.AllUsers : _options.AllUsers;
            _suppressMode = true;
            _rbAll.IsChecked = allUsers;
            _rbUser.IsChecked = !allUsers;
            _txtPath.Text = string.IsNullOrWhiteSpace(_options.Dir)
                ? InstallerEngine.GetDefaultDir(allUsers)
                : _options.Dir;
            _suppressMode = false;
            UpdateSpaceInfo();
            ClearPathError();

            if (_options.Elevated)
            {
                _installDir = InstallerEngine.ResolveInstallDir(_options);
                _launchAfter = _options.Launch;
                _elevatedLaunch = true;
                ConfigureInstallStages();
                ResetProgress("正在准备安装目录…", _installDir);
                ShowPage(3, false);
                Dispatcher.BeginInvoke(new Action(delegate { StartInstallAsync(BuildEffectiveOptions()); }));
            }
            else
            {
                ShowPage(0, false);
            }
        }

        private void InitializeUninstall()
        {
            _installDir = InstallerEngine.ResolveUninstallDir(_options);
            N<TextBlock>("SidebarSubtitle").Text = "卸载程序 · v" + InstallerEngine.AppVersion;
            _titleBarText.Text = "Y压缩 卸载程序";
            N<TextBlock>("TxtUninstallDirLine").Text = "程序文件：" + _installDir + " 中的 Y压缩 及组件";
            N<CheckBox>("ChkDeleteData").IsChecked = _options.DeleteData;

            _stepLabel[0].Text = "确认卸载";
            _stepBg[1].Visibility = Visibility.Collapsed;
            _stepBg[2].Visibility = Visibility.Collapsed;
            _stepLabel[3].Text = "正在卸载";
            _stepLabel[4].Text = "完成";
            ShowPage(0, false);
        }

        private void UpdateRuntimeCard()
        {
            bool has = RuntimeDetector.HasNet8Desktop();
            var card = N<Border>("RuntimeCard");
            var iconBg = N<Border>("RuntimeIconBg");
            var glyph = N<TextBlock>("RuntimeGlyph");
            var title = N<TextBlock>("RuntimeTitle");
            var detail = N<TextBlock>("RuntimeDetail");
            var btn = N<Button>("BtnDotNetDownload");

            if (has)
            {
                card.Background = Brush("#10251F");
                card.BorderBrush = Brush("#1E4D3F");
                iconBg.Background = Brush("#123B32");
                glyph.Foreground = Brush("#34D399");
                glyph.Text = "\uE73E";
                title.Text = "运行环境已就绪";
                title.Foreground = Brush("#D1FAE5");
                detail.Text = "已检测到 .NET 8 Desktop Runtime";
                detail.Foreground = Brush("#6EE7B7");
                btn.Visibility = Visibility.Collapsed;
            }
            else
            {
                card.Background = Brush("#2A2110");
                card.BorderBrush = Brush("#6B4E16");
                iconBg.Background = Brush("#3B2A0B");
                glyph.Foreground = Brush("#FBBF24");
                glyph.Text = "\uE7BA";
                title.Text = "未检测到 .NET 8 Desktop Runtime";
                title.Foreground = Brush("#FDE68A");
                detail.Text = "安装完成后请先安装该运行时，再启动 Y压缩";
                detail.Foreground = Brush("#FCD34D");
                btn.Visibility = Visibility.Visible;
            }
        }

        private void Mode_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressMode) return;
            bool all = _rbAll.IsChecked == true;
            _suppressMode = true;
            _txtPath.Text = InstallerEngine.GetDefaultDir(all);
            _suppressMode = false;
            ClearPathError();
            UpdateSpaceInfo();
        }

        private void TxtPath_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressMode) return;
            ClearPathError();
            UpdateSpaceInfo();
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            string picked = FolderPicker.PickFolder(this, _txtPath.Text);
            if (!string.IsNullOrEmpty(picked))
            {
                _txtPath.Text = picked;
                _txtPath.CaretIndex = _txtPath.Text.Length;
                ClearPathError();
                UpdateSpaceInfo();
            }
        }

        private void ClearPathError()
        {
            var err = N<TextBlock>("TxtPathError");
            err.Visibility = Visibility.Collapsed;
            err.Text = "";
        }

        private void ShowPathError(string message)
        {
            var err = N<TextBlock>("TxtPathError");
            err.Text = message;
            err.Visibility = Visibility.Visible;
        }

        private void UpdateSpaceInfo()
        {
            var text = N<TextBlock>("TxtSpaceInfo");
            try
            {
                string raw = InstallerEngine.StripQuotes(_txtPath.Text);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    text.Text = "需要约 8 MB 磁盘空间";
                    return;
                }
                string full = Path.GetFullPath(raw);
                string root = Path.GetPathRoot(full);
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    text.Text = "目标磁盘可用空间 " + FormatSize(drive.AvailableFreeSpace) + " · 需要约 8 MB";
                    return;
                }
            }
            catch
            {
                // ignore invalid path while typing
            }
            text.Text = "需要约 8 MB 磁盘空间";
        }

        private static string FormatSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return unit == 0 ? bytes + " B" : value.ToString("0.##", CultureInfo.InvariantCulture) + " " + units[unit];
        }

        private bool ValidateLocation()
        {
            string full, error;
            bool all = _rbAll.IsChecked == true;
            if (!InstallerEngine.ValidateInstallDir(_txtPath.Text, all, out full, out error))
            {
                ShowPathError(error);
                _txtPath.Focus();
                return false;
            }
            ClearPathError();
            _installDir = full;
            return true;
        }

        private void UpdateSummary()
        {
            _installDir = _installDir ?? "";
            N<TextBlock>("TxtSummaryPath").Text = _installDir;
            N<TextBlock>("TxtSummaryMode").Text = _rbAll.IsChecked == true ? "为所有用户安装" : "仅为我安装";
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && e.ClickCount == 1)
            {
                try { DragMove(); } catch { }
            }
        }

        private void SetupWindow_Closing(object sender, CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }
            if (_uninstallMode && _uninstallDone && !_cleanupScheduled)
            {
                _cleanupScheduled = true;
                InstallerEngine.ScheduleDirectoryRemoval(_installDir);
            }
        }

        // ------------------------------------------------------------ 页面与步骤

        private void ShowPage(int index, bool animate)
        {
            _page = index;
            var pages = _uninstallMode ? _uninstallPages : _installPages;
            foreach (var p in pages)
                p.Visibility = Visibility.Collapsed;

            var page = pages[index];
            page.Visibility = Visibility.Visible;
            if (animate) AnimatePage(page);
            UpdateSteps();
            UpdateFooter();
            if (!_uninstallMode && index == 2)
                UpdateSummary();
        }

        private static void AnimatePage(FrameworkElement page)
        {
            page.Opacity = 0;
            var transform = new TranslateTransform(0, 12);
            page.RenderTransform = transform;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)));
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease });
        }

        private void UpdateSteps()
        {
            int currentStep = _uninstallMode ? (_page == 0 ? 0 : (_page == 1 ? 3 : 4)) : _page;
            for (int i = 0; i < 5; i++)
            {
                if (_uninstallMode && (i == 1 || i == 2)) continue;
                StageState state = i < currentStep ? StageState.Done : (i == currentStep ? StageState.Active : StageState.Pending);
                ApplyStep(i, state);
            }
        }

        private void ApplyStep(int index, StageState state)
        {
            var bg = _stepBg[index];
            var dot = _stepDot[index];
            var num = _stepNum[index];
            var check = _stepCheck[index];
            var label = _stepLabel[index];

            if (state == StageState.Active)
            {
                bg.Background = Brush("#1A3053");
                bg.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x3B, 0x82, 0xF6));
                dot.Background = Brush("#2563EB");
                num.Visibility = Visibility.Visible;
                num.Foreground = Brushes.White;
                check.Visibility = Visibility.Collapsed;
                label.Foreground = Brush("#F8FAFC");
                label.FontWeight = FontWeights.SemiBold;
            }
            else if (state == StageState.Done)
            {
                bg.Background = Brushes.Transparent;
                bg.BorderBrush = Brushes.Transparent;
                dot.Background = Brush("#1D4ED8");
                num.Visibility = Visibility.Collapsed;
                check.Visibility = Visibility.Visible;
                label.Foreground = Brush("#94A3B8");
                label.FontWeight = FontWeights.Normal;
            }
            else
            {
                bg.Background = Brushes.Transparent;
                bg.BorderBrush = Brushes.Transparent;
                dot.Background = Brush("#152238");
                num.Visibility = Visibility.Visible;
                num.Foreground = Brush("#64748B");
                check.Visibility = Visibility.Collapsed;
                label.Foreground = Brush("#64748B");
                label.FontWeight = FontWeights.Normal;
            }
        }

        private void SetPrimary(string text, string styleKey, bool enabled)
        {
            _btnPrimary.Content = text;
            _btnPrimary.Style = (Style)_res[styleKey];
            _btnPrimary.IsEnabled = enabled;
            _btnPrimary.Visibility = Visibility.Visible;
        }

        private void UpdateFooter()
        {
            if (_busy)
            {
                _btnBack.Visibility = Visibility.Collapsed;
                _btnSecondary.Visibility = Visibility.Collapsed;
                _btnPrimary.Visibility = Visibility.Collapsed;
                _txtBusyFooter.Text = _busyText;
                _txtBusyFooter.Visibility = Visibility.Visible;
                return;
            }

            _txtBusyFooter.Visibility = Visibility.Collapsed;

            if (!_uninstallMode)
            {
                switch (_page)
                {
                    case 0:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        SetPrimary("下一步", "PrimaryButton", _chkAgree.IsChecked == true);
                        break;
                    case 1:
                        _btnBack.Visibility = Visibility.Visible;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        SetPrimary("下一步", "PrimaryButton", true);
                        break;
                    case 2:
                        _btnBack.Visibility = Visibility.Visible;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        SetPrimary("开始安装", "PrimaryButton", true);
                        break;
                    case 3:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        _btnPrimary.Visibility = Visibility.Collapsed;
                        _txtBusyFooter.Text = "正在安装，请稍候…";
                        _txtBusyFooter.Visibility = Visibility.Visible;
                        break;
                    case 4:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Visible;
                        _btnSecondary.Content = "打开安装目录";
                        SetPrimary("完成", "PrimaryButton", true);
                        break;
                }
            }
            else
            {
                switch (_page)
                {
                    case 0:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Visible;
                        _btnSecondary.Content = "取消";
                        SetPrimary("卸载 Y压缩", "DangerButton", true);
                        break;
                    case 1:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        _btnPrimary.Visibility = Visibility.Collapsed;
                        _txtBusyFooter.Text = "正在卸载，请稍候…";
                        _txtBusyFooter.Visibility = Visibility.Visible;
                        break;
                    case 2:
                        _btnBack.Visibility = Visibility.Collapsed;
                        _btnSecondary.Visibility = Visibility.Collapsed;
                        SetPrimary("完成", "PrimaryButton", true);
                        break;
                }
            }
        }

        private void GoBack()
        {
            if (_busy || _uninstallMode) return;
            if (_page == 1) ShowPage(0, true);
            else if (_page == 2) ShowPage(1, true);
        }

        // ------------------------------------------------------------ 主操作

        private void PrimaryAction()
        {
            if (_busy) return;

            if (_uninstallMode)
            {
                if (_page == 0) StartUninstallAsync();
                else if (_page == 2) Close();
                return;
            }

            if (_page == 0)
            {
                if (_chkAgree.IsChecked == true) ShowPage(1, true);
            }
            else if (_page == 1)
            {
                if (ValidateLocation()) ShowPage(2, true);
            }
            else if (_page == 2)
            {
                BeginInstallFromUi();
            }
            else if (_page == 4)
            {
                if (_installDone && _launchAfter)
                {
                    InstallerEngine.LaunchApp(Path.Combine(_installDir, InstallerEngine.AppExeName), _elevatedLaunch);
                }
                Close();
            }
        }

        private void SecondaryAction()
        {
            if (_busy) return;
            if (_uninstallMode)
            {
                if (_page == 0) Close();
            }
            else if (_page == 4)
            {
                InstallerEngine.OpenFolder(_installDir);
            }
        }

        private void BeginInstallFromUi()
        {
            if (!ValidateLocation())
            {
                ShowPage(1, true);
                return;
            }

            bool all = _rbAll.IsChecked == true;
            bool desktop = _chkDesktop.IsChecked == true;
            bool context = _chkContext.IsChecked == true;
            bool launch = _chkLaunch.IsChecked == true;
            _launchAfter = launch;
            _elevatedLaunch = InstallerEngine.IsAdmin();

            if (all && !InstallerEngine.IsAdmin())
            {
                string args = string.Format(
                    "--elevated --allusers --dir=\"{0}\" --desktop={1} --contextmenu={2} --launch={3}",
                    _installDir.Replace("\"", ""), desktop ? 1 : 0, context ? 1 : 0, launch ? 1 : 0);
                try
                {
                    Process.Start(new ProcessStartInfo(InstallerEngine.ExePath, args)
                    {
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                    Application.Current.Shutdown();
                }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode == 1223)
                    {
                        ShowMessageDialog("需要管理员权限",
                            "已取消管理员授权，无法为所有用户安装。\n请返回并选择“仅为我安装”，或允许管理员权限后重试。", false);
                    }
                    else
                    {
                        ShowMessageDialog("无法以管理员身份运行", ex.Message, true);
                    }
                }
                return;
            }

            var opts = new SetupOptions
            {
                Elevated = _elevatedLaunch,
                AllUsers = all,
                AllUsersSpecified = true,
                Dir = _installDir,
                Desktop = desktop,
                ContextMenu = context,
                Launch = launch
            };
            StartInstallAsync(opts);
        }

        private SetupOptions BuildEffectiveOptions()
        {
            return new SetupOptions
            {
                Elevated = true,
                AllUsers = true,
                AllUsersSpecified = true,
                Dir = _installDir,
                Desktop = _chkDesktop.IsChecked == true,
                ContextMenu = _chkContext.IsChecked == true,
                Launch = _chkLaunch.IsChecked == true
            };
        }

        private void ConfigureInstallStages()
        {
            string[] labels = { "准备安装目录", "复制程序文件", "创建快捷方式", "注册右键菜单与卸载信息", "完成安装" };
            _stages[4].Visibility = Visibility.Visible;
            for (int i = 0; i < 5; i++)
            {
                _stageLabel[i].Text = labels[i];
                SetStageVisual(i, StageState.Pending);
            }
        }

        private void ConfigureUninstallStages()
        {
            string[] labels = { "移除右键菜单与快捷方式", "删除程序文件", "清理残留文件", "完成卸载" };
            _stages[4].Visibility = Visibility.Collapsed;
            for (int i = 0; i < 4; i++)
            {
                _stageLabel[i].Text = labels[i];
                SetStageVisual(i, StageState.Pending);
            }
        }

        private void ResetProgress(string status, string detail)
        {
            _progress.Value = 0;
            _txtPercent.Text = "0%";
            N<TextBlock>("TxtInstallStatus").Text = status;
            N<TextBlock>("TxtInstallDetail").Text = detail ?? "";
        }

        private void SetStageVisual(int index, StageState state)
        {
            if (index < 0 || index > 4) return;
            var glyph = _stageGlyph[index];
            var label = _stageLabel[index];
            if (state == StageState.Done)
            {
                glyph.Text = "\uE73E";
                glyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
                glyph.FontSize = 11;
                glyph.Foreground = Brush("#34D399");
                label.Foreground = Brush("#CBD5E1");
                label.FontWeight = FontWeights.Normal;
            }
            else if (state == StageState.Active)
            {
                glyph.Text = "\u25CF";
                glyph.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
                glyph.FontSize = 10;
                glyph.Foreground = Brush("#60A5FA");
                label.Foreground = Brush("#F8FAFC");
                label.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                glyph.Text = "\u25CF";
                glyph.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
                glyph.FontSize = 9;
                glyph.Foreground = Brush("#475569");
                label.Foreground = Brush("#64748B");
                label.FontWeight = FontWeights.Normal;
            }
        }

        private void OnInstallProgress(InstallProgress p)
        {
            _progress.Value = p.Percent;
            _txtPercent.Text = p.Percent + "%";
            N<TextBlock>("TxtInstallStatus").Text = p.Status;
            if (!string.IsNullOrEmpty(p.Detail))
                N<TextBlock>("TxtInstallDetail").Text = p.Detail;
            SetStageVisual(p.Stage, p.State);
        }

        private void StartPulse()
        {
            var anim = new DoubleAnimation(1.0, 0.45, TimeSpan.FromMilliseconds(850))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _installPulse.BeginAnimation(OpacityProperty, anim);
        }

        private void StopPulse()
        {
            _installPulse.BeginAnimation(OpacityProperty, null);
            _installPulse.Opacity = 1;
        }

        private async void StartInstallAsync(SetupOptions opts)
        {
            if (_busy) return;
            _busy = true;
            _busyText = "正在安装，请稍候…";
            _btnClose.IsEnabled = false;
            UpdateFooter();

            ConfigureInstallStages();
            ResetProgress("正在准备安装目录…", opts.Dir ?? "");
            ShowPage(3, true);
            StartPulse();

            var progress = new Progress<InstallProgress>(OnInstallProgress);
            try
            {
                InstallResult result = await Task.Run(() => InstallerEngine.Install(opts, progress));
                StopPulse();
                _installDone = true;
                _installDir = result.InstallDir;
                _busy = false;
                _btnClose.IsEnabled = true;
                PrepareFinishInstall(result);
                ShowPage(4, true);
            }
            catch (Exception ex)
            {
                StopPulse();
                _busy = false;
                _btnClose.IsEnabled = true;
                InstallerEngine.Log("Install failed (UI): " + ex);
                ShowMessageDialog("安装失败", ex.Message, true);
                ShowPage(2, true);
                UpdateSummary();
            }
        }

        private void PrepareFinishInstall(InstallResult result)
        {
            N<TextBlock>("FinishTitle").Text = _options.RepairMode ? "修复完成" : "安装完成";
            N<TextBlock>("FinishSubtitle").Text = _options.RepairMode
                ? "缺失的安装文件已恢复，Y压缩 可以正常使用了。"
                : "Y压缩 已成功安装到你的电脑。";
            N<TextBlock>("FinishPathLabel").Text = "安装位置";
            N<TextBlock>("FinishPath").Text = result.InstallDir;
            N<StackPanel>("FinishChips").Visibility = Visibility.Visible;
            N<Border>("FinishChipDesktop").Visibility = result.Desktop ? Visibility.Visible : Visibility.Collapsed;
            N<Border>("FinishChipContext").Visibility = result.ContextMenu ? Visibility.Visible : Visibility.Collapsed;
            N<Border>("FinishRuntimeWarning").Visibility = RuntimeDetector.HasNet8Desktop() ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void StartUninstallAsync()
        {
            if (_busy) return;
            _busy = true;
            _busyText = "正在卸载，请稍候…";
            _btnClose.IsEnabled = false;
            UpdateFooter();

            bool deleteData = N<CheckBox>("ChkDeleteData").IsChecked == true;
            ConfigureUninstallStages();
            ResetProgress("正在移除右键菜单与快捷方式…", _installDir);
            ShowPage(1, true);
            StartPulse();

            var opts = new SetupOptions
            {
                Uninstall = true,
                Dir = _installDir,
                DeleteData = deleteData
            };
            var progress = new Progress<InstallProgress>(OnInstallProgress);
            try
            {
                await Task.Run(() => InstallerEngine.Uninstall(opts, progress));
                StopPulse();
                _busy = false;
                _btnClose.IsEnabled = true;
                _uninstallDone = true;
                PrepareFinishUninstall(deleteData);
                ShowPage(2, true);
            }
            catch (Exception ex)
            {
                StopPulse();
                _busy = false;
                _btnClose.IsEnabled = true;
                InstallerEngine.Log("Uninstall failed (UI): " + ex);
                ShowMessageDialog("卸载失败", ex.Message, true);
                ShowPage(0, true);
            }
        }

        private void PrepareFinishUninstall(bool deleteData)
        {
            N<TextBlock>("FinishTitle").Text = "卸载完成";
            N<TextBlock>("FinishSubtitle").Text = "Y压缩 已从你的电脑中移除。";
            N<TextBlock>("FinishPathLabel").Text = "安装目录";
            N<TextBlock>("FinishPath").Text = deleteData
                ? _installDir + "（程序文件、设置和日志均已清理）"
                : _installDir + "（程序文件已移除，设置和日志已保留）";
            N<StackPanel>("FinishChips").Visibility = Visibility.Collapsed;
            N<Border>("FinishRuntimeWarning").Visibility = Visibility.Collapsed;
        }

        // ------------------------------------------------------------ 通用对话框

        private Border CreateDialogFrame()
        {
            var frame = new Border
            {
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(16),
                Background = Brush("#0F1726"),
                BorderBrush = Brush("#243247"),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black }
            };
            return frame;
        }

        private void ShowLicenseDialog()
        {
            string text;
            try { text = InstallerEngine.ReadResourceText("payload.license.txt"); }
            catch { text = "许可说明不可用。"; }

            var win = new Window
            {
                Title = "许可说明",
                Width = 780,
                Height = 650,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };

            var frame = CreateDialogFrame();
            var grid = new Grid { Margin = new Thickness(26, 20, 26, 20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = "许可说明",
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#F8FAFC"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var closeBtn = new Button
            {
                Style = (Style)_res["CloseBtn"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Content = new TextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Foreground = Brush("#94A3B8") }
            };
            closeBtn.Click += delegate { win.Close(); };
            header.Children.Add(closeBtn);
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            var card = new Border
            {
                Background = Brush("#0B1322"),
                BorderBrush = Brush("#22324A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 14, 0, 0)
            };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(18, 16, 18, 16)
            };
            scroll.Content = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 12.5,
                Foreground = Brush("#CBD5E1"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            };
            card.Child = scroll;
            win.Loaded += delegate { scroll.ScrollToTop(); };
            Grid.SetRow(card, 1);
            grid.Children.Add(card);

            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new Button { Content = "关闭", Style = (Style)_res["PrimaryButton"], MinWidth = 96 };
            ok.Click += delegate { win.Close(); };
            footer.Children.Add(ok);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            frame.Child = grid;
            win.Content = frame;
            win.ShowDialog();
        }

        private void ShowMessageDialog(string title, string message, bool danger)
        {
            var win = new Window
            {
                Title = title,
                Width = 520,
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };

            var frame = CreateDialogFrame();
            var grid = new Grid { Margin = new Thickness(26, 22, 26, 20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new StackPanel { Orientation = Orientation.Horizontal };
            var iconBorder = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = Brush(danger ? "#3B1418" : "#172B4D"),
                VerticalAlignment = VerticalAlignment.Top
            };
            iconBorder.Child = new TextBlock
            {
                Text = danger ? "\uE783" : "\uE946",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 16,
                Foreground = Brush(danger ? "#F87171" : "#60A5FA"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(iconBorder);
            header.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#F8FAFC"),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            var body = new TextBlock
            {
                Text = message,
                FontSize = 13,
                Foreground = Brush("#CBD5E1"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21,
                Margin = new Thickness(0, 14, 0, 0)
            };
            Grid.SetRow(body, 1);
            grid.Children.Add(body);

            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var ok = new Button { Content = "确定", Style = (Style)_res["PrimaryButton"], MinWidth = 96 };
            ok.Click += delegate { win.Close(); };
            footer.Children.Add(ok);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            frame.Child = grid;
            win.Content = frame;
            win.ShowDialog();
        }

        private static SolidColorBrush Brush(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
    }
}
