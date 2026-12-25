#nullable disable
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace YCompress.Setup;

/// <summary>
/// 内置在 Y压缩.exe 中的安装 / 修复 / 卸载入口。
/// 所有载荷（界面、使用说明、7-Zip 许可、卸载程序自身）都来自当前 EXE，不依赖任何外部文件。
/// </summary>
public static class BuiltInSetup
{
    public static readonly string[] RequiredCompanionFiles =
    {
        "7-Zip-License.txt",
        "uninstall.exe",
        "使用说明.txt"
    };

    public static bool IsSetupInvocation(string[] args)
    {
        try
        {
            string exeName = Path.GetFileName(InstallerEngine.ExePath);
            if (string.Equals(exeName, "uninstall.exe", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch
        {
            // ignore
        }

        if (args == null) return false;
        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg)) continue;
            string low = arg.ToLowerInvariant();
            if (low == "--install" || low == "--setup" || low == "--repair" ||
                low == "--uninstall" || low == "/uninstall" ||
                low == "--silent" || low == "/silent" ||
                low == "--elevated" ||
                low == "--allusers" || low == "/allusers" ||
                low == "--currentuser" || low == "/currentuser" ||
                low == "--dir" || low.StartsWith("--dir=") ||
                low.StartsWith("--desktop") || low.StartsWith("--contextmenu") ||
                low.StartsWith("--launch") || low.StartsWith("--deletedata"))
            {
                return true;
            }
        }
        return false;
    }

    public static List<string> GetMissingCompanionFiles(string directory)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(directory)) return missing;
        foreach (var name in RequiredCompanionFiles)
        {
            string path = Path.Combine(directory, name);
            if (!File.Exists(path))
                missing.Add(name);
        }
        return missing;
    }

    public static SetupOptions CreateForcedOptions(List<string> missing)
    {
        string dir = (AppContext.BaseDirectory ?? "").TrimEnd('\\', '/');
        string registryDir = InstallerEngine.GetRegisteredInstallLocation();
        bool registryMatches = false;
        if (!string.IsNullOrWhiteSpace(registryDir) && !string.IsNullOrWhiteSpace(dir))
        {
            try
            {
                registryMatches = string.Equals(
                    Path.GetFullPath(registryDir).TrimEnd('\\', '/'),
                    Path.GetFullPath(dir).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                registryMatches = false;
            }
        }

        int existingCompanions = 0;
        foreach (var name in RequiredCompanionFiles)
        {
            try
            {
                if (File.Exists(Path.Combine(dir, name))) existingCompanions++;
            }
            catch
            {
                // ignore
            }
        }

        bool repair = existingCompanions > 0 || registryMatches;
        bool? registeredAllUsers = InstallerEngine.GetRegisteredAllUsers();
        bool allUsers;
        if (repair && registryMatches && registeredAllUsers.HasValue)
            allUsers = registeredAllUsers.Value;
        else if (IsUnderProgramFiles(dir))
            allUsers = true;
        else if (repair)
            allUsers = registeredAllUsers ?? false;
        else
            allUsers = true;

        string missingText = string.Join("、", missing);
        var options = new SetupOptions
        {
            AllUsers = allUsers,
            AllUsersSpecified = true,
            RepairMode = repair,
            Dir = repair ? dir : "",
            Desktop = true,
            ContextMenu = true,
            Launch = true
        };

        options.ForcedNotice = repair
            ? "检测到安装目录缺少以下文件：" + missingText + "。已强制启动内置安装程序，请保持安装位置为当前目录并完成修复。"
            : "检测到当前目录缺少安装文件：" + missingText + "。已强制启动内置安装程序，完成安装后即可正常使用。";
        return options;
    }

    private static bool IsUnderProgramFiles(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            string full = Path.GetFullPath(dir).TrimEnd('\\', '/');
            foreach (var folder in new[]
                     {
                         Environment.SpecialFolder.ProgramFiles,
                         Environment.SpecialFolder.ProgramFilesX86
                     })
            {
                string pf = Environment.GetFolderPath(folder);
                if (string.IsNullOrWhiteSpace(pf)) continue;
                pf = Path.GetFullPath(pf).TrimEnd('\\', '/');
                if (full.Equals(pf, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(pf + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
            // ignore
        }
        return false;
    }

    public static int RunSilent(SetupOptions options, string[] rawArgs)
    {
        try
        {
            if (options.Uninstall)
            {
                if (!options.Elevated && InstallerEngine.NeedsElevationForUninstall(options))
                {
                    int elevatedCode;
                    return RelaunchElevated(rawArgs, true, false, out elevatedCode) ? elevatedCode : 1;
                }
                InstallerEngine.Uninstall(options, null);
                InstallerEngine.ScheduleDirectoryRemoval(InstallerEngine.ResolveUninstallDir(options));
                return 0;
            }

            if (options.AllUsers && !options.Elevated && !InstallerEngine.IsAdmin())
            {
                int elevatedCode;
                return RelaunchElevated(rawArgs, true, false, out elevatedCode) ? elevatedCode : 1;
            }

            InstallerEngine.Install(options, null);
            if (options.Launch)
            {
                string dir = InstallerEngine.ResolveInstallDir(options);
                InstallerEngine.LaunchApp(Path.Combine(dir, InstallerEngine.AppExeName), options.Elevated);
            }
            return 0;
        }
        catch (Exception ex)
        {
            InstallerEngine.Log("Silent setup failed: " + ex);
            return 1;
        }
    }

    public static bool RelaunchElevated(string[] rawArgs, bool wait, bool showCancelMessage, out int exitCode)
    {
        exitCode = 0;
        try
        {
            var psi = new ProcessStartInfo(InstallerEngine.ExePath, JoinArgsWithElevated(rawArgs))
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            if (wait)
            {
                using (var p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                }
            }
            else
            {
                Process.Start(psi);
            }
            return true;
        }
        catch (Win32Exception ex)
        {
            InstallerEngine.Log("Elevation failed: " + ex.Message);
            if (showCancelMessage && ex.NativeErrorCode != 1223)
                MessageBox.Show("无法以管理员身份运行：" + ex.Message, "Y压缩", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        catch (Exception ex)
        {
            InstallerEngine.Log("Elevation failed: " + ex.Message);
            return false;
        }
    }

    public static string JoinArgsWithElevated(string[] args)
    {
        var list = new List<string>();
        if (args != null)
        {
            foreach (var arg in args)
            {
                if (string.Equals(arg, "--elevated", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(QuoteArg(arg));
            }
        }
        if (!list.Contains("--uninstall", StringComparer.OrdinalIgnoreCase) &&
            string.Equals(Path.GetFileName(InstallerEngine.ExePath), "uninstall.exe", StringComparison.OrdinalIgnoreCase))
        {
            list.Add("--uninstall");
        }
        list.Add("--elevated");
        return string.Join(" ", list);
    }

    private static string QuoteArg(string arg)
    {
        if (string.IsNullOrEmpty(arg)) return "\"\"";
        if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
        return "\"" + arg.Replace("\"", "\\\"") + "\"";
    }
}
