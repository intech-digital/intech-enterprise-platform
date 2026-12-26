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
    private static readonly string[] SalesRoles = ["viewer", "sale", "manager", "admin"];
    internal sealed record SalesInput(bool Enabled, string Role, GrantInput[] Scopes);

    internal static void MapAccountAdministration(this RouteGroupBuilder core)
    {
        core.MapGet("/account-directory", List).RequireAuthorization("Admin");
        core.MapGet("/account-directory/options", Options).RequireAuthorization("Admin");
        core.MapGet("/users/{id:guid}/account-details", Details).RequireAuthorization("Admin");
        core.MapGet("/users/{id:guid}/procurement-access", AccountProcurementAccess.Read).RequireAuthorization("Admin");
        core.MapPut("/users/{id:guid}/sales-access", UpdateSales).RequireAuthorization("Admin");
        core.MapPost("/users/{id:guid}/revoke-sessions", RevokeSessions).RequireAuthorization("Admin");
    }

    private static IResult Options(HttpContext http) => Results.Ok(new
    {
        CoreRoles = CorePolicy.Roles.Where(role => http.User.IsInRole("director") || role is not ("director" or "admin")),
        SalesRoles
    });

    private static async Task<IResult> List(HttpContext http, FoundationDbContext db, ProcurementDbContext procurement,
        IConfiguration config, TimeProvider clock, CancellationToken ct)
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
        var procurementOn = config.GetValue<bool>("Procurement:AccessEnabled");
        var enrollments = procurementOn ? await procurement.Set<ProcurementEnrollment>().Where(row => ids.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, ct) : [];
        var sales = await db.SalesAccess.Where(row => ids.Contains(row.UserId)).ToDictionaryAsync(row => row.UserId, ct);
        var salesIds = (await db.SalesScopes.Where(scope => ids.Contains(scope.UserId)
                && db.Companies.Any(company => company.Id == scope.CompanyId && company.Active)
                && (scope.BusinessUnitId == null || db.BusinessUnits.Any(unit => unit.Id == scope.BusinessUnitId && unit.Active)))
            .Select(row => row.UserId).Distinct().ToArrayAsync(ct)).ToHashSet();
        return Results.Ok(visible.Select(row =>
        {
            var access = sales.GetValueOrDefault(row.Id);
            var purchase = enrollments.GetValueOrDefault(row.Id);
            var linkedSales = linkedSalesIds.Contains(row.Id) || aliases[row.Id].Any(a => a.Source == "sales");
            var linkedPurchase = roles.ContainsKey(row.Id) || aliases[row.Id].Any(a => a.Source == "procurement");
            var hasPassword = credentials.Contains(row.Id);
            return new
            {
                row.Id, row.Username, row.DisplayName, row.Role, row.Active, row.MustChangePassword, row.Version,
                Locked = row.LockedUntil > now, HasCredential = hasPassword,
                Position = profiles.GetValueOrDefault(row.Id)?.Position,
                EmployeeCode = profiles.GetValueOrDefault(row.Id)?.EmployeeCode,
                Memberships = all[row.Id].Select(m => new { m.CompanyId, m.BusinessUnitId,
                    Company = names.GetValueOrDefault(m.CompanyId), Unit = m.BusinessUnitId is Guid unit ? units.GetValueOrDefault(unit) : null }),
                Sales = access is null ? purchase?.ProcurementOnly != true && (row.Role == "director" || all[row.Id].Any()) : access.Enabled && salesIds.Contains(row.Id),
                Procurement = purchase is { RevokedAt: null } && purchase.GrantedAt <= now,
                SalesRole = access?.Role ?? (purchase?.ProcurementOnly == true ? null : row.Role),
                ProcurementRole = roles.GetValueOrDefault(row.Id),
                LinkedSales = linkedSales, LinkedProcurement = linkedPurchase,
                CanEdit = CorePolicy.CanManage(actor, row)
            };
        }));
    }

    private static async Task<IResult> Details(Guid id, HttpContext http, FoundationDbContext db, ProcurementAccess procurement,
        IConfiguration config, CancellationToken ct)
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
            !config.GetValue<bool>("Procurement:AccessEnabled") || !await procurement.IsProcurementOnly(id, ct), ct);
        var scope = effectiveSales?.Grants.FirstOrDefault();
        var salesSummary = effectiveSales is null ? null : new { effectiveSales.User.Role,
            Source = sales is null ? "core" : "direct",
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
                                    "sessions_revoked", "identity.sales_access_updated" }.Contains(change.Action)
                            orderby change.At descending, change.Id descending
                            select new { change.Action, change.At, Actor = user == null ? null : user.DisplayName,
                                Details = actor.Role == "director" && change.Action == "identity.sales_access_updated" ? change.Details : null })
            .Take(30).ToArrayAsync(ct);
        return Results.Ok(new { user = UserView(target), memberships = membership.Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)),
            profile, links, events, sales = sales is null ? null : new { sales.Enabled, sales.Role, Scopes = scopes }, salesSummary, redactSales,
            Locked = target.LockedUntil > DateTimeOffset.UtcNow,
            CanEdit = CorePolicy.CanManage(actor, target), CanManageSales = actor.Role == "director" && CorePolicy.CanManage(actor, target),
            ProcurementRole = await ProcurementEmployees.RoleLabel(db, id, ct) });
    }

    private static async Task<IResult> UpdateSales(Guid id, SalesInput input, HttpContext http, FoundationDbContext db, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        Demand(actor.Role == "director" && CorePolicy.CanManage(actor, target));
        Match(http, target.Version);
        if (!SalesRoles.Contains(input.Role) || input.Scopes is null
            || input.Scopes.Length > 50 || input.Enabled && input.Scopes.Length == 0 || input.Scopes.Any(row => row is null)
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
}
