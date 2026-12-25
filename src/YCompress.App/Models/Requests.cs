namespace YCompress.Models;

public sealed class ExtractOptions
{
    public string TargetDirectory { get; set; } = "";
    public OverwritePolicy Overwrite { get; set; } = OverwritePolicy.Ask;
    public string? Password { get; set; }
    public bool SelectedOnly { get; set; }
    public bool OpenFolderAfter { get; set; }
}

public sealed class StagingResult
{
    public string StagingDirectory { get; set; } = "";
    public int FileCount { get; set; }
    public int FolderCount { get; set; }
    public long TotalSize { get; set; }
    public string Output { get; set; } = "";
    public List<string> Failures { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public sealed class MergeResult
{
    public long ExtractedFiles { get; set; }
    public long SkippedFiles { get; set; }
    public long RenamedFiles { get; set; }
    public long OverwrittenFiles { get; set; }
    public long CreatedFolders { get; set; }
    public List<string> Failures { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public sealed class CreateOptions
{
    public List<string> Sources { get; set; } = new();
    public string OutputPath { get; set; } = "";
    public ArchiveFormat Format { get; set; } = ArchiveFormat.Zip;
    public int Level { get; set; } = 5;
    public long? VolumeSize { get; set; }
    public string? Password { get; set; }
    public List<string> ExcludePatterns { get; set; } = new();
    public bool DeleteSourcesAfter { get; set; }
}

public sealed class OperationResult
{
    public bool Success { get; set; }
    public bool Partial { get; set; }
    public string Message { get; set; } = "";
    public string? OutputPath { get; set; }
    public string? TargetDirectory { get; set; }
    public long ExtractedFiles { get; set; }
    public long SkippedFiles { get; set; }
    public long RenamedFiles { get; set; }
    public long OverwrittenFiles { get; set; }
    public long CreatedFolders { get; set; }
    public long ArchiveSize { get; set; }
    public List<string> Failures { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public string Details { get; set; } = "";
}

public sealed record ProgressInfo(double Percent, string Status, long ProcessedBytes = 0, long TotalBytes = 0);

public sealed class ExtensionConflictException : Exception
{
    public ExtensionConflictException() : base("目标路径已存在同名文件或文件夹") { }
}

public static class FormatUtil
{
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB" };

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "—";
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : $"{value:0.##} {Units[unit]}";
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0 || double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond)) return "";
        return $"{FormatSize((long)bytesPerSecond)}/s";
    }

    public static string FormatDuration(TimeSpan span)
    {
        if (span.TotalSeconds < 1) return "不到 1 秒";
        if (span.TotalMinutes < 1) return $"{Math.Ceiling(span.TotalSeconds):0} 秒";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} 分 {span.Seconds:00} 秒";
        return $"{(int)span.TotalHours} 小时 {span.Minutes:00} 分";
    }

    public static string CleanPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var p = path.Trim().Trim('"');
        try { return Path.GetFullPath(p); } catch { return p; }
    }

    public static string GetArchiveBaseName(string archivePath)
    {
        var name = Path.GetFileName(archivePath);
        return StripArchiveExtension(name);
    }

    public static string StripArchiveExtension(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        string[] multi = { ".tar.gz", ".tar.bz2", ".tar.xz", ".part1.rar", ".7z.001", ".zip.001", ".rar.001" };
        foreach (var ext in multi)
        {
            if (lower.EndsWith(ext)) return fileName[..^ext.Length];
        }

        if (lower.Length > 4 && lower.EndsWith(".001")) return fileName[..^4];

        var ext2 = Path.GetExtension(fileName);
        if (lower.EndsWith(".z01") || lower.EndsWith(".z02") || lower.EndsWith(".r00"))
            return fileName[..^4];
        if (!string.IsNullOrEmpty(ext2) && ext2.Length <= 8)
            return fileName[..^ext2.Length];
        return fileName;
    }

    public static bool IsExecutableFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".exe" or ".bat" or ".cmd" or ".com" or ".scr" or ".lnk" or ".ps1" or ".vbs" or ".js" or ".msi" or ".reg";
    }

    public static bool IsDirectoryInput(string path) => Directory.Exists(path);

    public static long GetPathSize(string path, CancellationToken ct = default)
    {
        try
        {
            if (File.Exists(path))
            {
                return new FileInfo(path).Length;
            }
            if (!Directory.Exists(path)) return 0;
            long total = 0;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false
            };
            foreach (var f in Directory.EnumerateFiles(path, "*", options))
            {
                ct.ThrowIfCancellationRequested();
                try { total += new FileInfo(f).Length; } catch { }
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    public static string? GetCommonParent(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return null;
        var dirs = new List<string>();
        foreach (var p in paths)
        {
            var full = CleanPath(p);
            var dir = Directory.Exists(full) ? Path.GetDirectoryName(full.TrimEnd('\\', '/')) : Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(dir)) return null;
            dirs.Add(dir);
        }

        try
        {
            var common = dirs[0];
            foreach (var d in dirs.Skip(1))
            {
                common = CommonDirectory(common, d);
                if (string.IsNullOrEmpty(common)) return null;
            }
            return common;
        }
        catch
        {
            return null;
        }
    }

    private static string CommonDirectory(string a, string b)
    {
        var pa = Path.GetFullPath(a).TrimEnd('\\').Split('\\');
        var pb = Path.GetFullPath(b).TrimEnd('\\').Split('\\');
        int n = Math.Min(pa.Length, pb.Length);
        int i = 0;
        while (i < n && string.Equals(pa[i], pb[i], StringComparison.OrdinalIgnoreCase)) i++;
        if (i == 0) return "";
        return string.Join("\\", pa.Take(i));
    }
}
