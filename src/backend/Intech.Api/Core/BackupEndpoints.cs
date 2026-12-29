using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Backup;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

public sealed record BackupInput(string? Note, int? KeepDays);
public sealed record BackupPolicyInput(bool Enabled, string Frequency, int MinuteOfDay, int DayOfWeek, int DailyDays, int WeeklyWeeks, int MonthlyMonths,
    int PreMigrationDays, int? ManualDays, bool TestAfterBackup);

// Backups contain every company, credential hash and signature, so only an active Director reaches them.
public static class BackupEndpoints
{
    public static void MapBackups(this WebApplication app)
    {
        var api = app.MapGroup("/api/core/backups").RequireAuthorization("Admin");
        api.MapGet("", async (FoundationDbContext db, BackupSettings settings, HttpContext ctx, CancellationToken ct) => {
            await Director(db, ctx);
            var now = DateTimeOffset.UtcNow;
            var runner = await db.BackupRunners.AsNoTracking().SingleOrDefaultAsync(ct);
            var policy = await db.BackupPolicies.AsNoTracking().SingleOrDefaultAsync(ct) ?? new BackupPolicy { Version = 0 };
            var online = runner is not null && now - runner.SeenAt < TimeSpan.FromMinutes(2);
            var available = db.BackupPackages.AsNoTracking().Where(row => row.State == "available");
            var lastSuccess = await available.Where(row => row.Trigger != "upload").OrderByDescending(row => row.CreatedAt).FirstOrDefaultAsync(ct);
            var recoverable = await available.Where(row => row.RestoreTestedAt != null).OrderByDescending(row => row.CreatedAt).FirstOrDefaultAsync(ct);
            var lastRun = await db.BackupJobs.AsNoTracking().Where(row => row.Kind == "backup" && row.FinishedAt != null).OrderByDescending(row => row.FinishedAt).FirstOrDefaultAsync(ct);
            var lastTest = await db.BackupJobs.AsNoTracking().Where(row => row.Kind == "restore-test" && row.FinishedAt != null).OrderByDescending(row => row.FinishedAt).FirstOrDefaultAsync(ct);
            // An active job keeps the Worker busy without a new heartbeat, so its presence also counts as online.
            var active = await db.BackupJobs.AsNoTracking().Where(row => row.Status == "queued" || row.Status == "running").OrderBy(row => row.NotBefore).ToArrayAsync(ct);
            online |= runner?.Problem is null && active.Any(row => row.Status == "running" && now - row.StartedAt < settings.Timeout);
            return Results.Ok(new {
                problem = settings.StoreProblem() ?? (online ? runner!.Problem : runner is null ? "worker_unseen" : "worker_offline"),
                environment = settings.Environment, runner = runner is null ? null : new { runner.SeenAt, runner.FreeBytes, runner.TotalBytes, runner.KeyId, runner.Offsite },
                policy = PolicyView(policy), nextRun = policy.Enabled ? BackupSchedule.Next(policy, now) : (DateTimeOffset?)null,
                lastSuccess = lastSuccess is null ? null : new { lastSuccess.Id, lastSuccess.CreatedAt },
                lastRecoverable = recoverable is null ? null : new { recoverable.Id, recoverable.CreatedAt, recoverable.RestoreTestedAt },
                lastRun = lastRun is null ? null : JobView(lastRun, null), lastTest = lastTest is null ? null : JobView(lastTest, null),
                active = active.Select(row => JobView(row, null)), totalBytes = await available.SumAsync(row => row.Bytes, ct), count = await available.CountAsync(ct)
            });
        });
        api.MapGet("/packages", async (int? page, int? size, string? state, string? trigger, FoundationDbContext db, HttpContext ctx, CancellationToken ct) => {
            await Director(db, ctx);
            var (skip, take) = Page(page, size);
            var query = db.BackupPackages.AsNoTracking().Where(row => (state == null || row.State == state) && (trigger == null || row.Trigger == trigger));
            var rows = await query.OrderByDescending(row => row.CreatedAt).Skip(skip).Take(take).ToArrayAsync(ct);
            var names = await Names(db, rows.Select(row => row.CreatedBy), ct);
            return Results.Ok(new { total = await query.CountAsync(ct), items = rows.Select(row => new { row.Id, row.FileName, row.Trigger, row.Environment, row.Instance, row.KeyId, row.Note,
                createdBy = row.CreatedBy is { } id ? names.GetValueOrDefault(id) : null, row.CreatedAt, row.State, row.Bytes, row.Sha256, row.Tables, row.Rows, row.Objects, row.ObjectBytes,
                row.SchemaVersion, row.Offsite, row.RetainUntil, row.VerifiedAt, row.RestoreTestedAt, row.DeletedAt }) });
        });
        api.MapGet("/jobs", async (int? page, int? size, string? kind, string? status, FoundationDbContext db, HttpContext ctx, CancellationToken ct) => {
            await Director(db, ctx);
            var (skip, take) = Page(page, size);
            var query = db.BackupJobs.AsNoTracking().Where(row => (kind == null || row.Kind == kind) && (status == null || row.Status == status));
            var rows = await query.OrderByDescending(row => row.CreatedAt).Skip(skip).Take(take).ToArrayAsync(ct);
            var names = await Names(db, rows.Select(row => row.RequestedBy), ct);
            return Results.Ok(new { total = await query.CountAsync(ct), items = rows.Select(row => JobView(row, row.RequestedBy is { } id ? names.GetValueOrDefault(id) : null)) });
        });
        api.MapPost("", async (BackupInput input, FoundationDbContext db, BackupSettings settings, HttpContext ctx) => {
            var actor = await Director(db, ctx);
            Configured(settings);
            var note = input.Note?.Trim();
            if (note?.Length > 300 || note?.Any(char.IsControl) == true || input.KeepDays is < 1 or > 3650) throw new CoreFault(400, "Ghi chú hoặc thời hạn lưu không hợp lệ");
            return await Enqueue(db, ctx, new BackupJob { Note = string.IsNullOrEmpty(note) ? null : note, KeepDays = input.KeepDays, RequestedBy = actor.Id, CreatedAt = DateTimeOffset.UtcNow, NotBefore = DateTimeOffset.UtcNow }, "backup_requested");
        });
        foreach (var (route, kind, action) in new[] { ("verify", "verify", "backup_verify_requested"), ("restore-test", "restore-test", "backup_restore_test_requested") })
            api.MapPost("/{id:guid}/" + route, async (Guid id, FoundationDbContext db, BackupSettings settings, HttpContext ctx) => {
                var actor = await Director(db, ctx);
                Configured(settings);
                var package = await db.BackupPackages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id) ?? throw new CoreFault(404, "Không tìm thấy bản sao lưu");
                if (package.State == "expired") throw new CoreFault(409, "Bản sao lưu đã hết hạn lưu và không còn tệp");
                return await Enqueue(db, ctx, new BackupJob { Kind = kind, PackageId = id, RequestedBy = actor.Id, CreatedAt = DateTimeOffset.UtcNow, NotBefore = DateTimeOffset.UtcNow }, action);
            });
        api.MapGet("/{id:guid}/content", async (Guid id, FoundationDbContext db, BackupSettings settings, BackupEngine engine, HttpContext ctx) => {
            await Director(db, ctx);
            Configured(settings);
            var package = await db.BackupPackages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id) ?? throw new CoreFault(404, "Không tìm thấy bản sao lưu");
            var path = engine.PathOf(package.FileName);
            if (package.State != "available" || !File.Exists(path)) throw new CoreFault(409, "Tệp sao lưu không còn hoặc không đạt kiểm tra");
            Audit(db, ctx, "backup_downloaded", "backup", id, details: new { package.Sha256 });
            await db.SaveChangesAsync();
            return Results.File(path, "application/octet-stream", package.FileName);
        });
        api.MapPost("/import", async (FoundationDbContext db, BackupSettings settings, BackupEngine engine, HttpContext ctx, CancellationToken ct) => {
            var actor = await Director(db, ctx);
            Configured(settings);
            var length = ctx.Request.ContentLength ?? throw new CoreFault(411, "Thiếu dung lượng tệp");
            if (length > settings.MaxImportBytes) throw new CoreFault(413, "Tệp sao lưu vượt giới hạn cho phép");
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = settings.MaxImportBytes;
            try { engine.RequireSpace(length); } catch (BackupFault) { throw new CoreFault(507, "Không đủ dung lượng trống để nhận tệp"); }
            var job = new BackupJob { Kind = "import", Trigger = "upload", RequestedBy = actor.Id, CreatedAt = DateTimeOffset.UtcNow, NotBefore = DateTimeOffset.UtcNow };
            var path = Path.Combine(settings.Directory, BackupRunner.ImportName(job.Id));
            try
            {
                await using (var output = BackupEngine.Exclusive(path)) await ctx.Request.Body.CopyToAsync(output, ct);
                // Cheap rejection before queueing. The Worker still authenticates the complete file.
                BackupHeader header;
                await using (var input = File.OpenRead(path)) header = (await BackupFile.ReadHeader(input, ct)).Header;
                if (header.Environment != settings.Environment) throw new CoreFault(400, "Bản sao lưu thuộc môi trường khác và không được nhập vào đây");
                return await Enqueue(db, ctx, job, "backup_import_requested");
            }
            catch (Exception error)
            {
                File.Delete(path);
                if (error is BackupFault) throw new CoreFault(400, "Tệp không đúng định dạng bản sao lưu INTECH ERP");
                throw;
            }
        });
        api.MapPut("/policy", async (BackupPolicyInput input, FoundationDbContext db, BackupSettings settings, HttpContext ctx) => {
            await Director(db, ctx);
            if (input.Enabled) Configured(settings);
            if (input.Frequency is not ("hourly" or "daily" or "weekly") || input.MinuteOfDay is < 0 or > 1439 || input.DayOfWeek is < 0 or > 6
                || input.DailyDays is < 1 or > 365 || input.WeeklyWeeks is < 0 or > 104 || input.MonthlyMonths is < 0 or > 120
                || input.PreMigrationDays is < 1 or > 3650 || input.ManualDays is < 1 or > 3650) throw new CoreFault(400, "Lịch hoặc thời hạn lưu không hợp lệ");
            var policy = await db.BackupPolicies.SingleOrDefaultAsync();
            Match(ctx, policy?.Version ?? 0);
            var before = policy is null ? null : PolicyView(policy);
            if (policy is null) db.BackupPolicies.Add(policy = new BackupPolicy { Id = BackupPolicy.SingleId });
            if (input.Enabled && (!policy.Enabled || policy.Frequency != input.Frequency || policy.MinuteOfDay != input.MinuteOfDay || policy.DayOfWeek != input.DayOfWeek))
                policy.EffectiveFrom = DateTimeOffset.UtcNow;
            policy.Enabled = input.Enabled; policy.Frequency = input.Frequency; policy.MinuteOfDay = input.MinuteOfDay; policy.DayOfWeek = input.DayOfWeek;
            policy.DailyDays = input.DailyDays; policy.WeeklyWeeks = input.WeeklyWeeks; policy.MonthlyMonths = input.MonthlyMonths;
            policy.PreMigrationDays = input.PreMigrationDays; policy.ManualDays = input.ManualDays; policy.TestAfterBackup = input.TestAfterBackup;
            Audit(db, ctx, "backup_policy_updated", "backup", policy.Id, details: new { Before = before, After = PolicyView(policy) });
            await db.SaveChangesAsync();
            return Results.Ok(PolicyView(policy));
        });
    }

    private static async Task<CoreUser> Director(FoundationDbContext db, HttpContext ctx)
    {
        var actor = await Current(db, ctx);
        Demand(CorePolicy.FullAuthority(actor));
        return actor;
    }
    private static void Configured(BackupSettings settings)
    {
        if (settings.StoreProblem() is not null) throw new CoreFault(503, "Sao lưu chưa được cấu hình trên máy chủ này");
    }
    private static async Task<IResult> Enqueue(FoundationDbContext db, HttpContext ctx, BackupJob job, string action)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71523220)");
        if (await db.BackupJobs.AnyAsync(row => (row.Status == "queued" || row.Status == "running") && row.Kind == job.Kind && row.PackageId == job.PackageId))
            throw new CoreFault(409, "Đã có một lượt cùng loại đang chờ hoặc đang chạy");
        db.BackupJobs.Add(job);
        Audit(db, ctx, action, "backup", job.PackageId ?? job.Id, details: new { job.Trigger, job.KeepDays });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Accepted("/api/core/backups/jobs", JobView(job, null));
    }
    private static (int Skip, int Take) Page(int? page, int? size)
    {
        var take = Math.Clamp(size ?? 20, 1, 100);
        return ((Math.Clamp(page ?? 1, 1, 100000) - 1) * take, take);
    }
    private static async Task<Dictionary<Guid, string>> Names(FoundationDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToArray();
        return await db.Users.Where(user => wanted.Contains(user.Id)).ToDictionaryAsync(user => user.Id, user => user.DisplayName, ct);
    }
    private static object PolicyView(BackupPolicy row) => new { row.Enabled, row.Frequency, row.MinuteOfDay, row.DayOfWeek, row.DailyDays, row.WeeklyWeeks, row.MonthlyMonths,
        row.PreMigrationDays, row.ManualDays, row.TestAfterBackup, row.Version, row.UpdatedAt };
    private static object JobView(BackupJob row, string? requestedBy) => new { row.Id, row.Kind, row.Trigger, row.Status, row.Stage, row.PackageId, requestedBy, row.Note, row.CreatedAt,
        row.NotBefore, row.StartedAt, row.FinishedAt, row.Attempts, row.ErrorCode, report = JsonSerializer.Deserialize<JsonElement>(row.Report) };
}
