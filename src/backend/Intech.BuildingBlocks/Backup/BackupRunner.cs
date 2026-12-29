using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Intech.BuildingBlocks.Backup;

public static class BackupServices
{
    public static void AddBackups(this IServiceCollection services, string environment)
    {
        services.AddSingleton(provider => new BackupSettings(provider.GetRequiredService<IConfiguration>(), environment));
        services.AddSingleton<BackupDatabase>();
        services.AddSingleton<BackupEngine>();
        services.AddSingleton<BackupRunner>();
    }
}

// Executes at most one job across all Worker processes: a PostgreSQL session lock is held for the whole run,
// so the server releases it as soon as that Worker dies and the interrupted job can be recovered.
public sealed class BackupRunner(IServiceScopeFactory scopes, BackupSettings settings, BackupEngine engine, BackupDatabase database, TimeProvider clock, ILogger<BackupRunner> logger)
{
    private const long RunLock = 71523221;
    private const int MaxAttempts = 3;
    private static readonly TimeSpan ImportGrace = TimeSpan.FromHours(6);
    private DateTimeOffset reported;
    private bool cleaned;

    public async Task<bool> Cycle(CancellationToken ct)
    {
        var problem = settings.Problem();
        if (problem == "disabled") return false;
        await Report(problem, ct);
        if (problem is not null) return false;
        await Schedule(ct);
        await using (var scope = scopes.CreateAsyncScope())
        {
            var now = clock.GetUtcNow();
            if (!await Db(scope).BackupJobs.AnyAsync(job => job.Status == "running" || job.Status == "queued" && job.NotBefore <= now, ct)) return false;
        }
        await using var gate = await BackupDatabase.Open(settings.PlatformConnection, ct);
        if ((await BackupDatabase.Rows(gate, $"SELECT pg_try_advisory_lock({RunLock})::text", ct))[0][0] != "true") return false;
        if (!cleaned) { await Clean(ct); cleaned = true; }
        await Recover(ct);
        return await RunNext(gate, ct);
    }

    private async Task Report(string? problem, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (now - reported < TimeSpan.FromSeconds(20)) return;
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var row = await db.BackupRunners.SingleOrDefaultAsync(ct);
        if (row is null) db.BackupRunners.Add(row = new());
        row.SeenAt = now; row.Problem = problem; row.Offsite = settings.OffsiteDirectory is not null;
        if (settings.StoreProblem() is null) (row.FreeBytes, row.TotalBytes) = engine.Space();
        try { row.KeyId = settings.CurrentKey().Id; } catch (BackupFault) { row.KeyId = null; }
        await SaveUnlessRaced(db, ct);
        reported = now;
    }

    private async Task Schedule(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var policy = await db.BackupPolicies.AsNoTracking().SingleOrDefaultAsync(ct);
        if (policy is not { Enabled: true }) return;
        var now = clock.GetUtcNow();
        var slot = BackupSchedule.Previous(policy, now);
        var key = BackupSchedule.SlotKey(slot);
        if (slot < policy.EffectiveFrom || await db.BackupJobs.AnyAsync(job => job.SlotKey == key, ct)) return;
        db.BackupJobs.Add(new BackupJob { Trigger = "schedule", SlotKey = key, CreatedAt = now, NotBefore = now,
            Note = now - slot > TimeSpan.FromMinutes(10) ? "Chạy bù lịch " + slot.ToOffset(BackupSchedule.Zone).ToString("HH:mm dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : null });
        await SaveUnlessRaced(db, ct);
    }

    // The lock proves no other Worker is executing, so a row still marked running was interrupted.
    private async Task Recover(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var interrupted = await db.BackupJobs.Where(job => job.Status == "running").ToArrayAsync(ct);
        foreach (var job in interrupted) Fail(db, job, new BackupFault("worker_interrupted", true));
        if (interrupted.Length == 0) return;
        await db.SaveChangesAsync(ct);
        await Clean(ct);
    }
    private async Task Clean(CancellationToken ct)
    {
        engine.CleanTemporary(ImportGrace);
        try { await database.DropRestoreDatabases(ct); } catch (BackupFault) { /* No rehearsal target is configured or reachable. */ }
    }

    private async Task<bool> RunNext(NpgsqlConnection gate, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var now = clock.GetUtcNow();
        var job = await db.BackupJobs.Where(row => row.Status == "queued" && row.NotBefore <= now).OrderBy(row => row.NotBefore).FirstOrDefaultAsync(ct);
        if (job is null) return false;
        job.Status = "running"; job.StartedAt = now; job.Attempts++; job.ErrorCode = null; job.Stage = "starting";
        await db.SaveChangesAsync(ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(settings.Timeout);
        async Task Stage(string name)
        {
            job.Stage = name;
            await db.SaveChangesAsync(limit.Token);
            await StillOwned(gate, limit.Token);
        }
        try
        {
            var report = job.Kind switch
            {
                "backup" => await Backup(db, job, Stage, limit.Token),
                "verify" => await Verify(db, job, Stage, limit.Token),
                "restore-test" => await Test(db, job, Stage, limit.Token),
                "import" => await Import(db, job, Stage, limit.Token),
                _ => throw new BackupFault("job_unknown")
            };
            await StillOwned(gate, ct);
            job.Report = JsonSerializer.Serialize(report, JsonSerializerOptions.Web);
            job.Status = job.ErrorCode is null ? "succeeded" : "warning"; job.Stage = "done"; job.FinishedAt = clock.GetUtcNow();
            Audit(db, job, "success");
            await db.SaveChangesAsync(ct);
            logger.LogInformation(new EventId(700), "{Code}", "backup_job_" + job.Status);
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            var fault = error as BackupFault ?? new BackupFault(error is OperationCanceledException ? "timeout" : error is NpgsqlException or DbUpdateException ? "database_unavailable" : "unexpected", true);
            db.ChangeTracker.Clear();
            job = await db.BackupJobs.SingleAsync(row => row.Id == job.Id, ct);
            Fail(db, job, fault);
            await db.SaveChangesAsync(ct);
            logger.LogWarning(new EventId(701), "{Code}", "backup_" + fault.Code);
        }
        return true;
    }
    private static async Task StillOwned(NpgsqlConnection gate, CancellationToken ct)
    {
        try { await BackupDatabase.Rows(gate, "SELECT 1::text", ct); }
        catch (Exception error) when (error is NpgsqlException or InvalidOperationException) { throw new BackupFault("lock_lost", true); }
    }

    private void Fail(FoundationDbContext db, BackupJob job, BackupFault fault)
    {
        var now = clock.GetUtcNow();
        job.ErrorCode = fault.Code;
        if (fault.Retry && job.Attempts < MaxAttempts)
        {
            job.Status = "queued"; job.Stage = "retry"; job.NotBefore = now.AddMinutes(job.Attempts == 1 ? 1 : 5);
            return;
        }
        job.Status = "failed"; job.FinishedAt = now;
        Audit(db, job, "failed");
    }

    private async Task<object> Backup(FoundationDbContext db, BackupJob job, Func<string, Task> stage, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var policy = await db.BackupPolicies.AsNoTracking().SingleOrDefaultAsync(ct) ?? new BackupPolicy();
        var result = await engine.Create(Guid.NewGuid(), now, stage, ct);
        try
        {
            await stage("verify");
            var manifest = await engine.Read(engine.PathOf(result.FileName), result.Sha256, null, null, ct);
            var keep = job.Trigger switch { "schedule" => null, "pre-migration" => policy.PreMigrationDays, _ => job.KeepDays ?? policy.ManualDays };
            var package = Package(manifest, result.FileName, result.Bytes, result.Sha256, job, clock.GetUtcNow(), keep is { } days ? now.AddDays(days) : null);
            if (settings.OffsiteDirectory is not null)
                try { await stage("offsite"); await engine.CopyOffsite(result.FileName, result.Sha256, ct); package.Offsite = true; }
                catch (BackupFault fault) when (fault.Code == "offsite_failed") { job.ErrorCode = fault.Code; }
            db.BackupPackages.Add(package);
            await db.SaveChangesAsync(ct);
            job.PackageId = package.Id;
            if (policy.TestAfterBackup && job.Trigger is "schedule" or "pre-migration")
                db.BackupJobs.Add(new BackupJob { Kind = "restore-test", Trigger = job.Trigger, PackageId = package.Id, CreatedAt = now, NotBefore = now });
        }
        catch { File.Delete(engine.PathOf(result.FileName)); throw; }
        var expired = await Retain(db, policy, ct);
        return new { Tables = result.Manifest.Database.Tables.Length, Rows = result.Manifest.Database.Tables.Sum(row => row.Rows), Objects = result.Manifest.Objects.Length, result.Bytes, Expired = expired };
    }
    private static BackupPackage Package(BackupManifest manifest, string fileName, long bytes, string sha256, BackupJob job, DateTimeOffset verified, DateTimeOffset? retain) => new()
    {
        Id = manifest.Id, FileName = fileName, Trigger = job.Trigger, Environment = manifest.Environment, Instance = manifest.Instance, CreatedAt = manifest.CreatedAt,
        KeyId = manifest.KeyId, Note = job.Note, CreatedBy = job.RequestedBy, Bytes = bytes, Sha256 = sha256, Tables = manifest.Database.Tables.Length,
        Rows = manifest.Database.Tables.Sum(row => row.Rows), Objects = manifest.Objects.Length, ObjectBytes = manifest.Objects.Sum(row => row.Bytes),
        SchemaVersion = BackupEngine.SchemaVersion(manifest), VerifiedAt = verified, RetainUntil = retain
    };

    private async Task<int> Retain(FoundationDbContext db, BackupPolicy policy, CancellationToken ct)
    {
        var packages = await db.BackupPackages.Where(row => row.State == "available").ToArrayAsync(ct);
        foreach (var missing in packages.Where(row => !File.Exists(engine.PathOf(row.FileName)))) missing.State = "missing";
        var expired = BackupSchedule.Expired(packages, policy, clock.GetUtcNow());
        foreach (var package in expired)
        {
            File.Delete(engine.PathOf(package.FileName));
            if (settings.OffsiteDirectory is { } offsite) try { File.Delete(Path.Combine(offsite, package.FileName)); } catch (IOException) { }
            package.State = "expired"; package.DeletedAt = clock.GetUtcNow();
            db.AuditEvents.Add(new AuditEvent { Action = "backup_expired", ResourceType = "backup", ResourceId = package.Id, Outcome = "success", CorrelationId = Guid.NewGuid().ToString("N"), Details = JsonSerializer.Serialize(new { package.Trigger, package.CreatedAt }) });
        }
        await db.SaveChangesAsync(ct);
        return expired.Length;
    }

    private async Task<BackupPackage> Package(FoundationDbContext db, BackupJob job, CancellationToken ct)
    {
        var package = await db.BackupPackages.SingleOrDefaultAsync(row => row.Id == job.PackageId, ct) ?? throw new BackupFault("package_missing");
        if (package.State is "expired") throw new BackupFault("package_missing");
        return package;
    }
    private static async Task<T> Marking<T>(FoundationDbContext db, BackupPackage package, Func<Task<T>> run, CancellationToken ct)
    {
        try { return await run(); }
        catch (BackupFault fault) when (fault.Code is "package_checksum" or "package_corrupt" or "package_manifest" or "package_format" or "package_missing")
        {
            var state = fault.Code == "package_missing" ? "missing" : "corrupt";
            await db.BackupPackages.Where(row => row.Id == package.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.State, state), ct);
            throw;
        }
    }
    private async Task<object> Verify(FoundationDbContext db, BackupJob job, Func<string, Task> stage, CancellationToken ct)
    {
        var package = await Package(db, job, ct);
        await stage("verify");
        var manifest = await Marking(db, package, () => engine.Read(engine.PathOf(package.FileName), package.Sha256, null, null, ct), ct);
        package.VerifiedAt = clock.GetUtcNow(); package.State = "available";
        return new { Tables = manifest.Database.Tables.Length, Rows = package.Rows, Objects = manifest.Objects.Length };
    }
    private async Task<object> Test(FoundationDbContext db, BackupJob job, Func<string, Task> stage, CancellationToken ct)
    {
        var package = await Package(db, job, ct);
        var report = await Marking(db, package, () => engine.TestRestore(engine.PathOf(package.FileName), package.Sha256, stage, ct), ct);
        package.VerifiedAt = package.RestoreTestedAt = clock.GetUtcNow(); package.State = "available";
        return report;
    }
    private async Task<object> Import(FoundationDbContext db, BackupJob job, Func<string, Task> stage, CancellationToken ct)
    {
        await stage("verify");
        var upload = Path.Combine(settings.Directory, ImportName(job.Id));
        try
        {
            var manifest = await engine.Read(upload, null, null, null, ct);
            await engine.RequireKnownSchema(manifest, ct);
            if (await db.BackupPackages.AnyAsync(row => row.Id == manifest.Id && row.State == "available", ct)) throw new BackupFault("package_exists");
            var (bytes, sha) = await BackupEngine.Checksum(upload, ct);
            var existing = await db.BackupPackages.SingleOrDefaultAsync(row => row.Id == manifest.Id, ct);
            if (existing is not null && existing.Sha256 != sha) throw new BackupFault("package_checksum");
            var name = existing?.FileName ?? $"intech-import-{manifest.CreatedAt.ToOffset(BackupSchedule.Zone):yyyyMMdd-HHmmss}-{manifest.Id:N}{BackupEngine.Extension}";
            File.Move(upload, engine.PathOf(name), overwrite: false);
            if (existing is null) db.BackupPackages.Add(existing = Package(manifest, name, bytes, sha, job, clock.GetUtcNow(), null));
            existing.State = "available"; existing.DeletedAt = null; existing.VerifiedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            job.PackageId = existing.Id;
            return new { Tables = manifest.Database.Tables.Length, Rows = existing.Rows, Objects = manifest.Objects.Length, manifest.Instance };
        }
        finally { File.Delete(upload); }
    }
    public static string ImportName(Guid job) => "import-" + job.ToString("N") + ".partial";

    private static void Audit(FoundationDbContext db, BackupJob job, string outcome) => db.AuditEvents.Add(new AuditEvent
    {
        ActorId = job.RequestedBy, Action = job.Kind switch { "backup" => "backup_run", "verify" => "backup_verified", "restore-test" => "backup_restore_tested", _ => "backup_imported" },
        ResourceType = "backup", ResourceId = job.PackageId ?? job.Id, Outcome = outcome, CorrelationId = job.Id.ToString("N"),
        Details = JsonSerializer.Serialize(new { job.Trigger, job.Attempts, job.ErrorCode })
    });
    private static async Task SaveUnlessRaced(FoundationDbContext db, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: "23505" }) { /* Another Worker registered the same row first. */ }
    }
    private static FoundationDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
}
