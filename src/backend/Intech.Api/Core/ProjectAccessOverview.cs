using System.Security.Cryptography;
using System.Text;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

/// <summary>Project-centred view of Procurement rights and group assignment of existing scoped roles.</summary>
internal static class ProjectAccessOverview
{
    internal sealed record BulkInput(Guid RoleId, Guid[] ProjectIds, Guid[] UserIds, string? PreviewToken = null, bool AllProjects = false);
    private const int MaxProjects = 50, MaxUsers = 50;

    internal static void MapProjectAccess(this RouteGroupBuilder core, bool procurementEnabled)
    {
        if (!procurementEnabled) return;
        var group = core.MapGroup("/project-access").RequireAuthorization();
        group.MapGet("", Overview);
        group.MapPost("/preview", async (BulkInput input, FoundationDbContext db, ProcurementDbContext procurement, HttpContext http,
            TimeProvider clock, CancellationToken ct) =>
        {
            Demand(CorePolicy.FullAuthority(await Current(db, http)));
            var plan = await Plan(input, db, procurement, clock.GetUtcNow(), ct);
            return Results.Ok(new { plan.Token, Added = plan.Rows.Count(row => row.State == "new"), Existing = plan.Rows.Count(row => row.State == "existing"),
                Blocked = plan.Rows.Count(row => row.State == "blocked"), Items = plan.Rows });
        }).RequireAuthorization("Admin");
        group.MapPost("/assign", Assign).RequireAuthorization("Admin");
    }

    private static async Task<IResult> Overview(FoundationDbContext db, ProcurementDbContext procurement, ProcurementAccess access,
        HttpContext http, TimeProvider clock, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var full = CorePolicy.FullAuthority(actor);
        var managed = await access.ProjectIds(http.User, ProcurementAction.ProjectAccessManage, ct);
        Demand(full || managed.Length > 0);
        var now = clock.GetUtcNow();
        var projects = await procurement.Set<Project>().AsNoTracking().Where(row => full || managed.Contains(row.Id))
            .OrderBy(row => row.ArchivedAt != null).ThenBy(row => row.Code).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Code, row.Name, row.CompanyId, row.BusinessUnitId, row.ArchivedAt }).ToArrayAsync(ct);
        var ids = projects.Select(row => row.Id).ToArray();
        var grants = await procurement.Set<ProcurementProjectGrant>().AsNoTracking()
            .Where(row => ids.Contains(row.ProjectId) && row.RevokedAt == null && row.GrantedAt <= now)
            .Select(row => new { row.ProjectId, row.UserId, row.Action, row.Reach, row.GrantedBy }).ToArrayAsync(ct);
        var assigned = await (from assignment in db.ScopedRoleAssignments
                              join role in db.ScopedRoles on assignment.RoleId equals role.Id
                              where (ids.Contains(assignment.ScopeId) || assignment.ScopeId == ProcurementAccess.AllProjects) && role.Module == ProcurementAccess.RoleModule && role.ScopeKind == ProcurementAccess.RoleScope
                              select new { assignment.Id, assignment.ScopeId, assignment.UserId, RoleId = role.Id, role.Name, role.Active, role.Permissions })
            .ToArrayAsync(ct);
        var people = grants.Select(row => row.UserId).Concat(assigned.Select(row => row.UserId)).Distinct().ToArray();
        var users = await Directory(db).Where(row => people.Contains(row.Id))
            .Select(row => new { row.Id, row.Username, row.DisplayName, row.Role, row.Active, row.LockedUntil }).ToDictionaryAsync(row => row.Id, ct);
        var enrolled = (await ProcurementAccess.CurrentEnrollments(procurement, now).Where(row => people.Contains(row.UserId))
            .Select(row => row.UserId).ToArrayAsync(ct)).ToHashSet();
        // A grant only takes effect while the account still belongs to the project's company and unit.
        var memberships = (await db.Memberships.Where(row => people.Contains(row.UserId))
            .Select(row => new { row.UserId, row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct)).ToLookup(row => row.UserId);
        var companies = await db.Companies.ToDictionaryAsync(row => row.Id, row => new { row.Name, row.Active }, ct);
        var units = await db.BusinessUnits.ToDictionaryAsync(row => row.Id, row => new { row.Name, row.Active }, ct);
        var labels = await Procurement.ProcurementEmployees.RoleLabels(db, people, ct);
        var keys = ProcurementPermissions.Catalog.ToDictionary(row => row.Action, row => row.Key);
        var byProject = grants.Where(row => keys.ContainsKey(row.Action)).ToLookup(row => row.ProjectId);
        var rolesByProject = assigned.ToLookup(row => row.ScopeId);
        return Results.Ok(new
        {
            Editable = full,
            Directors = await Directory(db).Where(row => row.Active && row.Role == "director").OrderBy(row => row.DisplayName).Select(row => row.DisplayName).ToArrayAsync(ct),
            Permissions = ProcurementPermissions.Catalog.Select(row => new { row.Key, row.Meaning }),
            Everywhere = rolesByProject[ProcurementAccess.AllProjects].Where(row => users.ContainsKey(row.UserId)).Select(row => new
            {
                row.Id, row.UserId, users[row.UserId].DisplayName, users[row.UserId].Username, row.RoleId, row.Name, row.Active,
                Effective = row.Active && users[row.UserId].Active && enrolled.Contains(row.UserId)
            }).OrderBy(row => row.DisplayName, StringComparer.CurrentCulture),
            Projects = projects.Select(project =>
            {
                var direct = byProject[project.Id].ToLookup(row => row.UserId);
                var roles = rolesByProject[project.Id].Concat(rolesByProject[ProcurementAccess.AllProjects]).ToLookup(row => row.UserId);
                var organizationActive = companies.GetValueOrDefault(project.CompanyId)?.Active == true
                    && (project.BusinessUnitId is not Guid unitId || units.GetValueOrDefault(unitId)?.Active == true);
                return new
                {
                    project.Id, project.Code, project.Name, Archived = project.ArchivedAt != null, OrganizationActive = organizationActive,
                    project.CompanyId, project.BusinessUnitId, Company = companies.GetValueOrDefault(project.CompanyId)?.Name,
                    Unit = project.BusinessUnitId is Guid unit ? units.GetValueOrDefault(unit)?.Name : null,
                    People = direct.Select(row => row.Key).Union(roles.Select(row => row.Key)).Where(users.ContainsKey).Select(id =>
                    {
                        var user = users[id];
                        var inScope = memberships[id].Any(row => row.CompanyId == project.CompanyId
                            && (row.BusinessUnitId == null || row.BusinessUnitId == project.BusinessUnitId));
                        var everywhere = roles[id].Any(row => row.Active && row.ScopeId == ProcurementAccess.AllProjects);
                        var rolePermissions = roles[id].Where(row => row.Active && (inScope || row.ScopeId == ProcurementAccess.AllProjects)).SelectMany(row => row.Permissions);
                        return new
                        {
                            user.Id, user.Username, user.DisplayName, CoreRole = user.Role, LegacyRole = labels.GetValueOrDefault(id), user.Active,
                            Effective = user.Active && enrolled.Contains(id) && (inScope || everywhere) && organizationActive && project.ArchivedAt == null,
                            Blocked = !user.Active ? "account_inactive" : !enrolled.Contains(id) ? "not_enrolled" : !inScope && !everywhere ? "outside_scope"
                                : !organizationActive ? "organization_inactive" : project.ArchivedAt != null ? "project_archived" : null,
                            Roles = roles[id].Select(row => new { row.Id, row.RoleId, row.Name, row.Active, AllProjects = row.ScopeId == ProcurementAccess.AllProjects }),
                            Direct = direct[id].Select(row => new { Key = keys[row.Action], Reach = row.Reach.ToString(),
                                Source = row.GrantedBy == ProcurementEnrollment.LegacyImportIssuer ? "legacy" : "direct" }),
                            Permissions = (inScope || !everywhere ? direct[id].Select(row => keys[row.Action]) : []).Concat(rolePermissions).Distinct().Order(StringComparer.Ordinal)
                        };
                    }).OrderBy(row => row.DisplayName, StringComparer.CurrentCulture)
                };
            })
        });
    }

    private static async Task<IResult> Assign(BulkInput input, FoundationDbContext db, ProcurementDbContext procurement, HttpContext http,
        TimeProvider clock, CancellationToken ct)
    {
        var actor = await Current(db, http);
        Demand(CorePolicy.FullAuthority(actor));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow();
        var plan = await Plan(input, db, procurement, now, ct);
        if (string.IsNullOrEmpty(input.PreviewToken) || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(plan.Token), Encoding.UTF8.GetBytes(input.PreviewToken)))
            throw new CoreFault(412, "Quyền đã thay đổi sau khi xem trước; hãy xem trước lại");
        var added = plan.Rows.Where(row => row.State == "new").ToArray();
        if (added.Length == 0) throw new CoreFault(400, "Không có quyền mới để cấp");
        foreach (var row in added)
            db.ScopedRoleAssignments.Add(new ErpScopedRoleAssignment { RoleId = input.RoleId, ScopeId = row.ProjectId, UserId = row.UserId, GrantedBy = actor.Id, GrantedAt = now });
        foreach (var group in added.GroupBy(row => row.UserId))
        {
            db.Entry(plan.Users[group.Key]).Property(row => row.UpdatedAt).IsModified = true;
            foreach (var row in group)
                Audit(db, http, "identity.scoped_role_assigned", "user", row.UserId, company: row.CompanyId,
                    details: new { input.RoleId, ScopeId = row.ProjectId, plan.Permissions, Bulk = true });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(new { Added = added.Length, Skipped = plan.Rows.Length - added.Length });
    }

    private sealed record PlanRow(Guid ProjectId, string Project, Guid UserId, string User, string State, string? Reason, string[] AddedPermissions,
        [property: System.Text.Json.Serialization.JsonIgnore] Guid? CompanyId);
    private sealed record PlanResult(string Token, PlanRow[] Rows, string[] Permissions, Dictionary<Guid, CoreUser> Users);

    private static async Task<PlanResult> Plan(BulkInput input, FoundationDbContext db, ProcurementDbContext procurement, DateTimeOffset now, CancellationToken ct)
    {
        if (input.ProjectIds is null || (input.AllProjects ? input.ProjectIds.Length > 0 : input.ProjectIds is not { Length: > 0 and <= MaxProjects }) || input.UserIds is not { Length: > 0 and <= MaxUsers }
            || input.ProjectIds.Distinct().Count() != input.ProjectIds.Length || input.UserIds.Distinct().Count() != input.UserIds.Length)
            throw new CoreFault(400, $"Chọn từ 1 đến {MaxProjects} dự án và từ 1 đến {MaxUsers} nhân viên");
        var role = await db.ScopedRoles.SingleOrDefaultAsync(row => row.Id == input.RoleId && row.Active
            && row.Module == ProcurementAccess.RoleModule && row.ScopeKind == ProcurementAccess.RoleScope, ct)
            ?? throw new CoreFault(404, "Không tìm thấy vai trò đang hoạt động");
        var projects = await procurement.Set<Project>().AsNoTracking().Where(row => input.ProjectIds.Contains(row.Id) && row.ArchivedAt == null)
            .OrderBy(row => row.Code).ThenBy(row => row.Id).ToArrayAsync(ct);
        var users = await Directory(db).Where(row => input.UserIds.Contains(row.Id)).OrderBy(row => row.DisplayName).ThenBy(row => row.Id).ToArrayAsync(ct);
        if (projects.Length != input.ProjectIds.Length || users.Length != input.UserIds.Length)
            throw new CoreFault(404, "Dự án hoặc nhân viên đã chọn không còn khả dụng");
        var enrolled = (await ProcurementAccess.CurrentEnrollments(procurement, now).Where(row => input.UserIds.Contains(row.UserId))
            .Select(row => row.UserId).ToArrayAsync(ct)).ToHashSet();
        var memberships = (await db.Memberships.Where(row => input.UserIds.Contains(row.UserId)
                && db.Companies.Any(company => company.Id == row.CompanyId && company.Active)
                && (row.BusinessUnitId == null || db.BusinessUnits.Any(unit => unit.Id == row.BusinessUnitId && unit.Active)))
            .ToArrayAsync(ct)).ToLookup(row => row.UserId);
        var activeCompanies = (await db.Companies.Where(row => row.Active).Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        var activeUnits = (await db.BusinessUnits.Where(row => row.Active).Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        var assigned = await (from assignment in db.ScopedRoleAssignments
                              join owned in db.ScopedRoles on assignment.RoleId equals owned.Id
                              where input.UserIds.Contains(assignment.UserId) && (input.ProjectIds.Contains(assignment.ScopeId) || assignment.ScopeId == ProcurementAccess.AllProjects)
                              select new { assignment.UserId, assignment.ScopeId, assignment.RoleId, owned.Active, owned.Permissions }).ToArrayAsync(ct);
        var direct = await procurement.Set<ProcurementProjectGrant>().AsNoTracking().Where(row => input.UserIds.Contains(row.UserId)
                && input.ProjectIds.Contains(row.ProjectId) && row.RevokedAt == null && row.GrantedAt <= now && row.Reach == ProcurementReach.Project)
            .Select(row => new { row.UserId, row.ProjectId, row.Action }).ToArrayAsync(ct);
        var keys = ProcurementPermissions.Catalog.ToDictionary(row => row.Action, row => row.Key);
        var rows = (from project in projects
                    from user in users
                    let current = assigned.Where(row => row.UserId == user.Id && row.ScopeId == project.Id).ToArray()
                    let everywhere = assigned.Where(row => row.UserId == user.Id && row.ScopeId == ProcurementAccess.AllProjects)
                    let reason = user.Role == "director" ? "director_has_full_access" : !user.Active ? "account_inactive"
                        : !enrolled.Contains(user.Id) ? "not_enrolled"
                        : !activeCompanies.Contains(project.CompanyId) || project.BusinessUnitId is Guid unit && !activeUnits.Contains(unit) ? "organization_inactive"
                        : !memberships[user.Id].Any(row => row.CompanyId == project.CompanyId && (row.BusinessUnitId == null || row.BusinessUnitId == project.BusinessUnitId)) ? "outside_scope" : null
                    let state = current.Any(row => row.RoleId == role.Id) ? "existing" : reason is null ? "new" : "blocked"
                    let held = current.Concat(everywhere).Where(row => row.Active).SelectMany(row => row.Permissions)
                        .Concat(direct.Where(row => row.UserId == user.Id && row.ProjectId == project.Id && keys.ContainsKey(row.Action)).Select(row => keys[row.Action])).ToHashSet()
                    select new PlanRow(project.Id, $"{project.Code} · {project.Name}", user.Id, user.DisplayName, state, state == "blocked" ? reason : null,
                        state == "new" ? role.Permissions.Where(key => !held.Contains(key)).ToArray() : [], project.CompanyId)).ToArray();
        if (input.AllProjects)
            rows = users.Select(user =>
            {
                var current = assigned.Where(row => row.UserId == user.Id && row.ScopeId == ProcurementAccess.AllProjects).ToArray();
                var reason = user.Role == "director" ? "director_has_full_access" : !user.Active ? "account_inactive"
                    : !enrolled.Contains(user.Id) ? "not_enrolled" : null;
                var state = current.Any(row => row.RoleId == role.Id) ? "existing" : reason is null ? "new" : "blocked";
                var held = current.Where(row => row.Active).SelectMany(row => row.Permissions).ToHashSet();
                return new PlanRow(ProcurementAccess.AllProjects, "Mọi dự án của mọi công ty", user.Id, user.DisplayName, state,
                    state == "blocked" ? reason : null, state == "new" ? role.Permissions.Where(key => !held.Contains(key)).ToArray() : [], null);
            }).ToArray();
        var material = string.Join('\n', rows.Select(row => $"{row.ProjectId:N}|{row.UserId:N}|{row.State}|{string.Join(',', row.AddedPermissions)}")
            .Prepend($"{role.Id:N}|{role.Version}"));
        return new(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material))), rows, role.Permissions, users.ToDictionary(row => row.Id));
    }
}
