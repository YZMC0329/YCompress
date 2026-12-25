using System.Globalization;
using System.Text.RegularExpressions;

namespace YCompress.Services;

public enum ArchiveErrorKind
{
    Unknown,
    Password,
    Corrupt,
    MissingVolume,
    Unsupported,
    DiskFull,
    Permission,
    NotFound,
    Canceled
}

public sealed class ArchiveException : Exception
{
    public ArchiveErrorKind Kind { get; }
    public string Details { get; }
    public int ExitCode { get; }

    public ArchiveException(ArchiveErrorKind kind, string message, string details = "", int exitCode = 0, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        Details = details;
        ExitCode = exitCode;
    }

    public static ArchiveException FromProcess(ProcessResult result, string? archivePath = null)
    {
        var raw = (result.StdOut + Environment.NewLine + result.StdErr).Trim();
        var lower = raw.ToLowerInvariant();
        var kind = Classify(lower);
        var message = FriendlyMessage(kind);

        if (!string.IsNullOrWhiteSpace(archivePath) &&
            (kind == ArchiveErrorKind.MissingVolume || kind == ArchiveErrorKind.Corrupt))
        {
            var missing = FindMissingVolume(archivePath, lower);
            if (missing != null)
            {
                kind = ArchiveErrorKind.MissingVolume;
                message = $"缺少分卷：{Path.GetFileName(missing)}，请把全部分卷放在同一目录后重试。";
                return new ArchiveException(kind, message, raw, result.ExitCode);
            }
        }

        if (kind == ArchiveErrorKind.MissingVolume)
        {
            var match = Regex.Match(raw, @"(?im)^\s*(?:missing volume|cannot find volume|can not find volume)\s*:?\s*(.+?)\s*$");
            if (match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
                message = $"缺少分卷：{Path.GetFileName(match.Groups[1].Value.Trim())}，请把全部分卷放在同一目录后重试。";
        }

        if (kind == ArchiveErrorKind.Unknown && !string.IsNullOrWhiteSpace(archivePath))
            message = $"操作失败：{Path.GetFileName(archivePath)}";
        return new ArchiveException(kind, message, raw, result.ExitCode);
    }

    private static string? FindMissingVolume(string archivePath, string lowerRaw)
    {
        if (!lowerRaw.Contains("unexpected end of archive") &&
            !lowerRaw.Contains("missing volume") &&
            !lowerRaw.Contains("cannot find volume") &&
            !lowerRaw.Contains("can not find volume"))
            return null;

        try
        {
            var name = Path.GetFileName(archivePath);
            var lower = name.ToLowerInvariant();
            var directory = Path.GetDirectoryName(archivePath) ?? "";

            if (lower.Length > 4 && lower.EndsWith(".001", StringComparison.Ordinal))
            {
                var basePath = Path.Combine(directory, name[..^4]);
                int n = 1;
                while (File.Exists(basePath + "." + (n + 1).ToString("000", CultureInfo.InvariantCulture)))
                    n++;
                return basePath + "." + (n + 1).ToString("000", CultureInfo.InvariantCulture);
            }

            if (lower.EndsWith(".part1.rar", StringComparison.Ordinal) && lower.Length > 10)
            {
                var prefix = Path.Combine(directory, name[..^10]);
                int n = 1;
                while (File.Exists($"{prefix}.part{n + 1}.rar"))
                    n++;
                return $"{prefix}.part{n + 1}.rar";
            }
        }
        catch
        {
            // ignore path errors
        }

        return null;
    }

    public static ArchiveErrorKind Classify(string lower)
    {
        if (lower.Contains("wrong password") ||
            lower.Contains("can not open encrypted archive") ||
            lower.Contains("cannot open encrypted archive") ||
            lower.Contains("password is incorrect") ||
            lower.Contains("password incorrect") ||
            lower.Contains("enter password") ||
            lower.Contains("break signaled"))
            return ArchiveErrorKind.Password;

        if (lower.Contains("missing volume") ||
            lower.Contains("cannot find volume") ||
            lower.Contains("can not find volume") ||
            (lower.Contains("volume") && lower.Contains("not found")))
            return ArchiveErrorKind.MissingVolume;

        if (lower.Contains("not enough space") ||
            lower.Contains("disk full") ||
            lower.Contains("there is not enough space"))
            return ArchiveErrorKind.DiskFull;

        if (lower.Contains("access is denied") ||
            lower.Contains("permission denied"))
            return ArchiveErrorKind.Permission;

        if (lower.Contains("cannot find the file") ||
            lower.Contains("can not find the file") ||
            lower.Contains("the system cannot find the file") ||
            lower.Contains("no such file"))
            return ArchiveErrorKind.NotFound;

        if (lower.Contains("unsupported method") ||
            lower.Contains("is not supported archive") ||
            lower.Contains("unsupported archive"))
            return ArchiveErrorKind.Unsupported;

        if (lower.Contains("data error") ||
            lower.Contains("crc failed") ||
            lower.Contains("checksum error") ||
            lower.Contains("headers error") ||
            lower.Contains("unexpected end of archive") ||
            lower.Contains("cannot open the file as archive") ||
            lower.Contains("can not open the file as archive"))
            return ArchiveErrorKind.Corrupt;

        return ArchiveErrorKind.Unknown;
    }

    public static string FriendlyMessage(ArchiveErrorKind kind) => kind switch
    {
        ArchiveErrorKind.Password => "密码不正确，请重新输入。",
        ArchiveErrorKind.Corrupt => "压缩包已损坏或格式无法识别。",
        ArchiveErrorKind.MissingVolume => "缺少分卷，请把所有分卷放在同一目录后重试。",
        ArchiveErrorKind.Unsupported => "暂不支持该格式或压缩方法。",
        ArchiveErrorKind.DiskFull => "目标磁盘剩余空间不足。",
        ArchiveErrorKind.Permission => "没有写入权限，请换一个目录或以管理员身份重试。",
        ArchiveErrorKind.NotFound => "文件不存在或已被移动。",
        ArchiveErrorKind.Canceled => "操作已取消。",
        _ => "操作失败，请查看日志了解详情。"
    };
}
