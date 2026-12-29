using Intech.BuildingBlocks;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

internal static class AccountProcurementAccess
{
    internal static async Task<IResult> Read(Guid id, HttpContext http, FoundationDbContext core, ProcurementDbContext db,
        ProcurementAccess access, IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        var actor = await Current(core, http);
        var target = await DirectoryAccount(core, id);
        var assignedMemberships = await core.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct);
        Demand(VisibleUser(actor, target, await Grants(core, actor.Id), assignedMemberships));
        var membership = await Grants(core, id);
        if (!configuration.GetValue<bool>("Procurement:AccessEnabled")) return Results.NotFound();

        var actorActions = (await access.WorkspaceActions(actor.Id, ct)).Where(row => row.Reach == ProcurementReach.Project)
            .ToLookup(row => row.ProjectId, row => row.Action);
        var allowed = actorActions.Where(group => group.Contains(ProcurementAction.ProjectRead) || group.Contains(ProcurementAction.ProjectAccessManage))
            .Select(group => group.Key).ToArray();
        var projects = await db.Set<Project>().AsNoTracking().Where(row => allowed.Contains(row.Id) && row.ArchivedAt == null)
            .OrderBy(row => row.Code).ThenBy(row => row.Id).ToArrayAsync(ct);
        var companyIds = projects.Select(project => project.CompanyId).Distinct().ToArray();
        var unitIds = projects.Select(project => project.BusinessUnitId).OfType<Guid>().Distinct().ToArray();
        var companies = await core.Companies.Where(row => companyIds.Contains(row.Id) && row.Active).ToDictionaryAsync(row => row.Id, ct);
        var units = await core.BusinessUnits.Where(row => unitIds.Contains(row.Id) && row.Active).ToDictionaryAsync(row => row.Id, ct);
        var now = clock.GetUtcNow();
        var enrollment = await db.Set<ProcurementEnrollment>().AsNoTracking().SingleOrDefaultAsync(row => row.UserId == id, ct);
        var enrolled = enrollment is { RevokedAt: null } && enrollment.GrantedAt <= now;
        var effective = (await access.WorkspaceActions(id, ct)).ToHashSet();
        var assigned = (await db.Set<ProcurementProjectGrant>().AsNoTracking().Where(row => row.UserId == id && allowed.Contains(row.ProjectId)
            && row.RevokedAt == null).ToArrayAsync(ct)).ToLookup(row => row.ProjectId);
        var catalog = ProcurementPermissions.Catalog.ToDictionary(row => row.Action);
        var entries = projects.Where(project => companies.ContainsKey(project.CompanyId)
                && (project.BusinessUnitId is null || units.GetValueOrDefault(project.BusinessUnitId.Value)?.CompanyId == project.CompanyId))
            .Select(project =>
            {
                var rights = actorActions[project.Id].ToHashSet();
                var manage = actor.Id != id && rights.Contains(ProcurementAction.ProjectAccessManage);
                var member = membership.Any(scope => scope.CompanyId == project.CompanyId
                    && (scope.BusinessUnitId is null || scope.BusinessUnitId == project.BusinessUnitId));
                var grants = assigned[project.Id].Where(row => row.CompanyId == project.CompanyId && row.BusinessUnitId == project.BusinessUnitId
                    && catalog.ContainsKey(row.Action) && (row.GrantedAt <= now || manage)).Select(row => new
                {
                    row.Id, row.Version, catalog[row.Action].Key, catalog[row.Action].Meaning, Reach = row.Reach.ToString(),
                    Effective = effective.Contains(new(project.Id, row.Action, ProcurementAccess.EffectiveReach(row.Action, row.Reach))),
                    Source = row.GrantedBy == ProcurementEnrollment.LegacyImportIssuer ? "legacy" : "direct",
                    CanRevoke = manage && rights.Contains(row.Action) && row.Action != ProcurementAction.ProjectAccessManage
                }).ToArray();
                var permissions = manage && member && target.Active && enrolled ? rights.Where(action => action != ProcurementAction.ProjectAccessManage
                    && catalog.ContainsKey(action) && !grants.Any(row => row.Key == catalog[action].Key && row.Reach == nameof(ProcurementReach.Project)))
                    .Select(action => catalog[action].Key).ToArray() : [];
                return new { project.Id, project.Code, project.Name, Company = companies[project.CompanyId].Name,
                    Unit = project.BusinessUnitId is Guid unit ? units[unit].Name : null, Grants = grants, Permissions = permissions,
                    CanEnroll = manage && member && target.Active && enrollment is null && http.User.IsInRole("director") };
            }).Where(project => project.Grants.Length != 0 || project.Permissions.Length != 0 || project.CanEnroll).ToArray();
        return Results.Ok(new { Enrolled = enrolled, Revoked = enrollment?.RevokedAt != null, Projects = entries,
            Permissions = ProcurementPermissions.Catalog.Select(row => new { row.Key, row.Meaning }) });
    }
}
