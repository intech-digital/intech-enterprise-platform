using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Intech.Api.Procurement;

internal sealed record CommandOutcome(Guid Id, Guid? RelatedId = null, long? Version = null, string? State = null, string? Reason = null);

internal sealed class ProcurementCommandFault(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

internal sealed class ProcurementCommandContext(
    ProcurementDbContext db, FoundationDbContext core, ClaimsPrincipal actor, Guid userId, TimeProvider clock, CancellationToken ct)
{
    public ProcurementDbContext Db { get; } = db;
    public FoundationDbContext Core { get; } = core;
    public ClaimsPrincipal Actor { get; } = actor;
    public Guid UserId { get; } = userId;
    public DateTimeOffset Now { get; } = clock.GetUtcNow();
    public CancellationToken Ct { get; } = ct;
    public ProcurementAccess Access { get; } = new(db, core, clock);
    public DateOnly BusinessDate => DateOnly.FromDateTime(Now.ToOffset(TimeSpan.FromHours(7)).DateTime);
    internal Guid? AuditCompany { get; set; }

    public async Task ProjectPermission(Guid id, ProcurementAction action)
    {
        if (!(await Access.ProjectIds(Actor, action, Ct)).Contains(id))
            throw new ProcurementCommandFault(404, "resource_not_found");
        AuditCompany ??= await Db.Set<Project>().Where(row => row.Id == id).Select(row => (Guid?)row.CompanyId).SingleOrDefaultAsync(Ct);
    }

    public async Task<Proposal> ProposalPermission(Guid id, ProcurementAction action, bool allowLegacy = false)
    {
        var scopes = await Access.Scope(Actor, action, Ct);
        var proposal = await Access.Proposals(UserId, scopes).AsTracking().SingleOrDefaultAsync(x => x.Id == id, Ct)
            ?? throw new ProcurementCommandFault(404, "resource_not_found");
        if (!allowLegacy && await Db.Set<ProposalRevision>().AnyAsync(row => row.ProposalId == id && row.LegacyState != null, Ct))
            throw new ProcurementCommandFault(409, "legacy_history_read_only");
        AuditCompany ??= await Db.Set<Project>().Where(row => row.Id == proposal.ProjectId).Select(row => (Guid?)row.CompanyId).SingleOrDefaultAsync(Ct);
        return proposal;
    }

    public async Task<Proposal> ReceiptPermission(Guid id)
    {
        var proposal = await ProposalPermission(id, ProcurementAction.ProposalRead);
        Require(await Access.CanConfirmReceipt(Actor, id, Ct), "receipt_requester_only", 403);
        return proposal;
    }

    public long Advance<T>(T entity, long expected) where T : class, IVersionedProcurementRecord
    {
        Version(entity, expected);
        Db.Entry(entity).Property(x => x.Version).IsModified = true;
        return checked(expected + 1);
    }

    public static void Version(IVersionedProcurementRecord entity, long expected)
    {
        if (entity.Version != expected)
            throw new ProcurementCommandFault(412, "stale_version");
    }

    public static void Require(bool condition, string code, int status = 400)
    {
        if (!condition)
            throw new ProcurementCommandFault(status, code);
    }

    public static string Text(string? value, int limit)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= limit, "invalid_text");
        return value!.Trim();
    }

    public static string? OptionalText(string? value, int limit) => string.IsNullOrWhiteSpace(value) ? null : Text(value, limit);

    public static decimal Quantity(decimal value)
    {
        Require(value > 0 && value <= 99999999999999999999m && value == decimal.Round(value, 8), "invalid_quantity");
        return value;
    }

    public static decimal Amount(decimal value)
    {
        Require(value >= 0 && value <= 99999999999999999999m && value == decimal.Round(value, 8), "invalid_amount");
        return value;
    }

    public static decimal Round(decimal value) => decimal.Floor(value + 0.5m);
}

internal sealed class ProcurementCommands(ProcurementDbContext db, TimeProvider clock)
{
    public async Task<IResult> Run<T>(HttpContext http, string action, Guid target, T input,
        Func<ProcurementCommandContext, Task> authorize, Func<ProcurementCommandContext, Task<CommandOutcome>> execute)
    {
        if (!Guid.TryParse(http.Request.Headers["Idempotency-Key"].ToString(), out var intent) || intent == Guid.Empty)
            return Problem(http, 400, "idempotency_key_required");

        var actor = ProcurementAccess.Subject(http.User);
        if (!actor.HasValue)
            return Problem(http, 401, "invalid_session");

        var ct = http.RequestAborted;
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var coreOptions = new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options;
            await using var core = new FoundationDbContext(coreOptions);
            await core.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            var command = new ProcurementCommandContext(db, core, http.User, actor.Value, clock, ct);

            if (!Guid.TryParse(http.User.FindFirstValue("sid"), out var sessionId)
                || !long.TryParse(http.User.FindFirstValue("ver"), out var version))
                return Problem(http, 401, "invalid_session");

            // A grant/session revocation that writes first forces a stale snapshot to abort. If these shared locks win,
            // revocation waits until the command's decision and writes have committed or rolled back.
            await LockAuthorization(actor.Value, sessionId, ct);
            if (!await (from user in core.Users
                           join session in core.Sessions on user.Id equals session.UserId
                           where user.Id == actor && user.Active && !user.MustChangePassword
                               && user.SessionVersion == version && session.Id == sessionId
                               && !session.Revoked && session.ExpiresAt > command.Now
                           select user.Id).AnyAsync(ct))
                return Problem(http, 401, "invalid_session");

            if (!await command.Access.HasModule(http.User, ct))
                return Problem(http, 403, "module_access_required");

            await authorize(command);
            var previous = await db.Set<CommandReceipt>().SingleOrDefaultAsync(x => x.ActorId == actor
                && x.Action == action && x.TargetId == target && x.IntentId == intent, ct);
            if (previous is not null)
            {
                if (previous.Fingerprint != fingerprint || previous.ResultId == null)
                    return Problem(http, 409, "idempotency_conflict");
                return Results.Ok(new CommandOutcome(previous.ResultId.Value, previous.RelatedId, previous.ResultVersion, previous.ResultState));
            }

            var result = await execute(command);
            db.Add(new CommandReceipt
            {
                ActorId = actor.Value, Action = action, TargetId = target, IntentId = intent, Fingerprint = fingerprint,
                RecordedAt = command.Now, ResultId = result.Id, RelatedId = result.RelatedId,
                ResultVersion = result.Version, ResultState = result.State, Reason = result.Reason
            });
            core.AuditEvents.Add(new AuditEvent
            {
                ActorId = actor.Value, Action = action, ResourceType = "procurement", ResourceId = result.Id,
                CompanyId = command.AuditCompany, At = command.Now, CorrelationId = http.TraceIdentifier,
                Details = JsonSerializer.Serialize(new { targetId = target, relatedId = result.RelatedId, version = result.Version })
            });
            await db.SaveChangesAsync(ct);
            await core.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(result with { Reason = null });
        }
        catch (ProcurementCommandFault fault)
        {
            return Problem(http, fault.Status, fault.Code);
        }
        catch (OverflowException)
        {
            return Problem(http, 400, "numeric_range_exceeded");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(http, 412, "stale_version");
        }
        catch (Exception error) when (IsWriteConflict(error))
        {
            return Problem(http, 409, "concurrent_change");
        }
    }

    private async Task LockAuthorization(Guid actor, Guid session, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM identity.users WHERE "Id" = {actor} FOR SHARE;
            SELECT "Id" FROM identity.sessions WHERE "Id" = {session} AND "UserId" = {actor} FOR SHARE;
            SELECT "UserId" FROM procurement.module_access WHERE "UserId" = {actor} FOR SHARE;
            SELECT "Id" FROM procurement.project_action_grants WHERE "UserId" = {actor} AND "RevokedAt" IS NULL ORDER BY "Id" FOR SHARE;
            SELECT "Id" FROM procurement.project_creation_grants WHERE "UserId" = {actor} AND "RevokedAt" IS NULL ORDER BY "Id" FOR SHARE;
            """, ct);
    }

    private static bool IsWriteConflict(Exception exception)
    {
        // Npgsql's non-retrying EF execution strategy can wrap a transient database error.
        var cause = exception is InvalidOperationException { InnerException: not null } wrapped ? wrapped.InnerException : exception;
        var databaseError = cause is DbUpdateException update ? update.InnerException : cause;
        return databaseError is PostgresException { SqlState: "40001" or "40P01" or "23505" };
    }

    internal static IResult Problem(HttpContext http, int status, string code) => Results.Problem(statusCode: status,
        title: status == 412 ? "Phiên bản hồ sơ đã thay đổi" : "Không thể thực hiện thao tác mua hàng",
        extensions: new Dictionary<string, object?> { ["code"] = code, ["correlationId"] = http.TraceIdentifier });
}
