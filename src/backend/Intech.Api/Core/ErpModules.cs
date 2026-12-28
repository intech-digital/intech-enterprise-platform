using Intech.Api.Procurement;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Intech.Sales.Application;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Core;

public sealed record ErpApplication(string Code, string Name, string Description, string Path, string Icon);
public sealed record ModuleRole(string Code, string Name);
public sealed record ModulePermission(string Code, string Name);
public sealed record ModuleAssignment(string? Role, ModuleRole[]? ScopedRoles = null);

public sealed record ModuleSession(HttpContext Http, CoreUser User, SalesActor? Sales);
public sealed record ModuleDirectory(HttpContext Http, CoreUser[] Users, bool EnforceProcurementIsolation);

public sealed record ErpModule(
    ErpApplication Application,
    Func<bool, bool> Enabled,
    Func<ModuleSession, CancellationToken, Task<bool>> CanEnter,
    Func<ModuleDirectory, CancellationToken, Task<IReadOnlyDictionary<Guid, ModuleAssignment>>> Assignments,
    IReadOnlyList<ModuleRole> Roles,
    IReadOnlyList<ModulePermission> Permissions,
    IReadOnlyList<string> Scopes);

internal static class ErpModules
{
    internal static readonly string[] SalesRoles = ["viewer", "sale", "manager", "admin"];
    internal static readonly ErpApplication Administration = new("administration", "Quản trị ERP",
        "Quản lý người dùng, quyền truy cập và cơ cấu tổ chức.", "/admin", "settings");

    private static readonly ErpModule Sales = new(
        new("sales", "Quản lý kinh doanh", "Theo dõi khách hàng, cơ hội, chăm sóc và kết quả kinh doanh.", "/sales", "sales"),
        _ => true, (session, _) => Task.FromResult(session.Sales is not null), SalesAssignments,
        SalesRoles.Select(role => new ModuleRole(role, RoleName(role, sales: true))).ToArray(), [], ["Công ty", "Đơn vị", "Hồ sơ phụ trách"]);

    private static readonly ErpModule Procurement = new(
        new("procurement", "Kiểm soát mua hàng", "Công trình, định mức, đề xuất, giao nhận và công nợ.", "/procurement", "data"),
        enabled => enabled, (session, ct) => session.Http.RequestServices.GetRequiredService<ProcurementAccess>().HasModule(session.Http.User, ct),
        ProcurementAssignments, [], ProcurementPermissions.Catalog.Select(row => new ModulePermission(row.Key, row.Meaning)).ToArray(),
        ["Công trình", "Hồ sơ của tài khoản", "Hồ sơ được giao"]);

    internal static void AddErpModules(this IServiceCollection services)
    {
        services.AddSingleton(Sales);
        services.AddSingleton(Procurement);
    }

    internal static string RoleName(string code, bool sales = false) => code switch
    {
        "director" => "Giám đốc",
        "admin" => "Quản trị",
        "manager" => "Quản lý",
        "sale" => "Nhân viên kinh doanh",
        "viewer" => sales ? "Chỉ đọc" : "Người dùng ERP",
        _ => code
    };

    private static async Task<IReadOnlyDictionary<Guid, ModuleAssignment>> SalesAssignments(ModuleDirectory directory, CancellationToken ct)
    {
        var services = directory.Http.RequestServices;
        var db = services.GetRequiredService<FoundationDbContext>();
        var ids = directory.Users.Select(user => user.Id).ToArray();
        var explicitAccess = await db.SalesAccess.Where(row => ids.Contains(row.UserId)).ToDictionaryAsync(row => row.UserId, ct);
        var scopes = (await SalesIdentity.ActiveScopes(db).Where(row => ids.Contains(row.UserId))
            .Select(row => row.UserId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var isolated = directory.EnforceProcurementIsolation
            ? (await services.GetRequiredService<ProcurementDbContext>().Set<ProcurementEnrollment>()
                .Where(row => ids.Contains(row.UserId) && row.ProcurementOnly).Select(row => row.UserId).ToArrayAsync(ct)).ToHashSet()
            : [];
        var memberships = (await SalesIdentity.ActiveMemberships(db).Where(row => ids.Contains(row.UserId))
            .Select(row => row.UserId).Distinct().ToArrayAsync(ct)).ToHashSet();
        return directory.Users.Where(user => user.Role == "director" || (explicitAccess.TryGetValue(user.Id, out var entry)
                ? entry.Enabled && scopes.Contains(user.Id)
                : !isolated.Contains(user.Id) && memberships.Contains(user.Id)))
            .ToDictionary(user => user.Id, user => new ModuleAssignment(user.Role == "director" ? user.Role : explicitAccess.GetValueOrDefault(user.Id)?.Role ?? user.Role));
    }

    private static async Task<IReadOnlyDictionary<Guid, ModuleAssignment>> ProcurementAssignments(ModuleDirectory directory, CancellationToken ct)
    {
        var services = directory.Http.RequestServices;
        var db = services.GetRequiredService<ProcurementDbContext>();
        var ids = directory.Users.Select(user => user.Id).ToArray();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var enrolled = await ProcurementAccess.CurrentEnrollments(db, now).Where(row => ids.Contains(row.UserId))
            .Select(row => row.UserId).ToArrayAsync(ct);
        var roles = await ProcurementEmployees.RoleLabels(services.GetRequiredService<FoundationDbContext>(), enrolled, ct);
        var core = services.GetRequiredService<FoundationDbContext>();
        var scoped = (await (from assignment in core.ScopedRoleAssignments
                            join role in core.ScopedRoles on assignment.RoleId equals role.Id
                            where enrolled.Contains(assignment.UserId) && assignment.GrantedAt <= now && role.Active
                                && role.Module == ProcurementAccess.RoleModule && role.ScopeKind == ProcurementAccess.RoleScope
                            select new { assignment.UserId, role.Code, role.Name }).Distinct().ToArrayAsync(ct)).ToLookup(row => row.UserId);
        return directory.Users.Where(user => user.Role == "director" || enrolled.Contains(user.Id))
            .ToDictionary(user => user.Id, user => user.Role == "director" ? new ModuleAssignment(user.Role)
                : new ModuleAssignment(roles.GetValueOrDefault(user.Id), scoped[user.Id].Select(row => new ModuleRole(row.Code, row.Name)).ToArray()));
    }
}
