using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace YCompress.Services;

public static class ShellIntegration
{
    private static readonly string[] ArchiveExtensions =
    {
        ".yzp", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".tar.gz", ".xz", ".bz2", ".iso", ".cab", ".001"
    };

    private static readonly string[] AssociationExtensions =
    {
        ".yzp", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".tar.gz", ".xz", ".bz2", ".iso", ".cab"
    };

    private const string ClassesRoot = @"Software\Classes";

    public static string ExePath =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";

    public static bool IsContextMenuRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{ClassesRoot}\*\shell\YCompress\command");
        return key?.GetValue(null) is string s && !string.IsNullOrWhiteSpace(s);
    }

    public static void Register(bool fileAssociations)
    {
        var exe = ExePath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            throw new InvalidOperationException("无法定位当前程序路径。");

        var quotedExe = Quote(exe);
        var icon = $"{quotedExe},0";

        RegisterVerb($@"{ClassesRoot}\*\shell\YCompress", "添加到 Y压缩", icon, $"{quotedExe} -a \"%1\"");
        RegisterVerb($@"{ClassesRoot}\Directory\shell\YCompress", "添加到 Y压缩", icon, $"{quotedExe} -a \"%1\"");

        foreach (var ext in ArchiveExtensions)
        {
            var baseKey = $@"{ClassesRoot}\SystemFileAssociations\{ext}\shell";
            RegisterVerb($@"{baseKey}\YCompress.Open", "用 Y压缩打开", icon, $"{quotedExe} \"%1\"");
            RegisterVerb($@"{baseKey}\YCompress.ExtractHere", "解压到当前文件夹", icon, $"{quotedExe} -x \"%1\" -here");
            RegisterVerb($@"{baseKey}\YCompress.ExtractTo", "解压到…", icon, $"{quotedExe} -x \"%1\"");
            RegisterVerb($@"{baseKey}\YCompress.Test", "测试压缩包", icon, $"{quotedExe} -t \"%1\"");
        }

        if (fileAssociations)
            RegisterFileAssociations(exe);

        NotifyShellChange();
        Logger.Info("已注册右键菜单" + (fileAssociations ? "与文件关联" : ""));
    }

    public static void Unregister(bool removeFileAssociations = true)
    {
        DeleteKey($@"{ClassesRoot}\*\shell\YCompress");
        DeleteKey($@"{ClassesRoot}\Directory\shell\YCompress");

        foreach (var ext in ArchiveExtensions)
        {
            var baseKey = $@"{ClassesRoot}\SystemFileAssociations\{ext}\shell";
            DeleteKey($@"{baseKey}\YCompress.Open");
            DeleteKey($@"{baseKey}\YCompress.ExtractHere");
            DeleteKey($@"{baseKey}\YCompress.ExtractTo");
            DeleteKey($@"{baseKey}\YCompress.Test");
        }

        if (removeFileAssociations)
            UnregisterFileAssociations();

        NotifyShellChange();
        Logger.Info("已注销右键菜单");
    }

    public static void RegisterFileAssociations(string exe)
    {
        var quotedExe = Quote(exe);
        var progId = "YCompress.zip";
        using (var prog = Registry.CurrentUser.CreateSubKey($@"{ClassesRoot}\{progId}"))
        {
            if (prog == null) return;
            prog.SetValue(null, "Y压缩压缩包");
            using var icon = prog.CreateSubKey("DefaultIcon");
            icon?.SetValue(null, $"{quotedExe},0");
            using var command = prog.CreateSubKey(@"shell\open\command");
            command?.SetValue(null, $"{quotedExe} \"%1\"");
        }

        foreach (var ext in AssociationExtensions)
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{ClassesRoot}\{ext}\OpenWithProgids");
            key?.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
        }
    }

    public static void UnregisterFileAssociations()
    {
        var progId = "YCompress.zip";
        DeleteKey($@"{ClassesRoot}\{progId}");
        foreach (var ext in AssociationExtensions)
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{ClassesRoot}\{ext}\OpenWithProgids", writable: true);
            try { key?.DeleteValue(progId, false); } catch { }
        }
    }

    private static void RegisterVerb(string keyPath, string displayName, string icon, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        if (key == null) return;
        key.SetValue("MUIVerb", displayName);
        key.SetValue("Icon", icon);
        key.SetValue("MultiSelectModel", "Single");
        using var cmd = key.CreateSubKey("command");
        cmd?.SetValue(null, command);
    }

    private static void DeleteKey(string path)
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(path, false); }
        catch { }
    }

    private static string Quote(string path) => $"\"{path}\"";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static void NotifyShellChange()
    {
        const int SHCNE_ASSOCCHANGED = 0x08000000;
        const uint SHCNF_IDLIST = 0x0000;
        try { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero); }
        catch { }
    }
}
