using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementAdministration
{
    internal static void MapAdministration(this RouteGroupBuilder group)
    {
        group.MapGet("/access/matrix", Matrix);
        var grants = group.MapGroup("/projects/{projectId:guid}/access");
        grants.MapGet("", List);
        grants.MapPost("/accounts/{userId:guid}/enroll", (Guid projectId, Guid userId, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "access.enroll", userId, new { projectId, userId }, c => Administrator(c, projectId, userId), async c =>
            {
                await Member(c, projectId, userId);
                Require(!await c.Db.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == userId, c.Ct), "enrollment_history_exists", 409);
                c.Db.Add(new ProcurementEnrollment { UserId = userId, GrantedBy = c.UserId, GrantedAt = c.Now });
                return new(userId, Version: 0, State: "enrolled");
            }));
        grants.MapPost("/accounts/{userId:guid}/revoke", (Guid projectId, Guid userId, RevokeGrant input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "access.module_revoke", userId, new { projectId, userId, input }, c => Administrator(c, projectId, userId), async c =>
            {
                await Member(c, projectId, userId);
                var row = await c.Db.Set<ProcurementEnrollment>().SingleOrDefaultAsync(item => item.UserId == userId, c.Ct)
                    ?? throw new ProcurementCommandFault(404, "resource_not_found");
                Require(input.Confirm, "confirm_required");
                var caller = await c.Access.ProjectIds(c.Actor, ProcurementAction.ProjectAccessManage, c.Ct);
                Require(!await c.Db.Set<ProcurementProjectGrant>().AnyAsync(item => item.UserId == userId && item.RevokedAt == null
                    && !caller.Contains(item.ProjectId), c.Ct), "outside_managed_projects", 403);
                Require(!await c.Db.Set<ProjectCreationGrant>().AnyAsync(item => item.UserId == userId && item.RevokedAt == null, c.Ct),
                    "outside_managed_projects", 403);
                var version = c.Advance(row, input.ExpectedVersion);
                row.Revoke(c.UserId, c.Now);
                return new(userId, Version: version, State: "revoked");
            }));
        grants.MapPost("/grants/batch", (Guid projectId, BatchInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "access.batch", projectId, input, async c =>
            {
                Require(input.Targets is { Length: > 0 and <= 50 } && input.Targets.All(row => row != null)
                    && input.Targets.Select(row => row.UserId).Distinct().Count() == input.Targets.Length, "invalid_targets");
                foreach (var target in input.Targets!)
                    await GrantManager(c, projectId, target.UserId, input.Action);
            }, async c =>
            {
                Require(input.Confirm, "confirm_required");
                foreach (var target in input.Targets)
                {
                    if (!input.Revoke)
                    {
                        await Grant(c, projectId, target.UserId, input.Action);
                        continue;
                    }
                    var action = Permission(input.Action);
                    var grant = await c.Db.Set<ProcurementProjectGrant>().SingleOrDefaultAsync(row => row.ProjectId == projectId
                        && row.UserId == target.UserId && row.Action == action && row.Reach == ProcurementReach.Project
                        && row.RevokedAt == null && row.Id == target.GrantId, c.Ct);
                    Require(grant != null && target.Version.HasValue, "stale_version", 412);
                    c.Advance(grant!, target.Version!.Value);
                    grant!.Revoke(c.UserId, c.Now);
                }
                return new(projectId, State: input.Revoke ? "revoked" : "granted");
            }));
        grants.MapPost("/accounts/{userId:guid}/grants", (Guid projectId, Guid userId, GrantInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "access.grant", userId, new { projectId, input }, c => GrantManager(c, projectId, userId, input.Action), async c =>
            {
                return await Grant(c, projectId, userId, input.Action);
            }));
        grants.MapPut("/grants/{id:guid}/revoke", (Guid projectId, Guid id, RevokeGrant input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "access.grant_revoke", id, new { projectId, input },
            async c =>
            {
                await c.ProjectPermission(projectId, ProcurementAction.ProjectAccessManage);
                var row = await c.Db.Set<ProcurementProjectGrant>().SingleOrDefaultAsync(item => item.ProjectId == projectId && item.Id == id, c.Ct)
                    ?? throw new ProcurementCommandFault(404, "resource_not_found");
                Require(row.UserId != c.UserId && row.Action != ProcurementAction.ProjectAccessManage, "grant_not_delegable", 403);
                await c.ProjectPermission(projectId, row.Action);
            }, async c =>
            {
                Require(input.Confirm, "confirm_required");
                var row = await c.Db.Set<ProcurementProjectGrant>().SingleAsync(item => item.Id == id, c.Ct);
                var version = c.Advance(row, input.ExpectedVersion);
                row.Revoke(c.UserId, c.Now);
                return new(id, row.UserId, version, "revoked");
            }));
    }

    private static async Task<CommandOutcome> Grant(ProcurementCommandContext c, Guid projectId, Guid userId, string key)
    {
                var project = await Member(c, projectId, userId);
                Require(await c.Db.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == userId && row.RevokedAt == null
                    && row.GrantedAt <= c.Now, c.Ct), "target_not_enrolled", 409);
                var action = Permission(key);
                Require(!await c.Db.Set<ProcurementProjectGrant>().AnyAsync(row => row.ProjectId == projectId && row.UserId == userId
                    && row.Action == action && row.Reach == ProcurementReach.Project && row.RevokedAt == null, c.Ct), "grant_already_active", 409);
                var grant = new ProcurementProjectGrant { Id = Guid.NewGuid(), ProjectId = projectId, CompanyId = project.CompanyId,
                    BusinessUnitId = project.BusinessUnitId, UserId = userId, GrantedBy = c.UserId, GrantedAt = c.Now, Reach = ProcurementReach.Project, Action = action };
                c.Db.Add(grant);
                return new(grant.Id, userId, 0, "granted");
    }

    private static async Task<IResult> Matrix(HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var allowed = await access.ProjectIds(http.User, ProcurementAction.ProjectAccessManage, ct);
        if (allowed.Length == 0) return Results.Forbid();
        var now = time.GetUtcNow();
        var projects = await db.Set<Project>().Where(row => allowed.Contains(row.Id) && row.ArchivedAt == null)
            .Select(row => new { row.Id, row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct);
        var companies = projects.Select(row => row.CompanyId).Distinct().ToArray();
        var members = await (from membership in core.Memberships
                             join user in core.Users on membership.UserId equals user.Id
                             where user.Active && actor != user.Id && companies.Contains(membership.CompanyId)
                             select new { membership.CompanyId, membership.BusinessUnitId, user.Id, user.Role }).ToArrayAsync(ct);
        var grants = await (from grant in db.Set<ProcurementProjectGrant>()
                            join enrollment in db.Set<ProcurementEnrollment>() on grant.UserId equals enrollment.UserId
                            where allowed.Contains(grant.ProjectId) && grant.RevokedAt == null && enrollment.RevokedAt == null
                                && grant.UserId != actor && grant.GrantedAt <= now && enrollment.GrantedAt <= now
                            select new { grant.ProjectId, grant.UserId, grant.CompanyId, grant.BusinessUnitId }).Distinct().ToArrayAsync(ct);
        var lookup = grants.ToLookup(row => row.ProjectId);
        var memberships = members.ToLookup(row => row.CompanyId);
        return Results.Ok(projects.Select(project =>
        {
            var users = lookup[project.Id].Where(row => row.CompanyId == project.CompanyId && row.BusinessUnitId == project.BusinessUnitId)
                .Select(row => row.UserId).ToHashSet();
            return new { project.Id, roles = memberships[project.CompanyId]
                .Where(row => row.BusinessUnitId == null || row.BusinessUnitId == project.BusinessUnitId)
                .DistinctBy(row => row.Id).GroupBy(row => row.Role)
                .Select(group => new { role = group.Key, members = group.Count(), granted = group.Count(row => users.Contains(row.Id)) }) };
        }));
    }

    private static async Task<IResult> List(Guid projectId, string? search, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (search?.Length > 120) return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.ProjectAccessManage, ct)).Contains(projectId)) return Results.NotFound();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var project = await db.Set<Project>().SingleAsync(row => row.Id == projectId, ct);
        var users = await Members(core, project).Where(row => row.Id != actor && (string.IsNullOrEmpty(search) || row.DisplayName.Contains(search)))
            .OrderBy(row => row.DisplayName).ThenBy(row => row.Id).Take(100).Select(row => new { row.Id, row.DisplayName, row.Role }).ToArrayAsync(ct);
        var ids = users.Select(row => row.Id).ToArray();
        var enrollments = await db.Set<ProcurementEnrollment>().Where(row => ids.Contains(row.UserId)).ToDictionaryAsync(row => row.UserId, ct);
        var rights = (await access.WorkspaceActions(actor, ct)).Where(row => row.ProjectId == projectId && row.Reach == ProcurementReach.Project)
            .Select(row => row.Action).ToHashSet();
        var keys = ProcurementPermissions.Catalog.ToDictionary(row => row.Action, row => row.Key);
        var grants = (await db.Set<ProcurementProjectGrant>().Where(row => row.ProjectId == projectId && ids.Contains(row.UserId) && row.RevokedAt == null)
            .ToArrayAsync(ct)).ToLookup(row => row.UserId);
        return Results.Ok(new
        {
            canEnroll = http.User.IsInRole("director"),
            permissions = ProcurementPermissions.Catalog.Where(item => rights.Contains(item.Action) && item.Action != ProcurementAction.ProjectAccessManage)
                .Select(item => new { item.Key, item.Meaning }),
            items = users.Select(user =>
            {
                var accessRow = enrollments.GetValueOrDefault(user.Id);
                return new { user.Id, user.DisplayName, user.Role, enrolled = accessRow is { RevokedAt: null }, enrollmentVersion = accessRow?.Version,
                    grants = grants[user.Id].Select(row => new { row.Id, action = keys[row.Action], row.Version, reach = row.Reach.ToString(),
                        revocable = rights.Contains(row.Action) && row.Action != ProcurementAction.ProjectAccessManage }) };
            })
        });
    }

    private static async Task Administrator(ProcurementCommandContext c, Guid projectId, Guid user)
    {
        Require(c.Actor.IsInRole("director") && user != c.UserId, "access_administration_denied", 403);
        await c.ProjectPermission(projectId, ProcurementAction.ProjectAccessManage);
    }

    private static async Task GrantManager(ProcurementCommandContext c, Guid project, Guid user, string action)
    {
        var permission = Permission(action);
        Require(c.UserId != user && permission != ProcurementAction.ProjectAccessManage, "grant_not_delegable", 403);
        await c.ProjectPermission(project, ProcurementAction.ProjectAccessManage);
        await c.ProjectPermission(project, permission);
    }

    private static async Task<Project> Member(ProcurementCommandContext c, Guid projectId, Guid user)
    {
        var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == projectId, c.Ct);
        Require(await Members(c.Core, project).AnyAsync(row => row.Id == user, c.Ct), "resource_not_found", 404);
        return project;
    }

    private static IQueryable<CoreUser> Members(FoundationDbContext db, Project project) =>
        db.Users.Where(row => row.Active && db.Memberships.Any(membership => membership.UserId == row.Id
            && membership.CompanyId == project.CompanyId && (membership.BusinessUnitId == null || membership.BusinessUnitId == project.BusinessUnitId)));

    private static ProcurementAction Permission(string key) =>
        ProcurementPermissions.Catalog.FirstOrDefault(row => row.Key == key)?.Action ?? throw new ProcurementCommandFault(400, "unknown_procurement_permission");

    private sealed record GrantInput(string Action);
    private sealed record BatchInput(string Action, bool Revoke, bool Confirm, BatchTarget[] Targets);
    private sealed record BatchTarget(Guid UserId, Guid? GrantId, long? Version);
    private sealed record RevokeGrant(long ExpectedVersion, bool Confirm);
}
