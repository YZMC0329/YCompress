using YCompress.Models;

namespace YCompress.Services;

public static class FormatDetector
{
    private static readonly byte[] ZipMagic1 = { 0x50, 0x4B, 0x03, 0x04 };
    private static readonly byte[] ZipMagic2 = { 0x50, 0x4B, 0x05, 0x06 };
    private static readonly byte[] ZipMagic3 = { 0x50, 0x4B, 0x07, 0x08 };
    private static readonly byte[] SevenZipMagic = { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C };
    private static readonly byte[] RarMagic = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07 };
    private static readonly byte[] GzMagic = { 0x1F, 0x8B };
    private static readonly byte[] XzMagic = { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 };
    private static readonly byte[] Bz2Magic = { 0x42, 0x5A, 0x68 };
    private static readonly byte[] CabMagic = { 0x4D, 0x53, 0x43, 0x46 };

    public static ArchiveFormat Detect(string path)
    {
        var extFormat = FormatFromExtension(path);
        var header = ReadHeader(path);
        if (header.Length >= 4)
        {
            // YZP（Y压缩专属格式）优先按魔数识别：即使被改名为 .zip / .7z，也仍由 YZP 引擎处理
            if (StartsWith(header, YzpFormat.Magic)) return ArchiveFormat.Yzp;
            if (StartsWith(header, ZipMagic1) || StartsWith(header, ZipMagic2) || StartsWith(header, ZipMagic3))
                return ArchiveFormat.Zip;
            if (StartsWith(header, SevenZipMagic)) return ArchiveFormat.SevenZip;
            if (StartsWith(header, RarMagic)) return ArchiveFormat.Rar;
            if (StartsWith(header, GzMagic)) return extFormat is ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.TarXz ? extFormat : ArchiveFormat.GZip;
            if (StartsWith(header, XzMagic)) return extFormat == ArchiveFormat.TarXz ? ArchiveFormat.TarXz : ArchiveFormat.Xz;
            if (StartsWith(header, Bz2Magic)) return extFormat == ArchiveFormat.TarBz2 ? ArchiveFormat.TarBz2 : ArchiveFormat.BZip2;
            if (StartsWith(header, CabMagic)) return ArchiveFormat.Cab;
        }

        if (header.Length >= 262 && MatchesAscii(header, 257, "ustar"))
            return ArchiveFormat.Tar;

        if (header.Length >= 32774 && MatchesAscii(header, 32769, "CD001"))
            return ArchiveFormat.Iso;

        return extFormat;
    }

    public static ArchiveFormat FormatFromExtension(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        if (name.EndsWith(".tar.gz") || name.EndsWith(".tgz")) return ArchiveFormat.TarGz;
        if (name.EndsWith(".tar.bz2") || name.EndsWith(".tbz2") || name.EndsWith(".tbz")) return ArchiveFormat.TarBz2;
        if (name.EndsWith(".tar.xz") || name.EndsWith(".txz")) return ArchiveFormat.TarXz;
        if (name.EndsWith(".part1.rar") || name.EndsWith(".part01.rar") || name.EndsWith(".r00")) return ArchiveFormat.Rar;
        if (name.EndsWith(".z01") || name.EndsWith(".z02") || name.EndsWith(".z03")) return ArchiveFormat.Zip;

        if (name.Length > 4 && name.EndsWith(".001"))
        {
            var baseName = name[..^4];
            var baseFormat = FormatFromExtension(baseName);
            if (baseFormat != ArchiveFormat.Unknown) return baseFormat;
        }

        return Path.GetExtension(name) switch
        {
            ".zip" or ".zipx" or ".jar" or ".apk" or ".nupkg" => ArchiveFormat.Zip,
            ".7z" => ArchiveFormat.SevenZip,
            ".rar" => ArchiveFormat.Rar,
            ".tar" => ArchiveFormat.Tar,
            ".gz" => ArchiveFormat.GZip,
            ".xz" => ArchiveFormat.Xz,
            ".bz2" => ArchiveFormat.BZip2,
            ".iso" => ArchiveFormat.Iso,
            ".cab" => ArchiveFormat.Cab,
            ".yzp" => ArchiveFormat.Yzp,
            _ => ArchiveFormat.Unknown
        };
    }

    public static bool IsArchiveFile(string path)
    {
        if (!File.Exists(path)) return false;
        return Detect(path) != ArchiveFormat.Unknown;
    }

    /// <summary>
    /// 把 .z01 / .part2.rar / .7z.002 之类的路径映射到第一卷或主文件。
    /// </summary>
    public static string GetFirstVolume(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path) ?? "";
            var name = Path.GetFileName(path);
            var lower = name.ToLowerInvariant();

            if (lower.Length > 4 && lower[^4] == '.' && lower[^3] == 'z' &&
                char.IsDigit(lower[^2]) && char.IsDigit(lower[^1]))
            {
                var zip = Path.Combine(dir, name[..^4] + ".zip");
                if (File.Exists(zip)) return zip;
                var z01 = Path.Combine(dir, name[..^4] + ".z01");
                if (File.Exists(z01)) return z01;
                return path;
            }

            if (lower.Length > 4 && lower[^4] == '.' && lower[^3] == 'r' &&
                char.IsDigit(lower[^2]) && char.IsDigit(lower[^1]))
            {
                var rar = Path.Combine(dir, name[..^4] + ".rar");
                if (File.Exists(rar)) return rar;
                return path;
            }

            if (lower.Contains(".part") && lower.EndsWith(".rar"))
            {
                var idx = lower.LastIndexOf(".part", StringComparison.Ordinal);
                var suffix = lower[(idx + 5)..^4];
                if (int.TryParse(suffix, out var part) && part > 1)
                {
                    var first = Path.Combine(dir, name[..idx] + ".part1.rar");
                    if (File.Exists(first)) return first;
                }
                return path;
            }

            if (lower.Length > 4 && lower.EndsWith(".001"))
                return path;

            if (lower.Length > 4 && lower.EndsWith(".002"))
            {
                var first = Path.Combine(dir, name[..^4] + ".001");
                if (File.Exists(first)) return first;
            }

            return path;
        }
        catch
        {
            return path;
        }
    }

    public static bool LooksLikeVolume(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        return name.EndsWith(".001") || name.EndsWith(".z01") || name.EndsWith(".part1.rar") ||
               name.EndsWith(".r00") || name.EndsWith(".002");
    }

    private static byte[] ReadHeader(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.SequentialScan);
            var length = (int)Math.Min(stream.Length, 32774);
            var buffer = new byte[length];
            int read = 0;
            while (read < length)
            {
                int n = stream.Read(buffer, read, length - read);
                if (n <= 0) break;
                read += n;
            }
            if (read == buffer.Length) return buffer;
            var result = new byte[read];
            Array.Copy(buffer, result, read);
            return result;
        }
        catch
        {
            return Array.Empty<byte>();
        }
    }

    private static bool StartsWith(byte[] data, byte[] magic)
    {
        if (data.Length < magic.Length) return false;
        for (int i = 0; i < magic.Length; i++)
            if (data[i] != magic[i]) return false;
        return true;
    }

    private static bool MatchesAscii(byte[] data, int offset, string text)
    {
        if (data.Length < offset + text.Length) return false;
        for (int i = 0; i < text.Length; i++)
            if (data[offset + i] != (byte)text[i]) return false;
        return true;
    }
}
