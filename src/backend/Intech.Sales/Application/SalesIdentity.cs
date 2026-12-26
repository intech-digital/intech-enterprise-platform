using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public static class SalesIdentity
{
    public static async Task<bool> HasExplicitScope(FoundationDbContext db, Guid userId, CancellationToken ct = default) =>
        await db.SalesAccess.AnyAsync(row => row.UserId == userId && row.Enabled, ct)
        && await ActiveScopes(db, userId).AnyAsync(ct);

    internal static IQueryable<SalesModuleScope> ActiveScopes(FoundationDbContext db, Guid userId) =>
        db.SalesScopes.Where(scope => scope.UserId == userId
            && db.Companies.Any(company => company.Id == scope.CompanyId && company.Active)
            && (scope.BusinessUnitId == null || db.BusinessUnits.Any(unit => unit.Id == scope.BusinessUnitId
                && unit.CompanyId == scope.CompanyId && unit.Active)));

    public static async Task<SalesActor?> Resolve(FoundationDbContext db, CoreUser user, string correlation,
        bool inheritedAccess, CancellationToken ct = default)
    {
        if (!user.Active || user.MustChangePassword) return null;
        var explicitAccess = await db.SalesAccess.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == user.Id, ct);
        if (explicitAccess is not null)
        {
            if (!explicitAccess.Enabled) return null;
            var grants = await ActiveScopes(db, user.Id)
                .Select(scope => new Membership { Id = scope.Id, UserId = scope.UserId, CompanyId = scope.CompanyId,
                    BusinessUnitId = scope.BusinessUnitId }).ToArrayAsync(ct);
            if (grants.Length == 0) return null;
            var salesUser = new CoreUser { Id = user.Id, Username = user.Username, DisplayName = user.DisplayName,
                Role = explicitAccess.Role, Active = user.Active, SessionVersion = user.SessionVersion, MustChangePassword = false };
            return new SalesActor(salesUser, grants, correlation);
        }

        if (!inheritedAccess) return null;
        var memberships = await db.Memberships.AsNoTracking().Where(m => m.UserId == user.Id
                && db.Companies.Any(c => c.Id == m.CompanyId && c.Active)
                && (m.BusinessUnitId == null || db.BusinessUnits.Any(b => b.Id == m.BusinessUnitId && b.Active)))
            .ToArrayAsync(ct);
        return new SalesActor(user, memberships, correlation);
    }
}
