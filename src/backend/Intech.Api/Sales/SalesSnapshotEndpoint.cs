using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record SnapshotFile(Guid Id, Guid OpportunityId, Guid QuoteId, string Name, string ContentType, long Bytes, string Sha256, string State);
public sealed record SnapshotAttachment(Guid Id, Guid OpportunityId, string Stage, string Name, string ContentType, long Bytes, string Sha256, string State);
public sealed record SalesSnapshot(int SchemaVersion, bool Synthetic, string Resource, int Page, int Size, int Total, Customer[] Customers, Opportunity[] Opportunities, Intake[] Intakes, QuoteRound[] Quotes, CareActivity[] Cares, SalesHistory[] History, SalesTarget[] Targets, SnapshotFile[] Files, SnapshotAttachment[] Attachments);
public static class SalesSnapshotEndpoint
{
    public static void MapSalesSnapshot(this WebApplication app)
    {
        app.MapGet("/api/sales/transfer/snapshot", async (SalesService service, SalesReports reports, SalesDbContext db, HttpContext c, string resource = "opportunities", int page = 1, int size = 25, Guid? companyId = null) => {
            SalesService.Bounds(page, size); if (size > 50 || resource is not ("customers" or "opportunities" or "targets")) throw new SalesFault(400, "snapshot_resource", "Chọn customers/opportunities/targets, tối đa 50 hồ sơ mỗi trang");
            var actor = await SalesEndpoints.Actor(c); Customer[] customers = []; Opportunity[] opportunities = []; SalesTarget[] targets = []; Intake[] intakes = []; QuoteRound[] quotes = []; CareActivity[] cares = []; SalesHistory[] history = []; SnapshotFile[] files = []; SnapshotAttachment[] attachments = []; int total;
            if (resource == "customers")
            {
                var q = service.Customers(actor).AsNoTracking(); if (companyId != null) q = q.Where(x => x.CompanyId == companyId); total = await q.CountAsync(); customers = await q.OrderBy(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(); var ids = customers.Select(x => x.Id).ToArray();
                history = await db.History.AsNoTracking().Where(h => h.CustomerId != null && ids.Contains(h.CustomerId.Value)).OrderBy(h => h.Id).Take(5001).ToArrayAsync();
            }
            else if (resource == "targets")
            {
                var q = reports.Targets(actor); if (companyId != null) q = q.Where(x => x.CompanyId == companyId); total = await q.CountAsync(); targets = await q.OrderBy(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync();
            }
            else
            {
                var q = service.Opportunities(actor).AsNoTracking(); if (companyId != null) q = q.Where(x => x.CompanyId == companyId); total = await q.CountAsync(); opportunities = await q.OrderBy(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(); var ids = opportunities.Select(x => x.Id).ToArray();
                intakes = await db.Intakes.AsNoTracking().Where(x => ids.Contains(x.OpportunityId)).ToArrayAsync(); quotes = await db.Quotes.AsNoTracking().Where(x => ids.Contains(x.OpportunityId)).OrderBy(x => x.Id).Take(5001).ToArrayAsync(); cares = await db.Cares.AsNoTracking().Where(x => ids.Contains(x.OpportunityId)).OrderBy(x => x.Id).Take(5001).ToArrayAsync(); history = await db.History.AsNoTracking().Where(x => x.OpportunityId != null && ids.Contains(x.OpportunityId.Value)).OrderBy(x => x.Id).Take(5001).ToArrayAsync();
                files = await (from r in db.QuoteFiles join f in db.Set<StoredFile>() on r.FileId equals f.Id where ids.Contains(r.OpportunityId) select new SnapshotFile(f.Id, r.OpportunityId, r.QuoteId, f.Name, f.ContentType, f.Bytes, f.Sha256, f.State)).Take(5001).ToArrayAsync();
                attachments = await (from r in db.Attachments
                                     join f in db.Set<StoredFile>() on r.FileId equals f.Id
                                     where r.OpportunityId != null && ids.Contains(r.OpportunityId.Value)
                                     orderby r.OpportunityId, f.Id
                                     select new SnapshotAttachment(f.Id, r.OpportunityId!.Value, r.Stage, f.Name, f.ContentType, f.Bytes, f.Sha256, f.State))
                    .Take(5001).ToArrayAsync(c.RequestAborted);
            }
            if (quotes.Length > 5000 || cares.Length > 5000 || history.Length > 5000 || files.Length > 5000 || attachments.Length > 5000) throw new SalesFault(409, "snapshot_child_limit", "Có quá nhiều hồ sơ liên quan. Hãy giảm số hồ sơ mỗi trang rồi xuất lại.");
            return Results.Ok(new SalesSnapshot(2, app.Environment.IsEnvironment("Demo") || app.Environment.IsEnvironment("Test"), resource, page, size, total, customers, opportunities, intakes, quotes, cares, history, targets, files, attachments));
        }).RequireAuthorization("Admin").WithTags("Sales scoped snapshot export");
    }
}
