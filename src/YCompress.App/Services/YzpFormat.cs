using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YCompress.Services;

/// <summary>
/// YZP（Y压缩专属格式）的底层定义：
/// 文件头 96 字节 + 逐条目数据区 + 目录区（明文或 AES-256-GCM 加密）。
/// 目录区记录每个条目的路径、偏移、压缩后大小、CRC32 与修改时间。
/// </summary>
internal static class YzpFormat
{
    // "YZPACK\x1A\n"：非标准压缩格式魔数，7-Zip / WinRAR 等无法识别
    public static readonly byte[] Magic = { 0x59, 0x5A, 0x50, 0x41, 0x43, 0x4B, 0x1A, 0x0A };

    public const ushort CurrentVersion = 1;
    public const int HeaderSize = 96;
    public const int KdfIterations = 210_000;
    public const int SaltSize = 16;
    public const int VerifierSize = 16;
    public const int NonceSize = 12;
    public const int HashSize = 16;
    public const int TagSize = 16;
    public const int IvSize = 16;
    public const int HmacSize = 32;
    public const int MinEncryptedPayloadSize = IvSize + 16 + HmacSize;
    public const int MaxMetadataLength = 256 * 1024 * 1024;
    public const ushort FlagEncrypted = 0x0001;

    public const string MethodStore = "Store";
    public const string MethodBrotli = "Brotli";

    public const int OffsetVersion = 8;
    public const int OffsetFlags = 10;
    public const int OffsetIterations = 12;
    public const int OffsetSalt = 16;
    public const int OffsetVerifier = 32;
    public const int OffsetMetadataOffset = 48;
    public const int OffsetMetadataLength = 56;
    public const int OffsetMetadataNonce = 60;
    public const int OffsetMetadataHash = 80;
    public const int AuthenticatedHeaderLength = 80;

    private static readonly byte[] VerifierContext = Encoding.UTF8.GetBytes("Y压缩-YZP-v1-verifier");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static ArchiveException Corrupt(string message) =>
        new(ArchiveErrorKind.Corrupt, message);

    public static ArchiveException PasswordRequired() =>
        new(ArchiveErrorKind.Password, "该压缩包已加密，需要输入密码。");

    public static ArchiveException WrongPassword() =>
        new(ArchiveErrorKind.Password, "密码不正确，请重新输入。");

    public static ArchiveException UnsupportedVersion(int version) =>
        new(ArchiveErrorKind.Unsupported, $"不支持的 YZP 版本（{version}）。");

    public static YzpCryptoKeys DeriveKeys(string password, byte[] salt, int iterations)
    {
        if (salt.Length != SaltSize) throw Corrupt("YZP 加密盐值无效。");
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[] material = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, 64);
        try
        {
            return new YzpCryptoKeys
            {
                EncKey = material.AsSpan(0, 32).ToArray(),
                MacKey = material.AsSpan(32, 32).ToArray()
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(material);
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public static byte[] ComputeVerifier(byte[] macKey) =>
        HMACSHA256.HashData(macKey, VerifierContext).AsSpan(0, VerifierSize).ToArray();

    public static byte[] ComputeMetadataHash(byte[] plainMetadata) =>
        SHA256.HashData(plainMetadata).AsSpan(0, HashSize).ToArray();

    public static byte[] SerializeMetadata(YzpMetadata metadata) =>
        JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions);

    public static (YzpHeader Header, byte[] Blob) SealMetadata(
        byte[] plainMetadata,
        bool encrypted,
        long metadataOffset,
        uint iterations,
        byte[] salt,
        byte[] verifier,
        YzpCryptoKeys? keys)
    {
        byte[] nonce = encrypted ? RandomNumberGenerator.GetBytes(NonceSize) : new byte[NonceSize];
        int storedLength = checked(plainMetadata.Length + (encrypted ? TagSize : 0));
        var header = new YzpHeader
        {
            Version = CurrentVersion,
            Flags = encrypted ? FlagEncrypted : (ushort)0,
            Iterations = encrypted ? iterations : 0,
            Salt = encrypted ? salt : new byte[SaltSize],
            Verifier = encrypted ? verifier : new byte[VerifierSize],
            MetadataOffset = metadataOffset,
            MetadataLength = (uint)storedLength,
            MetadataNonce = nonce,
            MetadataHash = ComputeMetadataHash(plainMetadata)
        };

        if (!encrypted)
            return (header, plainMetadata);

        if (keys == null)
            throw new InvalidOperationException("缺少 YZP 加密密钥。");

        var prefix = header.ToBytes();
        var cipher = new byte[plainMetadata.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(keys.EncKey, TagSize))
        {
            aes.Encrypt(nonce, plainMetadata, cipher, tag, prefix.AsSpan(0, AuthenticatedHeaderLength));
        }
        var blob = new byte[cipher.Length + TagSize];
        cipher.CopyTo(blob, 0);
        tag.CopyTo(blob, cipher.Length);
        return (header, blob);
    }

    public static YzpArchive Open(string archivePath, string? password)
    {
        FileStream? stream = null;
        try
        {
            stream = new FileStream(
                archivePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                131072, FileOptions.RandomAccess);

            if (stream.Length < HeaderSize)
                throw Corrupt("YZP 文件过短或已损坏。");

            var headerBytes = new byte[HeaderSize];
            stream.ReadExactly(headerBytes, 0, HeaderSize);
            var header = YzpHeader.Parse(headerBytes);
            ValidateHeaderLayout(header, stream.Length);

            stream.Position = header.MetadataOffset;
            var blob = new byte[(int)header.MetadataLength];
            stream.ReadExactly(blob, 0, blob.Length);

            string? pwd = string.IsNullOrEmpty(password) ? null : password;
            YzpCryptoKeys? keys = null;
            byte[] plain;
            if (header.IsEncrypted)
            {
                if (pwd == null) throw PasswordRequired();
                keys = DeriveKeys(pwd, header.Salt, (int)header.Iterations);
                var verifier = ComputeVerifier(keys.MacKey);
                if (!CryptographicOperations.FixedTimeEquals(verifier, header.Verifier))
                    throw WrongPassword();
                if (blob.Length < TagSize)
                    throw Corrupt("YZP 目录数据已损坏。");

                plain = new byte[blob.Length - TagSize];
                try
                {
                    using var aes = new AesGcm(keys.EncKey, TagSize);
                    aes.Decrypt(
                        header.MetadataNonce,
                        blob.AsSpan(0, blob.Length - TagSize),
                        blob.AsSpan(blob.Length - TagSize, TagSize),
                        plain,
                        headerBytes.AsSpan(0, AuthenticatedHeaderLength));
                }
                catch (CryptographicException ex)
                {
                    throw new ArchiveException(ArchiveErrorKind.Corrupt, "YZP 目录数据已损坏。", ex.Message, 0, ex);
                }
            }
            else
            {
                plain = blob;
            }

            var hash = ComputeMetadataHash(plain);
            if (!CryptographicOperations.FixedTimeEquals(hash, header.MetadataHash))
                throw Corrupt("YZP 目录校验失败，文件可能已损坏。");

            YzpMetadata? metadata;
            try
            {
                metadata = JsonSerializer.Deserialize<YzpMetadata>(plain, JsonOptions);
            }
            catch (JsonException ex)
            {
                throw new ArchiveException(ArchiveErrorKind.Corrupt, "YZP 目录数据无法解析。", ex.Message, 0, ex);
            }

            if (metadata?.Entries == null || metadata.Entries.Count == 0)
                throw Corrupt("YZP 压缩包中没有有效目录信息。");
            ValidateMetadata(metadata, header);

            return new YzpArchive
            {
                Stream = stream,
                Header = header,
                Metadata = metadata,
                Keys = keys
            };
        }
        catch
        {
            stream?.Dispose();
            throw;
        }
    }

    private static void ValidateHeaderLayout(YzpHeader header, long fileLength)
    {
        if (header.MetadataOffset < HeaderSize || header.MetadataOffset > fileLength)
            throw Corrupt("YZP 文件头信息无效或文件已损坏。");
        if (header.MetadataLength == 0 || header.MetadataLength > MaxMetadataLength)
            throw Corrupt("YZP 目录数据长度无效。");
        long metaEnd = header.MetadataOffset + header.MetadataLength;
        if (metaEnd != fileLength)
            throw Corrupt("YZP 文件长度与目录信息不一致，文件可能已损坏或被截断。");
        if (header.IsEncrypted)
        {
            if (header.Iterations < 10_000 || header.Iterations > 5_000_000)
                throw Corrupt("YZP 文件头加密参数无效。");
        }
    }

    private static void ValidateMetadata(YzpMetadata metadata, YzpHeader header)
    {
        if (metadata.Entries.Count > 5_000_000)
            throw Corrupt("YZP 目录条目数量异常。");

        long payloadLength = header.MetadataOffset - HeaderSize;
        foreach (var entry in metadata.Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Path))
                throw Corrupt("YZP 目录包含无效条目。");
            if (entry.Offset < 0 || entry.Offset > payloadLength)
                throw Corrupt("YZP 条目数据范围无效。");
            if (entry.Size < 0 || entry.PackedSize < 0)
                throw Corrupt("YZP 条目大小无效。");
            if (entry.ModifiedUtcTicks < 0 || entry.ModifiedUtcTicks > DateTime.MaxValue.Ticks)
                throw Corrupt("YZP 条目时间无效。");

            if (entry.IsDirectory)
            {
                if (entry.Size != 0 || entry.PackedSize != 0)
                    throw Corrupt("YZP 文件夹条目数据无效。");
                continue;
            }

            if (entry.Method != MethodStore && entry.Method != MethodBrotli)
                throw Corrupt("YZP 条目使用了不支持的压缩方法。");
            if (entry.PackedSize > payloadLength - entry.Offset)
                throw Corrupt("YZP 条目数据范围无效。");
            if (entry.PackedSize == 0 && entry.Size > 0)
                throw Corrupt("YZP 条目数据长度无效。");
            if (entry.Crc.Length != 8 ||
                !uint.TryParse(entry.Crc, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
                throw Corrupt("YZP 条目校验值无效。");
        }
    }
}

internal sealed class YzpHeader
{
    public ushort Version { get; init; } = YzpFormat.CurrentVersion;
    public ushort Flags { get; init; }
    public uint Iterations { get; init; }
    public byte[] Salt { get; init; } = new byte[YzpFormat.SaltSize];
    public byte[] Verifier { get; init; } = new byte[YzpFormat.VerifierSize];
    public long MetadataOffset { get; init; }
    public uint MetadataLength { get; init; }
    public byte[] MetadataNonce { get; init; } = new byte[YzpFormat.NonceSize];
    public byte[] MetadataHash { get; init; } = new byte[YzpFormat.HashSize];
    public bool IsEncrypted => (Flags & YzpFormat.FlagEncrypted) != 0;

    public byte[] ToBytes()
    {
        var bytes = new byte[YzpFormat.HeaderSize];
        YzpFormat.Magic.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(YzpFormat.OffsetVersion, 2), Version);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(YzpFormat.OffsetFlags, 2), Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(YzpFormat.OffsetIterations, 4), Iterations);
        CopyPadded(Salt, bytes.AsSpan(YzpFormat.OffsetSalt, YzpFormat.SaltSize));
        CopyPadded(Verifier, bytes.AsSpan(YzpFormat.OffsetVerifier, YzpFormat.VerifierSize));
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(YzpFormat.OffsetMetadataOffset, 8), MetadataOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(YzpFormat.OffsetMetadataLength, 4), MetadataLength);
        CopyPadded(MetadataNonce, bytes.AsSpan(YzpFormat.OffsetMetadataNonce, YzpFormat.NonceSize));
        // 72..79 保留为 0
        CopyPadded(MetadataHash, bytes.AsSpan(YzpFormat.OffsetMetadataHash, YzpFormat.HashSize));
        return bytes;
    }

    public static YzpHeader Parse(byte[] bytes)
    {
        if (bytes.Length < YzpFormat.HeaderSize ||
            !bytes.AsSpan(0, YzpFormat.Magic.Length).SequenceEqual(YzpFormat.Magic))
            throw YzpFormat.Corrupt("不是有效的 YZP 压缩包。");

        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(YzpFormat.OffsetVersion, 2));
        if (version != YzpFormat.CurrentVersion)
            throw YzpFormat.UnsupportedVersion(version);

        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(YzpFormat.OffsetFlags, 2));
        if ((flags & ~YzpFormat.FlagEncrypted) != 0)
            throw YzpFormat.Corrupt("YZP 文件头包含未知标志。");

        return new YzpHeader
        {
            Version = version,
            Flags = flags,
            Iterations = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(YzpFormat.OffsetIterations, 4)),
            Salt = bytes.AsSpan(YzpFormat.OffsetSalt, YzpFormat.SaltSize).ToArray(),
            Verifier = bytes.AsSpan(YzpFormat.OffsetVerifier, YzpFormat.VerifierSize).ToArray(),
            MetadataOffset = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(YzpFormat.OffsetMetadataOffset, 8)),
            MetadataLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(YzpFormat.OffsetMetadataLength, 4)),
            MetadataNonce = bytes.AsSpan(YzpFormat.OffsetMetadataNonce, YzpFormat.NonceSize).ToArray(),
            MetadataHash = bytes.AsSpan(YzpFormat.OffsetMetadataHash, YzpFormat.HashSize).ToArray()
        };
    }

    private static void CopyPadded(byte[] source, Span<byte> destination)
    {
        destination.Clear();
        if (source.Length > 0)
            source.AsSpan(0, Math.Min(source.Length, destination.Length)).CopyTo(destination);
    }
}

internal sealed class YzpCryptoKeys
{
    public byte[] EncKey { get; init; } = Array.Empty<byte>();
    public byte[] MacKey { get; init; } = Array.Empty<byte>();
}

internal sealed class YzpMetadata
{
    public List<YzpEntryMeta> Entries { get; set; } = new();
}

internal sealed class YzpEntryMeta
{
    public string Path { get; set; } = "";
    public bool IsDirectory { get; set; }
    public long Size { get; set; }
    public long PackedSize { get; set; }
    public long Offset { get; set; }
    public long ModifiedUtcTicks { get; set; }
    public string Crc { get; set; } = "";
    public string Method { get; set; } = "";
    public string Attributes { get; set; } = "";
}

internal sealed class YzpArchive : IDisposable
{
    public FileStream Stream { get; init; } = null!;
    public YzpHeader Header { get; init; } = null!;
    public YzpMetadata Metadata { get; init; } = null!;
    public YzpCryptoKeys? Keys { get; init; }

    public void Dispose() => Stream.Dispose();
}

internal sealed class YzpDataException : Exception
{
    public YzpDataException(string message, Exception? inner = null) : base(message, inner) { }
}

internal sealed class Crc32
{
    private static readonly uint[] Table = BuildTable();
    private uint _state = 0xFFFFFFFFu;

    public void Append(ReadOnlySpan<byte> data)
    {
        uint crc = _state;
        foreach (byte b in data)
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        _state = crc;
    }

    public uint Value => ~_state;

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}

internal sealed class LimitedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private long _remaining;

    public LimitedReadStream(Stream inner, long length, bool leaveOpen = true)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        _inner = inner;
        _remaining = length;
        _leaveOpen = leaveOpen;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_remaining <= 0 || buffer.Length == 0) return 0;
        int toRead = (int)Math.Min(buffer.Length, _remaining);
        int read = _inner.Read(buffer[..toRead]);
        if (read > 0) _remaining -= read;
        return read;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_remaining <= 0 || buffer.Length == 0)
            return ValueTask.FromResult(0);
        int toRead = (int)Math.Min(buffer.Length, _remaining);
        return ReadInnerAsync(buffer[..toRead], cancellationToken);
    }

    private async ValueTask<int> ReadInnerAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read > 0) _remaining -= read;
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush() { }
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
            _inner.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class HmacWriteStream : Stream
{
    private readonly Stream _inner;
    private readonly IncrementalHash _hmac;

    public HmacWriteStream(Stream inner, IncrementalHash hmac)
    {
        _inner = inner;
        _hmac = hmac;
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (count == 0) return;
        _hmac.AppendData(buffer, offset, count);
        _inner.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length == 0) return;
        _hmac.AppendData(buffer);
        _inner.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return ValueTask.CompletedTask;
        _hmac.AppendData(buffer.Span);
        return _inner.WriteAsync(buffer, cancellationToken);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
