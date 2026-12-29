using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Intech.BuildingBlocks.Backup;

public sealed record BackupHeader(Guid Id, DateTimeOffset CreatedAt, string Environment, string Instance, string KeyId, byte[] Salt);

// Layout: magic, header length, clear JSON header, then AES-256-GCM chunks of a framed entry stream.
// Every chunk authenticates the header, its position and whether it is last, so edits, reordering and truncation all fail.
public static class BackupFile
{
    private static readonly byte[] Magic = "INTBKP01"u8.ToArray();
    internal const int ChunkSize = 1024 * 1024;
    internal const int TagSize = 16;

    public static async Task<BackupWriter> Create(Stream output, BackupHeader header, BackupKey key, CancellationToken ct)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(header);
        var prefix = new byte[Magic.Length + 4];
        Magic.CopyTo(prefix, 0);
        BinaryPrimitives.WriteInt32BigEndian(prefix.AsSpan(Magic.Length), json.Length);
        await output.WriteAsync(prefix, ct);
        await output.WriteAsync(json, ct);
        return new BackupWriter(output, Derive(key, header), SHA256.HashData(json));
    }

    public static async Task<(BackupHeader Header, byte[] Digest)> ReadHeader(Stream input, CancellationToken ct)
    {
        try
        {
            var prefix = new byte[Magic.Length + 4];
            await input.ReadExactlyAsync(prefix, ct);
            var length = BinaryPrimitives.ReadInt32BigEndian(prefix.AsSpan(Magic.Length));
            if (!prefix.AsSpan(0, Magic.Length).SequenceEqual(Magic) || length is < 2 or > 4096) throw new BackupFault("package_format");
            var json = new byte[length];
            await input.ReadExactlyAsync(json, ct);
            var header = JsonSerializer.Deserialize<BackupHeader>(json);
            if (header is null || header.Id == Guid.Empty || header.Salt is not { Length: 32 } || header.KeyId is null
                || header.Environment is not { Length: <= 40 } || header.Instance is not { Length: <= 80 }) throw new BackupFault("package_format");
            return (header, SHA256.HashData(json));
        }
        catch (Exception error) when (error is EndOfStreamException or JsonException) { throw new BackupFault("package_format"); }
    }

    public static async Task<BackupReader> Open(Stream input, Func<string, BackupKey> keys, CancellationToken ct)
    {
        var (header, digest) = await ReadHeader(input, ct);
        return new BackupReader(input, header, Derive(keys(header.KeyId), header), digest);
    }

    private static AesGcm Derive(BackupKey key, BackupHeader header) =>
        new(HKDF.DeriveKey(HashAlgorithmName.SHA256, key.Material, 32, header.Salt, "intech-backup-v1"u8.ToArray()), TagSize);

    internal static (byte[] Nonce, byte[] Associated) Chunk(byte[] header, long index, bool last)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(4), index);
        return (nonce, [.. header, .. nonce, last ? (byte)1 : (byte)0]);
    }
}

public sealed class BackupWriter(Stream output, AesGcm cipher, byte[] header) : IDisposable
{
    private readonly byte[] buffer = new byte[BackupFile.ChunkSize];
    private int used;
    private long index;

    public async Task<(long Bytes, string Sha256)> Entry(string name, Func<Stream, Task> write, CancellationToken ct)
    {
        var label = Encoding.UTF8.GetBytes(name);
        await Number(label.Length, ct);
        await Append(label, ct);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var entry = new EntryStream(this, hash);
        await write(entry);
        await Number(0, ct);
        return (entry.Written, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
    public async Task Complete(CancellationToken ct)
    {
        await Number(0, ct);
        await Flush(true, ct);
        await output.FlushAsync(ct);
    }
    public void Dispose() => cipher.Dispose();

    private async Task Number(int value, CancellationToken ct)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        await Append(bytes, ct);
    }
    private async Task Append(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        while (data.Length > 0)
        {
            if (used == buffer.Length) await Flush(false, ct);
            var take = Math.Min(data.Length, buffer.Length - used);
            data[..take].CopyTo(buffer.AsMemory(used));
            used += take;
            data = data[take..];
        }
    }
    private async Task Flush(bool last, CancellationToken ct)
    {
        var record = new byte[5 + used + BackupFile.TagSize];
        BinaryPrimitives.WriteInt32BigEndian(record, used);
        record[4] = last ? (byte)1 : (byte)0;
        var (nonce, associated) = BackupFile.Chunk(header, index++, last);
        cipher.Encrypt(nonce, buffer.AsSpan(0, used), record.AsSpan(5, used), record.AsSpan(5 + used), associated);
        await output.WriteAsync(record, ct);
        used = 0;
    }

    private sealed class EntryStream(BackupWriter owner, IncrementalHash hash) : Stream
    {
        public long Written { get; private set; }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            if (data.Length == 0) return;
            hash.AppendData(data.Span);
            Written += data.Length;
            await owner.Number(data.Length, ct);
            await owner.Append(data, ct);
        }
        public override Task WriteAsync(byte[] data, int offset, int count, CancellationToken ct) => WriteAsync(data.AsMemory(offset, count), ct).AsTask();
        public override void Write(byte[] data, int offset, int count) => WriteAsync(data.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] data, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

public sealed class BackupReader(Stream input, BackupHeader header, AesGcm cipher, byte[] digest) : IDisposable
{
    private byte[] chunk = [];
    private int position;
    private long index;
    private bool last;
    public BackupHeader Header => header;

    public async Task<string?> Next(CancellationToken ct)
    {
        var length = await Number(ct);
        if (length == 0)
        {
            if (!last || position != chunk.Length || await input.ReadAsync(new byte[1], ct) != 0) throw new BackupFault("package_corrupt");
            return null;
        }
        if (length is < 0 or > 2048) throw new BackupFault("package_corrupt");
        var name = new byte[length];
        await Fill(name, ct);
        return Encoding.UTF8.GetString(name);
    }
    public async Task<(long Bytes, string Sha256)> CopyTo(Stream output, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        for (int left; (left = await Number(ct)) != 0;)
        {
            if (left < 0) throw new BackupFault("package_corrupt");
            while (left > 0)
            {
                if (position == chunk.Length) await Load(ct);
                var take = Math.Min(left, chunk.Length - position);
                hash.AppendData(chunk, position, take);
                await output.WriteAsync(chunk.AsMemory(position, take), ct);
                position += take; left -= take; total += take;
            }
        }
        return (total, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
    public void Dispose() => cipher.Dispose();

    private async Task<int> Number(CancellationToken ct)
    {
        var bytes = new byte[4];
        await Fill(bytes, ct);
        return BinaryPrimitives.ReadInt32BigEndian(bytes);
    }
    private async Task Fill(Memory<byte> target, CancellationToken ct)
    {
        while (target.Length > 0)
        {
            if (position == chunk.Length) await Load(ct);
            var take = Math.Min(target.Length, chunk.Length - position);
            chunk.AsMemory(position, take).CopyTo(target);
            position += take;
            target = target[take..];
        }
    }
    private async Task Load(CancellationToken ct)
    {
        if (last) throw new BackupFault("package_corrupt");
        try
        {
            var prefix = new byte[5];
            await input.ReadExactlyAsync(prefix, ct);
            var length = BinaryPrimitives.ReadInt32BigEndian(prefix);
            if (length is < 1 or > BackupFile.ChunkSize || prefix[4] > 1) throw new BackupFault("package_corrupt");
            var sealedBytes = new byte[length + BackupFile.TagSize];
            await input.ReadExactlyAsync(sealedBytes, ct);
            var (nonce, associated) = BackupFile.Chunk(digest, index++, prefix[4] == 1);
            var plain = new byte[length];
            cipher.Decrypt(nonce, sealedBytes.AsSpan(0, length), sealedBytes.AsSpan(length), plain, associated);
            chunk = plain; position = 0; last = prefix[4] == 1;
        }
        catch (Exception error) when (error is EndOfStreamException or CryptographicException) { throw new BackupFault("package_corrupt"); }
    }
}
