namespace YCompress.Models;

public sealed class ArchiveInfo
{
    public string ArchivePath { get; set; } = "";
    public ArchiveFormat Format { get; set; }
    public string TypeName { get; set; } = "";
    public long PhysicalSize { get; set; }
    public long TotalSize { get; set; }
    public long TotalPackedSize { get; set; }
    public bool IsEncrypted { get; set; }
    public bool IsSolid { get; set; }
    public bool IsVolume { get; set; }
    public string Method { get; set; } = "";
    public List<ArchiveEntry> Entries { get; set; } = new();

    public int FileCount => Entries.Count(e => !e.IsDirectory);
    public int FolderCount => Entries.Count(e => e.IsDirectory);
    public int EntryCount => Entries.Count;
    public double Ratio => TotalSize > 0 && TotalPackedSize >= 0
        ? (1.0 - (double)TotalPackedSize / TotalSize) * 100.0
        : 0;

    public string RatioText => TotalSize > 0 ? $"{Math.Max(0, Ratio):0}%" : "—";
    public string SizeText => FormatUtil.FormatSize(TotalSize);
    public string PackedText => FormatUtil.FormatSize(TotalPackedSize);
    public string PhysicalText => FormatUtil.FormatSize(PhysicalSize);
    public string FormatText => Format.IsKnown() ? Format.DisplayName() : (string.IsNullOrWhiteSpace(TypeName) ? "未知" : TypeName);
}

internal static class ArchiveFormatCheck
{
    public static bool IsKnown(this ArchiveFormat f) => f != ArchiveFormat.Unknown;
}
