using System.Text.RegularExpressions;
using YCompress.Models;

namespace YCompress.Services;

public static class PathGuard
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly Regex DriveRegex = new(@"^[A-Za-z]:", RegexOptions.Compiled);
    private static readonly char[] InvalidChars = { '<', '>', ':', '"', '|', '?', '*' };

    public static bool IsSafeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return false;
        var path = relativePath.Replace('/', '\\').TrimEnd('\\');
        if (path.Length == 0) return false;
        if (path.StartsWith("\\", StringComparison.Ordinal)) return false;
        if (DriveRegex.IsMatch(path)) return false;
        if (path.Contains(':')) return false;

        var segments = path.Split('\\');
        foreach (var raw in segments)
        {
            if (raw.Length == 0) return false;
            if (raw == "." || raw == "..") return false;
            if (raw.EndsWith(' ') || raw.EndsWith('.')) return false;
            if (raw.Any(c => c < 32 || InvalidChars.Contains(c))) return false;

            var baseName = raw;
            var dot = baseName.LastIndexOf('.');
            if (dot > 0) baseName = baseName[..dot];
            if (ReservedNames.Contains(baseName)) return false;
        }
        return true;
    }

    public static bool IsUnderRoot(string root, string candidate)
    {
        try
        {
            var rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
            var candidateFull = Path.GetFullPath(candidate);
            if (string.Equals(rootFull, candidateFull, StringComparison.OrdinalIgnoreCase)) return true;
            return candidateFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static List<ArchiveEntry> FindUnsafeEntries(IEnumerable<ArchiveEntry> entries) =>
        entries.Where(e => !IsSafeRelativePath(e.FullPath)).ToList();

    public static string SafeJoin(string root, string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!IsUnderRoot(root, full))
            throw new InvalidOperationException($"条目路径越界：{relativePath}");
        return full;
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(InvalidChars).Distinct().ToArray();
        var chars = name.Select(c => invalid.Contains(c) || c < 32 ? '_' : c).ToArray();
        var result = new string(chars).TrimEnd(' ', '.');
        if (result.Length == 0) result = "_";
        var baseName = result;
        var dot = baseName.LastIndexOf('.');
        if (dot > 0) baseName = baseName[..dot];
        if (ReservedNames.Contains(baseName)) result = "_" + result;
        return result;
    }
}
