#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace YCompress.Setup
{
    public enum StageState
    {
        Pending = 0,
        Active = 1,
        Done = 2
    }

    public sealed class InstallProgress
    {
        public int Percent { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
        public int Stage { get; set; }
        public StageState State { get; set; }
    }

    public sealed class InstallResult
    {
        public string InstallDir { get; set; }
        public bool AllUsers { get; set; }
        public bool Desktop { get; set; }
        public bool ContextMenu { get; set; }
        public long SizeBytes { get; set; }
    }

    public sealed class InstallerException : Exception
    {
        public InstallerException(string message) : base(message) { }
        public InstallerException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class SetupOptions
    {
        public bool Silent { get; set; }
        public bool Uninstall { get; set; }
        public bool Elevated { get; set; }
        public bool AllUsers { get; set; }
        public bool AllUsersSpecified { get; set; }
        public string Dir { get; set; }
        public bool Desktop { get; set; }
        public bool ContextMenu { get; set; }
        public bool Launch { get; set; }
        public bool DeleteData { get; set; }
        public bool RepairMode { get; set; }
        public string ForcedNotice { get; set; }

        public SetupOptions()
        {
            AllUsers = true;
            Desktop = true;
            ContextMenu = true;
            Launch = true;
            DeleteData = true;
            Dir = "";
        }

        public static SetupOptions Parse(string[] args)
        {
            var o = new SetupOptions();
            if (args == null) return o;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                string low = a.ToLowerInvariant();

                if (low == "--silent" || low == "/silent")
                {
                    o.Silent = true;
                }
                else if (low == "--uninstall" || low == "/uninstall")
                {
                    o.Uninstall = true;
                }
                else if (low == "--repair")
                {
                    o.RepairMode = true;
                }
                else if (low == "--elevated")
                {
                    o.Elevated = true;
                }
                else if (low == "--allusers" || low == "/allusers")
                {
                    o.AllUsers = true;
                    o.AllUsersSpecified = true;
                }
                else if (low == "--currentuser" || low == "/currentuser")
                {
                    o.AllUsers = false;
                    o.AllUsersSpecified = true;
                }
                else if (low.StartsWith("--dir="))
                {
                    o.Dir = InstallerEngine.StripQuotes(a.Substring(6));
                }
                else if (low == "--dir" && i + 1 < args.Length)
                {
                    o.Dir = InstallerEngine.StripQuotes(args[++i]);
                }
                else
                {
                    bool value;
                    if (TryParseBoolSwitch(args, ref i, "--desktop", out value)) o.Desktop = value;
                    else if (TryParseBoolSwitch(args, ref i, "--contextmenu", out value)) o.ContextMenu = value;
                    else if (TryParseBoolSwitch(args, ref i, "--launch", out value)) o.Launch = value;
                    else if (TryParseBoolSwitch(args, ref i, "--deletedata", out value)) o.DeleteData = value;
                }
            }
            return o;
        }

        private static bool TryParseBoolSwitch(string[] args, ref int index, string name, out bool value)
        {
            value = false;
            string a = args[index] ?? "";
            string low = a.ToLowerInvariant();
            string prefix = name + "=";
            string raw = null;
            if (low.StartsWith(prefix))
            {
                raw = a.Substring(prefix.Length);
            }
            else if (low == name && index + 1 < args.Length)
            {
                raw = args[index + 1];
                if (raw == "1" || raw == "0" || raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw.Equals("false", StringComparison.OrdinalIgnoreCase))
                    index++;
                else
                    return false;
            }
            else
            {
                return false;
            }

            if (raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                value = true;
                return true;
            }
            if (raw == "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                value = false;
                return true;
            }
            return false;
        }
    }

    public static class RuntimeDetector
    {
        public static bool HasNet8Desktop()
        {
            var roots = new List<string>();
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet"));
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userProfile))
                roots.Add(Path.Combine(userProfile, ".dotnet"));
            string envRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (!string.IsNullOrEmpty(envRoot)) roots.Add(envRoot);

            foreach (var root in roots)
            {
                try
                {
                    string dir = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
                    if (!Directory.Exists(dir)) continue;
                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if (name.StartsWith("8.", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                catch
                {
                    // ignore
                }
            }
            return false;
        }
    }

    public static class InstallerEngine
    {
        public const string AppName = "Y压缩";
        public const string AppVersion = "1.0.0";
        public const string Publisher = "YCompress";
        public const string AppExeName = "Y压缩.exe";
        public const string UninstallerName = "uninstall.exe";
        public const string ReadmeName = "使用说明.txt";
        public const string SevenZipLicenseName = "7-Zip-License.txt";
        public const string UninstallRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\YCompress";
        private const string LegacyInnoRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F3A0E1B-5B7C-4D2E-9A61-7C4D2B8E1F03}_is1";
        private const string DownloadUrl = "https://dotnet.microsoft.com/download/dotnet/8.0";
        private static readonly string[] ArchiveExtensions =
        {
            ".yzp", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".tar.gz", ".xz", ".bz2", ".iso", ".cab", ".001"
        };
        private static readonly string[] AssociationExtensions =
        {
            ".yzp", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".tar.gz", ".xz", ".bz2", ".iso", ".cab"
        };

        public static string ExePath
        {
            get
            {
                try
                {
                    string path = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(path)) return path;
                }
                catch
                {
                    // ignore
                }
                try { return Process.GetCurrentProcess().MainModule?.FileName ?? ""; }
                catch { return Assembly.GetExecutingAssembly().Location; }
            }
        }

        public static string LogPath
        {
            get { return Path.Combine(Path.GetTempPath(), "YCompressSetup.log"); }
        }

        public static void Log(string message)
        {
            try
            {
                File.AppendAllText(LogPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // ignore
            }
        }

        public static string ResolveResourceName(string name)
        {
            switch (name)
            {
                case "SetupUI.xaml": return "YCompress.Assets.SetupUI.xaml";
                case "payload.app.ico": return "YCompress.Assets.app.ico";
                case "payload.license.txt": return "YCompress.Assets.installer-license.txt";
                case "payload.readme.txt": return "YCompress.Assets.readme.txt";
                case "payload.7ziplicense.txt": return "YCompress.Assets.7-Zip-License.txt";
                default: return name;
            }
        }

        public static Stream OpenResource(string name)
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResolveResourceName(name));
            if (stream == null)
                throw new InstallerException("安装资源缺失：" + name);
            return stream;
        }

        public static byte[] ReadResourceBytes(string name)
        {
            using (var stream = OpenResource(name))
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static string ReadResourceText(string name)
        {
            using (var stream = OpenResource(name))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        public static bool IsAdmin()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static string StripQuotes(string value)
        {
            if (value == null) return "";
            return value.Trim().Trim('"');
        }

        public static string GetDefaultDir(bool allUsers)
        {
            // 优先使用 D 盘，避免占用系统盘（C 盘）空间
            if (Directory.Exists(@"D:\"))
            {
                if (allUsers)
                    return Path.Combine(@"D:\Program Files", AppName);
                return @"D:\YCompress";
            }

            if (allUsers)
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
        }

        public static string ResolveInstallDir(SetupOptions o)
        {
            if (!string.IsNullOrWhiteSpace(o.Dir))
                return Path.GetFullPath(StripQuotes(o.Dir));
            return GetDefaultDir(o.AllUsers);
        }

        public static string ResolveUninstallDir(SetupOptions o)
        {
            if (!string.IsNullOrWhiteSpace(o.Dir))
                return Path.GetFullPath(StripQuotes(o.Dir));
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(baseDir))
                return baseDir.TrimEnd('\\', '/');
            string exeDir = Path.GetDirectoryName(ExePath);
            return exeDir ?? "";
        }

        public static bool ValidateInstallDir(string raw, bool allUsers, out string fullPath, out string error)
        {
            fullPath = "";
            error = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "请输入安装目录。";
                return false;
            }

            string s = StripQuotes(raw);
            if (s.Length == 0)
            {
                error = "请输入安装目录。";
                return false;
            }

            try
            {
                fullPath = Path.GetFullPath(s);
            }
            catch
            {
                error = "安装目录路径格式不正确，请重新输入。";
                return false;
            }

            if (fullPath.Length > 3)
                fullPath = fullPath.TrimEnd('\\');
            if (File.Exists(fullPath))
            {
                error = "目标路径是一个已存在的文件，请选择文件夹。";
                return false;
            }

            string root = Path.GetPathRoot(fullPath);
            if (!string.IsNullOrEmpty(root) &&
                string.Equals(fullPath.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                error = "请不要直接安装到磁盘根目录，请选择或新建一个子文件夹。";
                return false;
            }

            try
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady && drive.AvailableFreeSpace < 16L * 1024 * 1024)
                {
                    error = "目标磁盘剩余空间不足（至少需要约 16 MB）。";
                    return false;
                }
            }
            catch
            {
                // ignore drive check failure
            }

            return true;
        }

        private static void Report(IProgress<InstallProgress> progress, int percent, string status, string detail, int stage, StageState state)
        {
            if (progress == null) return;
            progress.Report(new InstallProgress { Percent = percent, Status = status, Detail = detail ?? "", Stage = stage, State = state });
            Thread.Sleep(90);
        }

        public static InstallResult Install(SetupOptions opt, IProgress<InstallProgress> progress)
        {
            string dir = ResolveInstallDir(opt);
            string full, error;
            if (!ValidateInstallDir(dir, opt.AllUsers, out full, out error))
                throw new InstallerException(error);
            dir = full;

            bool allUsers = opt.AllUsers;
            string appExe = Path.Combine(dir, AppExeName);
            string readme = Path.Combine(dir, ReadmeName);
            string license = Path.Combine(dir, SevenZipLicenseName);
            string uninstaller = Path.Combine(dir, UninstallerName);
            string selfExe = ExePath;

            try
            {
                Report(progress, 2, "正在准备安装目录…", dir, 0, StageState.Active);
                Directory.CreateDirectory(dir);
                TestDirectoryWritable(dir);
                Report(progress, 8, "安装目录已就绪", dir, 0, StageState.Done);

                Report(progress, 10, "正在复制程序文件…", AppExeName, 1, StageState.Active);
                CopyFileOverwrite(selfExe, appExe);
                Report(progress, 30, "正在复制程序文件…", ReadmeName + "、" + SevenZipLicenseName, 1, StageState.Active);
                WriteResourceToFile("payload.readme.txt", readme);
                WriteResourceToFile("payload.7ziplicense.txt", license);
                Report(progress, 42, "正在复制程序文件…", UninstallerName, 1, StageState.Active);
                CopyFileOverwrite(selfExe, uninstaller);
                Report(progress, 58, "程序文件复制完成", dir, 1, StageState.Done);

                Report(progress, 60, "正在创建快捷方式…", "开始菜单" + (opt.Desktop ? "、桌面" : ""), 2, StageState.Active);
                CreateShortcuts(dir, allUsers, opt.Desktop);
                Report(progress, 72, "快捷方式已创建", "", 2, StageState.Done);

                Report(progress, 74, "正在写入卸载信息…", "应用和功能", 3, StageState.Active);
                long size = GetInstalledSize(dir);
                WriteUninstallRegistry(dir, appExe, uninstaller, allUsers, size);
                if (opt.ContextMenu)
                {
                    Report(progress, 84, "正在注册右键菜单…", "当前用户", 3, StageState.Active);
                    RegisterShellIntegration(dir);
                }
                Report(progress, 93, "系统集成已配置", "", 3, StageState.Done);

                Report(progress, 95, "正在完成安装…", "", 4, StageState.Active);
                Report(progress, 100, "安装完成", dir, 4, StageState.Done);

                return new InstallResult
                {
                    InstallDir = dir,
                    AllUsers = allUsers,
                    Desktop = opt.Desktop,
                    ContextMenu = opt.ContextMenu,
                    SizeBytes = GetInstalledSize(dir)
                };
            }
            catch (InstallerException)
            {
                throw;
            }
            catch (UnauthorizedAccessException ex)
            {
                Log("Install unauthorized: " + ex);
                throw new InstallerException("没有写入权限，无法安装到该目录。\n请选择其他目录，或选择“为所有用户安装”后重试。", ex);
            }
            catch (IOException ex)
            {
                Log("Install IO error: " + ex);
                throw new InstallerException("写入文件失败：" + ex.Message + "\n请确认没有正在运行的 Y压缩，并检查磁盘空间后重试。", ex);
            }
            catch (Exception ex)
            {
                Log("Install error: " + ex);
                throw new InstallerException("安装失败：" + ex.Message, ex);
            }
        }

        private static void TestDirectoryWritable(string dir)
        {
            string probe = Path.Combine(dir, ".ycompress-write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "test");
            File.Delete(probe);
        }

        private static void WriteResourceToFile(string resourceName, string targetPath)
        {
            byte[] bytes = ReadResourceBytes(resourceName);
            EnsureWritable(targetPath);
            File.WriteAllBytes(targetPath, bytes);
        }

        private static void CopyFileOverwrite(string source, string destination)
        {
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                return;
            EnsureWritable(destination);
            File.Copy(source, destination, true);
        }

        private static void EnsureWritable(string path)
        {
            if (!File.Exists(path)) return;
            try
            {
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                File.SetAttributes(path, FileAttributes.Normal);
            }
            catch
            {
                // ignore
            }
        }

        private static long GetInstalledSize(string dir)
        {
            long size = 0;
            foreach (var name in new[] { AppExeName, ReadmeName, SevenZipLicenseName, UninstallerName })
            {
                try
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p)) size += new FileInfo(p).Length;
                }
                catch
                {
                    // ignore
                }
            }
            return size;
        }

        private static void CreateShortcuts(string dir, bool allUsers, bool desktop)
        {
            string appExe = Path.Combine(dir, AppExeName);
            string uninstaller = Path.Combine(dir, UninstallerName);
            string readme = Path.Combine(dir, ReadmeName);

            string programs = Environment.GetFolderPath(allUsers ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
            string group = Path.Combine(programs, AppName);
            Directory.CreateDirectory(group);
            CreateShortcut(Path.Combine(group, "Y压缩.lnk"), appExe, "", dir, appExe, "Y压缩 压缩解压工具");
            CreateShortcut(Path.Combine(group, "使用说明.lnk"), readme, "", dir, appExe, "Y压缩 使用说明");
            CreateShortcut(Path.Combine(group, "卸载 Y压缩.lnk"), uninstaller, "--uninstall", dir, appExe, "卸载 Y压缩");

            if (desktop)
            {
                string desktopDir = Environment.GetFolderPath(allUsers ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);
                Directory.CreateDirectory(desktopDir);
                CreateShortcut(Path.Combine(desktopDir, "Y压缩.lnk"), appExe, "", dir, appExe, "Y压缩 压缩解压工具");
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string arguments, string workingDir, string iconPath, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                throw new InstallerException("无法创建快捷方式：系统未注册 WScript.Shell 组件。");

            object shell = Activator.CreateInstance(shellType);
            try
            {
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments ?? "" });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir ?? "" });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description ?? "" });
                if (!string.IsNullOrEmpty(iconPath))
                    scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.FinalReleaseComObject(shortcut);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void WriteUninstallRegistry(string dir, string appExe, string uninstaller, bool allUsers, long sizeBytes)
        {
            AttemptDeleteRegistry(RegistryHive.CurrentUser, LegacyInnoRegSubKey);
            if (allUsers) AttemptDeleteRegistry(RegistryHive.CurrentUser, UninstallRegSubKey);

            RegistryHive hive = allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (var key = baseKey.CreateSubKey(UninstallRegSubKey))
            {
                if (key == null)
                    throw new InstallerException("无法写入卸载信息注册表。");
                key.SetValue("DisplayName", AppName, RegistryValueKind.String);
                key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
                key.SetValue("Publisher", Publisher, RegistryValueKind.String);
                key.SetValue("DisplayIcon", appExe + ",0", RegistryValueKind.String);
                key.SetValue("InstallLocation", dir, RegistryValueKind.String);
                key.SetValue("UninstallString", "\"" + uninstaller + "\" --uninstall", RegistryValueKind.String);
                key.SetValue("QuietUninstallString", "\"" + uninstaller + "\" --uninstall --silent", RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", (int)Math.Max(1, sizeBytes / 1024), RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("Comments", "轻量、无广告、不捆绑的 Windows 压缩解压工具", RegistryValueKind.String);
                key.SetValue("YCompressMode", allUsers ? "all" : "user", RegistryValueKind.String);
            }
        }

        private static void AttemptDeleteRegistry(RegistryHive hive, string subKey)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                {
                    baseKey.DeleteSubKeyTree(subKey, false);
                }
            }
            catch
            {
                // ignore
            }
        }

        private static bool RegistryKeyExists(RegistryHive hive, string subKey)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.OpenSubKey(subKey))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string ReadUninstallValue(RegistryHive hive, string valueName)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.OpenSubKey(UninstallRegSubKey))
                {
                    if (key == null) return null;
                    object value = key.GetValue(valueName);
                    return value == null ? null : value.ToString();
                }
            }
            catch
            {
                return null;
            }
        }

        public static string GetRegisteredInstallLocation()
        {
            return ReadUninstallValue(RegistryHive.CurrentUser, "InstallLocation")
                   ?? ReadUninstallValue(RegistryHive.LocalMachine, "InstallLocation");
        }

        public static bool? GetRegisteredAllUsers()
        {
            string mode = ReadUninstallValue(RegistryHive.CurrentUser, "YCompressMode")
                          ?? ReadUninstallValue(RegistryHive.LocalMachine, "YCompressMode");
            if (string.Equals(mode, "all", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(mode, "user", StringComparison.OrdinalIgnoreCase)) return false;
            if (RegistryKeyExists(RegistryHive.LocalMachine, UninstallRegSubKey)) return true;
            if (RegistryKeyExists(RegistryHive.CurrentUser, UninstallRegSubKey)) return false;
            return null;
        }

        public static bool NeedsElevationForUninstall(SetupOptions opt)
        {
            if (IsAdmin()) return false;
            if (RegistryKeyExists(RegistryHive.LocalMachine, UninstallRegSubKey)) return true;
            if (RegistryKeyExists(RegistryHive.LocalMachine, LegacyInnoRegSubKey)) return true;
            try
            {
                string dir = ResolveUninstallDir(opt);
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (!string.IsNullOrEmpty(dir) && dir.StartsWith(programFiles, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch
            {
                // ignore
            }
            return false;
        }

        private static void RegisterShellIntegration(string dir)
        {
            string exe = Path.Combine(dir, AppExeName);
            string quotedExe = "\"" + exe + "\"";
            string icon = quotedExe + ",0";

            using (var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
            {
                if (classes == null)
                    throw new InstallerException("无法写入当前用户的资源管理器集成注册表。");

                RegisterVerb(classes, @"*\shell\YCompress", "添加到 Y压缩", icon, quotedExe + " -a \"%1\"");
                RegisterVerb(classes, @"Directory\shell\YCompress", "添加到 Y压缩", icon, quotedExe + " -a \"%1\"");

                foreach (var ext in ArchiveExtensions)
                {
                    string baseKey = @"SystemFileAssociations\" + ext + @"\shell";
                    RegisterVerb(classes, baseKey + @"\YCompress.Open", "用 Y压缩打开", icon, quotedExe + " \"%1\"");
                    RegisterVerb(classes, baseKey + @"\YCompress.ExtractHere", "解压到当前文件夹", icon, quotedExe + " -x \"%1\" -here");
                    RegisterVerb(classes, baseKey + @"\YCompress.ExtractTo", "解压到…", icon, quotedExe + " -x \"%1\"");
                    RegisterVerb(classes, baseKey + @"\YCompress.Test", "测试压缩包", icon, quotedExe + " -t \"%1\"");
                }

                using (var prog = classes.CreateSubKey("YCompress.zip"))
                {
                    if (prog != null)
                    {
                        prog.SetValue(null, "Y压缩压缩包", RegistryValueKind.String);
                        using (var progIcon = prog.CreateSubKey("DefaultIcon"))
                            if (progIcon != null) progIcon.SetValue(null, icon, RegistryValueKind.String);
                        using (var command = prog.CreateSubKey(@"shell\open\command"))
                            if (command != null) command.SetValue(null, quotedExe + " \"%1\"", RegistryValueKind.String);
                    }
                }

                foreach (var ext in AssociationExtensions)
                {
                    using (var openWith = classes.CreateSubKey(ext + @"\OpenWithProgids"))
                        if (openWith != null) openWith.SetValue("YCompress.zip", new byte[0], RegistryValueKind.None);
                }
            }

            NotifyShellChange();
        }

        private static void RegisterVerb(RegistryKey classes, string keyPath, string displayName, string icon, string command)
        {
            using (var key = classes.CreateSubKey(keyPath))
            {
                if (key == null) return;
                key.SetValue("MUIVerb", displayName, RegistryValueKind.String);
                key.SetValue("Icon", icon, RegistryValueKind.String);
                key.SetValue("MultiSelectModel", "Single", RegistryValueKind.String);
                using (var cmd = key.CreateSubKey("command"))
                    if (cmd != null) cmd.SetValue(null, command, RegistryValueKind.String);
            }
        }

        private static void UnregisterShellIntegration()
        {
            try
            {
                using (var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                {
                    if (classes != null)
                    {
                        DeleteSubKeyTreeSafe(classes, @"*\shell\YCompress");
                        DeleteSubKeyTreeSafe(classes, @"Directory\shell\YCompress");
                        foreach (var ext in ArchiveExtensions)
                        {
                            string baseKey = @"SystemFileAssociations\" + ext + @"\shell";
                            DeleteSubKeyTreeSafe(classes, baseKey + @"\YCompress.Open");
                            DeleteSubKeyTreeSafe(classes, baseKey + @"\YCompress.ExtractHere");
                            DeleteSubKeyTreeSafe(classes, baseKey + @"\YCompress.ExtractTo");
                            DeleteSubKeyTreeSafe(classes, baseKey + @"\YCompress.Test");
                        }
                        DeleteSubKeyTreeSafe(classes, "YCompress.zip");
                        foreach (var ext in AssociationExtensions)
                        {
                            using (var openWith = classes.OpenSubKey(ext + @"\OpenWithProgids", true))
                            {
                                if (openWith != null)
                                {
                                    try { openWith.DeleteValue("YCompress.zip", false); } catch { }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("UnregisterShellIntegration failed: " + ex.Message);
            }
            NotifyShellChange();
        }

        private static void DeleteSubKeyTreeSafe(RegistryKey parent, string path)
        {
            try { parent.DeleteSubKeyTree(path, false); } catch { }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        private static void NotifyShellChange()
        {
            try { SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }

        public static void Uninstall(SetupOptions opt, IProgress<InstallProgress> progress)
        {
            string dir = ResolveUninstallDir(opt);
            string appExe = Path.Combine(dir, AppExeName);
            try
            {
                Report(progress, 2, "正在移除右键菜单与快捷方式…", "", 0, StageState.Active);
                UnregisterShellIntegration();
                RemoveShortcuts();
                RemoveRegistryEntries();
                Report(progress, 28, "已移除系统集成", "", 0, StageState.Done);

                Report(progress, 32, "正在删除程序文件…", dir, 1, StageState.Active);
                DeleteFileSafe(appExe);
                DeleteFileSafe(Path.Combine(dir, ReadmeName));
                DeleteFileSafe(Path.Combine(dir, SevenZipLicenseName));
                Report(progress, 62, "程序文件已删除", "", 1, StageState.Done);

                Report(progress, 66, "正在清理残留文件…", opt.DeleteData ? "YCompressData" : "保留用户设置与日志", 2, StageState.Active);
                if (opt.DeleteData)
                    DeleteAppDataDirectories();
                Report(progress, 90, "清理完成", "", 2, StageState.Done);

                Report(progress, 94, "正在完成卸载…", "", 3, StageState.Active);
                Report(progress, 100, "卸载完成", dir, 3, StageState.Done);
            }
            catch (Exception ex)
            {
                Log("Uninstall error: " + ex);
                throw new InstallerException("卸载失败：" + ex.Message, ex);
            }
        }

        private static void DeleteAppDataDirectories()
        {
            // 旧版本数据目录与回退目录
            DeleteDirectoryRobust(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YCompress"));

            // 当前版本优先使用非系统盘上的 YCompressData
            try
            {
                string systemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                        string root = drive.RootDirectory.FullName;
                        if (string.Equals(root.TrimEnd('\\'), systemRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                            continue;
                        DeleteDirectoryRobust(Path.Combine(root, "YCompressData"));
                    }
                    catch
                    {
                        // ignore
                    }
                }
            }
            catch
            {
                // ignore
            }
        }

        private static void RemoveShortcuts()
        {
            string[] programRoots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };
            foreach (var root in programRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                try
                {
                    string group = Path.Combine(root, AppName);
                    if (Directory.Exists(group)) DeleteDirectoryRobust(group);
                }
                catch (Exception ex) { Log("Remove start menu failed: " + ex.Message); }
            }

            string[] desktopRoots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (var root in desktopRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                try { DeleteFileSafe(Path.Combine(root, "Y压缩.lnk")); }
                catch (Exception ex) { Log("Remove desktop shortcut failed: " + ex.Message); }
            }
        }

        private static void RemoveRegistryEntries()
        {
            AttemptDeleteRegistry(RegistryHive.CurrentUser, UninstallRegSubKey);
            AttemptDeleteRegistry(RegistryHive.LocalMachine, UninstallRegSubKey);
            AttemptDeleteRegistry(RegistryHive.CurrentUser, LegacyInnoRegSubKey);
            AttemptDeleteRegistry(RegistryHive.LocalMachine, LegacyInnoRegSubKey);
        }

        private static void DeleteFileSafe(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                EnsureWritable(path);
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Log("Delete file failed (" + path + "): " + ex.Message);
            }
        }

        public static void DeleteDirectoryRobust(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try
            {
                foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { EnsureWritable(file); } catch { }
                }
                Directory.Delete(path, true);
            }
            catch (Exception ex)
            {
                Log("Delete directory failed (" + path + "): " + ex.Message);
            }
        }

        public static void ScheduleDirectoryRemoval(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                string self = ExePath;
                bool selfInside = self.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                string deleteSelf = selfInside
                    ? "del /f /q \"" + self + "\" >nul 2>&1 & "
                    : "";
                string args = "/c ping 127.0.0.1 -n 3 >nul & " + deleteSelf + "rmdir /q \"" + dir.TrimEnd('\\') + "\" >nul 2>&1";
                Process.Start(new ProcessStartInfo("cmd.exe", args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch (Exception ex)
            {
                Log("ScheduleDirectoryRemoval failed: " + ex.Message);
            }
        }

        public static void LaunchApp(string exePath, bool viaExplorer)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;
                if (viaExplorer)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exePath + "\"") { UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(exePath)
                    {
                        WorkingDirectory = Path.GetDirectoryName(exePath),
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                Log("LaunchApp failed: " + ex.Message);
            }
        }

        public static void OpenFolder(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return;
                if (!Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log("OpenFolder failed: " + ex.Message);
            }
        }

        public static void OpenDownloadPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log("OpenDownloadPage failed: " + ex.Message);
            }
        }
    }
}
