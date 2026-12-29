using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

/// <summary>One effective Sales role and scope of an account.</summary>
public sealed class SalesSeat
{
    public Guid UserId { get; init; }
    public string DisplayName { get; init; } = "";
    public string Role { get; init; } = "";
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
}

public static class SalesIdentity
{
    public static async Task<bool> HasExplicitScope(FoundationDbContext db, Guid userId, CancellationToken ct = default) =>
        await db.SalesAccess.AnyAsync(row => row.UserId == userId && row.Enabled
            && (row.Role == "admin" ? db.Companies.Any(company => company.Active) : ActiveScopes(db).Any(scope => scope.UserId == userId)), ct);

    // A Sales administrator manages every active company, inside the Sales module only.
    private static IQueryable<Membership> AllCompanies(FoundationDbContext db, Guid userId) =>
        db.Companies.Where(company => company.Active).Select(company => new Membership { Id = company.Id, UserId = userId, CompanyId = company.Id });

    public static IQueryable<SalesModuleScope> ActiveScopes(FoundationDbContext db) =>
        db.SalesScopes.Where(scope => db.Companies.Any(company => company.Id == scope.CompanyId && company.Active)
            && (scope.BusinessUnitId == null || db.BusinessUnits.Any(unit => unit.Id == scope.BusinessUnitId
                && unit.CompanyId == scope.CompanyId && unit.Active)));

    public static IQueryable<Membership> ActiveMemberships(FoundationDbContext db) => db.Memberships.Where(m =>
        db.Companies.Any(c => c.Id == m.CompanyId && c.Active)
        && (m.BusinessUnitId == null || db.BusinessUnits.Any(b => b.Id == m.BusinessUnitId && b.Active)));

    // Same precedence as Resolve: explicit Sales access replaces the inherited ERP role and scope.
    public static IQueryable<SalesSeat> Seats(FoundationDbContext db) =>
        (from user in db.Users
         join access in db.SalesAccess on user.Id equals access.UserId
         join scope in ActiveScopes(db) on user.Id equals scope.UserId
         where user.Active && access.Enabled && (access.Role != "admin" || user.Role == "director")
         select new SalesSeat { UserId = user.Id, DisplayName = user.DisplayName, Role = user.Role == "director" ? user.Role : access.Role,
             CompanyId = scope.CompanyId, BusinessUnitId = scope.BusinessUnitId })
        .Concat(from user in db.Users
                join access in db.SalesAccess on user.Id equals access.UserId
                from company in db.Companies
                where user.Active && access.Enabled && access.Role == "admin" && user.Role != "director" && company.Active
                select new SalesSeat { UserId = user.Id, DisplayName = user.DisplayName, Role = access.Role,
                    CompanyId = company.Id, BusinessUnitId = (Guid?)null })
        .Concat(from user in db.Users
                join grant in ActiveMemberships(db) on user.Id equals grant.UserId
                where user.Active && !db.SalesAccess.Any(access => access.UserId == user.Id)
                select new SalesSeat { UserId = user.Id, DisplayName = user.DisplayName, Role = user.Role,
                    CompanyId = grant.CompanyId, BusinessUnitId = grant.BusinessUnitId });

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
            if (explicitAccess.Role == "admin") grants = await AllCompanies(db, user.Id).ToArrayAsync(ct);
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
