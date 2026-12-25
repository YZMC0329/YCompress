namespace YCompress.Models;

public enum ArchiveFormat
{
    Unknown = 0,
    Zip,
    SevenZip,
    Rar,
    Tar,
    TarGz,
    TarBz2,
    TarXz,
    GZip,
    Xz,
    BZip2,
    Iso,
    Cab,
    Yzp
}

public enum NameEncoding
{
    Auto = 0,
    Utf8,
    Gbk,
    Big5,
    ShiftJis
}

public enum OverwritePolicy
{
    Overwrite = 0,
    Skip,
    Rename,
    Ask
}

public enum TargetMode
{
    CurrentFolder = 0,
    SameNameFolder,
    Custom
}

public static class FormatExtensions
{
    public static string DisplayName(this ArchiveFormat format) => format switch
    {
        ArchiveFormat.Zip => "ZIP",
        ArchiveFormat.SevenZip => "7Z",
        ArchiveFormat.Rar => "RAR",
        ArchiveFormat.Tar => "TAR",
        ArchiveFormat.TarGz => "TAR.GZ",
        ArchiveFormat.TarBz2 => "TAR.BZ2",
        ArchiveFormat.TarXz => "TAR.XZ",
        ArchiveFormat.GZip => "GZ",
        ArchiveFormat.Xz => "XZ",
        ArchiveFormat.BZip2 => "BZ2",
        ArchiveFormat.Iso => "ISO",
        ArchiveFormat.Cab => "CAB",
        ArchiveFormat.Yzp => "YZP",
        _ => "未知"
    };

    public static string PrimaryExtension(this ArchiveFormat format) => format switch
    {
        ArchiveFormat.Zip => ".zip",
        ArchiveFormat.SevenZip => ".7z",
        ArchiveFormat.Rar => ".rar",
        ArchiveFormat.Tar => ".tar",
        ArchiveFormat.TarGz => ".tar.gz",
        ArchiveFormat.TarBz2 => ".tar.bz2",
        ArchiveFormat.TarXz => ".tar.xz",
        ArchiveFormat.GZip => ".gz",
        ArchiveFormat.Xz => ".xz",
        ArchiveFormat.BZip2 => ".bz2",
        ArchiveFormat.Iso => ".iso",
        ArchiveFormat.Cab => ".cab",
        ArchiveFormat.Yzp => ".yzp",
        _ => ""
    };

    public static bool CanCreate(this ArchiveFormat format) =>
        format is ArchiveFormat.Zip or ArchiveFormat.SevenZip or ArchiveFormat.Tar or ArchiveFormat.TarGz or ArchiveFormat.Yzp;

    public static bool SupportsPassword(this ArchiveFormat format) =>
        format is ArchiveFormat.Zip or ArchiveFormat.SevenZip or ArchiveFormat.Yzp;

    public static bool SupportsVolumes(this ArchiveFormat format) =>
        format is ArchiveFormat.Zip or ArchiveFormat.SevenZip;

    public static bool IsTarCompound(this ArchiveFormat format) =>
        format is ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.TarXz;

    public static string DisplayName(this NameEncoding encoding) => encoding switch
    {
        NameEncoding.Utf8 => "UTF-8",
        NameEncoding.Gbk => "GBK",
        NameEncoding.Big5 => "Big5",
        NameEncoding.ShiftJis => "Shift-JIS",
        _ => "自动 (GBK 回退)"
    };

    public static int? CodePage(this NameEncoding encoding) => encoding switch
    {
        NameEncoding.Utf8 => 65001,
        NameEncoding.Gbk => 936,
        NameEncoding.Big5 => 950,
        NameEncoding.ShiftJis => 932,
        _ => null
    };

    public static string DisplayName(this OverwritePolicy policy) => policy switch
    {
        OverwritePolicy.Overwrite => "覆盖已有文件",
        OverwritePolicy.Skip => "跳过已有文件",
        OverwritePolicy.Rename => "自动重命名",
        _ => "每次询问"
    };
}
