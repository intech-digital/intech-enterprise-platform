using System.Text.Json;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementEmployees
{
    private const string LegacyProfile = "identity.legacy_procurement_profile";

    internal static void MapEmployees(this RouteGroupBuilder group) =>
        group.MapGet("/employees", List).RequireAuthorization("Admin");

    internal static async Task<string?> RoleLabel(FoundationDbContext core, Guid employee, CancellationToken ct)
    {
        var details = await Profiles(core).Where(row => row.ResourceId == employee)
            .Select(row => row.Details).FirstOrDefaultAsync(ct);
        return details is null ? null : ReadRoleLabel(details);
    }

    internal static async Task<Dictionary<Guid, string?>> RoleLabels(FoundationDbContext core, Guid[] ids, CancellationToken ct)
    {
        var rows = await Profiles(core).Where(row => ids.Contains(row.ResourceId!.Value))
            .Select(row => new { Id = row.ResourceId!.Value, row.Details }).ToArrayAsync(ct);
        return rows.DistinctBy(row => row.Id).ToDictionary(row => row.Id, row => ReadRoleLabel(row.Details));
    }

    private static IOrderedQueryable<AuditEvent> Profiles(FoundationDbContext core) => core.AuditEvents.Where(row => row.Action == LegacyProfile
        && row.ResourceType == "user" && row.Outcome == "success" && row.ResourceId != null)
        .OrderByDescending(row => row.At).ThenByDescending(row => row.Id);

    private static async Task<IResult> List(HttpContext http, FoundationDbContext core, ProcurementDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        var actor = await CoreAuthEndpoints.Current(core, http);
        var actorScopes = await CoreAdminEndpoints.Grants(core, actor.Id);
        var now = clock.GetUtcNow();
        var enrolled = (await db.Set<ProcurementEnrollment>().Where(row => row.RevokedAt == null && row.GrantedAt <= now)
            .Select(row => row.UserId).ToArrayAsync(ct)).ToHashSet();
        var profiles = await Profiles(core)
            .Select(row => new { Id = row.ResourceId!.Value, row.Details }).ToArrayAsync(ct);
        var roles = profiles.DistinctBy(row => row.Id).ToDictionary(row => row.Id, row => ReadRoleLabel(row.Details));
        var userIds = enrolled.Concat(roles.Keys).Distinct().ToArray();
        var accounts = await CoreAdminEndpoints.Directory(core).Where(user => userIds.Contains(user.Id)).OrderBy(user => user.Username)
            .Select(user => new { user.Id, user.Username, user.DisplayName, user.Role, user.Active, user.LockedUntil,
                user.MustChangePassword, HasCredential = core.Credentials.Any(row => row.UserId == user.Id) }).ToArrayAsync(ct);
        var scopes = await (from member in core.Memberships
                            join company in core.Companies on member.CompanyId equals company.Id
                            join unit in core.BusinessUnits on member.BusinessUnitId equals unit.Id into units
                            from unit in units.DefaultIfEmpty()
                            where userIds.Contains(member.UserId) && company.Active && (unit == null || unit.Active)
                            orderby company.Name, unit.Name
                            select new { member.UserId, member.CompanyId, member.BusinessUnitId, Company = company.Name,
                                Unit = unit == null ? null : unit.Name }).ToArrayAsync(ct);
        var perUser = scopes.ToLookup(row => row.UserId);
        var projectScopes = await (from grant in db.Set<ProcurementProjectGrant>()
                                   join project in db.Set<Project>() on grant.ProjectId equals project.Id
                                   where userIds.Contains(grant.UserId) && grant.Action == ProcurementAction.ProjectRead
                                       && grant.Reach == ProcurementReach.Project && grant.RevokedAt == null && grant.GrantedAt <= now
                                       && project.ArchivedAt == null && grant.CompanyId == project.CompanyId
                                       && grant.BusinessUnitId == project.BusinessUnitId
                                   select new { grant.UserId, project.Id, project.CompanyId, project.BusinessUnitId }).ToArrayAsync(ct);
        var projectsByUser = projectScopes.ToLookup(row => row.UserId);
        return Results.Ok(accounts.Where(user => actor.Role == "director" || user.Role != "director" && perUser[user.Id].Any()
                && perUser[user.Id].All(scope => CorePolicy.InScope(actor, actorScopes, scope.CompanyId, scope.BusinessUnitId)))
            .Select(user => new
            {
                user.Id, user.Username, user.DisplayName, CoreRole = user.Role, ProcurementRole = roles.GetValueOrDefault(user.Id),
                CanEdit = actor.Id != user.Id && (actor.Role == "director" || user.Role is not ("admin" or "director")),
                user.Active, Locked = user.LockedUntil > now, Enrolled = enrolled.Contains(user.Id), user.HasCredential,
                MustChangePassword = user.HasCredential && user.MustChangePassword,
                ProjectCount = user.Active && !user.MustChangePassword && enrolled.Contains(user.Id)
                    ? projectsByUser[user.Id].Count(project => perUser[user.Id].Any(scope => scope.CompanyId == project.CompanyId
                        && (scope.BusinessUnitId == null || scope.BusinessUnitId == project.BusinessUnitId))) : 0,
                Scopes = perUser[user.Id].Select(row => new { row.Company, row.Unit })
            }));
    }

    private static string? ReadRoleLabel(string details)
    {
        using var json = JsonDocument.Parse(details);
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("label", out var label)
            && label.ValueKind == JsonValueKind.String ? label.GetString() : null;
    }
}
