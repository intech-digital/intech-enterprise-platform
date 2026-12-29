using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Backup;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class BackupTests(CoreFixture f) : IClassFixture<CoreFixture>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("intech-backup-test-").FullName;
    private readonly ObjectStore storage = new();
    private readonly Clock clock = new();
    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Store => Path.Combine(root, "store");
    private WebApplicationFactory<Program> Host(Dictionary<string, string?>? changes = null)
    {
        Directory.CreateDirectory(Store);
        var key = Path.Combine(root, "backup.key");
        if (!File.Exists(key)) File.WriteAllText(key, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var values = new Dictionary<string, string?>
        {
            ["Backup:Enabled"] = "true", ["Backup:Directory"] = Store, ["Backup:KeyFile"] = key, ["Backup:Container"] = f.Pg.Id,
            ["Backup:MinFreeBytes"] = "1", ["Storage:Enabled"] = "true", ["Storage:Endpoint"] = "http://127.0.0.1:9", ["Storage:AccessKey"] = "synthetic", ["Storage:SecretKey"] = "synthetic", ["Storage:Bucket"] = "synthetic"
        };
        foreach (var (name, value) in changes ?? []) values[name] = value;
        return f.Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(values)).ConfigureTestServices(services =>
        {
            services.RemoveAll<IObjectStorage>(); services.AddSingleton<IObjectStorage>(storage);
            services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(clock);
        }));
    }
    private async Task<HttpClient> Client(WebApplicationFactory<Program> host, string? username = null)
    {
        var client = host.CreateClient();
        await CoreFixture.Csrf(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { username = username ?? "fixture-director", password = username is null ? f.Changed : f.Initial })).StatusCode);
        await CoreFixture.Csrf(client);
        return client;
    }
    private async Task Reset()
    {
        await using var db = f.Db();
        await db.BackupJobs.ExecuteDeleteAsync(); await db.BackupPackages.ExecuteDeleteAsync(); await db.BackupPolicies.ExecuteDeleteAsync(); await db.BackupRunners.ExecuteDeleteAsync();
        await db.Files.ExecuteDeleteAsync();
        db.Files.Add(Attach("synthetic/one", "Synthetic attachment"u8.ToArray()));
        db.Files.Add(Attach("synthetic/two", RandomNumberGenerator.GetBytes(1_500_000)));
        var failed = Attach("synthetic/failed", [0]);
        failed.State = "Failed";
        db.Files.Add(failed);
        await db.SaveChangesAsync();
    }
    private StoredFile Attach(string key, byte[] bytes)
    {
        storage.Objects[key] = bytes;
        return new() { OwnerId = f.Director, CompanyId = Guid.Parse("10000000-0000-0000-0000-000000000001"), ObjectKey = key, Name = "synthetic.pdf", ContentType = "application/pdf", State = "Ready", Bytes = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
    }
    private static BackupRunner Runner(WebApplicationFactory<Program> host) => host.Services.GetRequiredService<BackupRunner>();
    private static async Task Drain(WebApplicationFactory<Program> host) { while (await Runner(host).Cycle(default)) { } }
    private async Task<BackupJob> Latest(string kind) { await using var db = f.Db(); return await db.BackupJobs.AsNoTracking().Where(row => row.Kind == kind).OrderByDescending(row => row.CreatedAt).FirstAsync(); }

    [Fact]
    public async Task Manual_backup_is_encrypted_verified_restore_tested_downloaded_and_reimported()
    {
        await Reset();
        await using var host = Host();
        using var director = await Client(host);
        Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsJsonAsync("/api/core/backups", new { note = "Synthetic note", keepDays = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await director.PostAsJsonAsync("/api/core/backups", new { note = "Twice" })).StatusCode);
        await Drain(host);
        var job = await Latest("backup");
        Assert.True(job.Status == "succeeded", job.ErrorCode);
        var list = await director.GetFromJsonAsync<JsonElement>("/api/core/backups/packages");
        var package = Assert.Single(list.GetProperty("items").EnumerateArray());
        var id = package.GetProperty("id").GetGuid();
        Assert.Equal(2, package.GetProperty("objects").GetInt32());
        Assert.Equal(JsonValueKind.Null, package.GetProperty("restoreTestedAt").ValueKind);
        var overview = await director.GetFromJsonAsync<JsonElement>("/api/core/backups");
        Assert.Equal(JsonValueKind.Null, overview.GetProperty("problem").ValueKind);
        Assert.Equal(JsonValueKind.Null, overview.GetProperty("lastRecoverable").ValueKind);

        Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsync($"/api/core/backups/{id}/restore-test", null)).StatusCode);
        await Drain(host);
        job = await Latest("restore-test");
        Assert.True(job.Status == "succeeded", job.ErrorCode);
        using (var report = JsonDocument.Parse(job.Report))
        {
            Assert.Equal(report.RootElement.GetProperty("tables").GetInt32(), report.RootElement.GetProperty("tablesMatched").GetInt32());
            Assert.Equal(2, report.RootElement.GetProperty("objectsMatched").GetInt32());
            Assert.True(report.RootElement.GetProperty("directors").GetInt32() >= 1);
        }
        overview = await director.GetFromJsonAsync<JsonElement>("/api/core/backups");
        Assert.Equal(id, overview.GetProperty("lastRecoverable").GetProperty("id").GetGuid());
        await using (var connection = new NpgsqlConnection(f.Pg.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var leftover = new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname LIKE 'intech_restore_%'", connection);
            Assert.Equal(0L, await leftover.ExecuteScalarAsync());
        }
        Assert.Single(Directory.GetFileSystemEntries(Store));

        var bytes = await director.GetByteArrayAsync($"/api/core/backups/{id}/content");
        Assert.Equal(package.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Equal(-1, bytes.AsSpan().IndexOf("fixture-director"u8));
        await using (var db = f.Db())
        {
            Assert.True(await db.AuditEvents.AnyAsync(row => row.Action == "backup_downloaded" && row.ActorId == f.Director && row.ResourceId == id));
            await db.BackupJobs.ExecuteDeleteAsync(); await db.BackupPackages.ExecuteDeleteAsync();
        }
        File.Delete(Assert.Single(Directory.GetFiles(Store)));
        Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsync("/api/core/backups/import", new ByteArrayContent(bytes))).StatusCode);
        await Drain(host);
        job = await Latest("import");
        Assert.True(job.Status == "succeeded" && job.PackageId == id, job.ErrorCode);

        // A changed payload passes the clear header check but never becomes a package.
        bytes[^100] ^= 1;
        Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsync("/api/core/backups/import", new ByteArrayContent(bytes))).StatusCode);
        await Drain(host);
        Assert.Equal("package_corrupt", (await Latest("import")).ErrorCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PostAsync("/api/core/backups/import", new ByteArrayContent("synthetic text"u8.ToArray()))).StatusCode);
        Assert.Single(Directory.GetFileSystemEntries(Store));
    }

    [Fact]
    public async Task Only_active_directors_reach_backups()
    {
        await using var host = Host();
        foreach (var role in new[] { "admin", "manager", "sale", "viewer" })
        {
            var user = await f.User(role);
            using var client = await Client(host, user.Username);
            foreach (var path in new[] { "", "/packages", "/jobs", $"/{Guid.NewGuid()}/content" })
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/core/backups" + path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/core/backups", new { note = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/core/backups/import", new ByteArrayContent([1, 2]))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/core/backups/policy", Policy())).StatusCode);
            Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("administration").GetProperty("backups").GetBoolean());
        }
        using var anonymous = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/core/backups")).StatusCode);
        using var director = await Client(host);
        director.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PostAsJsonAsync("/api/core/backups", new { note = "x" })).StatusCode);
    }

    [Theory]
    [InlineData("disk", "disk_space")]
    [InlineData("missing", "file_missing")]
    [InlineData("changed", "file_checksum")]
    [InlineData("offline", "storage_unavailable")]
    public async Task Failed_backup_is_reported_and_leaves_nothing_behind(string mode, string code)
    {
        await Reset();
        await using var host = Host(mode == "disk" ? new() { ["Backup:MinFreeBytes"] = long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture)[..18] } : null);
        if (mode == "missing") storage.Failure = new Amazon.S3.AmazonS3Exception("synthetic") { StatusCode = HttpStatusCode.NotFound };
        if (mode == "offline") storage.Failure = new HttpRequestException("synthetic");
        if (mode == "changed") storage.Objects["synthetic/one"] = "Synthetic attachmenT"u8.ToArray();
        using var director = await Client(host);
        Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsJsonAsync("/api/core/backups", new { note = "x" })).StatusCode);
        for (var attempt = 0; attempt < 3; attempt++) { await Drain(host); clock.Offset += TimeSpan.FromMinutes(6); }
        var job = await Latest("backup");
        Assert.Equal(("failed", code), (job.Status, job.ErrorCode));
        Assert.Equal(mode == "disk" ? 1 : 3, job.Attempts);
        Assert.Empty(Directory.GetFileSystemEntries(Store));
        await using var db = f.Db();
        Assert.False(await db.BackupPackages.AnyAsync());
        Assert.True(await db.AuditEvents.AnyAsync(row => row.Action == "backup_run" && row.Outcome == "failed" && row.ResourceId == job.Id));
    }

    [Fact]
    public async Task Damaged_missing_foreign_and_unknown_key_packages_are_refused()
    {
        await Reset();
        await using var host = Host();
        using var director = await Client(host);
        await director.PostAsJsonAsync("/api/core/backups", new { note = "x" });
        await Drain(host);
        var file = Assert.Single(Directory.GetFiles(Store));
        var original = await File.ReadAllBytesAsync(file);
        await using var db = f.Db();
        var id = (await db.BackupPackages.AsNoTracking().SingleAsync()).Id;
        async Task<string?> Check(string route)
        {
            clock.Offset += TimeSpan.FromSeconds(1);
            Assert.Equal(HttpStatusCode.Accepted, (await director.PostAsync($"/api/core/backups/{id}/{route}", null)).StatusCode);
            await Drain(host);
            await using var fresh = f.Db();
            return (await fresh.BackupJobs.AsNoTracking().Where(row => row.Kind == route).OrderByDescending(row => row.StartedAt).FirstAsync()).ErrorCode;
        }
        Assert.Null(await Check("verify"));
        original[^50] ^= 1; await File.WriteAllBytesAsync(file, original);
        Assert.Equal("package_checksum", await Check("restore-test"));
        Assert.Equal("corrupt", (await db.BackupPackages.AsNoTracking().SingleAsync()).State);
        Assert.Equal(HttpStatusCode.Conflict, (await director.GetAsync($"/api/core/backups/{id}/content")).StatusCode);
        original[^50] ^= 1; await File.WriteAllBytesAsync(file, original);
        Assert.Null(await Check("verify"));

        // Same bytes offered to another environment or without the matching key.
        var settings = host.Services.GetRequiredService<IConfiguration>();
        async Task<string> Read(BackupSettings use) => (await Assert.ThrowsAsync<BackupFault>(() => new BackupEngine(use, new BackupDatabase(use), host.Services).Read(file, null, null, null, default))).Code;
        Assert.Equal("package_environment", await Read(new BackupSettings(settings, "Staging")));
        var otherKey = Path.Combine(root, "other.key"); await File.WriteAllTextAsync(otherKey, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var changed = new ConfigurationBuilder().AddConfiguration(settings).AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:KeyFile"] = otherKey }).Build();
        Assert.Equal("key_unknown", await Read(new BackupSettings(changed, "Test")));
        var inside = Path.Combine(Store, "inside.key"); File.Copy(otherKey, inside);
        var unsafeKey = new ConfigurationBuilder().AddConfiguration(settings).AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:KeyFile"] = inside }).Build();
        Assert.Equal("key_in_directory", new BackupSettings(unsafeKey, "Test").Problem());
        Assert.Equal("container_refused", new BackupSettings(settings, "Production").Problem());
        File.Delete(inside);
        File.Delete(file);
        Assert.Equal("package_missing", await Check("verify"));
    }

    [Fact]
    public async Task Two_workers_run_each_slot_once_and_an_interrupted_run_recovers()
    {
        await Reset();
        await using var one = Host(); await using var two = Host();
        using var director = await Client(one);
        var saved = await Put(director, Policy() with { TestAfterBackup = false }, 0);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Put(director, Policy(), 7)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(director, Policy() with { Frequency = "yearly" }, 1)).StatusCode);
        await Drain(one);
        await using var db = f.Db();
        Assert.False(await db.BackupJobs.AnyAsync());

        clock.Offset += TimeSpan.FromDays(3); // Three missed nights become one catch-up run.
        await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Drain(index % 2 == 0 ? one : two)));
        await Drain(one);
        var job = await db.BackupJobs.AsNoTracking().SingleAsync();
        Assert.True(job.Status == "succeeded", job.ErrorCode);
        Assert.Equal(1, job.Attempts);
        Assert.StartsWith("Chạy bù", job.Note, StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(Store));

        clock.Offset += TimeSpan.FromDays(1);
        await using (var busy = await BackupDatabase.Open(f.Pg.GetConnectionString(), default))
        {
            await BackupDatabase.Rows(busy, "SELECT pg_advisory_lock(71523221)::text", default);
            Assert.False(await Runner(two).Cycle(default));
            // The other Worker started this job, then its process and database session died together.
            await db.BackupJobs.Where(row => row.Status == "queued").ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, "running").SetProperty(row => row.Attempts, 1));
            await File.WriteAllTextAsync(Path.Combine(Store, "half-written.partial"), "x");
        }
        await Drain(two);
        Assert.Equal(("queued", "worker_interrupted"), await db.BackupJobs.AsNoTracking().OrderByDescending(row => row.CreatedAt).Select(row => new ValueTuple<string, string?>(row.Status, row.ErrorCode)).FirstAsync());
        Assert.False(File.Exists(Path.Combine(Store, "half-written.partial")));
        clock.Offset += TimeSpan.FromMinutes(2);
        await Drain(two);
        Assert.Equal(2, await db.BackupJobs.CountAsync(row => row.Status == "succeeded"));
        Assert.Equal(2, await db.BackupPackages.CountAsync());
    }

    [Fact]
    public async Task Recovery_fills_only_an_empty_target_and_starts_quiet()
    {
        await Reset();
        await using var host = Host();
        using var director = await Client(host);
        await Put(director, Policy(), 0);
        await director.PostAsJsonAsync("/api/core/backups", new { note = "x" });
        await Drain(host);
        var file = Assert.Single(Directory.GetFiles(Store));
        var name = "intech_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = await BackupDatabase.Open(f.Pg.GetConnectionString(), default))
        {
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        var target = new NpgsqlConnectionStringBuilder(f.Pg.GetConnectionString()) { Database = name }.ConnectionString;
        var engine = host.Services.GetRequiredService<BackupEngine>();
        var recovered = new ObjectStore();
        Task<RestoreReport> Restore(string connection, bool empty) => engine.RestoreInto(file, connection, recovered, () => Task.FromResult(empty), _ => Task.CompletedTask, default);
        Assert.Equal("target_not_empty", (await Assert.ThrowsAsync<BackupFault>(() => Restore(f.Pg.GetConnectionString(), true))).Code);
        Assert.Equal("target_not_empty", (await Assert.ThrowsAsync<BackupFault>(() => Restore(target, false))).Code);
        var report = await Restore(target, true);
        Assert.Equal((report.Tables, 2), (report.TablesMatched, report.ObjectsMatched));
        Assert.Equal(storage.Objects["synthetic/two"], recovered.Objects["synthetic/two"]);
        Assert.Equal("target_not_empty", (await Assert.ThrowsAsync<BackupFault>(() => Restore(target, true))).Code);

        await using var copy = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(target).Options);
        Assert.False(await copy.Sessions.AnyAsync(row => !row.Revoked));
        Assert.False((await copy.BackupPolicies.SingleAsync()).Enabled);
        Assert.False(await copy.BackupJobs.AnyAsync(row => row.Status == "running" || row.Status == "queued"));
        await using var restored = f.Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = target })));
        using var signedIn = await Client(restored);
        Assert.Equal("director", (await signedIn.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("user").GetProperty("role").GetString());
        NpgsqlConnection.ClearAllPools();
    }

    private sealed record PolicyBody(bool Enabled, string Frequency, int MinuteOfDay, int DayOfWeek, int DailyDays, int WeeklyWeeks, int MonthlyMonths, int PreMigrationDays, int? ManualDays, bool TestAfterBackup);
    private static PolicyBody Policy() => new(true, "daily", 120, 1, 14, 8, 12, 30, 90, true);
    private static Task<HttpResponseMessage> Put(HttpClient client, PolicyBody body, long version)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/core/backups/policy") { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("If-Match", version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return client.SendAsync(request);
    }
    private sealed class Clock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }
    private sealed class ObjectStore : IObjectStorage
    {
        public Dictionary<string, byte[]> Objects { get; } = [];
        public Exception? Failure { get; set; }
        public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) { using var copy = new MemoryStream(); await content.CopyToAsync(copy, ct); Objects[key] = copy.ToArray(); }
        public async Task CopyToAsync(string key, Stream destination, CancellationToken ct) { if (Failure is not null) throw Failure; await destination.WriteAsync(Objects[key], ct); }
        public Task DeleteAsync(string key, CancellationToken ct) { Objects.Remove(key); return Task.CompletedTask; }
    }
}
