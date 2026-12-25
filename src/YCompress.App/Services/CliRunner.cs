using System.Text;
using YCompress.Models;

namespace YCompress.Services;

public static class CliRunner
{
    public static async Task<int> RunAsync(CommandLineOptions options)
    {
        if (options.ParseError != null)
        {
            Logger.Warn("命令行参数解析失败：" + options.ParseError);
            ConsoleHelper.WriteLine("Y压缩: " + options.ParseError);
            ConsoleHelper.WriteLine(Usage);
            return 2;
        }

        try
        {
            return options.Mode switch
            {
                CliMode.Extract => await RunExtractAsync(options).ConfigureAwait(false),
                CliMode.Create => await RunCreateAsync(options).ConfigureAwait(false),
                CliMode.Test => await RunTestAsync(options).ConfigureAwait(false),
                CliMode.Help => PrintHelp(),
                CliMode.Register or CliMode.Unregister => 0,
                _ => 2
            };
        }
        catch (OperationCanceledException)
        {
            ConsoleHelper.WriteLine("操作已取消。");
            return 1;
        }
        catch (ArchiveException ex)
        {
            Logger.Error("命令行操作失败：" + ex.Message, ex);
            ConsoleHelper.WriteLine(ex.Message);
            if (!string.IsNullOrWhiteSpace(ex.Details)) ConsoleHelper.WriteLine(ex.Details);
            return MapError(ex.Kind);
        }
        catch (Exception ex)
        {
            Logger.Error("命令行操作异常", ex);
            ConsoleHelper.WriteLine("操作失败：" + ex.Message);
            return 1;
        }
    }

    private static async Task<int> RunExtractAsync(CommandLineOptions options)
    {
        var archive = FormatUtil.CleanPath(options.Archive ?? "");
        if (!File.Exists(archive))
        {
            ConsoleHelper.WriteLine("文件不存在：" + archive);
            return 1;
        }

        var target = options.ExtractHere
            ? Path.GetDirectoryName(archive) ?? Environment.CurrentDirectory
            : !string.IsNullOrWhiteSpace(options.Output)
                ? FormatUtil.CleanPath(options.Output)
                : Environment.CurrentDirectory;

        Directory.CreateDirectory(target);
        var password = ResolvePassword(options.Password);
        var staging = Path.Combine(target, ".ycompress-tmp-" + Guid.NewGuid().ToString("N"));
        var engine = new SevenZipEngine();
        var cancellation = new CancellationTokenSource();

        try
        {
            StagingResult stagingResult;
            try
            {
                stagingResult = await engine.ExtractToStagingAsync(
                    archive, staging, null, password, NameEncoding.Auto, null, cancellation.Token)
                    .ConfigureAwait(false);
            }
            catch (ArchiveException ex) when (ex.Kind == ArchiveErrorKind.Password && string.IsNullOrEmpty(password))
            {
                ConsoleHelper.WriteLine("该压缩包需要密码，请使用 -p <password> 指定。");
                return 3;
            }

            var policy = options.Overwrite == OverwritePolicy.Ask
                ? OverwritePolicy.Overwrite
                : options.Overwrite;
            var merge = await FileMerger.MergeAsync(
                staging, target, policy, null, cancellation.Token).ConfigureAwait(false);

            var failures = new List<string>();
            failures.AddRange(stagingResult.Failures);
            failures.AddRange(merge.Failures);

            ConsoleHelper.WriteLine($"解压完成：{stagingResult.FileCount} 个文件，写入 {merge.ExtractedFiles} 个，覆盖 {merge.OverwrittenFiles} 个，跳过 {merge.SkippedFiles} 个，重命名 {merge.RenamedFiles} 个。");
            if (failures.Count > 0)
            {
                ConsoleHelper.WriteLine($"有 {failures.Count} 个条目失败：");
                foreach (var failure in failures.Take(20))
                    ConsoleHelper.WriteLine("  " + failure);
            }
            return failures.Count > 0 ? 1 : 0;
        }
        finally
        {
            FileMerger.CleanupStaging(staging);
        }
    }

    private static async Task<int> RunCreateAsync(CommandLineOptions options)
    {
        var output = FormatUtil.CleanPath(options.Output ?? "");
        var format = FormatDetector.FormatFromExtension(output);
        if (format == ArchiveFormat.Unknown)
        {
            ConsoleHelper.WriteLine("无法从输出文件扩展名判断格式，请使用 .yzp、.zip、.7z、.tar 或 .tar.gz。");
            return 2;
        }
        if (!format.CanCreate())
        {
            ConsoleHelper.WriteLine("暂不支持创建该格式。");
            return 4;
        }

        var sources = options.Sources
            .Select(FormatUtil.CleanPath)
            .Where(s => File.Exists(s) || Directory.Exists(s))
            .ToList();
        if (sources.Count == 0)
        {
            ConsoleHelper.WriteLine("没有可压缩的文件或文件夹。");
            return 2;
        }

        var password = ResolvePassword(options.Password);
        var create = new CreateOptions
        {
            Sources = sources,
            OutputPath = output,
            Format = format,
            Level = options.Level ?? 5,
            VolumeSize = options.VolumeSize,
            Password = password
        };

        var engine = new SevenZipEngine();
        var result = await engine.CreateAsync(create, null, CancellationToken.None).ConfigureAwait(false);
        ConsoleHelper.WriteLine($"压缩包创建完成：{result.OutputPath}（{FormatUtil.FormatSize(result.ArchiveSize)}）");
        return 0;
    }

    private static async Task<int> RunTestAsync(CommandLineOptions options)
    {
        var archive = FormatUtil.CleanPath(options.Archive ?? "");
        if (!File.Exists(archive))
        {
            ConsoleHelper.WriteLine("文件不存在：" + archive);
            return 1;
        }

        var password = ResolvePassword(options.Password);
        var engine = new SevenZipEngine();
        var result = await engine.TestAsync(archive, password, NameEncoding.Auto, null, CancellationToken.None)
            .ConfigureAwait(false);
        ConsoleHelper.WriteLine(result.Message);
        if (!string.IsNullOrWhiteSpace(result.Details)) ConsoleHelper.WriteLine(result.Details);
        return result.Success ? 0 : 1;
    }

    private static string? ResolvePassword(string? password)
    {
        if (password == "-")
        {
            try
            {
                // 直接读取标准输入流，兼容管道/重定向；不附加父控制台，避免切回键盘输入
                using var input = Console.OpenStandardInput();
                using var reader = new StreamReader(input, Encoding.UTF8, true, 1024, leaveOpen: true);
                var line = reader.ReadLine();
                if (line == null) return null;
                return line.TrimEnd('\r', '\n');
            }
            catch
            {
                return null;
            }
        }
        return password;
    }

    private static int MapError(ArchiveErrorKind kind) => kind switch
    {
        ArchiveErrorKind.Password => 3,
        ArchiveErrorKind.Unsupported => 4,
        ArchiveErrorKind.DiskFull => 5,
        _ => 1
    };

    private static int PrintHelp()
    {
        ConsoleHelper.WriteLine(Usage);
        return 0;
    }

    public const string Usage =
        "Y压缩 1.0 命令行\n" +
        "  -x <archive> [-o <dir>] [-p <password>] [-silent]\n" +
        "  -a <source...> -o <out> [-l 0-9] [-v 100m] [-p <password>]\n" +
        "  -t <archive> [-p <password>]\n" +
        "  -register / -unregister\n" +
        "返回码：0 成功，1 部分失败，2 参数错误，3 密码错误，4 格式不支持，5 空间不足";
}

public static class ConsoleHelper
{
    private static bool _attached;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static bool Attach()
    {
        if (_attached) return true;
        try { _attached = AttachConsole(-1); }
        catch { _attached = false; }
        return _attached;
    }

    public static void WriteLine(string text)
    {
        Attach();
        if (!_attached) return;
        try { Console.WriteLine(text); }
        catch { }
    }
}
