using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record TransitionAction(string Stage, bool Allowed, string? Reason, bool RequiresReason);
public sealed record SalesCapabilities(bool CanCreate, bool CanEdit, bool CanArchive, bool CanRestore, bool CanReassign, bool CanCorrectResult, bool CanManageTargets, bool CanTransfer, IReadOnlyList<TransitionAction> Transitions, bool CanEvaluate = false, bool CanSurvey = false);
public static class SalesWorkspaceEndpoints
{
    public static void MapSalesWorkspace(this WebApplication app)
    {
        var group = app.MapGroup("/api/sales").RequireAuthorization().WithTags("Sales workspace");
        group.MapGet("/lookups", async (FoundationDbContext db, SalesDbContext salesDb, SalesService sales, SalesReports reports, HttpContext ctx) => {
            var a = await SalesEndpoints.Actor(ctx); var wide = a.Grants.Where(g => g.BusinessUnitId == null).Select(g => g.CompanyId).ToArray(); var ids = a.Grants.Select(g => g.CompanyId).ToArray(); var units = a.Grants.Where(g => g.BusinessUnitId != null).Select(g => g.BusinessUnitId!.Value).ToArray(); var director = a.User.Role == "director";
            var visibleCompanies = db.Companies.AsNoTracking().Where(c => c.Active && (director || ids.Contains(c.Id)));
            var companies = await visibleCompanies.OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Name }).Take(501).ToArrayAsync();
            var visibleUnits = await db.BusinessUnits.AsNoTracking().Where(b => b.Active && db.Companies.Any(c => c.Id == b.CompanyId && c.Active) && (director || wide.Contains(b.CompanyId) || units.Contains(b.Id))).OrderBy(b => b.Code).Select(b => new { b.Id, b.CompanyId, b.Code, b.Name, b.Line, b.Location }).Take(1001).ToArrayAsync();
            var scopedPeople = from m in db.Memberships
                join u in db.Users on m.UserId equals u.Id
                where u.Active && u.Role != "director" && !db.SalesAccess.Any(row => row.UserId == u.Id)
                    && visibleCompanies.Any(c => c.Id == m.CompanyId)
                    && (m.BusinessUnitId == null || db.BusinessUnits.Any(b => b.Id == m.BusinessUnitId && b.Active)
                        && (director || wide.Contains(m.CompanyId) || units.Contains(m.BusinessUnitId.Value)))
                select new { u.Id, u.DisplayName, u.Role, m.CompanyId, m.BusinessUnitId };
            var explicitlyScopedPeople = from m in db.SalesScopes
                join u in db.Users on m.UserId equals u.Id
                join access in db.SalesAccess on u.Id equals access.UserId
                where u.Active && !u.MustChangePassword && access.Enabled && (access.Role != "admin" || u.Role == "director") && visibleCompanies.Any(c => c.Id == m.CompanyId)
                    && (m.BusinessUnitId == null
                        || db.BusinessUnits.Any(unit => unit.Id == m.BusinessUnitId && unit.Active)
                        && (director || wide.Contains(m.CompanyId) || units.Contains(m.BusinessUnitId.Value)))
                select new { u.Id, u.DisplayName, access.Role, m.CompanyId, m.BusinessUnitId };
            var salesAdministrators = from c in visibleCompanies from access in db.SalesAccess
                join u in db.Users on access.UserId equals u.Id
                where u.Active && !u.MustChangePassword && u.Role != "director" && access.Enabled && access.Role == "admin"
                select new { u.Id, u.DisplayName, access.Role, CompanyId = c.Id, BusinessUnitId = (Guid?)null };
            var directors = from c in visibleCompanies from u in db.Users
                where u.Active && u.Role == "director" && !db.SalesAccess.Any(row => row.UserId == u.Id)
                select new { u.Id, u.DisplayName, u.Role, CompanyId = c.Id, BusinessUnitId = (Guid?)null };
            var people = await scopedPeople.Concat(explicitlyScopedPeople).Concat(salesAdministrators).Concat(directors).OrderBy(p => p.DisplayName).ThenBy(p => p.Id)
                .ThenBy(p => p.CompanyId).ThenBy(p => p.BusinessUnitId).Take(1001).ToArrayAsync();
            var owners = sales.Customers(a).Where(row => row.OwnerId.HasValue)
                .Select(row => new { Id = row.OwnerId!.Value, row.CompanyId })
                .Union(sales.Opportunities(a).Where(row => row.OwnerId.HasValue)
                    .Select(row => new { Id = row.OwnerId!.Value, row.CompanyId }))
                .Union(reports.Targets(a).Select(row => new { Id = row.OwnerId, row.CompanyId }));
            var historicalPeople = await (from owner in owners
                join user in salesDb.Set<CoreUser>().AsNoTracking() on owner.Id equals user.Id
                where !user.Active
                orderby user.DisplayName, user.Id, owner.CompanyId
                select new { user.Id, user.DisplayName, owner.CompanyId }).Take(1001).ToArrayAsync(ctx.RequestAborted);
            if (companies.Length > 500 || visibleUnits.Length > 1000 || people.Length > 1000 || historicalPeople.Length > 1000)
                throw new SalesFault(409, "lookup_limit", "Danh mục vượt giới hạn; cần bộ chọn phân trang trước khi tiếp tục");
            var companyWideIds = companies.Where(c => director || wide.Contains(c.Id)).Select(c => c.Id).ToArray();
            return Results.Ok(new { companies, units = visibleUnits, people, historicalPeople,
                currentUser = new { a.User.Id, a.User.DisplayName, a.User.Role, companyWideIds } });
        });
        group.MapGet("/capabilities", async (SalesService service, HttpContext ctx, Guid? customerId = null, Guid? opportunityId = null) => {
            var a = await SalesEndpoints.Actor(ctx); if (customerId != null && opportunityId != null) throw new SalesFault(400, "invalid_resource", "Chỉ chọn một loại hồ sơ");
            SalesRecord? record = customerId != null ? await service.Customer(customerId.Value, a) : opportunityId != null ? await service.Opportunity(opportunityId.Value, a) : null;
            var privileged = a.User.Role is "director" or "admin" or "manager";
            var open = record is not Opportunity d || SalesRules.Open.Contains(d.Stage);
            var writable = record == null ? a.User.Active && a.User.Role != "viewer" : SalesService.CanEdit(a, record);
            var canArchive = record != null && SalesService.CanArchive(a, record, !record.Archived);
            List<TransitionAction> actions = [];
            if (record is Opportunity opportunity && writable && (open || privileged))
            {
                var rounds = await service.Rounds(opportunity.Id);
                foreach (var next in SalesRules.Transitions[opportunity.Stage])
                {
                    try { SalesRules.Transition(opportunity, next, rounds); actions.Add(new(next, true, null, !open)); }
                    catch (SalesFault fault) { actions.Add(new(next, false, fault.Message, !open)); }
                }
            }
            return Results.Ok(new SalesCapabilities(a.User.Role != "viewer", writable && open, canArchive && record?.Archived == false, canArchive && record?.Archived == true, record == null ? writable && privileged : SalesService.CanReassign(a, record), writable && (open || privileged), privileged, a.User.Role is "director" or "admin", actions, writable && record is Opportunity { Stage: "moi" }, writable && record is Opportunity { Stage: "khao_sat" }));
        });
        group.MapGet("/storage-status", (IConfiguration config) => Results.Ok(new { configured = config.GetValue<bool>("Storage:Enabled"), available = config.GetValue<bool>("Storage:Enabled") && config.GetValue<bool>("Storage:RuntimeVerified"), message = "Kho tệp chỉ được sử dụng khi cấu hình và kiểm chứng runtime hoàn tất." }));
    }
}
