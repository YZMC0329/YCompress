namespace YCompress.Services;

/// <summary>
/// 统一选择应用数据目录：优先使用非系统固定磁盘（如 D:\YCompressData），
/// 避免把日志、设置、引擎缓存和临时文件写到系统盘；没有可用非系统盘时回退到 LocalAppData。
/// </summary>
public static class AppPaths
{
    public static string SystemRoot { get; } = Path.GetPathRoot(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";

    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string TempDirectory => Path.Combine(DataDirectory, "tmp");

    private static string ResolveDataDirectory()
    {
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                    string root = drive.RootDirectory.FullName;
                    if (string.Equals(root.TrimEnd('\\'), SystemRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        continue;

                    string candidate = Path.Combine(root, "YCompressData");
                    if (TryPrepare(candidate)) return candidate;
                }
                catch
                {
                    // 忽略不可用的磁盘
                }
            }
        }
        catch
        {
            // ignore
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YCompress");
    }

    private static bool TryPrepare(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
