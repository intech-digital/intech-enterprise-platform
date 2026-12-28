namespace Intech.BuildingBlocks.Core;

// Conservative Local policies; BGD/display names carry no privileges.
public static class CorePolicy
{
    public static readonly string[] Roles = ["director", "admin", "manager", "sale", "viewer"];
    public static bool FullAuthority(CoreUser user) => user.Active && !user.MustChangePassword && user.Role == "director";
    public static bool Administrator(CoreUser u) => u.Active && u.Role is "director" or "admin";
    public static bool InScope(CoreUser u, IEnumerable<Membership> grants, Guid company, Guid? bu) =>
        company != Guid.Empty && u.Active && (u.Role == "director" || grants.Any(m => m.UserId == u.Id && m.CompanyId == company && (m.BusinessUnitId == null || m.BusinessUnitId == bu)));
    public static bool CanResource(CoreUser u, IEnumerable<Membership> grants, Guid company, Guid? bu, Guid? owner, bool write) =>
        InScope(u, grants, company, bu) && (!write || (u.Role != "viewer" && (u.Role != "sale" || owner == u.Id)));
    public static bool CanManage(CoreUser actor, CoreUser target) => Administrator(actor) && actor.Id != target.Id
        && (actor.Role == "director" || target.Role is not ("director" or "admin"));
}
