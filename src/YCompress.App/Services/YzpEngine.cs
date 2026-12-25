using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using YCompress.Models;

namespace YCompress.Services;

/// <summary>
/// YZP（Y压缩专属格式）的列表、解压、测试与创建实现。
/// 数据压缩使用 Brotli（级别 0 为仅存储），可选 AES-256-CBC + HMAC-SHA256 加密；
/// 目录信息使用 AES-256-GCM 加密并以 PBKDF2-HMAC-SHA256 派生密钥。
/// </summary>
internal static class YzpEngine
{
    private const int BufferSize = 128 * 1024;

    // ------------------------------------------------------------ 列表

    public static Task<ArchiveInfo> ListAsync(
        string archivePath,
        string? password,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => ListCore(archivePath, password, cancellationToken), cancellationToken);
    }

    private static ArchiveInfo ListCore(string archivePath, string? password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var archive = YzpFormat.Open(archivePath, password);
        return BuildArchiveInfo(archivePath, archive);
    }

    private static ArchiveInfo BuildArchiveInfo(string archivePath, YzpArchive archive)
    {
        var header = archive.Header;
        bool encrypted = header.IsEncrypted;
        var entries = new List<ArchiveEntry>(archive.Metadata.Entries.Count);
        var methods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var meta in archive.Metadata.Entries)
        {
            bool isDirectory = meta.IsDirectory;
            if (!isDirectory) methods.Add(meta.Method);
            DateTime? modified = meta.ModifiedUtcTicks > 0
                ? new DateTime(meta.ModifiedUtcTicks, DateTimeKind.Utc).ToLocalTime()
                : null;

            entries.Add(new ArchiveEntry
            {
                FullPath = NormalizeEntryPath(meta.Path),
                Size = meta.Size,
                PackedSize = isDirectory ? 0 : meta.PackedSize,
                Offset = YzpFormat.HeaderSize + meta.Offset,
                Modified = modified,
                Crc = isDirectory ? "" : meta.Crc.ToUpperInvariant(),
                IsDirectory = isDirectory,
                IsEncrypted = encrypted && !isDirectory,
                Method = isDirectory ? "" : (encrypted ? meta.Method + " + AES-256" : meta.Method),
                Attributes = string.IsNullOrWhiteSpace(meta.Attributes) ? (isDirectory ? "D" : "A") : meta.Attributes,
                HostOs = "Windows",
                IsSelected = !isDirectory
            });
        }

        string methodSummary = methods.Count == 0
            ? ""
            : string.Join(" / ", methods.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
        if (encrypted)
            methodSummary = string.IsNullOrEmpty(methodSummary) ? "AES-256" : methodSummary + " + AES-256";

        long totalSize = entries.Where(e => !e.IsDirectory).Sum(e => e.Size);
        return new ArchiveInfo
        {
            ArchivePath = archivePath,
            Format = ArchiveFormat.Yzp,
            TypeName = "YZP",
            PhysicalSize = archive.Stream.Length,
            TotalSize = totalSize,
            TotalPackedSize = archive.Stream.Length,
            IsEncrypted = encrypted,
            IsSolid = false,
            IsVolume = false,
            Method = methodSummary,
            Entries = entries
        };
    }

    // ------------------------------------------------------------ 解压

    public static async Task<StagingResult> ExtractToStagingAsync(
        string archivePath,
        string stagingDirectory,
        IReadOnlyList<string>? includes,
        string? password,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        using var archive = YzpFormat.Open(archivePath, password);
        Directory.CreateDirectory(stagingDirectory);

        var result = new StagingResult { StagingDirectory = stagingDirectory };
        var includeSet = BuildIncludeSet(includes);
        if (includeSet != null && includeSet.Count == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }

        long totalBytes = 0;
        foreach (var meta in archive.Metadata.Entries)
        {
            if (!meta.IsDirectory && ShouldInclude(meta.Path, includeSet))
                totalBytes += meta.Size;
        }

        long processedBytes = 0;
        int unsafeSkipped = 0;
        var reporter = new ProgressThrottle(progress, 0, 100);
        reporter.Report(0, "正在解压 YZP");

        foreach (var meta in archive.Metadata.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ShouldInclude(meta.Path, includeSet)) continue;

            string relative = NormalizeEntryPath(meta.Path);
            if (!PathGuard.IsSafeRelativePath(relative))
            {
                unsafeSkipped++;
                continue;
            }

            string destination;
            try
            {
                destination = PathGuard.SafeJoin(stagingDirectory, relative);
            }
            catch (Exception)
            {
                unsafeSkipped++;
                continue;
            }

            if (meta.IsDirectory)
            {
                try
                {
                    Directory.CreateDirectory(destination);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    result.Failures.Add($"{relative}：无法创建文件夹：{ex.Message}");
                }
                continue;
            }

            try
            {
                var parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                await using (var output = new FileStream(
                    destination, FileMode.Create, FileAccess.Write, FileShare.None,
                    BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    await ProcessEntryDataAsync(archive, meta, output, delta =>
                    {
                        processedBytes += delta;
                        double percent = totalBytes > 0
                            ? Math.Min(processedBytes * 100.0 / totalBytes, 99.5)
                            : 0;
                        reporter.Report(percent, "正在解压 YZP");
                    }, cancellationToken).ConfigureAwait(false);
                }
                TrySetLastWriteTime(destination, meta.ModifiedUtcTicks);
            }
            catch (YzpDataException ex)
            {
                TryDeleteFile(destination);
                result.Failures.Add($"{relative}：{ex.Message}");
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(destination);
                throw;
            }
            catch (IOException ex)
            {
                TryDeleteFile(destination);
                if (IsDiskFull(ex))
                    throw new ArchiveException(ArchiveErrorKind.DiskFull, "目标磁盘剩余空间不足。", ex.Message, 0, ex);
                throw new ArchiveException(
                    ArchiveErrorKind.Permission, $"解压失败：无法写入 {relative}：{ex.Message}", ex.ToString(), 0, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                TryDeleteFile(destination);
                throw new ArchiveException(
                    ArchiveErrorKind.Permission, $"解压失败：没有权限写入 {relative}。", ex.Message, 0, ex);
            }
        }

        var counts = CountDirectory(stagingDirectory);
        result.StagingDirectory = stagingDirectory;
        result.FileCount = counts.FileCount;
        result.FolderCount = counts.FolderCount;
        result.TotalSize = counts.TotalSize;
        if (unsafeSkipped > 0)
            result.Warnings.Add($"已跳过 {unsafeSkipped} 个包含不安全路径的条目。");
        if (result.Failures.Count > 0)
            result.Warnings.Add("部分条目损坏或校验失败，已跳过并继续解压其余文件。");
        result.Output =
            $"YZP v1 · {result.FileCount} 个文件，{result.FolderCount} 个文件夹" +
            (archive.Header.IsEncrypted ? " · AES-256 加密" : "");
        reporter.Report(100, "正在解压 YZP");
        return result;
    }

    // ------------------------------------------------------------ 测试

    public static async Task<OperationResult> TestAsync(
        string archivePath,
        string? password,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        using var archive = YzpFormat.Open(archivePath, password);
        var fileEntries = archive.Metadata.Entries.Where(e => !e.IsDirectory).ToList();
        long totalBytes = 0;
        foreach (var entry in fileEntries) totalBytes += entry.Size;

        long processedBytes = 0;
        var failures = new List<string>();
        var reporter = new ProgressThrottle(progress, 0, 100);
        reporter.Report(0, "正在测试 YZP");

        foreach (var entry in fileEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = NormalizeEntryPath(entry.Path);
            try
            {
                await ProcessEntryDataAsync(archive, entry, null, delta =>
                {
                    processedBytes += delta;
                    double percent = totalBytes > 0
                        ? Math.Min(processedBytes * 100.0 / totalBytes, 99.5)
                        : 0;
                    reporter.Report(percent, "正在测试 YZP");
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (YzpDataException ex)
            {
                failures.Add($"{relative}：{ex.Message}");
            }
        }

        reporter.Report(100, "正在测试 YZP");
        var result = new OperationResult
        {
            Success = failures.Count == 0,
            Partial = failures.Count > 0,
            Message = failures.Count == 0
                ? "YZP 压缩包完整，未发现错误。"
                : "YZP 测试完成，但发现损坏条目。",
            Details = failures.Count == 0
                ? $"YZP v1 · {fileEntries.Count} 个文件全部通过 CRC 校验" +
                  (archive.Header.IsEncrypted ? "（AES-256 加密）" : "")
                : string.Join(Environment.NewLine, failures.Take(100))
        };
        if (failures.Count > 0)
        {
            result.Warnings.Add("部分条目损坏或校验失败。");
            result.Failures.AddRange(failures.Take(100));
        }
        return result;
    }

    // ------------------------------------------------------------ 压缩

    public static async Task<OperationResult> CreateAsync(
        CreateOptions options,
        IReadOnlyList<string> sources,
        string output,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        bool encrypted = !string.IsNullOrEmpty(options.Password);
        string? password = encrypted ? options.Password : null;
        var warnings = new List<string>();
        var workItems = BuildWorkItems(sources, output, options.ExcludePatterns, warnings);
        if (workItems.Count == 0)
            throw new ArchiveException(ArchiveErrorKind.Unknown, "没有可压缩的文件（可能都被排除规则过滤了）。");

        long totalBytes = 0;
        foreach (var item in workItems)
        {
            if (!item.IsDirectory) totalBytes += item.Size;
        }

        long processedBytes = 0;
        int itemIndex = 0;
        var reporter = new ProgressThrottle(progress, 0, 100);
        reporter.Report(0, "正在压缩 YZP");

        byte[] salt = new byte[YzpFormat.SaltSize];
        byte[] verifier = new byte[YzpFormat.VerifierSize];
        YzpCryptoKeys? keys = null;
        if (encrypted)
        {
            salt = RandomNumberGenerator.GetBytes(YzpFormat.SaltSize);
            keys = YzpFormat.DeriveKeys(password!, salt, YzpFormat.KdfIterations);
            verifier = YzpFormat.ComputeVerifier(keys.MacKey);
        }

        var metadata = new YzpMetadata();
        bool completed = false;
        try
        {
            await using (var outStream = OpenOutputForWrite(output))
            {
                outStream.Write(new byte[YzpFormat.HeaderSize], 0, YzpFormat.HeaderSize);

                foreach (var item in workItems)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    long offset = outStream.Position - YzpFormat.HeaderSize;
                    var meta = new YzpEntryMeta
                    {
                        Path = item.EntryPath,
                        IsDirectory = item.IsDirectory,
                        Offset = offset,
                        ModifiedUtcTicks = item.ModifiedUtcTicks,
                        Attributes = item.Attributes
                    };

                    if (!item.IsDirectory)
                    {
                        string method = options.Level <= 0 ? YzpFormat.MethodStore : YzpFormat.MethodBrotli;
                        var written = await WriteFileEntryAsync(
                            outStream, item.FullPath, method, options.Level, encrypted, keys,
                            delta =>
                            {
                                processedBytes += delta;
                                double percent = totalBytes > 0
                                    ? Math.Min(processedBytes * 100.0 / totalBytes, 99.5)
                                    : Math.Min((itemIndex + 1) * 100.0 / workItems.Count, 99.5);
                                reporter.Report(percent, "正在压缩 YZP");
                            }, cancellationToken).ConfigureAwait(false);

                        meta.Method = method;
                        meta.Size = written.Size;
                        meta.Crc = written.Crc;
                        meta.PackedSize = written.PackedSize;
                    }

                    metadata.Entries.Add(meta);
                    itemIndex++;
                }

                long metadataOffset = outStream.Position;
                byte[] plainMetadata = YzpFormat.SerializeMetadata(metadata);
                var sealedMetadata = YzpFormat.SealMetadata(
                    plainMetadata, encrypted, metadataOffset,
                    (uint)YzpFormat.KdfIterations, salt, verifier, keys);
                outStream.Write(sealedMetadata.Blob, 0, sealedMetadata.Blob.Length);

                outStream.Position = 0;
                byte[] headerBytes = sealedMetadata.Header.ToBytes();
                outStream.Write(headerBytes, 0, headerBytes.Length);
                await outStream.FlushAsync(cancellationToken).ConfigureAwait(false);
                completed = true;
            }
        }
        catch (IOException ex)
        {
            TryDeleteFile(output);
            if (IsDiskFull(ex))
                throw new ArchiveException(ArchiveErrorKind.DiskFull, "目标磁盘剩余空间不足。", ex.Message, 0, ex);
            throw new ArchiveException(
                ArchiveErrorKind.Unknown, "写入 YZP 文件失败：" + ex.Message, ex.ToString(), 0, ex);
        }
        catch
        {
            TryDeleteFile(output);
            throw;
        }
        finally
        {
            if (!completed) TryDeleteFile(output);
        }

        reporter.Report(100, "正在压缩 YZP");
        return new OperationResult
        {
            Success = true,
            Message = "YZP 压缩包创建完成。",
            OutputPath = output,
            ArchiveSize = new FileInfo(output).Length,
            Warnings = warnings
        };
    }

    // ------------------------------------------------------------ 条目数据处理

    private static async Task ProcessEntryDataAsync(
        YzpArchive archive,
        YzpEntryMeta entry,
        Stream? destination,
        Action<long>? onBytes,
        CancellationToken cancellationToken)
    {
        long payloadLength = archive.Header.MetadataOffset - YzpFormat.HeaderSize;
        if (entry.Offset < 0 || entry.Offset > payloadLength ||
            entry.PackedSize < 0 || entry.PackedSize > payloadLength - entry.Offset)
            throw new YzpDataException("条目数据范围无效。");
        if (entry.Method != YzpFormat.MethodStore && entry.Method != YzpFormat.MethodBrotli)
            throw new YzpDataException("不支持的压缩方法。");
        if (!uint.TryParse(entry.Crc, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint expectedCrc))
            throw new YzpDataException("条目校验值无效。");

        long dataStart = YzpFormat.HeaderSize + entry.Offset;
        var baseStream = archive.Stream;
        LimitedReadStream? limited = null;
        ICryptoTransform? decryptor = null;
        CryptoStream? crypto = null;
        BrotliStream? brotli = null;

        try
        {
            Stream source;
            if (archive.Header.IsEncrypted)
            {
                var keys = archive.Keys ?? throw new YzpDataException("缺少解密密钥。");
                if (entry.PackedSize < YzpFormat.MinEncryptedPayloadSize)
                    throw new YzpDataException("加密数据长度无效。");

                long cipherLength = entry.PackedSize - YzpFormat.IvSize - YzpFormat.HmacSize;
                if (cipherLength <= 0 || cipherLength % 16 != 0)
                    throw new YzpDataException("加密数据长度无效。");

                var iv = new byte[YzpFormat.IvSize];
                baseStream.Position = dataStart;
                await ReadExactlyAsync(baseStream, iv, cancellationToken).ConfigureAwait(false);

                var storedMac = new byte[YzpFormat.HmacSize];
                baseStream.Position = dataStart + YzpFormat.IvSize + cipherLength;
                await ReadExactlyAsync(baseStream, storedMac, cancellationToken).ConfigureAwait(false);

                using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, keys.MacKey);
                hmac.AppendData(iv);
                baseStream.Position = dataStart + YzpFormat.IvSize;
                var macBuffer = new byte[BufferSize];
                long remaining = cipherLength;
                while (remaining > 0)
                {
                    int want = (int)Math.Min(macBuffer.Length, remaining);
                    int read = await baseStream.ReadAsync(macBuffer.AsMemory(0, want), cancellationToken).ConfigureAwait(false);
                    if (read <= 0) throw new YzpDataException("加密数据不完整。");
                    hmac.AppendData(macBuffer.AsSpan(0, read));
                    remaining -= read;
                }
                var computedMac = hmac.GetHashAndReset();
                if (!CryptographicOperations.FixedTimeEquals(computedMac, storedMac))
                    throw new YzpDataException("加密校验失败，数据可能已损坏。");

                baseStream.Position = dataStart + YzpFormat.IvSize;
                limited = new LimitedReadStream(baseStream, cipherLength, leaveOpen: true);
                using (var aes = Aes.Create())
                {
                    aes.Key = keys.EncKey;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    decryptor = aes.CreateDecryptor(keys.EncKey, iv);
                }
                crypto = new CryptoStream(limited, decryptor, CryptoStreamMode.Read, leaveOpen: false);
                if (entry.Method == YzpFormat.MethodBrotli)
                {
                    brotli = new BrotliStream(crypto, CompressionMode.Decompress, leaveOpen: true);
                    source = brotli;
                }
                else
                {
                    source = crypto;
                }
            }
            else
            {
                baseStream.Position = dataStart;
                limited = new LimitedReadStream(baseStream, entry.PackedSize, leaveOpen: true);
                if (entry.Method == YzpFormat.MethodBrotli)
                {
                    brotli = new BrotliStream(limited, CompressionMode.Decompress, leaveOpen: true);
                    source = brotli;
                }
                else
                {
                    source = limited;
                }
            }

            var crc = new Crc32();
            long total = 0;
            var buffer = new byte[BufferSize];
            while (true)
            {
                int read;
                try
                {
                    read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidDataException ex)
                {
                    throw new YzpDataException("压缩数据损坏或校验失败。", ex);
                }
                catch (CryptographicException ex)
                {
                    throw new YzpDataException("解密失败或数据损坏。", ex);
                }
                catch (EndOfStreamException ex)
                {
                    throw new YzpDataException("数据不完整。", ex);
                }
                catch (IOException ex)
                {
                    throw new YzpDataException("读取压缩数据失败。", ex);
                }

                if (read <= 0) break;
                total += read;
                if (total > entry.Size)
                    throw new YzpDataException("解压数据大小与记录不符。");
                crc.Append(buffer.AsSpan(0, read));
                if (destination != null)
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                onBytes?.Invoke(read);
            }

            if (total != entry.Size)
                throw new YzpDataException("解压数据大小与记录不符。");
            if (crc.Value != expectedCrc)
                throw new YzpDataException("CRC 校验失败。");
        }
        finally
        {
            try { brotli?.Dispose(); } catch { }
            try { crypto?.Dispose(); } catch { }
            try { limited?.Dispose(); } catch { }
            try { decryptor?.Dispose(); } catch { }
        }
    }

    private static async Task<(long Size, string Crc, long PackedSize)> WriteFileEntryAsync(
        FileStream output,
        string sourcePath,
        string method,
        int level,
        bool encrypted,
        YzpCryptoKeys? keys,
        Action<long> onBytes,
        CancellationToken cancellationToken)
    {
        FileStream input;
        try
        {
            input = new FileStream(
                sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ArchiveException(
                ArchiveErrorKind.Permission, $"没有权限读取文件：{Path.GetFileName(sourcePath)}", ex.Message, 0, ex);
        }
        catch (IOException ex)
        {
            throw new ArchiveException(
                ArchiveErrorKind.Permission, $"无法读取文件：{Path.GetFileName(sourcePath)}：{ex.Message}", ex.ToString(), 0, ex);
        }

        long startPayloadOffset = output.Position - YzpFormat.HeaderSize;
        Aes? aes = null;
        ICryptoTransform? encryptor = null;
        CryptoStream? crypto = null;
        BrotliStream? brotli = null;
        IncrementalHash? hmac = null;

        try
        {
            await using (input)
            {
                Stream sink = output;
                if (encrypted)
                {
                    var key = keys ?? throw new InvalidOperationException("缺少 YZP 加密密钥。");
                    var iv = RandomNumberGenerator.GetBytes(YzpFormat.IvSize);
                    output.Write(iv, 0, iv.Length);

                    hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey);
                    hmac.AppendData(iv);
                    var hmacStream = new HmacWriteStream(output, hmac);

                    aes = Aes.Create();
                    aes.Key = key.EncKey;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    encryptor = aes.CreateEncryptor(key.EncKey, iv);
                    crypto = new CryptoStream(hmacStream, encryptor, CryptoStreamMode.Write, leaveOpen: true);
                    sink = crypto;
                }

                if (method == YzpFormat.MethodBrotli)
                {
                    brotli = new BrotliStream(sink, MapCompressionLevel(level), leaveOpen: true);
                    sink = brotli;
                }

                var crc = new Crc32();
                long size = 0;
                var buffer = new byte[BufferSize];
                while (true)
                {
                    int read;
                    try
                    {
                        read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException ex)
                    {
                        throw new ArchiveException(
                            ArchiveErrorKind.Permission, $"读取源文件失败：{Path.GetFileName(sourcePath)}：{ex.Message}",
                            ex.ToString(), 0, ex);
                    }
                    if (read <= 0) break;

                    size += read;
                    crc.Append(buffer.AsSpan(0, read));
                    try
                    {
                        await sink.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException ex) when (IsDiskFull(ex))
                    {
                        throw new ArchiveException(ArchiveErrorKind.DiskFull, "目标磁盘剩余空间不足。", ex.Message, 0, ex);
                    }
                    catch (IOException ex)
                    {
                        throw new ArchiveException(
                            ArchiveErrorKind.Permission, $"写入 YZP 文件失败：{ex.Message}", ex.ToString(), 0, ex);
                    }
                    onBytes(read);
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (brotli != null)
                {
                    await brotli.DisposeAsync().ConfigureAwait(false);
                    brotli = null;
                }
                if (crypto != null)
                {
                    crypto.FlushFinalBlock();
                    await crypto.DisposeAsync().ConfigureAwait(false);
                    crypto = null;
                }
                if (hmac != null)
                {
                    var tag = hmac.GetHashAndReset();
                    output.Write(tag, 0, tag.Length);
                    hmac.Dispose();
                    hmac = null;
                }

                long packed = output.Position - YzpFormat.HeaderSize - startPayloadOffset;
                return (size, crc.Value.ToString("X8", CultureInfo.InvariantCulture), packed);
            }
        }
        finally
        {
            try { if (brotli != null) brotli.Dispose(); } catch { }
            try { if (crypto != null) crypto.Dispose(); } catch { }
            try { encryptor?.Dispose(); } catch { }
            try { aes?.Dispose(); } catch { }
            try { hmac?.Dispose(); } catch { }
        }
    }

    private static CompressionLevel MapCompressionLevel(int level) => level switch
    {
        <= 2 => CompressionLevel.Fastest,
        <= 6 => CompressionLevel.Optimal,
        _ => CompressionLevel.SmallestSize
    };

    // ------------------------------------------------------------ 源文件收集

    private sealed class YzpWorkItem
    {
        public string FullPath { get; init; } = "";
        public string EntryPath { get; init; } = "";
        public bool IsDirectory { get; init; }
        public long Size { get; init; }
        public long ModifiedUtcTicks { get; init; }
        public string Attributes { get; init; } = "";
    }

    private static List<YzpWorkItem> BuildWorkItems(
        IReadOnlyList<string> sources,
        string outputPath,
        IReadOnlyList<string> excludePatterns,
        List<string> warnings)
    {
        var items = new List<YzpWorkItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var excludes = CompileExcludes(excludePatterns);

        var cleaned = sources
            .Select(s => s.TrimEnd('\\', '/'))
            .Where(s => s.Length > 0)
            .ToList();
        string? common = FormatUtil.GetCommonParent(cleaned);
        if (!string.IsNullOrEmpty(common) && Regex.IsMatch(common, @"^[A-Za-z]:$"))
            common += "\\";
        string outputFull = Path.GetFullPath(outputPath);

        foreach (var source in cleaned)
        {
            if (File.Exists(source))
            {
                string entryPath = BuildTopLevelEntryPath(common, source);
                if (string.IsNullOrEmpty(entryPath) || !PathGuard.IsSafeRelativePath(entryPath))
                    throw new ArchiveException(
                        ArchiveErrorKind.Permission, $"文件名无法安全存入 YZP：{Path.GetFileName(source)}");
                AddFileItem(items, seen, excludes, source, entryPath, outputFull, warnings);
            }
            else if (Directory.Exists(source))
            {
                string entryPath = BuildTopLevelEntryPath(common, source);
                if (string.IsNullOrEmpty(entryPath) || !PathGuard.IsSafeRelativePath(entryPath))
                    throw new ArchiveException(
                        ArchiveErrorKind.Permission, $"文件夹名无法安全存入 YZP：{Path.GetFileName(source.TrimEnd('\\', '/'))}");
                AddDirectoryTree(items, seen, excludes, source, entryPath, outputFull, warnings);
            }
        }

        return items;
    }

    private static string BuildTopLevelEntryPath(string? common, string source)
    {
        string entry = "";
        if (!string.IsNullOrEmpty(common))
        {
            try
            {
                entry = Path.GetRelativePath(common, source);
            }
            catch
            {
                entry = "";
            }
            entry = entry.Replace('/', '\\').Trim('\\');
            if (entry.Length == 0 || entry == "." ||
                entry.StartsWith("..", StringComparison.Ordinal) ||
                Path.IsPathRooted(entry))
                entry = "";
        }

        if (entry.Length == 0)
        {
            entry = Path.GetFileName(source.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(entry))
                entry = File.Exists(source) ? "file" : "folder";
        }
        return entry;
    }

    private static void AddDirectoryTree(
        List<YzpWorkItem> items,
        HashSet<string> seen,
        List<Regex> excludes,
        string fullDir,
        string entryPath,
        string outputFull,
        List<string> warnings)
    {
        if (!PathGuard.IsSafeRelativePath(entryPath))
        {
            warnings.Add("跳过不支持的文件夹名称：" + entryPath);
            return;
        }
        if (IsExcluded(excludes, entryPath)) return;

        FileAttributes attrs;
        DateTime modifiedUtc;
        try
        {
            var info = new DirectoryInfo(fullDir);
            attrs = info.Attributes;
            modifiedUtc = info.LastWriteTimeUtc;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"无法读取文件夹 {entryPath}：{ex.Message}");
            return;
        }
        if ((attrs & FileAttributes.ReparsePoint) != 0) return;

        if (!seen.Add(entryPath))
        {
            warnings.Add("跳过重名条目：" + entryPath);
            return;
        }
        items.Add(new YzpWorkItem
        {
            FullPath = fullDir,
            EntryPath = entryPath,
            IsDirectory = true,
            Size = 0,
            ModifiedUtcTicks = SafeUtcTicks(modifiedUtc),
            Attributes = BuildAttributes(attrs, true)
        });

        string[] files;
        string[] dirs;
        try
        {
            files = Directory.GetFiles(fullDir);
            dirs = Directory.GetDirectories(fullDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"无法读取文件夹 {entryPath}：{ex.Message}");
            return;
        }

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
            AddFileItem(items, seen, excludes, file, entryPath + "\\" + Path.GetFileName(file), outputFull, warnings);
        foreach (var dir in dirs)
            AddDirectoryTree(items, seen, excludes, dir, entryPath + "\\" + Path.GetFileName(dir), outputFull, warnings);
    }

    private static void AddFileItem(
        List<YzpWorkItem> items,
        HashSet<string> seen,
        List<Regex> excludes,
        string fullFile,
        string entryPath,
        string outputFull,
        List<string> warnings)
    {
        try
        {
            string full = Path.GetFullPath(fullFile);
            if (string.Equals(full, outputFull, StringComparison.OrdinalIgnoreCase)) return;
            if (!PathGuard.IsSafeRelativePath(entryPath))
            {
                warnings.Add("跳过不支持的文件名称：" + entryPath);
                return;
            }
            if (IsExcluded(excludes, entryPath)) return;

            var info = new FileInfo(full);
            if (!info.Exists) return;
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return;
            if (!seen.Add(entryPath))
            {
                warnings.Add("跳过重名条目：" + entryPath);
                return;
            }

            items.Add(new YzpWorkItem
            {
                FullPath = full,
                EntryPath = entryPath,
                IsDirectory = false,
                Size = info.Length,
                ModifiedUtcTicks = SafeUtcTicks(info.LastWriteTimeUtc),
                Attributes = BuildAttributes(info.Attributes, false)
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"无法读取文件 {entryPath}：{ex.Message}");
        }
    }

    private static long SafeUtcTicks(DateTime utc)
    {
        try
        {
            if (utc.Year < 1601) return 0;
            long ticks = utc.Ticks;
            return ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? ticks : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string BuildAttributes(FileAttributes attrs, bool isDirectory)
    {
        var sb = new StringBuilder();
        sb.Append(isDirectory ? 'D' : 'A');
        if ((attrs & FileAttributes.ReadOnly) != 0) sb.Append('R');
        if ((attrs & FileAttributes.Hidden) != 0) sb.Append('H');
        if ((attrs & FileAttributes.System) != 0) sb.Append('S');
        return sb.ToString();
    }

    private static List<Regex> CompileExcludes(IReadOnlyList<string> patterns)
    {
        var result = new List<Regex>();
        foreach (var raw in patterns)
        {
            foreach (var part in raw.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string pattern = part.Trim().Replace('/', '\\');
                if (pattern.Length == 0) continue;
                string regex = "^" + Regex.Escape(pattern)
                    .Replace(@"\*", ".*")
                    .Replace(@"\?", ".") + "$";
                result.Add(new Regex(regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled));
            }
        }
        return result;
    }

    private static bool IsExcluded(List<Regex> excludes, string entryPath)
    {
        if (excludes.Count == 0) return false;
        string normalized = entryPath.Replace('/', '\\').TrimEnd('\\');
        int idx = normalized.LastIndexOf('\\');
        string leaf = idx >= 0 ? normalized[(idx + 1)..] : normalized;
        foreach (var regex in excludes)
        {
            if (regex.IsMatch(normalized) || regex.IsMatch(leaf)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------ 工具

    private static HashSet<string>? BuildIncludeSet(IReadOnlyList<string>? includes)
    {
        if (includes == null) return null;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in includes)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string p = raw.Replace('/', '\\').TrimEnd('\\');
            if (p.Length > 0) set.Add(p);
        }
        return set;
    }

    private static bool ShouldInclude(string rawPath, HashSet<string>? includeSet)
    {
        if (includeSet == null) return true;
        string path = NormalizeEntryPath(rawPath).TrimEnd('\\');
        if (includeSet.Contains(path)) return true;
        foreach (var inc in includeSet)
        {
            if (path.StartsWith(inc + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string NormalizeEntryPath(string path) => path.Replace('/', '\\');

    private static FileStream OpenOutputForWrite(string path)
    {
        try
        {
            return new FileStream(
                path, FileMode.Create, FileAccess.ReadWrite, FileShare.None,
                BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (IOException ex) when (IsDiskFull(ex))
        {
            throw new ArchiveException(ArchiveErrorKind.DiskFull, "目标磁盘剩余空间不足。", ex.Message, 0, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ArchiveException(
                ArchiveErrorKind.Permission, "无法创建输出文件，请检查写入权限。", ex.Message, 0, ex);
        }
        catch (IOException ex)
        {
            throw new ArchiveException(
                ArchiveErrorKind.Unknown, "无法创建输出文件：" + ex.Message, ex.ToString(), 0, ex);
        }
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), cancellationToken)
                .ConfigureAwait(false);
            if (read <= 0) throw new YzpDataException("数据不完整。");
            offset += read;
        }
    }

    private static (int FileCount, int FolderCount, long TotalSize) CountDirectory(string directory)
    {
        int files = 0, folders = 0;
        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                files++;
                try { total += new FileInfo(file).Length; } catch { }
            }
            folders = Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).Count();
        }
        catch
        {
            // ignore
        }
        return (files, folders, total);
    }

    private static void TrySetLastWriteTime(string path, long utcTicks)
    {
        try
        {
            if (utcTicks <= 0 || utcTicks > DateTime.MaxValue.Ticks) return;
            var utc = new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime();
            if (utc.Year < 1601) return;
            File.SetLastWriteTime(path, utc);
        }
        catch
        {
            // ignore
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }

    private static bool IsDiskFull(IOException ex)
    {
        int code = ex.HResult & 0xFFFF;
        return code == 112 || code == 39; // ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL
    }

    private sealed class ProgressThrottle
    {
        private readonly IProgress<ProgressInfo>? _progress;
        private readonly double _start;
        private readonly double _end;
        private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
        private double _lastPercent = -1000;
        private long _lastTicks = -1000;

        public ProgressThrottle(IProgress<ProgressInfo>? progress, double start, double end)
        {
            _progress = progress;
            _start = start;
            _end = end;
        }

        public void Report(double percent, string status)
        {
            if (_progress == null) return;
            percent = Math.Clamp(percent, 0, 100);
            long now = _watch.ElapsedMilliseconds;
            if (percent < 100 && percent - _lastPercent < 0.5 && now - _lastTicks < 150) return;
            _lastPercent = percent;
            _lastTicks = now;
            double mapped = _start + (percent / 100.0) * (_end - _start);
            _progress.Report(new ProgressInfo(mapped, status));
        }
    }
}
