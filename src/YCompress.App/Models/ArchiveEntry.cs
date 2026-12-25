using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace YCompress.Models;

public sealed class ArchiveEntry : INotifyPropertyChanged
{
    private bool _isSelected;

    public string FullPath { get; init; } = "";
    public string Name
    {
        get
        {
            var p = FullPath.TrimEnd('\\', '/');
            var idx = p.LastIndexOfAny(new[] { '\\', '/' });
            return idx >= 0 ? p[(idx + 1)..] : p;
        }
    }

    public long Size { get; init; }
    public long PackedSize { get; init; }
    public long Offset { get; init; }
    public DateTime? Modified { get; init; }
    public string Crc { get; init; } = "";
    public bool IsDirectory { get; init; }
    public bool IsEncrypted { get; init; }
    public string Method { get; init; } = "";
    public string Attributes { get; init; } = "";
    public string HostOs { get; init; } = "";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public double Ratio => Size > 0 && PackedSize >= 0 ? (1.0 - (double)PackedSize / Size) * 100.0 : 0;
    public string SizeText => IsDirectory ? "—" : FormatUtil.FormatSize(Size);
    public string PackedText => IsDirectory ? "—" : FormatUtil.FormatSize(PackedSize);
    public string RatioText => IsDirectory || Size <= 0 ? "—" : $"{Math.Max(0, Ratio):0}%";
    public string ModifiedText => Modified?.ToString("yyyy-MM-dd HH:mm") ?? "—";
    public string CrcText => string.IsNullOrWhiteSpace(Crc) ? "—" : Crc.ToUpperInvariant();
    public string IconGlyph => IsDirectory ? "\uE8B7" : "\uE8A5";
    public string TypeText => IsDirectory ? "文件夹" : (string.IsNullOrWhiteSpace(Method) ? "文件" : Method);
    public string EncryptedText => IsEncrypted ? "是" : "否";
    public string AttributesText => string.IsNullOrWhiteSpace(Attributes) ? "—" : Attributes;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
