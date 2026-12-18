using Intech.Sales.Application;
using Intech.Sales.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public static class SalesDraftEndpoints
{
    public static void MapSalesDrafts(this WebApplication app)
    {
        var g = app.MapGroup("/api/sales/drafts").RequireAuthorization().WithTags("Sales owner-only drafts");
        g.MapGet("", async (OpportunityDrafts drafts, HttpContext c, int page = 1, int size = 20) => {
            SalesService.Bounds(page, size); var actor = await SalesEndpoints.Actor(c); OpportunityDrafts.DemandEditor(actor);
            var owned = drafts.Owned(actor).AsNoTracking().Where(d => !d.Discarded && d.PromotedOpportunityId == null);
            var all = await owned.OrderByDescending(d => d.UpdatedAt).ThenByDescending(d => d.Id).Skip((page - 1) * size).Take(size).ToArrayAsync();
            // Each selected draft rechecks current scope; metadata never grants administrator visibility.
            var rows = new List<DraftView>(); foreach (var d in all) { try { await drafts.Get(d.Id, actor); rows.Add(OpportunityDrafts.View(d)); } catch (SalesFault f) when (f.Status == 403) { } }
            return Results.Ok(new Page<DraftView>(page, size, await owned.CountAsync(), rows));
        });
        g.MapGet("/latest", async (OpportunityDrafts drafts, HttpContext c, Guid? companyId = null, Guid? businessUnitId = null) =>
        {
            var draft = await drafts.Latest(await SalesEndpoints.Actor(c), companyId, businessUnitId);
            return draft == null ? Results.NoContent() : Results.Ok(draft);
        });
        g.MapGet("/{id:guid}", async (Guid id, OpportunityDrafts d, HttpContext c) => Results.Ok(OpportunityDrafts.View(await d.Get(id, await SalesEndpoints.Actor(c)))));
        g.MapPost("", async (DraftInput i, OpportunityDrafts d, HttpContext c) => Results.Ok(await d.Save(null, i, 0, await SalesEndpoints.Actor(c))));
        g.MapPut("/{id:guid}", async (Guid id, DraftInput i, OpportunityDrafts d, HttpContext c) => Results.Ok(await d.Save(id, i, SalesEndpoints.Version(c), await SalesEndpoints.Actor(c))));
        g.MapDelete("/{id:guid}", async (Guid id, OpportunityDrafts d, HttpContext c) => { await d.Discard(id, SalesEndpoints.Version(c), await SalesEndpoints.Actor(c)); return Results.NoContent(); });
        g.MapPost("/{id:guid}/promote", async (Guid id, OpportunityDrafts d, HttpContext c) => Results.Ok(await d.Promote(id, SalesEndpoints.Version(c), await SalesEndpoints.Actor(c))));
    }
}
