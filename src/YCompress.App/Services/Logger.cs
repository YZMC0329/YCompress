using System.Text;
using System.Text.RegularExpressions;

namespace YCompress.Services;

public static class Logger
{
    private static readonly object Sync = new();
    private static string _level = "Info";

    public static string LogDirectory { get; } = Path.Combine(AppPaths.DataDirectory, "logs");

    public static string CurrentLogPath =>
        Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");

    public static void Initialize(string level = "Info")
    {
        _level = NormalizeLevel(level);
        try
        {
            Directory.CreateDirectory(LogDirectory);
            CleanupOldLogs();
            Info($"Y压缩启动，版本 {typeof(Logger).Assembly.GetName().Version}");
        }
        catch
        {
            // 日志不可用不应影响主流程
        }
    }

    public static void SetLevel(string level) => _level = NormalizeLevel(level);

    public static void Debug(string message) => Write("DEBUG", message);
    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}{Environment.NewLine}{ex}");

    private static string NormalizeLevel(string level) => level?.Trim().ToLowerInvariant() switch
    {
        "debug" => "debug",
        "warn" or "warning" => "warn",
        "error" => "error",
        _ => "info"
    };

    private static bool ShouldWrite(string level)
    {
        int current = _level switch { "debug" => 0, "info" => 1, "warn" => 2, "error" => 3, _ => 1 };
        int msg = level switch { "DEBUG" => 0, "INFO" => 1, "WARN" => 2, _ => 3 };
        return msg >= current;
    }

    private static void Write(string level, string message)
    {
        if (!ShouldWrite(level)) return;
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(LogDirectory);
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {Redact(message)}{Environment.NewLine}";
                File.AppendAllText(CurrentLogPath, line, new UTF8Encoding(false));
            }
        }
        catch
        {
            // ignore
        }
    }

    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        // -p <密码> / --password <密码> / -p=<密码> / -p<密码>，包括带引号的密码
        var result = Regex.Replace(
            text,
            @"(?<![A-Za-z0-9])(?<flag>--password|-p)(?<sep>\s*=\s*|\s*)(?<val>""[^""]*""|'[^']*'|[^\s""']+)",
            "${flag}${sep}***",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);
        result = Regex.Replace(result, @"(?i)(password\s*[=:]\s*)\S+", "$1***");
        result = Regex.Replace(result, @"(密码\s*[=:：]\s*)\S+", "$1***");
        return result;
    }

    /// <summary>按参数边界脱敏命令行，密码即使包含空格也不会泄漏到日志。</summary>
    public static string RedactArguments(IEnumerable<string> args)
    {
        var parts = new List<string>();
        bool maskNext = false;

        foreach (var raw in args)
        {
            var arg = raw ?? "";
            if (maskNext)
            {
                parts.Add("***");
                maskNext = false;
                continue;
            }

            if (string.Equals(arg, "-p", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--password", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(arg);
                maskNext = true;
            }
            else if (arg.StartsWith("--password=", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add("--password=***");
            }
            else if (arg.StartsWith("-p=", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add("-p=***");
            }
            else if (arg.StartsWith("-p", StringComparison.OrdinalIgnoreCase) &&
                     arg.Length > 2 && arg[2] != '-')
            {
                // 与命令行解析保持一致：-p<密码> 理论上不是受支持写法，仍按密码脱敏
                parts.Add("-p***");
            }
            else
            {
                parts.Add(arg);
            }
        }

        return string.Join(" ", parts);
    }

    public static string ReadCurrentLog()
    {
        try
        {
            if (File.Exists(CurrentLogPath)) return File.ReadAllText(CurrentLogPath, Encoding.UTF8);
        }
        catch
        {
            // ignore
        }
        return "";
    }

    public static void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{LogDirectory}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // ignore
        }
    }

    private static void CleanupOldLogs()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-7);
            foreach (var file in Directory.EnumerateFiles(LogDirectory, "app-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch
        {
            // ignore
        }
    }
}
