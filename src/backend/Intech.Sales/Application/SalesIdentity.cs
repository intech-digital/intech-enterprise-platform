using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public static class SalesIdentity
{
    public static async Task<bool> HasExplicitScope(FoundationDbContext db, Guid userId, CancellationToken ct = default) =>
        await db.SalesAccess.AnyAsync(row => row.UserId == userId && row.Enabled, ct)
        && await ActiveScopes(db).AnyAsync(scope => scope.UserId == userId, ct);

    public static IQueryable<SalesModuleScope> ActiveScopes(FoundationDbContext db) =>
        db.SalesScopes.Where(scope => db.Companies.Any(company => company.Id == scope.CompanyId && company.Active)
            && (scope.BusinessUnitId == null || db.BusinessUnits.Any(unit => unit.Id == scope.BusinessUnitId
                && unit.CompanyId == scope.CompanyId && unit.Active)));

    public static IQueryable<Membership> ActiveMemberships(FoundationDbContext db) => db.Memberships.Where(m =>
        db.Companies.Any(c => c.Id == m.CompanyId && c.Active)
        && (m.BusinessUnitId == null || db.BusinessUnits.Any(b => b.Id == m.BusinessUnitId && b.Active)));

    public static async Task<SalesActor?> Resolve(FoundationDbContext db, CoreUser user, string correlation,
        bool inheritedAccess, CancellationToken ct = default)
    {
        if (!user.Active || user.MustChangePassword) return null;
        var fullAuthority = CorePolicy.FullAuthority(user);
        var explicitAccess = await db.SalesAccess.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == user.Id, ct);
        if (explicitAccess is not null)
        {
            if (!explicitAccess.Enabled) return fullAuthority ? new SalesActor(user, [], correlation) : null;
            var grants = await ActiveScopes(db).Where(scope => scope.UserId == user.Id)
                .Select(scope => new Membership { Id = scope.Id, UserId = scope.UserId, CompanyId = scope.CompanyId,
                    BusinessUnitId = scope.BusinessUnitId }).ToArrayAsync(ct);
            if (fullAuthority) return new SalesActor(user, grants, correlation);
            if (grants.Length == 0) return null;
            var salesUser = new CoreUser { Id = user.Id, Username = user.Username, DisplayName = user.DisplayName,
                Role = explicitAccess.Role, Active = user.Active, SessionVersion = user.SessionVersion, MustChangePassword = false };
            return new SalesActor(salesUser, grants, correlation);
        }

        if (!inheritedAccess && !fullAuthority) return null;
        var memberships = await ActiveMemberships(db).AsNoTracking().Where(m => m.UserId == user.Id)
            .ToArrayAsync(ct);
        if (user.Role != "director" && memberships.Length == 0) return null;
        return new SalesActor(user, memberships, correlation);
    }
}
