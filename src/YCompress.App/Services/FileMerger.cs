using System.Diagnostics;
using YCompress.Models;

namespace YCompress.Services;

public sealed class ConflictScanResult
{
    public int Count { get; set; }
    public List<string> Samples { get; set; } = new();
    public bool Truncated { get; set; }
}

public static class FileMerger
{
    public static ConflictScanResult FindConflicts(string stagingDirectory, string targetDirectory, int maxSamples = 50)
    {
        var result = new ConflictScanResult();
        if (!Directory.Exists(stagingDirectory)) return result;

        foreach (var entry in Directory.EnumerateFileSystemEntries(stagingDirectory, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(stagingDirectory, entry);
            var dest = Path.Combine(targetDirectory, rel);
            bool conflict;
            if (Directory.Exists(entry))
                conflict = File.Exists(dest);
            else
                conflict = File.Exists(dest) || Directory.Exists(dest);

            if (!conflict) continue;
            result.Count++;
            if (result.Samples.Count < maxSamples) result.Samples.Add(rel);
            else result.Truncated = true;
        }

        return result;
    }

    public static Task<MergeResult> MergeAsync(
        string stagingDirectory,
        string targetDirectory,
        OverwritePolicy policy,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => MergeCore(stagingDirectory, targetDirectory, policy, progress, cancellationToken), cancellationToken);
    }

    private static MergeResult MergeCore(
        string stagingDirectory,
        string targetDirectory,
        OverwritePolicy policy,
        IProgress<ProgressInfo>? progress,
        CancellationToken ct)
    {
        var result = new MergeResult();
        int totalFiles;
        try
        {
            totalFiles = Directory.EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories).Count();
        }
        catch
        {
            totalFiles = 0;
        }

        long processed = 0;
        var stopwatch = Stopwatch.StartNew();
        int lastPercent = -1;

        void Report(bool force = false)
        {
            if (progress == null) return;
            if (!force && stopwatch.ElapsedMilliseconds < 100) return;
            stopwatch.Restart();
            int percent = totalFiles <= 0 ? 100 : (int)Math.Clamp(processed * 100.0 / totalFiles, 0, 100);
            if (!force && percent == lastPercent) return;
            lastPercent = percent;
            progress.Report(new ProgressInfo(percent, "正在写入文件", processed, totalFiles));
        }

        void MergeDirectory(string srcDir, string dstDir, string rel)
        {
            ct.ThrowIfCancellationRequested();
            try { Directory.CreateDirectory(dstDir); }
            catch (Exception ex)
            {
                result.Failures.Add($"{rel}：{ex.Message}");
                return;
            }

            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(srcDir, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = false,
                    IgnoreInaccessible = false,
                    AttributesToSkip = 0,
                    ReturnSpecialDirectories = false
                });
            }
            catch (Exception ex)
            {
                result.Failures.Add($"{rel}：{ex.Message}");
                return;
            }

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                string name = Path.GetFileName(entry);
                string relPath = string.IsNullOrEmpty(rel) ? name : Path.Combine(rel, name);
                string dest = Path.Combine(dstDir, name);

                try
                {
                    var attrs = File.GetAttributes(entry);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        if ((attrs & FileAttributes.Directory) != 0)
                            Directory.Delete(entry, false);
                        else
                            File.Delete(entry);
                        result.Warnings.Add($"已跳过符号链接/重解析点：{relPath}");
                        continue;
                    }

                    if ((attrs & FileAttributes.Directory) != 0)
                    {
                        if (File.Exists(dest))
                        {
                            switch (policy)
                            {
                                case OverwritePolicy.Skip:
                                    TryDeleteDirectory(entry);
                                    result.Warnings.Add($"目标存在同名文件，已跳过文件夹：{relPath}");
                                    continue;
                                case OverwritePolicy.Rename:
                                    dest = GetAvailableDirectoryPath(dest);
                                    result.RenamedFiles++;
                                    break;
                                default:
                                    MakeWritable(dest);
                                    File.Delete(dest);
                                    result.OverwrittenFiles++;
                                    break;
                            }
                        }

                        if (!Directory.Exists(dest))
                        {
                            Directory.CreateDirectory(dest);
                            result.CreatedFolders++;
                        }

                        MergeDirectory(entry, dest, relPath);
                        try
                        {
                            if (!Directory.EnumerateFileSystemEntries(entry).Any())
                                Directory.Delete(entry, false);
                        }
                        catch
                        {
                            // ignore
                        }
                    }
                    else
                    {
                        if (Directory.Exists(dest))
                        {
                            switch (policy)
                            {
                                case OverwritePolicy.Skip:
                                    File.Delete(entry);
                                    result.SkippedFiles++;
                                    continue;
                                case OverwritePolicy.Rename:
                                    dest = GetAvailableFilePath(dest);
                                    result.RenamedFiles++;
                                    break;
                                default:
                                    TryDeleteDirectory(dest);
                                    result.OverwrittenFiles++;
                                    break;
                            }
                        }

                        if (File.Exists(dest))
                        {
                            switch (policy)
                            {
                                case OverwritePolicy.Skip:
                                    File.Delete(entry);
                                    result.SkippedFiles++;
                                    continue;
                                case OverwritePolicy.Rename:
                                    dest = GetAvailableFilePath(dest);
                                    result.RenamedFiles++;
                                    break;
                                default:
                                    MakeWritable(dest);
                                    File.Delete(dest);
                                    result.OverwrittenFiles++;
                                    break;
                            }
                        }

                        MoveFile(entry, dest);
                        result.ExtractedFiles++;

                        if (FormatUtil.IsExecutableFile(dest) && result.Warnings.Count < 100)
                            result.Warnings.Add($"解压出可执行文件：{relPath}");

                        processed++;
                        Report();
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    result.Failures.Add($"{relPath}：{ex.Message}");
                }
            }
        }

        try
        {
            MergeDirectory(stagingDirectory, targetDirectory, "");
            Report(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.Failures.Add($"写入目标目录失败：{ex.Message}");
        }

        return result;
    }

    private static void MoveFile(string source, string destination)
    {
        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        try
        {
            File.Move(source, destination, false);
        }
        catch (IOException)
        {
            var lastWrite = File.GetLastWriteTimeUtc(source);
            File.Copy(source, destination, true);
            File.SetLastWriteTimeUtc(destination, lastWrite);
            File.Delete(source);
        }
    }

    private static void MakeWritable(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
        catch
        {
            // ignore
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                MakeWritable(f);
            Directory.Delete(path, true);
        }
        catch
        {
            // ignore
        }
    }

    public static string GetAvailableFilePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 1; i < 10000; i++)
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, $"{name} ({Guid.NewGuid():N}){ext}");
    }

    public static string GetAvailableDirectoryPath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var parent = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileName(path);
        for (int i = 1; i < 10000; i++)
        {
            var candidate = Path.Combine(parent, $"{name} ({i})");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(parent, $"{name} ({Guid.NewGuid():N})");
    }

    public static void CleanupStaging(string? stagingDirectory)
    {
        if (string.IsNullOrWhiteSpace(stagingDirectory)) return;
        try
        {
            if (Directory.Exists(stagingDirectory))
            {
                foreach (var f in Directory.EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories))
                    MakeWritable(f);
                Directory.Delete(stagingDirectory, true);
            }
        }
        catch
        {
            // ignore
        }
    }
}
