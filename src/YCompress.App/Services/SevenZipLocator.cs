using System.Reflection;
using System.Text;

namespace YCompress.Services;

public static class SevenZipLocator
{
    private static readonly object Sync = new();
    private static string? _binDir;

    public static string BinDirectory => _binDir ?? Ensure();

    public static string SevenZipExe => Path.Combine(BinDirectory, "7z.exe");

    public static string LicenseText
    {
        get
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("YCompress.Assets.7-Zip-License.txt");
                if (stream == null) return "";
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch
            {
                return "";
            }
        }
    }

    public static string Ensure()
    {
        lock (Sync)
        {
            if (_binDir != null && File.Exists(Path.Combine(_binDir, "7z.exe")))
                return _binDir;

            var candidates = new List<string>
            {
                Path.Combine(AppPaths.DataDirectory, "bin"),
                Path.Combine(Path.GetTempPath(), "YCompress", "bin"),
                Path.Combine(AppContext.BaseDirectory, "bin")
            };

            Exception? lastError = null;
            foreach (var dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (ExtractTo(dir))
                    {
                        _binDir = dir;
                        return dir;
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Logger.Warn($"初始化 7-Zip 引擎到 {dir} 失败：{ex.Message}");
                }
            }

            throw new InvalidOperationException("无法初始化 7-Zip 引擎，请检查杀毒软件是否拦截了程序目录。", lastError);
        }
    }

    private static bool ExtractTo(string dir)
    {
        Directory.CreateDirectory(dir);
        var exePath = Path.Combine(dir, "7z.exe");
        var dllPath = Path.Combine(dir, "7z.dll");
        var markerPath = Path.Combine(dir, "engine.version");

        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version?.ToString() ?? "1.0.0";
        var exeSize = GetResourceSize(assembly, "YCompress.Assets.7z.exe");
        var dllSize = GetResourceSize(assembly, "YCompress.Assets.7z.dll");
        var expectedMarker = $"{version}|{exeSize}|{dllSize}|7z-24.09";

        if (File.Exists(exePath) && File.Exists(dllPath) &&
            new FileInfo(exePath).Length == exeSize &&
            new FileInfo(dllPath).Length == dllSize &&
            File.Exists(markerPath) &&
            string.Equals(File.ReadAllText(markerPath).Trim(), expectedMarker, StringComparison.Ordinal))
        {
            return true;
        }

        if (!WriteResource(assembly, "YCompress.Assets.7z.exe", exePath, exeSize)) return false;
        if (!WriteResource(assembly, "YCompress.Assets.7z.dll", dllPath, dllSize)) return false;
        File.WriteAllText(markerPath, expectedMarker, new UTF8Encoding(false));
        Logger.Info($"7-Zip 引擎已释放到 {dir}");
        return true;
    }

    private static long GetResourceSize(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name);
        return stream?.Length ?? 0;
    }

    private static bool WriteResource(Assembly assembly, string name, string targetPath, long expectedSize)
    {
        if (File.Exists(targetPath) && new FileInfo(targetPath).Length == expectedSize && expectedSize > 0)
            return true;

        using var stream = assembly.GetManifestResourceStream(name);
        if (stream == null || stream.Length == 0) return false;

        var temp = targetPath + ".tmp";
        using (var file = File.Create(temp))
        {
            stream.CopyTo(file);
        }

        try
        {
            File.Move(temp, targetPath, true);
        }
        catch
        {
            try { File.Delete(temp); } catch { }
            throw;
        }
        return true;
    }
}
