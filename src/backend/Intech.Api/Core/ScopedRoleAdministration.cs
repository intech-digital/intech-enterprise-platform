using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

internal static class ScopedRoleAdministration
{
    internal sealed record RoleInput(string Code, string Name, string[] Permissions, bool Active);
    internal sealed record AssignInput(Guid RoleId, Guid ScopeId);

    internal static void MapScopedRoles(this RouteGroupBuilder core, bool procurementEnabled)
    {
        if (!procurementEnabled) return;
        var roles = core.MapGroup("/scoped-roles/procurement").RequireAuthorization("Admin");
        roles.MapGet("", async (FoundationDbContext db, CancellationToken ct) =>
            Results.Ok(await ProcurementRoles(db).AsNoTracking().OrderBy(role => role.Name).ThenBy(role => role.Id).ToArrayAsync(ct)));
        roles.MapPost("", (RoleInput input, FoundationDbContext db, HttpContext http, CancellationToken ct) => Save(null, input, db, http, ct));
        roles.MapPut("/{id:guid}", (Guid id, RoleInput input, FoundationDbContext db, HttpContext http, CancellationToken ct) => Save(id, input, db, http, ct));
        var assignments = core.MapGroup("/users/{id:guid}/procurement-roles").RequireAuthorization("Admin");
        assignments.MapGet("", List);
        assignments.MapPost("", Assign);
        assignments.MapDelete("/{assignmentId:guid}", Revoke);
    }

    private static IQueryable<ErpScopedRole> ProcurementRoles(FoundationDbContext db) => db.ScopedRoles.Where(row =>
        row.Module == ProcurementAccess.RoleModule && row.ScopeKind == ProcurementAccess.RoleScope);

    private static async Task<IResult> Save(Guid? id, RoleInput input, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        Demand(CorePolicy.FullAuthority(await Current(db, http)));
        ValidateCompany(new(input.Code, input.Name, input.Active));
        var code = input.Code.Trim().ToLowerInvariant();
        if (CorePolicy.Roles.Contains(code)) throw new CoreFault(400, "Mã đã dành cho vai trò hệ thống");
        var catalog = ProcurementPermissions.Catalog.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        if (input.Permissions is not { Length: > 0 } || input.Permissions.Length > catalog.Count
            || input.Permissions.Distinct(StringComparer.Ordinal).Count() != input.Permissions.Length
            || input.Permissions.Any(permission => !catalog.Contains(permission)))
            throw new CoreFault(400, "Chọn các quyền Mua hàng hợp lệ");
        var role = id is null ? new ErpScopedRole { Module = ProcurementAccess.RoleModule, ScopeKind = ProcurementAccess.RoleScope, Code = code, Name = input.Name.Trim() }
            : await ProcurementRoles(db).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new CoreFault(404, "Không tìm thấy vai trò");
        if (id is null) db.ScopedRoles.Add(role);
        else
        {
            Match(http, role.Version);
            if (role.Code != code) throw new CoreFault(400, "Giữ nguyên mã vai trò đã tạo");
        }
        var before = id is null ? null : new { role.Name, role.Active, role.Permissions };
        role.Name = input.Name.Trim();
        role.Permissions = input.Permissions.Order(StringComparer.Ordinal).ToArray();
        role.Active = input.Active;
        Audit(db, http, id is null ? "identity.scoped_role_created" : "identity.scoped_role_updated", "scoped_role", role.Id,
            details: new { role.Module, role.Code, Before = before, After = new { role.Name, role.Active, role.Permissions } });
        await db.SaveChangesAsync(ct);
        return Results.Ok(role);
    }

    private static async Task<IResult> List(Guid id, FoundationDbContext db, ProcurementDbContext procurement, ProcurementAccess access,
        HttpContext http, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        Demand(VisibleUser(actor, target, await Grants(db, actor.Id), await TargetMemberships(db, id, ct)));
        var visible = (await access.ProjectIds(http.User, ProcurementAction.ProjectRead, ct)).ToHashSet();
        var assigned = await (from assignment in db.ScopedRoleAssignments
                              join role in ProcurementRoles(db) on assignment.RoleId equals role.Id
                              where assignment.UserId == id
                              select new { assignment.Id, assignment.ScopeId, assignment.RoleId, role.Name, role.Active, role.Permissions })
            .ToArrayAsync(ct);
        var ids = assigned.Select(row => row.ScopeId).Distinct().ToArray();
        var projects = await procurement.Set<Project>().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        return Results.Ok(new { target.Version, Editable = CorePolicy.FullAuthority(actor) && CorePolicy.CanManage(actor, target),
            Items = assigned.Where(row => CorePolicy.FullAuthority(actor) || row.ScopeId == ProcurementAccess.AllProjects || visible.Contains(row.ScopeId)).Select(row => new
            {
                row.Id, row.ScopeId, row.RoleId, row.Name, row.Active, row.Permissions,
                AllProjects = row.ScopeId == ProcurementAccess.AllProjects, Project = projects.GetValueOrDefault(row.ScopeId)?.Name
            }) });
    }

    private static async Task<IResult> Assign(Guid id, AssignInput input, FoundationDbContext db, ProcurementDbContext procurement,
        HttpContext http, TimeProvider time, CancellationToken ct)
    {
        var (actor, target) = await Editable(db, http, id);
        var now = time.GetUtcNow();
        var role = await ProcurementRoles(db).SingleOrDefaultAsync(row => row.Id == input.RoleId && row.Active, ct)
            ?? throw new CoreFault(404, "Không tìm thấy vai trò đang hoạt động");
        var enrolled = await ProcurementAccess.CurrentEnrollments(procurement, now).AnyAsync(row => row.UserId == id, ct);
        var project = input.ScopeId == ProcurementAccess.AllProjects ? null
            : await procurement.Set<Project>().SingleOrDefaultAsync(row => row.Id == input.ScopeId && row.ArchivedAt == null, ct)
                ?? throw new CoreFault(404, "Không tìm thấy dự án đang hoạt động");
        Demand(target.Active && enrolled && (project is null || await db.Companies.AnyAsync(row => row.Id == project.CompanyId && row.Active, ct)
            && (project.BusinessUnitId is not Guid unit || await db.BusinessUnits.AnyAsync(row => row.Id == unit && row.Active && row.CompanyId == project.CompanyId, ct))
            && (await Grants(db, id)).Any(row => row.CompanyId == project.CompanyId && (row.BusinessUnitId is null || row.BusinessUnitId == project.BusinessUnitId))));
        var assignment = new ErpScopedRoleAssignment { RoleId = role.Id, ScopeId = input.ScopeId, UserId = id, GrantedBy = actor.Id, GrantedAt = now };
        db.ScopedRoleAssignments.Add(assignment);
        db.Entry(target).Property(row => row.UpdatedAt).IsModified = true;
        Audit(db, http, "identity.scoped_role_assigned", "user", id, company: project?.CompanyId,
            details: new { assignment.RoleId, assignment.ScopeId, role.Permissions });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Revoke(Guid id, Guid assignmentId, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        var (_, target) = await Editable(db, http, id);
        var assignment = await db.ScopedRoleAssignments.SingleOrDefaultAsync(row => row.Id == assignmentId && row.UserId == id
            && ProcurementRoles(db).Any(role => role.Id == row.RoleId), ct) ?? throw new CoreFault(404, "Không tìm thấy quyền đã cấp");
        db.ScopedRoleAssignments.Remove(assignment);
        db.Entry(target).Property(row => row.UpdatedAt).IsModified = true;
        Audit(db, http, "identity.scoped_role_revoked", "user", id, details: new { assignment.RoleId, assignment.ScopeId });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<(CoreUser Actor, CoreUser Target)> Editable(FoundationDbContext db, HttpContext http, Guid id)
    {
        var actor = await Current(db, http);
        Demand(CorePolicy.FullAuthority(actor));
        var target = await DirectoryAccount(db, id);
        Demand(CorePolicy.CanManage(actor, target) && target.Role != "director");
        Match(http, target.Version);
        return (actor, target);
    }

    private static Task<Membership[]> TargetMemberships(FoundationDbContext db, Guid id, CancellationToken ct) =>
        db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct);
}
