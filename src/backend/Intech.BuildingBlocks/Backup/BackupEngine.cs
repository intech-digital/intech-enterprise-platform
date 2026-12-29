using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace Intech.BuildingBlocks.Backup;

public sealed record BackupObject(string Key, string ContentType, long Bytes, string Sha256);
public sealed record BackupManifest(int Format, Guid Id, DateTimeOffset CreatedAt, string Environment, string Instance, string KeyId, string AppVersion,
    string PostgresVersion, BackupInventory Database, long DumpBytes, string DumpSha256, BackupObject[] Objects,
    Dictionary<string, string> Configuration, string[] NotIncluded);
public sealed record BackupResult(BackupManifest Manifest, string FileName, long Bytes, string Sha256);
public sealed record RestoreReport(int Tables, int TablesMatched, long Rows, int Objects, int ObjectsMatched, int Constraints, int Indexes, int Triggers,
    int Users, int ActiveUsers, int Directors, string SchemaVersion);

public sealed class BackupEngine(BackupSettings settings, BackupDatabase database, IServiceProvider services)
{
    private const string DumpEntry = "postgres.dump";
    private const string ManifestEntry = "manifest.json";
    private const string ObjectPrefix = "objects/";
    public const string CoreHistory = "public.__EFMigrationsHistory";
    public const string Extension = ".intechbak";
    private static readonly string[] Outside =
    [
        "Khóa mã hóa backup và mật khẩu kết nối (lưu riêng)",
        "Khóa Data Protection và khóa thông báo đẩy (sau khôi phục, người dùng đăng nhập lại và đăng ký lại thiết bị)",
        "Redis cache và dữ liệu hai hệ thống Legacy"
    ];

    public string PathOf(string fileName)
    {
        if (Path.GetFileName(fileName) != fileName || !fileName.EndsWith(Extension, StringComparison.Ordinal)) throw new BackupFault("package_missing");
        return Path.Combine(settings.Directory, fileName);
    }

    public async Task<BackupResult> Create(Guid id, DateTimeOffset now, Func<string, Task> stage, CancellationToken ct)
    {
        var key = settings.CurrentKey();
        await using var session = await BackupDatabase.Open(settings.SourceConnection, ct);
        await using var transaction = await session.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var snapshot = (await BackupDatabase.Rows(session, "SET TRANSACTION READ ONLY; SELECT pg_export_snapshot()", ct))[0][0];
        // Metadata, dump and fingerprints all read the same snapshot; attachments are then proven against that metadata.
        var files = (await BackupDatabase.Rows(session, "SELECT \"ObjectKey\", \"ContentType\", \"Bytes\"::text, \"Sha256\" FROM storage.objects WHERE \"State\"='Ready' ORDER BY 1", ct))
            .Select(row => new BackupObject(row[0], row[1], long.Parse(row[2], System.Globalization.CultureInfo.InvariantCulture), row[3])).ToArray();
        var size = long.Parse((await BackupDatabase.Rows(session, "SELECT pg_database_size(current_database())::text", ct))[0][0], System.Globalization.CultureInfo.InvariantCulture);
        RequireSpace(size + files.Sum(file => file.Bytes));

        var name = $"intech-{Slug(settings.Environment)}-{now.ToOffset(BackupSchedule.Zone):yyyyMMdd-HHmmss}-{id:N}{Extension}";
        var partial = PathOf(name) + ".partial";
        try
        {
            BackupManifest manifest;
            await using (var output = Exclusive(partial))
            {
                using var writer = await BackupFile.Create(output, new(id, now, settings.Environment, settings.Instance, key.Id, RandomNumberGenerator.GetBytes(32)), key, ct);
                await stage("database");
                var dump = await writer.Entry(DumpEntry, stream => database.Dump(settings.SourceConnection, snapshot, stream, ct), ct);
                if (dump.Bytes == 0) throw new BackupFault("dump_failed", true);
                await stage("fingerprint");
                var inventory = await BackupDatabase.Inventory(session, ct);
                await stage("files");
                if (files.Length > 0)
                {
                    if (!settings.StorageEnabled) throw new BackupFault("storage_unavailable");
                    var storage = Storage();
                    foreach (var file in files)
                    {
                        (long Bytes, string Sha256) copied;
                        try { copied = await writer.Entry(ObjectPrefix + file.Key, stream => storage.CopyToAsync(file.Key, stream, ct), ct); }
                        catch (Amazon.S3.AmazonS3Exception error) { throw new BackupFault(error.StatusCode == System.Net.HttpStatusCode.NotFound ? "file_missing" : "storage_unavailable", true); }
                        catch (Exception error) when (error is HttpRequestException or Amazon.Runtime.AmazonClientException or KeyNotFoundException) { throw new BackupFault("storage_unavailable", true); }
                        if (copied.Bytes != file.Bytes || copied.Sha256 != file.Sha256) throw new BackupFault("file_checksum", true);
                    }
                }
                manifest = new(1, id, now, settings.Environment, settings.Instance, key.Id, "0.1.0", session.ServerVersion, inventory, dump.Bytes, dump.Sha256, files,
                    new() { ["StorageBucket"] = settings.Bucket, ["StorageEnabled"] = settings.StorageEnabled ? "true" : "false" }, Outside);
                await writer.Entry(ManifestEntry, stream => JsonSerializer.SerializeAsync(stream, manifest, cancellationToken: ct), ct);
                await writer.Complete(ct);
                output.Flush(flushToDisk: true);
            }
            await transaction.RollbackAsync(ct);
            File.Move(partial, PathOf(name), overwrite: false);
            var (bytes, sha) = await Checksum(PathOf(name), ct);
            return new(manifest, name, bytes, sha);
        }
        catch (PostgresException) { throw new BackupFault("database_unavailable", true); }
        catch (IOException error) when (error is not FileNotFoundException) { throw new BackupFault("store_write_failed", true); }
        finally { File.Delete(partial); }
    }

    // Reads and authenticates every byte. The optional sinks receive content only while it is being checked.
    public async Task<BackupManifest> Read(string path, string? sha256, Func<Func<Stream, Task>, Task>? dump, Func<string, Func<Stream, Task>, Task>? file, CancellationToken ct)
    {
        if (!File.Exists(path)) throw new BackupFault("package_missing");
        if (sha256 is not null && (await Checksum(path, ct)).Sha256 != sha256) throw new BackupFault("package_checksum");
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024, useAsync: true);
        using var reader = await BackupFile.Open(input, settings.Key, ct);
        if (reader.Header.Environment != settings.Environment) throw new BackupFault("package_environment");
        var found = new Dictionary<string, (long Bytes, string Sha256)>();
        BackupManifest? manifest = null;
        for (string? name; (name = await reader.Next(ct)) is not null;)
        {
            (long, string) seen = default;
            async Task Copy(Stream target) => seen = await reader.CopyTo(target, ct);
            if (name == ManifestEntry)
            {
                using var json = new MemoryStream();
                await Copy(json); json.Position = 0;
                try { manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(json, cancellationToken: ct); } catch (JsonException) { throw new BackupFault("package_manifest"); }
            }
            else if (name == DumpEntry && dump is not null) await dump(Copy);
            else if (name.StartsWith(ObjectPrefix, StringComparison.Ordinal) && file is not null) await file(name[ObjectPrefix.Length..], Copy);
            else await Copy(Stream.Null);
            if (!found.TryAdd(name, seen)) throw new BackupFault("package_manifest");
        }
        if (manifest is not { Format: 1 } || manifest.Id != reader.Header.Id || manifest.Environment != reader.Header.Environment
            || found.Count != manifest.Objects.Length + 2 || !found.TryGetValue(DumpEntry, out var database) || database != (manifest.DumpBytes, manifest.DumpSha256)
            || manifest.Objects.Any(row => !found.TryGetValue(ObjectPrefix + row.Key, out var content) || content != (row.Bytes, row.Sha256)))
            throw new BackupFault("package_manifest");
        return manifest;
    }

    public async Task<RestoreReport> TestRestore(string path, string sha256, Func<string, Task> stage, CancellationToken ct)
    {
        RequireSpace(new FileInfo(path).Exists ? new FileInfo(path).Length : 0);
        await stage("verify");
        var checkedManifest = await Read(path, sha256, null, null, ct);
        await RequireKnownSchema(checkedManifest, ct);
        var scratch = Path.Combine(settings.Directory, "restore-test-" + Guid.NewGuid().ToString("N"));
        var target = await database.CreateRestoreDatabase(ct);
        try
        {
            CreatePrivate(scratch);
            await stage("restore");
            var index = 0;
            var stored = new Dictionary<string, string>();
            await Read(path, null, copy => database.Restore(target, copy, ct), async (key, copy) =>
            {
                var local = Path.Combine(scratch, (index++).ToString("D8", System.Globalization.CultureInfo.InvariantCulture));
                await using (var output = Exclusive(local)) await copy(output);
                stored.Add(key, local);
            }, ct);
            await stage("compare");
            return await Compare(target, checkedManifest, async file => stored.TryGetValue(file.Key, out var local) ? await Checksum(local, ct) : default, ct);
        }
        finally
        {
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
            await database.DropRestoreDatabases(CancellationToken.None);
        }
    }

    // Operator recovery into a prepared, empty target. It never replaces an existing database or bucket.
    public async Task<RestoreReport> RestoreInto(string path, string connection, IObjectStorage storage, Func<Task<bool>> storageIsEmpty, Func<string, Task> stage, CancellationToken ct)
    {
        await stage("target");
        await using (var target = await BackupDatabase.Open(connection, ct))
            if ((await BackupDatabase.Rows(target, "SELECT count(*)::text FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','p','v','m','S') AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg_toast%'", ct))[0][0] != "0")
                throw new BackupFault("target_not_empty");
        if (!await storageIsEmpty()) throw new BackupFault("target_not_empty");
        await stage("verify");
        var manifest = await Read(path, null, null, null, ct);
        var types = manifest.Objects.ToDictionary(row => row.Key, row => row.ContentType);
        await stage("restore");
        var scratch = Path.Combine(Directory.Exists(settings.Directory) ? settings.Directory : Path.GetTempPath(), "intech-restore-" + Guid.NewGuid().ToString("N"));
        CreatePrivate(scratch);
        try
        {
            await Read(path, null, copy => database.Restore(connection, copy, ct), async (key, copy) =>
            {
                await using var buffer = new FileStream(Path.Combine(scratch, "object"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                await copy(buffer); buffer.Position = 0;
                await storage.PutAsync(key, buffer, types[key], ct);
            }, ct);
        }
        finally { Directory.Delete(scratch, recursive: true); }
        await stage("compare");
        var report = await Compare(connection, manifest, async file =>
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var sink = new HashStream(hash);
            await storage.CopyToAsync(file.Key, sink, ct);
            return (sink.Total, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }, ct);
        // A recovered system must not resume old sessions, jobs or the source schedule before an operator accepts it.
        await using var settle = await BackupDatabase.Open(connection, ct);
        await using var command = new NpgsqlCommand("""
            UPDATE identity.sessions SET "Revoked"=true WHERE NOT "Revoked";
            UPDATE storage.backup_policy SET "Enabled"=false, "Version"="Version"+1;
            UPDATE storage.backup_jobs SET "Status"='failed', "ErrorCode"='recovered_environment', "FinishedAt"=now() WHERE "Status" IN ('queued','running');
            """, settle);
        await command.ExecuteNonQueryAsync(ct);
        return report;
    }

    private static async Task<RestoreReport> Compare(string connection, BackupManifest manifest, Func<BackupObject, Task<(long Bytes, string Sha256)>> content, CancellationToken ct)
    {
        await using var restored = await BackupDatabase.Open(connection, ct);
        var actual = await BackupDatabase.Inventory(restored, ct);
        var expected = manifest.Database;
        var rows = actual.Tables.ToDictionary(row => row.Name);
        var tables = expected.Tables.Count(row => rows.TryGetValue(row.Name, out var found) && found == row);
        var linked = (await BackupDatabase.Rows(restored, "SELECT \"ObjectKey\", \"Sha256\" FROM storage.objects WHERE \"State\"='Ready'", ct)).ToDictionary(row => row[0], row => row[1]);
        var files = 0;
        foreach (var file in manifest.Objects)
            if (linked.TryGetValue(file.Key, out var sha) && sha == file.Sha256 && await content(file) == (file.Bytes, file.Sha256)) files++;
        if (tables != expected.Tables.Length || actual.Tables.Length != expected.Tables.Length) throw new BackupFault("restore_rows_mismatch");
        if ((actual.Constraints, actual.Indexes, actual.Triggers, actual.Sequences) != (expected.Constraints, expected.Indexes, expected.Triggers, expected.Sequences)) throw new BackupFault("restore_schema_mismatch");
        if (files != manifest.Objects.Length || linked.Count != manifest.Objects.Length) throw new BackupFault("restore_files_mismatch");
        if ((actual.Users, actual.ActiveUsers, actual.Directors) != (expected.Users, expected.ActiveUsers, expected.Directors) || actual.Directors == 0) throw new BackupFault("restore_accounts_mismatch");
        return new(expected.Tables.Length, tables, expected.Tables.Sum(row => row.Rows), manifest.Objects.Length, files, actual.Constraints, actual.Indexes, actual.Triggers,
            actual.Users, actual.ActiveUsers, actual.Directors, SchemaVersion(manifest));
    }

    // A package from a newer schema cannot be operated by this release. Older ones are upgraded after recovery.
    public async Task RequireKnownSchema(BackupManifest manifest, CancellationToken ct)
    {
        await using var source = await BackupDatabase.Open(settings.SourceConnection, ct);
        foreach (var (history, applied) in manifest.Database.Migrations)
        {
            var parts = history.Split('.', 2);
            var exists = (await BackupDatabase.Rows(source, "SELECT count(*)::text FROM pg_tables WHERE schemaname||'.'||tablename='" + history.Replace("'", "''", StringComparison.Ordinal) + "'", ct))[0][0] == "1";
            var quote = new NpgsqlCommandBuilder();
            var known = exists ? (await BackupDatabase.Rows(source, $"SELECT \"MigrationId\" FROM {quote.QuoteIdentifier(parts[0])}.{quote.QuoteIdentifier(parts[1])}", ct)).Select(row => row[0]).ToHashSet() : [];
            if (applied.Any(migration => !known.Contains(migration))) throw new BackupFault("package_schema_newer");
        }
    }
    public static string SchemaVersion(BackupManifest manifest) =>
        manifest.Database.Migrations.TryGetValue(CoreHistory, out var core) ? core.LastOrDefault() ?? "" : "";

    public async Task CopyOffsite(string fileName, string sha256, CancellationToken ct)
    {
        var target = Path.Combine(settings.OffsiteDirectory!, fileName);
        try
        {
            await using (var input = File.OpenRead(PathOf(fileName)))
            await using (var output = Exclusive(target + ".partial")) { await input.CopyToAsync(output, ct); output.Flush(flushToDisk: true); }
            if ((await Checksum(target + ".partial", ct)).Sha256 != sha256) throw new BackupFault("offsite_failed", true);
            File.Move(target + ".partial", target, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new BackupFault("offsite_failed", true); }
        finally { try { File.Delete(target + ".partial"); } catch (IOException) { } }
    }

    // Called only while the exclusive run lock is held, so nothing here can belong to a live job.
    public void CleanTemporary(TimeSpan importGrace)
    {
        foreach (var file in Directory.EnumerateFiles(settings.Directory, "*.partial"))
            if (!Path.GetFileName(file).StartsWith("import-", StringComparison.Ordinal) || File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - importGrace) File.Delete(file);
        foreach (var directory in Directory.EnumerateDirectories(settings.Directory, "restore-test-*")) Directory.Delete(directory, recursive: true);
    }

    public (long Free, long Total) Space()
    {
        try { var drive = new DriveInfo(Path.GetFullPath(settings.Directory)); return (drive.AvailableFreeSpace, drive.TotalSize); }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { return (0, 0); }
    }
    public void RequireSpace(long expected)
    {
        if (Space().Free < settings.MinFreeBytes + expected) throw new BackupFault("disk_space");
    }

    public static async Task<(long Bytes, string Sha256)> Checksum(string path, CancellationToken ct)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024, useAsync: true);
        return (input.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(input, ct)));
    }
    public static FileStream Exclusive(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 256 * 1024, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }
    private static void CreatePrivate(string path)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
    private IObjectStorage Storage() => (IObjectStorage?)services.GetService(typeof(IObjectStorage)) ?? throw new BackupFault("storage_unavailable");
    private static string Slug(string value) => new(value.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    private sealed class HashStream(IncrementalHash hash) : Stream
    {
        public long Total { get; private set; }
        public override void Write(byte[] data, int offset, int count) { hash.AppendData(data, offset, count); Total += count; }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default) { hash.AppendData(data.Span); Total += data.Length; return ValueTask.CompletedTask; }
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => Total;
        public override long Position { get => Total; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] data, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
