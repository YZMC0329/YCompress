namespace YCompress.Models;

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
    public string DefaultTarget { get; set; } = "SameNameFolder";
    public string Overwrite { get; set; } = "Ask";
    public string Encoding { get; set; } = "Auto";
    public bool SingleInstance { get; set; } = true;
    public bool ContextMenuRegistered { get; set; }
    public bool FileAssociations { get; set; }
    public bool OpenFolderAfterExtract { get; set; }
    public bool DeleteSourceAfterCreate { get; set; }
    public bool ShowInfoPanel { get; set; } = true;
    public string TempDir { get; set; } = "";
    public string LogLevel { get; set; } = "Info";
    public List<string> Recent { get; set; } = new();
    public double WindowWidth { get; set; } = 1160;
    public double WindowHeight { get; set; } = 720;
    public bool WindowMaximized { get; set; }
    public string LastOutputDir { get; set; } = "";
    public string DefaultCreateFormat { get; set; } = "Zip";
    public int DefaultLevel { get; set; } = 5;

    public OverwritePolicy DefaultOverwritePolicy =>
        Enum.TryParse<OverwritePolicy>(Overwrite, true, out var p) ? p : OverwritePolicy.Ask;

    public TargetMode DefaultTargetMode =>
        Enum.TryParse<TargetMode>(DefaultTarget, true, out var t) ? t : TargetMode.SameNameFolder;

    public NameEncoding DefaultNameEncoding =>
        Enum.TryParse<NameEncoding>(Encoding, true, out var e) ? e : NameEncoding.Auto;

    public ArchiveFormat DefaultCreateArchiveFormat =>
        Enum.TryParse<ArchiveFormat>(DefaultCreateFormat, true, out var f) && f.CanCreate() ? f : ArchiveFormat.Zip;

    public void AddRecent(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, path);
        if (Recent.Count > 10) Recent.RemoveRange(10, Recent.Count - 10);
    }

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.Recent = new List<string>(Recent);
        return copy;
    }
}
