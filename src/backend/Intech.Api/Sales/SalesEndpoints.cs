using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record TargetUpdate(TargetInput Target, long[] Versions);
public static class SalesEndpoints
{
    public static async Task<SalesActor> Actor(HttpContext ctx)
    { var db = ctx.RequestServices.GetRequiredService<FoundationDbContext>(); var u = await CoreAuthEndpoints.Current(db, ctx); return new(u, await CoreAdminEndpoints.Grants(db, u.Id), ctx.TraceIdentifier); }
    public static long Version(HttpContext ctx)
    { if (!long.TryParse(ctx.Request.Headers.IfMatch.ToString().Trim('"'), out var v) || v < 1) throw new SalesFault(428, "if_match_required", "Cần If-Match là phiên bản hiện tại"); return v; }
    public static IResult View(HttpContext ctx, Versioned d) { ctx.Response.Headers.ETag = "\"" + d.Version + "\""; return Results.Ok(d); }
    public static void MapSales(this WebApplication app)
    {
        var g = app.MapGroup("/api/sales").RequireAuthorization().WithTags("Sales").AddEndpointFilter(async (context, next) => {
            foreach (var argument in context.Arguments) ValidateInput(argument);
            return await next(context);
        });
        g.MapGet("/catalogs", async (SalesService service, HttpContext c) => {
            var custom = await service.Customers(await Actor(c)).Select(x => x.Region).Where(x => x != "").Distinct().Take(501).ToArrayAsync();
            if (custom.Length > 500) throw new SalesFault(409, "region_limit", "Danh mục khu vực vượt giới hạn; cần bộ chọn phân trang");
            return Results.Ok(new { stages = SalesRules.Stages, transitions = SalesRules.Transitions, services = SalesRules.Services, teams = SalesRules.Teams, industries = SalesRules.Industries, regions = SalesRules.Regions.Concat(custom).Distinct().ToArray(), sources = SalesRules.Sources, activities = SalesRules.Activities, lossReasons = SalesRules.LossReasons, evaluation = new[] { "theo", "bo" }, reporting = new ReportingSettings() });
        });
        g.MapGet("/customers", Customers);
        g.MapGet("/customers/{id:guid}", async (Guid id, SalesService s, HttpContext c) => View(c, await s.Customer(id, await Actor(c))));
        g.MapPost("/customers", async (CustomerInput i, SalesService s, HttpContext c) => View(c, await s.CreateCustomer(i, await Actor(c))));
        g.MapPut("/customers/{id:guid}", async (Guid id, CustomerInput i, SalesService s, HttpContext c) => View(c, await s.UpdateCustomer(id, i, Version(c), await Actor(c))));
        g.MapGet("/opportunities", Opportunities);
        g.MapGet("/opportunities/{id:guid}", async (Guid id, SalesService s, SalesDbContext db, HttpContext c) => {
            var d = await s.Opportunity(id, await Actor(c)); c.Response.Headers.ETag = "\"" + d.Version + "\"";
            return Results.Ok(new OpportunityDetail(d, await db.Intakes.AsNoTracking().SingleOrDefaultAsync(i => i.OpportunityId == id), await s.Rounds(id), await db.Cares.AsNoTracking().Where(i => i.OpportunityId == id).OrderBy(i => i.Ordinal).ToArrayAsync()));
        });
        g.MapPost("/opportunities", async (OpportunityInput i, SalesService s, OpportunityDrafts drafts, HttpContext c) => View(c, i.DraftId == null ? await s.CreateOpportunity(i, await Actor(c)) : await drafts.Promote(i.DraftId.Value, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}", async (Guid id, OpportunityInput i, SalesService s, HttpContext c) => View(c, await s.UpdateOpportunity(id, i, Version(c), await Actor(c))));
        g.MapPost("/opportunities/{id:guid}/transitions", async (Guid id, TransitionInput i, SalesService s, HttpContext c) => View(c, await s.Transition(id, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/evaluation", async (Guid id, EvaluationInput i, SalesService s, HttpContext c) => View(c, await s.Evaluate(id, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/survey", async (Guid id, SurveyInput i, SalesService s, HttpContext c) => View(c, await s.Survey(id, i, Version(c), await Actor(c))));
        g.MapPost("/opportunities/{id:guid}/quotes", async (Guid id, QuoteInput i, SalesService s, HttpContext c) => View(c, await s.Quote(id, null, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/quotes/{quoteId:guid}", async (Guid id, Guid quoteId, QuoteInput i, SalesService s, HttpContext c) => View(c, await s.Quote(id, quoteId, i, Version(c), await Actor(c))));
        g.MapDelete("/opportunities/{id:guid}/quotes/{quoteId:guid}", async (Guid id, Guid quoteId, SalesService s, HttpContext c) => View(c, await s.Quote(id, quoteId, null, Version(c), await Actor(c))));
        g.MapPost("/opportunities/{id:guid}/cares", async (Guid id, CareInput i, SalesService s, HttpContext c) => View(c, await s.Care(id, null, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/cares/{careId:guid}", async (Guid id, Guid careId, CareInput i, SalesService s, HttpContext c) => View(c, await s.Care(id, careId, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/negotiation", async (Guid id, NegotiationInput i, SalesService s, HttpContext c) => View(c, await s.Negotiate(id, i, Version(c), await Actor(c))));
        g.MapPut("/opportunities/{id:guid}/result", async (Guid id, ResultInput i, SalesService s, HttpContext c) => View(c, await s.Result(id, i, Version(c), await Actor(c))));
        foreach (var resource in new[] { "customers", "opportunities" })
        {
            var customer = resource == "customers";
            g.MapGet("/" + resource + "/{id:guid}/history", async (Guid id, SalesService s, HttpContext c, int page = 1, int size = 25) => Results.Ok(await s.History(id, customer, page, size, await Actor(c))));
            g.MapPost("/" + resource + "/{id:guid}/reassign", async (Guid id, ReassignInput i, SalesService s, HttpContext c) => View(c, await s.Reassign(id, customer, i, Version(c), await Actor(c))));
            g.MapPost("/" + resource + "/{id:guid}/archive", async (Guid id, ArchiveInput i, SalesService s, HttpContext c) => View(c, await s.Archive(id, customer, i, Version(c), await Actor(c))));
        }
        g.MapGet("/dashboard", async (SalesReports r, HttpContext c, int year, int month, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null) => Results.Ok(await r.Dashboard(await Actor(c), year, month, companyId, businessUnitId, ownerId)));
        g.MapGet("/targets", async (SalesReports r, HttpContext c, int year, int page = 1, int size = 100, Guid? ownerId = null) => { SalesService.Bounds(page, size); if (year is < 2000 or > 2200) throw new SalesFault(400, "invalid_period", "Năm không hợp lệ"); var q = r.Targets(await Actor(c)).Where(t => t.Year == year); if (ownerId != null) q = q.Where(t => t.OwnerId == ownerId); return Results.Ok(new Page<SalesTarget>(page, size, await q.CountAsync(), await q.OrderBy(t => t.OwnerId).ThenBy(t => t.Month).Skip((page - 1) * size).Take(size).ToArrayAsync())); });
        g.MapPut("/targets", async (TargetUpdate i, SalesReports r, HttpContext c) => Results.Ok(await r.SetTarget(i.Target, i.Versions, await Actor(c))));
        g.MapGet("/trends", async (SalesReports r, HttpContext c, int year, int month, string dimension = "source", Guid? companyId = null, Guid? businessUnitId = null, int months = 12, Guid? ownerId = null) => Results.Ok(await r.Trends(await Actor(c), year, month, dimension, companyId, businessUnitId, months, ownerId)));
    }
    private static void ValidateInput(object? argument)
    {
        if (argument is TargetUpdate target) { if (target.Target == null || target.Versions == null) throw new SalesFault(400, "invalid_body", "Thiếu dữ liệu chỉ tiêu"); ValidateInput(target.Target); }
        if (argument is null || argument.GetType().Namespace != typeof(CustomerInput).Namespace) return;
        foreach (var property in argument.GetType().GetProperties())
        {
            var value = property.GetValue(argument);
            if (property.PropertyType == typeof(string) && (value == null && property.Name != "Classification" || value is string text && text.Length > 4000) || property.PropertyType.IsArray && value == null)
                throw new SalesFault(400, "invalid_body", "Nội dung bắt buộc không được null hoặc vượt giới hạn");
        }
    }
    private static async Task<IResult> Customers(HttpContext c, SalesService s, int page = 1, int size = 25, string? search = null, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null, string? source = null, string? industry = null, string? region = null, string sort = "name", bool archived = false)
    {
        SalesService.Bounds(page, size); var q = s.Customers(await Actor(c)).AsNoTracking().Where(d => d.Archived == archived);
        if (search != null) { var text = SalesRules.Text(search, 200).ToLowerInvariant(); q = q.Where(d => d.NormalizedName.Contains(text) || d.TaxCode.Contains(text)); }
        if (companyId != null) q = q.Where(d => d.CompanyId == companyId); if (businessUnitId != null) q = q.Where(d => d.BusinessUnitId == businessUnitId); if (ownerId != null) q = q.Where(d => d.OwnerId == ownerId);
        if (source != null) q = q.Where(d => d.Source == source); if (industry != null) q = q.Where(d => d.Industry == industry); if (region != null) q = q.Where(d => d.Region == region);
        var total = await q.CountAsync(); q = sort switch { "name" => q.OrderBy(d => d.NormalizedName).ThenBy(d => d.Id), "-name" => q.OrderByDescending(d => d.NormalizedName).ThenBy(d => d.Id), "created" => q.OrderByDescending(d => d.CreatedAt).ThenBy(d => d.Id), _ => throw new SalesFault(400, "invalid_sort", "Trường sắp xếp không hợp lệ") };
        return Results.Ok(new Page<CustomerRow>(page, size, total, await q.Skip((page - 1) * size).Take(size).Select(d => new CustomerRow(d.Id, d.CompanyId, d.BusinessUnitId, d.OwnerId, d.Name, d.TaxCode, d.Industry, d.Region, d.Source, d.Archived, d.Version)).ToArrayAsync()));
    }
    private static async Task<IResult> Opportunities(HttpContext c, SalesService s, int page = 1, int size = 25, string? search = null, Guid? customerId = null, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null, string? stage = null, string? service = null, DateOnly? closeFrom = null, DateOnly? closeTo = null, string sort = "updated", bool archived = false, string? classification = null)
    {
        SalesService.Bounds(page, size); var q = s.Opportunities(await Actor(c)).AsNoTracking().Where(d => d.Archived == archived);
        if (search != null) { var text = SalesRules.Text(search, 200).ToLowerInvariant(); q = q.Where(d => d.Name.ToLower().Contains(text)); }
        if (classification != null) { if (classification == "unclassified") q=q.Where(d=>d.Classification==null); else { SalesRules.Classification(classification); q=q.Where(d=>d.Classification==classification); } }
        if (customerId != null) q = q.Where(d => d.CustomerId == customerId); if (companyId != null) q = q.Where(d => d.CompanyId == companyId); if (businessUnitId != null) q = q.Where(d => d.BusinessUnitId == businessUnitId); if (ownerId != null) q = q.Where(d => d.OwnerId == ownerId);
        if (stage != null) q = q.Where(d => d.Stage == stage); if (service != null) q = q.Where(d => d.Service == service); if (closeFrom != null) q = q.Where(d => d.CloseDate >= closeFrom); if (closeTo != null) q = q.Where(d => d.CloseDate <= closeTo);
        var total = await q.CountAsync(); q = sort switch { "updated" => q.OrderByDescending(d => d.UpdatedAt).ThenBy(d => d.Id), "value" => q.OrderByDescending(d => d.Value).ThenBy(d => d.Id), "close" => q.OrderBy(d => d.CloseDate).ThenBy(d => d.Id), _ => throw new SalesFault(400, "invalid_sort", "Trường sắp xếp không hợp lệ") };
        return Results.Ok(new Page<OpportunityRow>(page, size, total, await q.Skip((page - 1) * size).Take(size).Select(d => new OpportunityRow(d.Id, d.CustomerId, d.CompanyId, d.BusinessUnitId, d.OwnerId, d.Name, d.Stage, d.Value, d.CloseDate, d.NextAction, d.NextDate, d.Version, d.Classification)).ToArrayAsync()));
    }
}
