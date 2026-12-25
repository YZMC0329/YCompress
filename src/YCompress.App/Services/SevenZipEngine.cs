using System.Globalization;
using System.Text;
using YCompress.Models;

namespace YCompress.Services;

public sealed class SevenZipEngine
{
    private readonly string _exe;

    public SevenZipEngine()
    {
        _exe = SevenZipLocator.SevenZipExe;
    }

    public string EnginePath => _exe;

    // ---------------------------------------------------------------- 列表

    public async Task<ArchiveInfo> ListAsync(
        string archivePath,
        string? password,
        NameEncoding encoding,
        CancellationToken cancellationToken)
    {
        if (Directory.Exists(archivePath))
            throw new ArchiveException(ArchiveErrorKind.Unsupported, "暂不支持直接打开文件夹，请选择压缩包文件。");

        var first = FormatDetector.GetFirstVolume(archivePath);
        if (!File.Exists(first))
            throw new ArchiveException(ArchiveErrorKind.NotFound, "文件不存在或已被移动。");

        var format = FormatDetector.Detect(first);
        if (format == ArchiveFormat.Unknown)
            throw new ArchiveException(ArchiveErrorKind.Unsupported, "暂不支持该格式。");

        if (format == ArchiveFormat.Yzp)
            return await YzpEngine.ListAsync(first, password, cancellationToken).ConfigureAwait(false);

        if (format.IsTarCompound())
            return await ListCompoundAsync(archivePath, first, format, cancellationToken).ConfigureAwait(false);

        return await ListCoreAsync(first, password, encoding, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ArchiveInfo> ListCompoundAsync(
        string originalPath,
        string firstVolume,
        ArchiveFormat format,
        CancellationToken cancellationToken)
    {
        var tempDir = CreateTempDir();
        try
        {
            var tar = await DecompressToTarAsync(firstVolume, tempDir, null, cancellationToken, 0, 100)
                .ConfigureAwait(false);
            var info = await ListCoreAsync(tar, null, NameEncoding.Auto, cancellationToken).ConfigureAwait(false);
            info.ArchivePath = originalPath;
            info.Format = format;
            info.TypeName = format.DisplayName().ToLowerInvariant();
            info.PhysicalSize = new FileInfo(firstVolume).Length;
            info.TotalPackedSize = info.PhysicalSize;
            return info;
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private async Task<ArchiveInfo> ListCoreAsync(
        string archivePath,
        string? password,
        NameEncoding encoding,
        CancellationToken cancellationToken)
    {
        var format = FormatDetector.Detect(archivePath);
        var args = new List<string> { "l", "-slt", "-sccUTF-8", "-bd" };
        if (!string.IsNullOrEmpty(password))
            args.Add("-p" + password);
        if (format == ArchiveFormat.Zip && encoding.CodePage() is int codePage)
            args.Add("-mcp=" + codePage.ToString(CultureInfo.InvariantCulture));
        args.Add(archivePath);

        var result = await ProcessRunner.RunAsync(_exe, args, null, null, null, null, cancellationToken)
            .ConfigureAwait(false);
        if (result.Canceled) throw new OperationCanceledException(cancellationToken);
        if (result.ExitCode >= 2)
            throw ArchiveException.FromProcess(result, archivePath);

        var info = ParseListing(result.StdOut, archivePath, format);
        if (info == null)
            throw new ArchiveException(ArchiveErrorKind.Corrupt, "无法读取压缩包目录。", result.StdOut, result.ExitCode);
        if (info.IsEncrypted && info.Entries.Count == 0)
            throw new ArchiveException(ArchiveErrorKind.Password, ArchiveException.FriendlyMessage(ArchiveErrorKind.Password), result.StdOut, result.ExitCode);
        return info;
    }

    private static ArchiveInfo? ParseListing(string output, string archivePath, ArchiveFormat detectedFormat)
    {
        var lines = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int separator = Array.FindIndex(lines, l => l.Trim() == "----------");
        if (separator < 0) return null;

        var archiveFields = ParseFields(lines, 0, separator);
        var info = new ArchiveInfo
        {
            ArchivePath = archivePath,
            Format = detectedFormat,
            TypeName = Get(archiveFields, "Type"),
            PhysicalSize = ParseLong(Get(archiveFields, "Physical Size")),
            Method = Get(archiveFields, "Method"),
            IsSolid = Get(archiveFields, "Solid") == "+",
            IsVolume = FormatDetector.LooksLikeVolume(archivePath) ||
                       ParseInt(Get(archiveFields, "Volumes")) > 1
        };

        var entries = new List<ArchiveEntry>();
        var block = new List<string>();
        for (int i = separator + 1; i <= lines.Length; i++)
        {
            bool end = i == lines.Length || string.IsNullOrWhiteSpace(lines[i]);
            if (!end)
            {
                block.Add(lines[i]);
                continue;
            }

            if (block.Count > 0)
            {
                var fields = ParseFields(block);
                var path = Get(fields, "Path");
                if (!string.IsNullOrEmpty(path))
                {
                    path = path.Replace('/', '\\');
                    bool isDirectory = Get(fields, "Folder") == "+" ||
                                       Get(fields, "Attributes").StartsWith("D", StringComparison.OrdinalIgnoreCase) ||
                                       path.EndsWith("\\", StringComparison.Ordinal);

                    entries.Add(new ArchiveEntry
                    {
                        FullPath = path,
                        Size = ParseLong(Get(fields, "Size")),
                        PackedSize = ParseLong(Get(fields, "Packed Size")),
                        Offset = ParseLong(Get(fields, "Offset")),
                        Modified = ParseDateTime(Get(fields, "Modified")),
                        Crc = Get(fields, "CRC"),
                        IsDirectory = isDirectory,
                        IsEncrypted = Get(fields, "Encrypted") == "+",
                        Method = Get(fields, "Method"),
                        Attributes = Get(fields, "Attributes"),
                        HostOs = Get(fields, "Host OS"),
                        IsSelected = !isDirectory
                    });
                }
                block.Clear();
            }
        }

        info.Entries = entries;
        info.TotalSize = entries.Where(e => !e.IsDirectory).Sum(e => e.Size);
        var packedSum = entries.Where(e => !e.IsDirectory).Sum(e => e.PackedSize);
        info.TotalPackedSize = info.PhysicalSize > 0 ? info.PhysicalSize : packedSum;
        info.IsEncrypted = entries.Any(e => e.IsEncrypted);
        if (string.IsNullOrWhiteSpace(info.Method))
            info.Method = entries.FirstOrDefault(e => !e.IsDirectory)?.Method ?? "";
        if (detectedFormat == ArchiveFormat.Unknown)
            info.Format = FormatFromType(info.TypeName);
        return info;
    }

    private static Dictionary<string, string> ParseFields(IEnumerable<string> lines, int start = 0, int end = -1)
    {
        var list = lines as IList<string> ?? lines.ToList();
        if (end < 0) end = list.Count;
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = start; i < end && i < list.Count; i++)
        {
            var line = list[i];
            int idx = line.IndexOf(" = ", StringComparison.Ordinal);
            if (idx <= 0) continue;
            var key = line[..idx].Trim();
            var value = line[(idx + 3)..];
            result[key] = value;
        }
        return result;
    }

    private static string Get(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) ? value : "";

    private static long ParseLong(string value) =>
        long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0;

    private static int ParseInt(string value) =>
        int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0;

    private static DateTime? ParseDateTime(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt))
            return dt;
        if (DateTime.TryParse(value, out dt)) return dt;
        return null;
    }

    private static ArchiveFormat FormatFromType(string type)
    {
        var t = type.ToLowerInvariant();
        if (t.Contains("7z")) return ArchiveFormat.SevenZip;
        if (t.Contains("zip")) return ArchiveFormat.Zip;
        if (t.Contains("rar")) return ArchiveFormat.Rar;
        if (t.Contains("tar")) return ArchiveFormat.Tar;
        if (t.Contains("gzip")) return ArchiveFormat.GZip;
        if (t.Contains("bzip")) return ArchiveFormat.BZip2;
        if (t.Contains("xz")) return ArchiveFormat.Xz;
        if (t.Contains("cab")) return ArchiveFormat.Cab;
        if (t.Contains("iso")) return ArchiveFormat.Iso;
        return ArchiveFormat.Unknown;
    }

    // ---------------------------------------------------------------- 解压

    public async Task<StagingResult> ExtractToStagingAsync(
        string archivePath,
        string stagingDirectory,
        IReadOnlyList<string>? includes,
        string? password,
        NameEncoding encoding,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var first = FormatDetector.GetFirstVolume(archivePath);
        var format = FormatDetector.Detect(first);
        Directory.CreateDirectory(stagingDirectory);

        if (format == ArchiveFormat.Yzp)
            return await YzpEngine.ExtractToStagingAsync(
                first, stagingDirectory, includes, password, progress, cancellationToken).ConfigureAwait(false);

        if (format.IsTarCompound())
        {
            var tempDir = CreateTempDir();
            try
            {
                var tar = await DecompressToTarAsync(first, tempDir, progress, cancellationToken, 0, 25)
                    .ConfigureAwait(false);
                return await ExtractCoreAsync(
                    tar, stagingDirectory, includes, null, NameEncoding.Auto, progress,
                    cancellationToken, 25, 100, ArchiveFormat.Tar).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        return await ExtractCoreAsync(
            first, stagingDirectory, includes, password, encoding, progress,
            cancellationToken, 0, 100, format).ConfigureAwait(false);
    }

    private async Task<StagingResult> ExtractCoreAsync(
        string archivePath,
        string stagingDirectory,
        IReadOnlyList<string>? includes,
        string? password,
        NameEncoding encoding,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken,
        double progressStart,
        double progressEnd,
        ArchiveFormat format)
    {
        if (includes != null && includes.Count == 0)
        {
            return new StagingResult { StagingDirectory = stagingDirectory };
        }

        var args = new List<string>
        {
            "x", archivePath, "-o" + stagingDirectory, "-y", "-bsp1", "-sccUTF-8"
        };
        if (!string.IsNullOrEmpty(password))
            args.Add("-p" + password);
        if (format == ArchiveFormat.Zip && encoding.CodePage() is int codePage)
            args.Add("-mcp=" + codePage.ToString(CultureInfo.InvariantCulture));

        string? listFile = null;
        try
        {
            if (includes != null && includes.Count > 0)
            {
                var normalized = NormalizeIncludes(includes);
                listFile = Path.Combine(AppPaths.TempDirectory,
                    "list-" + Guid.NewGuid().ToString("N") + ".txt");
                Directory.CreateDirectory(Path.GetDirectoryName(listFile)!);
                File.WriteAllLines(listFile, normalized, new UTF8Encoding(true));
                args.Add("-i@" + listFile);
            }

            var result = await ProcessRunner.RunAsync(
                _exe, args, null, null, null,
                percent => ReportProgress(progress, percent, progressStart, progressEnd, "正在解压"),
                cancellationToken).ConfigureAwait(false);

            if (result.Canceled) throw new OperationCanceledException(cancellationToken);
            if (result.ExitCode >= 2)
            {
                var exception = ArchiveException.FromProcess(result, archivePath);
                if (exception.Kind == ArchiveErrorKind.Corrupt)
                {
                    var failures = CollectFailureLines(result.StdOut, result.StdErr, stagingDirectory);
                    var partial = CountDirectory(stagingDirectory);
                    if (partial.FileCount > 0 || failures.Count > 0)
                    {
                        if (failures.Count == 0)
                            failures.Add("部分条目数据损坏或校验失败，已跳过。");
                        partial.StagingDirectory = stagingDirectory;
                        partial.Output = Tail(result.StdOut, 12);
                        partial.Failures.AddRange(failures);
                        partial.Warnings.Add("部分条目损坏或校验失败，已跳过并继续解压其余文件。");
                        return partial;
                    }
                }
                throw exception;
            }

            var staging = CountDirectory(stagingDirectory);
            staging.StagingDirectory = stagingDirectory;
            staging.Output = Tail(result.StdOut, 12);
            if (result.ExitCode == 1)
                staging.Warnings.Add("7-Zip 报告了警告，部分条目可能未完整解压。");
            return staging;
        }
        finally
        {
            if (listFile != null)
            {
                try { File.Delete(listFile); } catch { }
            }
        }
    }

    private static List<string> CollectFailureLines(string stdout, string stderr, string stagingDirectory)
    {
        var result = new List<string>();
        var raw = (stdout + "\n" + stderr).Replace("\b", "");
        var lines = raw.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .ToList();

        foreach (var line in lines)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                line, @"^(?:ERROR:\s*)?(?:Data Error|CRC Failed|Unsupported Method)\s*:\s*(.+)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var relative = match.Groups[1].Value.Trim().Replace('/', '\\');
                if (PathGuard.IsSafeRelativePath(relative))
                {
                    try
                    {
                        var full = PathGuard.SafeJoin(stagingDirectory, relative);
                        if (File.Exists(full)) File.Delete(full);
                    }
                    catch
                    {
                        // ignore cleanup failure
                    }
                }
                result.Add($"{relative}：数据损坏或校验失败，已跳过。");
                continue;
            }

            if (line.Contains("Data Error", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("CRC Failed", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(line);
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
    }

    private static List<string> NormalizeIncludes(IReadOnlyList<string> includes)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in includes)
        {
            var p = item.TrimEnd('\\', '/');
            if (p.Length > 0) set.Add(p);
        }

        var result = new List<string>();
        foreach (var item in set.OrderBy(x => x.Length))
        {
            bool covered = result.Any(parent =>
                item.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase));
            if (!covered) result.Add(item);
        }
        return result;
    }

    // ---------------------------------------------------------------- 测试

    public async Task<OperationResult> TestAsync(
        string archivePath,
        string? password,
        NameEncoding encoding,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var first = FormatDetector.GetFirstVolume(archivePath);
        var format = FormatDetector.Detect(first);

        if (format == ArchiveFormat.Yzp)
            return await YzpEngine.TestAsync(first, password, progress, cancellationToken).ConfigureAwait(false);

        if (format.IsTarCompound())
        {
            var tempDir = CreateTempDir();
            try
            {
                var tar = await DecompressToTarAsync(first, tempDir, progress, cancellationToken, 0, 30)
                    .ConfigureAwait(false);
                var inner = await TestCoreAsync(tar, null, NameEncoding.Auto, progress,
                    cancellationToken, 30, 100, ArchiveFormat.Tar).ConfigureAwait(false);
                inner.Message = inner.Success ? "压缩包完整，未发现错误。" : inner.Message;
                return inner;
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        return await TestCoreAsync(first, password, encoding, progress, cancellationToken, 0, 100, format)
            .ConfigureAwait(false);
    }

    private async Task<OperationResult> TestCoreAsync(
        string archivePath,
        string? password,
        NameEncoding encoding,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken,
        double progressStart,
        double progressEnd,
        ArchiveFormat format)
    {
        var args = new List<string> { "t", archivePath, "-bsp1", "-sccUTF-8" };
        if (!string.IsNullOrEmpty(password))
            args.Add("-p" + password);
        if (format == ArchiveFormat.Zip && encoding.CodePage() is int codePage)
            args.Add("-mcp=" + codePage.ToString(CultureInfo.InvariantCulture));

        var result = await ProcessRunner.RunAsync(
            _exe, args, null, null, null,
            percent => ReportProgress(progress, percent, progressStart, progressEnd, "正在测试"),
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled) throw new OperationCanceledException(cancellationToken);
        if (result.ExitCode >= 2)
            throw ArchiveException.FromProcess(result, archivePath);

        return new OperationResult
        {
            Success = result.ExitCode == 0,
            Partial = result.ExitCode == 1,
            Message = result.ExitCode == 0
                ? "压缩包完整，未发现错误。"
                : "测试完成，但发现警告或损坏条目。",
            Details = Tail(result.StdOut, 20)
        };
    }

    // ---------------------------------------------------------------- 压缩

    public async Task<OperationResult> CreateAsync(
        CreateOptions options,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        if (!options.Format.CanCreate())
            throw new ArchiveException(ArchiveErrorKind.Unsupported, "暂不支持创建该格式。");

        var sources = options.Sources
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(FormatUtil.CleanPath)
            .Where(s => File.Exists(s) || Directory.Exists(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        sources = RemoveNestedSources(sources);

        if (sources.Count == 0)
            throw new ArchiveException(ArchiveErrorKind.NotFound, "没有可压缩的文件或文件夹。");

        var output = EnsureExtension(Path.GetFullPath(options.OutputPath), options.Format);
        foreach (var source in sources)
        {
            if (string.Equals(source.TrimEnd('\\'), output.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new ArchiveException(ArchiveErrorKind.Permission, "输出文件不能与要压缩的文件相同。");
            if (Directory.Exists(source) && PathGuard.IsUnderRoot(source, output))
                throw new ArchiveException(ArchiveErrorKind.Permission, $"输出文件不能放在要压缩的文件夹内部：{Path.GetFileName(source.TrimEnd('\\'))}");
        }

        var outputDir = Path.GetDirectoryName(output);
        if (!string.IsNullOrEmpty(outputDir)) Directory.CreateDirectory(outputDir);

        var volume = options.VolumeSize;
        if (!options.Format.SupportsVolumes()) volume = null;

        PrepareOutput(output, volume);

        if (options.Format == ArchiveFormat.Yzp)
        {
            return await YzpEngine.CreateAsync(options, sources, output, progress, cancellationToken)
                .ConfigureAwait(false);
        }

        var (workingDirectory, sourceArgs) = BuildSourceArgs(sources);
        var excludes = options.ExcludePatterns
            .SelectMany(p => p.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (options.Format == ArchiveFormat.TarGz)
        {
            var tempDir = CreateTempDir();
            var tarName = Path.GetFileName(output);
            if (tarName.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
                tarName = tarName[..^4] + ".tar";
            else if (tarName.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                tarName = tarName[..^3];
            if (!tarName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                tarName += ".tar";
            var tempTar = Path.Combine(tempDir, tarName);
            try
            {
                await CreateCoreAsync(
                    tempTar, ArchiveFormat.Tar, 0, null, null,
                    workingDirectory, sourceArgs, excludes, progress, cancellationToken, 0, 55)
                    .ConfigureAwait(false);
                await CreateCoreAsync(
                    output, ArchiveFormat.GZip, options.Level, null, null,
                    tempDir, new[] { tarName }, new List<string>(), progress, cancellationToken, 55, 100)
                    .ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }

            if (!File.Exists(output))
                throw new ArchiveException(ArchiveErrorKind.Unknown, "压缩包创建失败，未生成输出文件。");
            return new OperationResult
            {
                Success = true,
                Message = "压缩包创建完成。",
                OutputPath = output,
                ArchiveSize = new FileInfo(output).Length
            };
        }

        await CreateCoreAsync(
            output, options.Format, options.Level, options.Password, volume,
            workingDirectory, sourceArgs, excludes, progress, cancellationToken, 0, 100)
            .ConfigureAwait(false);

        var actual = volume.HasValue && File.Exists(output + ".001") ? output + ".001" : output;
        if (!File.Exists(actual))
            throw new ArchiveException(ArchiveErrorKind.Unknown, "压缩包创建失败，未生成输出文件。");

        return new OperationResult
        {
            Success = true,
            Message = volume.HasValue ? "分卷压缩包创建完成。" : "压缩包创建完成。",
            OutputPath = actual,
            ArchiveSize = new FileInfo(actual).Length
        };
    }

    private static List<string> RemoveNestedSources(List<string> sources)
    {
        var result = new List<string>();
        foreach (var source in sources.OrderBy(s => s.Length))
        {
            bool covered = result.Any(parent =>
                Directory.Exists(parent) &&
                !string.Equals(parent, source, StringComparison.OrdinalIgnoreCase) &&
                PathGuard.IsUnderRoot(parent, source));
            if (!covered) result.Add(source);
        }
        return result;
    }

    private async Task CreateCoreAsync(
        string outputPath,
        ArchiveFormat format,
        int level,
        string? password,
        long? volumeSize,
        string? workingDirectory,
        IReadOnlyList<string> sources,
        IReadOnlyList<string> excludes,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken,
        double progressStart,
        double progressEnd)
    {
        var args = new List<string>
        {
            "a",
            "-t" + TypeSwitch(format),
            outputPath
        };
        args.AddRange(sources);
        args.Add("-mx=" + Math.Clamp(level, 0, 9).ToString(CultureInfo.InvariantCulture));
        args.Add("-bsp1");
        args.Add("-sccUTF-8");
        args.Add("-y");

        if (!string.IsNullOrEmpty(password) && format.SupportsPassword())
        {
            args.Add("-p" + password);
            if (format == ArchiveFormat.Zip) args.Add("-mem=AES256");
            if (format == ArchiveFormat.SevenZip) args.Add("-mhe=on");
        }

        if (volumeSize.HasValue && volumeSize.Value > 0 && format.SupportsVolumes())
            args.Add($"-v{volumeSize.Value}b");

        foreach (var pattern in excludes)
            args.Add("-xr!" + pattern);

        var result = await ProcessRunner.RunAsync(
            _exe, args, workingDirectory, null, null,
            percent => ReportProgress(progress, percent, progressStart, progressEnd, "正在压缩"),
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled) throw new OperationCanceledException(cancellationToken);
        if (result.ExitCode >= 2)
            throw ArchiveException.FromProcess(result, outputPath);
    }

    private static string TypeSwitch(ArchiveFormat format) => format switch
    {
        ArchiveFormat.Zip => "zip",
        ArchiveFormat.SevenZip => "7z",
        ArchiveFormat.Tar => "tar",
        ArchiveFormat.GZip => "gzip",
        _ => "zip"
    };

    private static string EnsureExtension(string output, ArchiveFormat format)
    {
        var lower = output.ToLowerInvariant();
        return format switch
        {
            ArchiveFormat.Zip when !lower.EndsWith(".zip") => output + ".zip",
            ArchiveFormat.SevenZip when !lower.EndsWith(".7z") => output + ".7z",
            ArchiveFormat.Tar when !lower.EndsWith(".tar") => output + ".tar",
            ArchiveFormat.TarGz when !lower.EndsWith(".tar.gz") && !lower.EndsWith(".tgz") => output + ".tar.gz",
            ArchiveFormat.Yzp when !lower.EndsWith(".yzp") => output + ".yzp",
            _ => output
        };
    }

    private static (string? WorkingDirectory, List<string> Sources) BuildSourceArgs(IReadOnlyList<string> sources)
    {
        var cleaned = sources.Select(s => s.TrimEnd('\\', '/')).ToList();
        var common = FormatUtil.GetCommonParent(cleaned);
        if (string.IsNullOrEmpty(common))
            return (null, cleaned);

        var relative = new List<string>();
        foreach (var source in cleaned)
        {
            string rel;
            try { rel = Path.GetRelativePath(common, source); }
            catch { rel = source; }
            if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
                rel = source;
            relative.Add(rel);
        }
        return (common, relative);
    }

    private static void PrepareOutput(string output, long? volume)
    {
        try
        {
            if (File.Exists(output))
            {
                var attrs = File.GetAttributes(output);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(output, attrs & ~FileAttributes.ReadOnly);
                File.Delete(output);
            }

            if (volume.HasValue)
            {
                for (int i = 1; i <= 999; i++)
                {
                    var part = output + "." + i.ToString("000", CultureInfo.InvariantCulture);
                    if (File.Exists(part)) File.Delete(part);
                }
            }
        }
        catch (Exception ex)
        {
            throw new ArchiveException(ArchiveErrorKind.Permission, "无法覆盖输出文件，请检查文件是否被占用。", ex.Message, 0, ex);
        }
    }

    // ---------------------------------------------------------------- 复合格式

    private async Task<string> DecompressToTarAsync(
        string archivePath,
        string tempDirectory,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken,
        double progressStart,
        double progressEnd)
    {
        var args = new List<string>
        {
            "x", archivePath, "-o" + tempDirectory, "-y", "-bsp1", "-sccUTF-8"
        };

        var result = await ProcessRunner.RunAsync(
            _exe, args, null, null, null,
            percent => ReportProgress(progress, percent, progressStart, progressEnd, "正在解压"),
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled) throw new OperationCanceledException(cancellationToken);
        if (result.ExitCode >= 2)
            throw ArchiveException.FromProcess(result, archivePath);

        var tar = Directory.EnumerateFiles(tempDirectory, "*.tar", SearchOption.AllDirectories).FirstOrDefault()
                  ?? Directory.EnumerateFiles(tempDirectory, "*", SearchOption.AllDirectories).FirstOrDefault();
        if (tar == null || !File.Exists(tar))
            throw new ArchiveException(ArchiveErrorKind.Corrupt, "无法读取 tar 数据。", result.StdOut, result.ExitCode);
        return tar;
    }

    // ---------------------------------------------------------------- 工具

    private static void ReportProgress(
        IProgress<ProgressInfo>? progress,
        int percent,
        double start,
        double end,
        string status)
    {
        if (progress == null) return;
        double mapped = start + Math.Clamp(percent, 0, 100) * (end - start) / 100.0;
        progress.Report(new ProgressInfo(mapped, status));
    }

    private static StagingResult CountDirectory(string directory)
    {
        var result = new StagingResult { StagingDirectory = directory };
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                result.FileCount++;
                try { result.TotalSize += new FileInfo(file).Length; } catch { }
            }
            result.FolderCount = Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).Count();
        }
        catch
        {
            // ignore
        }
        return result;
    }

    private static string Tail(string text, int lines)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var all = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd())
            .Where(l => l.Length > 0)
            .ToList();
        return string.Join(Environment.NewLine, all.TakeLast(lines));
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(AppPaths.TempDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch
        {
            // ignore
        }
    }
}
