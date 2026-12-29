using System.Text.Json;
using Intech.Api.Procurement;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Intech.Sales.Application;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

internal static class AccountAdministration
{
    internal sealed record SalesInput(bool Enabled, string Role, GrantInput[] Scopes);

    internal static void MapAccountAdministration(this RouteGroupBuilder core, bool enforceProcurementIsolation, bool procurementEnabled)
    {
        core.MapGet("/account-directory", (HttpContext http, FoundationDbContext db, IEnumerable<ErpModule> modules,
            TimeProvider clock, CancellationToken ct) => List(http, db, modules, clock, enforceProcurementIsolation, procurementEnabled, ct))
            .RequireAuthorization("Admin");
        core.MapGet("/account-directory/options", Options).RequireAuthorization("Admin");
        core.MapGet("/administration/modules", (IEnumerable<ErpModule> modules) => Results.Ok(new
        {
            CoreRoles = CorePolicy.Roles.Select(role => new ModuleRole(role, ErpModules.RoleName(role))),
            Modules = modules.Select(module => new { module.Application, Active = module.Enabled(procurementEnabled),
                module.Roles, module.Permissions, module.Scopes })
        })).RequireAuthorization("Admin");
        core.MapGet("/users/{id:guid}/account-details", (Guid id, HttpContext http, FoundationDbContext db,
            ProcurementAccess procurement, CancellationToken ct) => Details(id, http, db, procurement, enforceProcurementIsolation, ct))
            .RequireAuthorization("Admin");
        core.MapGet("/users/{id:guid}/procurement-access", AccountProcurementAccess.Read).RequireAuthorization("Admin");
        core.MapPut("/users/{id:guid}/sales-access", UpdateSales).RequireAuthorization("Admin");
        core.MapPost("/users/{id:guid}/revoke-sessions", RevokeSessions).RequireAuthorization("Admin");
        core.MapPost("/users/{id:guid}/login-lock", SetLoginLock).RequireAuthorization("Admin");
    }

    private static IResult Options(HttpContext http) => Results.Ok(new
    {
        CoreRoles = CorePolicy.Roles.Where(role => http.User.IsInRole("director") || role is not ("director" or "admin")),
        ErpModules.SalesRoles
    });

    private static async Task<IResult> List(HttpContext http, FoundationDbContext db, IEnumerable<ErpModule> modules,
        TimeProvider clock, bool enforceProcurementIsolation, bool procurementEnabled, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var grants = await Grants(db, actor.Id);
        var users = await Directory(db).AsNoTracking().OrderBy(row => row.DisplayName).ThenBy(row => row.Id).ToArrayAsync(ct);
        var all = (await db.Memberships.AsNoTracking().ToArrayAsync(ct)).ToLookup(row => row.UserId);
        var visible = users.Where(row => VisibleUser(actor, row, grants, all[row.Id])).ToArray();
        var ids = visible.Select(row => row.Id).ToArray();
        var names = await db.Companies.ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var units = await db.BusinessUnits.ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var profiles = await db.EmployeeProfiles.Where(row => ids.Contains(row.UserId)).ToDictionaryAsync(row => row.UserId, ct);
        var companyGrants = grants.Where(row => row.BusinessUnitId is null).Select(row => row.CompanyId).ToArray();
        var affiliations = (await (from row in db.EmployeeAffiliations
            join department in db.OrganizationEntries on row.DepartmentId equals (Guid?)department.Id into departments
            from department in departments.DefaultIfEmpty()
            join position in db.OrganizationEntries on row.PositionId equals (Guid?)position.Id into positions
            from position in positions.DefaultIfEmpty()
            where ids.Contains(row.UserId) && (actor.Role == "director" || companyGrants.Contains(row.CompanyId))
            select new { row.UserId, row.CompanyId, row.DepartmentId, row.PositionId,
                Department = department == null ? null : department.Name, Position = position == null ? null : position.Name }).ToArrayAsync(ct))
            .ToLookup(row => row.UserId);
        var now = clock.GetUtcNow();
        var credentials = (await db.Credentials.Where(row => ids.Contains(row.UserId)).Select(row => row.UserId)
            .Union(db.LegacyLogins.Where(row => ids.Contains(row.UserId) && row.Verifier != null && row.ExpiresAt > now).Select(row => row.UserId))
            .ToArrayAsync(ct)).ToHashSet();
        var aliases = (await db.LegacyLogins.Where(row => ids.Contains(row.UserId))
            .Select(row => new { row.UserId, row.Source }).ToArrayAsync(ct)).ToLookup(row => row.UserId);
        var linkedSalesIds = (await db.AuditEvents.Where(row => row.Action == "identity.legacy_sales_reference_linked"
                && row.ResourceType == "user" && row.Outcome == "success" && row.ResourceId.HasValue && ids.Contains(row.ResourceId.Value))
            .Select(row => row.ResourceId!.Value).Distinct().ToArrayAsync(ct)).ToHashSet();
        var roles = await ProcurementEmployees.RoleLabels(db, ids, ct);
        var context = new ModuleDirectory(http, visible, enforceProcurementIsolation);
        var assignments = new Dictionary<string, IReadOnlyDictionary<Guid, ModuleAssignment>>();
        foreach (var module in modules.Where(module => module.Enabled(procurementEnabled)))
            assignments.Add(module.Application.Code, await module.Assignments(context, ct));
        return Results.Ok(visible.Select(row =>
        {
            var accountModules = assignments.Where(module => module.Value.ContainsKey(row.Id))
                .ToDictionary(module => module.Key, module => module.Value[row.Id]);
            var linkedSales = linkedSalesIds.Contains(row.Id) || aliases[row.Id].Any(a => a.Source == "sales");
            var linkedPurchase = roles.ContainsKey(row.Id) || aliases[row.Id].Any(a => a.Source == "procurement");
            var hasPassword = credentials.Contains(row.Id);
            return new
            {
                row.Id, row.Username, row.DisplayName, row.Role, row.Active, row.MustChangePassword, row.Version,
                Locked = row.LockedUntil > now, HasCredential = hasPassword,
                Position = profiles.GetValueOrDefault(row.Id)?.Position,
                EmployeeCode = profiles.GetValueOrDefault(row.Id)?.EmployeeCode,
                Email = profiles.GetValueOrDefault(row.Id)?.Email,
                Affiliations = affiliations[row.Id].Select(a => new { a.CompanyId, a.DepartmentId, a.PositionId, a.Department, a.Position }),
                Memberships = all[row.Id].Select(m => new { m.CompanyId, m.BusinessUnitId,
                    Company = names.GetValueOrDefault(m.CompanyId), Unit = m.BusinessUnitId is Guid unit ? units.GetValueOrDefault(unit) : null }),
                Modules = accountModules,
                Sales = accountModules.ContainsKey("sales"),
                Procurement = accountModules.ContainsKey("procurement"),
                SalesRole = accountModules.GetValueOrDefault("sales")?.Role,
                ProcurementRole = roles.GetValueOrDefault(row.Id),
                LinkedSales = linkedSales, LinkedProcurement = linkedPurchase,
                CanEdit = CorePolicy.CanManage(actor, row)
            };
        }));
    }

    private static async Task<IResult> Details(Guid id, HttpContext http, FoundationDbContext db, ProcurementAccess procurement,
        bool enforceProcurementIsolation, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        var actorGrants = await Grants(db, actor.Id);
        var membership = await db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct);
        Demand(VisibleUser(actor, target, actorGrants, membership));
        var scopes = await db.SalesScopes.Where(row => row.UserId == id).Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)).ToArrayAsync(ct);
        var mayViewSales = scopes.All(scope => CorePolicy.InScope(actor, actorGrants, scope.CompanyId, scope.BusinessUnitId));
        var sales = mayViewSales ? await db.SalesAccess.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == id, ct) : null;
        var redactSales = !mayViewSales || (sales is null && !membership.All(scope => CorePolicy.InScope(actor, actorGrants,
            scope.CompanyId, scope.BusinessUnitId)));
        var effectiveSales = redactSales ? null : await SalesIdentity.Resolve(db, target, http.TraceIdentifier,
            !enforceProcurementIsolation || !await procurement.IsProcurementOnly(id, ct), ct);
        var scope = effectiveSales?.Grants.FirstOrDefault();
        var salesSummary = effectiveSales is null ? null : new { effectiveSales.User.Role,
            Source = CorePolicy.FullAuthority(target) || sales is null ? "core" : "direct",
            Scope = effectiveSales.Grants.Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)),
            CompanyWide = effectiveSales.User.Role == "director",
            CanWriteOwned = CorePolicy.CanResource(effectiveSales.User, effectiveSales.Grants, scope?.CompanyId ?? id,
                scope?.BusinessUnitId, id, true),
            CanWriteOthers = CorePolicy.CanResource(effectiveSales.User, effectiveSales.Grants, scope?.CompanyId ?? id,
                scope?.BusinessUnitId, null, true) };
        var profile = await db.EmployeeProfiles.Where(row => row.UserId == id)
            .Select(row => new EmployeeProfileInput(row.EmployeeCode, row.Email, row.Phone, row.Position)).SingleOrDefaultAsync(ct);
        var links = await db.LegacyLogins.Where(row => row.UserId == id).Select(row => new { row.NormalizedUsername, row.Source }).ToArrayAsync(ct);
        var events = await (from change in db.AuditEvents
                            join user in db.Users on change.ActorId equals user.Id into authors
                            from user in authors.DefaultIfEmpty()
                            where change.ResourceType == "user" && change.ResourceId == id && change.Outcome == "success"
                                && new[] { "user_created", "user_updated", "password_reset", "password_changed",
                                    "sessions_revoked", "identity.login_locked", "identity.login_unlocked", "identity.sales_access_updated",
                                    "organization.affiliation_added", "organization.affiliation_removed", "identity.scoped_role_assigned",
                                    "identity.scoped_role_revoked" }.Contains(change.Action)
                            orderby change.At descending, change.Id descending
                            select new { change.Action, change.At, Actor = user == null ? null : user.DisplayName,
                                Details = actor.Role == "director" && new[] { "identity.sales_access_updated", "user_updated" }.Contains(change.Action) ? change.Details : null })
            .Take(30).ToArrayAsync(ct);
        return Results.Ok(new { user = UserView(target), memberships = membership.Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)),
            profile, links, events, sales = sales is null ? null : new { sales.Enabled, sales.Role, Scopes = scopes }, salesSummary, redactSales,
            Locked = target.LockedUntil > DateTimeOffset.UtcNow,
            CanEdit = CorePolicy.CanManage(actor, target), CanManageSales = actor.Role == "director" && target.Role != "director" && CorePolicy.CanManage(actor, target),
            ProcurementRole = await ProcurementEmployees.RoleLabel(db, id, ct) });
    }

    private static async Task<IResult> UpdateSales(Guid id, SalesInput input, HttpContext http, FoundationDbContext db, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        Demand(actor.Role == "director" && target.Role != "director" && CorePolicy.CanManage(actor, target));
        Match(http, target.Version);
        if (!ErpModules.SalesRoles.Contains(input.Role) || input.Scopes is null
            || input.Scopes.Length > 50 || input.Enabled && input.Role != "admin" && input.Scopes.Length == 0 || input.Scopes.Any(row => row is null)
            || input.Scopes.Distinct().Count() != input.Scopes.Length)
            throw new CoreFault(400, "Vai trò hoặc phạm vi Kinh doanh không hợp lệ");
        foreach (var scope in input.Scopes)
            if (!await db.Companies.AnyAsync(c => c.Id == scope.CompanyId && c.Active, ct)
                || scope.BusinessUnitId is Guid unit && !await db.BusinessUnits.AnyAsync(row =>
                    row.Id == unit && row.CompanyId == scope.CompanyId && row.Active, ct))
                throw new CoreFault(400, "Công ty hoặc đơn vị Kinh doanh không hợp lệ");
        var previous = await db.SalesScopes.Where(row => row.UserId == id).ToArrayAsync(ct);
        var access = await db.SalesAccess.SingleOrDefaultAsync(row => row.UserId == id, ct);
        var before = access is null ? null : new { access.Role, access.Enabled,
            Scopes = previous.Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)).ToArray() };
        if (access is null) { access = new SalesModuleAccess { UserId = id }; db.SalesAccess.Add(access); }
        access.Role = input.Role;
        access.Enabled = input.Enabled;
        foreach (var scope in previous.Where(row => !input.Scopes.Contains(new(row.CompanyId, row.BusinessUnitId))))
            db.SalesScopes.Remove(scope);
        foreach (var scope in input.Scopes.Where(row => !previous.Any(old => old.CompanyId == row.CompanyId && old.BusinessUnitId == row.BusinessUnitId)))
            db.SalesScopes.Add(new SalesModuleScope { UserId = id, CompanyId = scope.CompanyId, BusinessUnitId = scope.BusinessUnitId });
        if (!input.Enabled) await RetireLegacyVerifiers(db, id, ct);
        target.SessionVersion++;
        db.AuditEvents.Add(new AuditEvent { ActorId = actor.Id, ResourceId = id, ResourceType = "user",
            Action = "identity.sales_access_updated", CorrelationId = http.TraceIdentifier,
            Details = JsonSerializer.Serialize(new { Before = before, After = input }) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeSessions(Guid id, HttpContext http, FoundationDbContext db, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        Demand(CorePolicy.CanManage(actor, target) && VisibleUser(actor, target, await Grants(db, actor.Id),
            await db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct)));
        Match(http, target.Version);
        target.SessionVersion++;
        Audit(db, http, "sessions_revoked", "user", id);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    internal sealed record LoginLockInput(bool Locked);

    private static async Task<IResult> SetLoginLock(Guid id, LoginLockInput input, HttpContext http, FoundationDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71523219)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString("N")}, 7860202))", ct);
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        var memberships = await db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct);
        Demand(CorePolicy.CanManage(actor, target) && VisibleUser(actor, target, await Grants(db, actor.Id), memberships));
        Match(http, target.Version);
        var now = clock.GetUtcNow();
        if (input.Locked && target.Active && target.Role == "director") await RequireAnotherDirector(db, id, now, ct);
        if (input.Locked ? target.LockedUntil == DateTimeOffset.MaxValue : target.LockedUntil is null && target.FailedAttempts == 0)
            return Results.NoContent();
        var wasLocked = target.LockedUntil > now;
        target.LockedUntil = input.Locked ? DateTimeOffset.MaxValue : null;
        target.FailedAttempts = 0;
        target.SessionVersion++;
        Audit(db, http, input.Locked ? "identity.login_locked" : "identity.login_unlocked", "user", id,
            details: new { Before = new { Locked = wasLocked }, After = input });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
