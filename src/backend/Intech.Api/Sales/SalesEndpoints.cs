using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record TargetUpdate(TargetInput Target, long[] Versions);
public static class SalesEndpoints
{
    public static void UseSalesIdentity(this WebApplication app, bool enforceProcurementIsolation)
    {
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api/sales") && ctx.User.Identity?.IsAuthenticated == true)
            {
                var db = ctx.RequestServices.GetRequiredService<FoundationDbContext>();
                var user = await CoreAuthEndpoints.Current(db, ctx);
                var procurement = ctx.RequestServices.GetRequiredService<ProcurementAccess>();
                var access = await SalesIdentity.Resolve(db, user, ctx.TraceIdentifier,
                    !enforceProcurementIsolation || !await procurement.IsProcurementOnly(user.Id, ctx.RequestAborted), ctx.RequestAborted);
                if (access is null)
                {
                    await Results.Forbid().ExecuteAsync(ctx);
                    return;
                }
                ctx.Items[typeof(SalesActor)] = access;
            }
            await next(ctx);
        });
    }

    public static async Task<SalesActor> Actor(HttpContext ctx)
    {
        if (ctx.Items.TryGetValue(typeof(SalesActor), out var access) && access is SalesActor actor) return actor;
        var db = ctx.RequestServices.GetRequiredService<FoundationDbContext>();
        var user = await CoreAuthEndpoints.Current(db, ctx);
        return await SalesIdentity.Resolve(db, user, ctx.TraceIdentifier, inheritedAccess: true, ctx.RequestAborted)
            ?? throw new SalesFault(403, "sales_module_denied", "Tài khoản chưa được cấp quyền Kinh doanh");
    }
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
        g.MapGet("/legacy-reconciliation", LegacyReconciliation.List);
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
        g.MapGet("/sales-activity", async (SalesReports reports, HttpContext c, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null) =>
            Results.Ok(await reports.Activity(await Actor(c), companyId, businessUnitId, ownerId)));
        g.MapGet("/sales-revenue", async (SalesReports reports, HttpContext c, string period = "year", Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null) =>
            Results.Ok(await reports.Revenue(await Actor(c), period, companyId, businessUnitId, ownerId)));
        g.MapGet("/sales-revenue/details", async (SalesReports reports, HttpContext c, Guid ownerId, string period = "year", string result = "won", Guid? companyId = null, Guid? businessUnitId = null, int page = 1, int size = 20) =>
            Results.Ok(await reports.RevenueDetails(await Actor(c), period, result, ownerId, companyId, businessUnitId, page, size)));
        g.MapGet("/targets", async (SalesReports reports, HttpContext c, int year, int page = 1, int size = 100, Guid? ownerId = null, Guid? companyId = null, Guid? businessUnitId = null, bool exactUnit = false) =>
        {
            SalesService.Bounds(page, size);
            if (year is < 2000 or > 2200) throw new SalesFault(400, "invalid_period", "Năm không hợp lệ");
            var query = reports.Targets(await Actor(c)).Where(row => row.Year == year);
            if (ownerId != null) query = query.Where(row => row.OwnerId == ownerId);
            if (companyId != null) query = query.Where(row => row.CompanyId == companyId);
            if (exactUnit || businessUnitId != null) query = query.Where(row => row.BusinessUnitId == businessUnitId);
            return Results.Ok(new Page<SalesTarget>(page, size, await query.CountAsync(), await query.OrderBy(row => row.OwnerId).ThenBy(row => row.Month).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync()));
        });
        g.MapPut("/targets", async (TargetUpdate i, SalesReports r, HttpContext c) => Results.Ok(await r.SetTarget(i.Target, i.Versions, await Actor(c))));
        g.MapGet("/targets/matrix", async (SalesReports r, HttpContext c, int year, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null, int page = 1, int size = 15) =>
            Results.Ok(await r.TargetMatrix(await Actor(c), year, companyId, businessUnitId, ownerId, page, size, c.RequestAborted)));
        g.MapPut("/targets/batch", async (TargetUpdate[] updates, SalesReports r, SalesDbContext db, HttpContext c) => {
            if (updates.Length is < 1 or > 50 || updates.Any(row => row is null)) throw new SalesFault(400, "target_batch_size", "Chọn từ 1 đến 50 dòng chỉ tiêu");
            foreach (var update in updates) ValidateInput(update);
            var ordered = updates.OrderBy(row => row.Target.CompanyId).ThenBy(row => row.Target.BusinessUnitId).ThenBy(row => row.Target.OwnerId).ToArray();
            if (ordered.Select(row => row.Target.Year).Distinct().Count() != 1 || ordered.Select(row => (row.Target.CompanyId, row.Target.BusinessUnitId, row.Target.OwnerId)).Distinct().Count() != ordered.Length)
                throw new SalesFault(400, "target_batch_scope", "Các dòng chỉ tiêu phải khác nhau và cùng một năm");
            var actor = await Actor(c);
            await using var transaction = await db.Database.BeginTransactionAsync(c.RequestAborted);
            foreach (var update in ordered) await r.SetTarget(update.Target, update.Versions, actor);
            await transaction.CommitAsync(c.RequestAborted);
            return Results.NoContent();
        });
        g.MapGet("/targets/actuals", async (SalesReports reports, HttpContext c, int year, Guid companyId, Guid ownerId, Guid? businessUnitId = null) =>
            Results.Ok(await reports.TargetActuals(await Actor(c), year, companyId, businessUnitId, ownerId)));
        g.MapGet("/trends", async (SalesReports r, HttpContext c, int year, int month, string dimension = "source", Guid? companyId = null, Guid? businessUnitId = null, int months = 12, Guid? ownerId = null) => Results.Ok(await r.Trends(await Actor(c), year, month, dimension, companyId, businessUnitId, months, ownerId)));
        g.MapGet("/trends/summary", async (SalesReports r, HttpContext c, int year, int month, string dimension = "industry", Guid? companyId = null, Guid? businessUnitId = null, int months = 12, Guid? ownerId = null) => Results.Ok(await r.TrendsSummary(await Actor(c), year, month, dimension, companyId, businessUnitId, months, ownerId)));
        g.MapGet("/customers/{id:guid}/timeline", async (Guid id, SalesService service, HttpContext c, string? category = null, int page = 1, int size = 20, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null) =>
            Results.Ok(await service.CustomerTimeline(id, category, page, size, await Actor(c), companyId, businessUnitId, ownerId)));
        g.MapGet("/customers/history-index", async (SalesService service, HttpContext c, string? search = null, int page = 1, int size = 15, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null) =>
            Results.Ok(await service.HistoryCustomers(search, page, size, await Actor(c), companyId, businessUnitId, ownerId)));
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
    private static async Task<IResult> Customers(HttpContext c, SalesService s, AlertEngine alerts, int page = 1, int size = 25, string? search = null, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null, string? source = null, string? industry = null, string? region = null, string sort = "name", bool archived = false, bool includeSummary = false)
    {
        SalesService.Bounds(page, size);
        var actor = await Actor(c);
        var customers = s.Customers(actor).AsNoTracking().Where(row => row.Archived == archived);
        if (search != null)
        {
            var text = SalesRules.Text(search, 200).ToLowerInvariant();
            customers = customers.Where(row => row.NormalizedName.Contains(text) || row.TaxCode.Contains(text) || row.Phone.Contains(text) || row.ContactPhone.Contains(text) || row.ContactName.ToLower().Contains(text));
        }
        if (companyId != null) customers = customers.Where(row => row.CompanyId == companyId);
        if (businessUnitId != null) customers = customers.Where(row => row.BusinessUnitId == businessUnitId);
        if (ownerId != null) customers = customers.Where(row => row.OwnerId == ownerId);
        if (source != null) customers = customers.Where(row => row.Source == source);
        if (industry != null) customers = customers.Where(row => row.Industry == industry);
        if (region != null) customers = customers.Where(row => row.Region == region);

        var projects = s.Opportunities(actor).AsNoTracking().Where(row => !row.Archived);
        if (companyId != null) projects = projects.Where(row => row.CompanyId == companyId);
        if (businessUnitId != null) projects = projects.Where(row => row.BusinessUnitId == businessUnitId);
        if (ownerId != null) projects = projects.Where(row => row.OwnerId == ownerId);
        var open = projects.Where(row => SalesRules.Open.Contains(row.Stage));
        var ordered = sort switch
        {
            "name" => customers.OrderBy(row => row.NormalizedName).ThenBy(row => row.Id),
            "-name" => customers.OrderByDescending(row => row.NormalizedName).ThenBy(row => row.Id),
            "created" => customers.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id),
            "value" => customers.OrderByDescending(row => open.Where(project => project.CustomerId == row.Id).Sum(project => (decimal?)project.Value) ?? 0).ThenBy(row => row.NormalizedName).ThenBy(row => row.Id),
            _ => throw new SalesFault(400, "invalid_sort", "Trường sắp xếp không hợp lệ")
        };
        var total = await customers.CountAsync(c.RequestAborted);
        var rows = await ordered.Skip((page - 1) * size).Take(size).Select(row => new CustomerRow(row.Id, row.CompanyId, row.BusinessUnitId, row.OwnerId, row.Name, row.TaxCode, row.Industry, row.Region, row.Source, row.Archived, row.Version)
        {
            Summary = includeSummary ? new CustomerRegisterSummary(row.Phone, row.ContactName, row.ContactPhone, row.SourceDetail,
                open.Count(project => project.CustomerId == row.Id),
                open.Where(project => project.CustomerId == row.Id).Sum(project => (decimal?)project.Value) ?? 0,
                projects.Count(project => project.CustomerId == row.Id && project.Stage == "trung"), null) : null
        }).ToArrayAsync(c.RequestAborted);
        if (includeSummary && rows.Length > 0 && !archived)
        {
            var customerIds = rows.Select(row => row.Id).ToArray();
            var selectedProjects = await open.Where(row => row.CustomerId.HasValue && customerIds.Contains(row.CustomerId.Value))
                .Select(row => new { row.Id, row.CustomerId }).Take(5001).ToArrayAsync(c.RequestAborted);
            // Use the same detector as Alerts within its batch bound. An unavailable indicator stays unknown.
            if (selectedProjects.Length <= 5000)
            {
                var overdue = selectedProjects.Length == 0 ? new HashSet<Guid>() :
                    (await alerts.Current(actor, resources: selectedProjects.Select(row => row.Id).ToArray()))
                    .Where(row => row.Category == "over").Select(row => row.OpportunityId).ToHashSet();
                var affected = selectedProjects.Where(row => overdue.Contains(row.Id)).Select(row => row.CustomerId).ToHashSet();
                rows = rows.Select(row => row with { Summary = row.Summary! with { Overdue = affected.Contains(row.Id) } }).ToArray();
            }
        }
        return Results.Ok(new Page<CustomerRow>(page, size, total, rows));
    }
    private static async Task<IResult> Opportunities(HttpContext c, SalesService s, Intech.Sales.Automation.AlertEngine alerts, int page = 1, int size = 25, string? search = null, Guid? customerId = null, Guid? companyId = null, Guid? businessUnitId = null, Guid? ownerId = null, string? stage = null, string? service = null, DateOnly? closeFrom = null, DateOnly? closeTo = null, string sort = "updated", bool archived = false, string? classification = null, bool includeSummary = false, bool activeOnly = false)
    {
        SalesService.Bounds(page, size);
        var actor = await Actor(c);
        var visibleCustomers = s.Customers(actor).AsNoTracking();
        var q = s.Opportunities(actor).AsNoTracking().Where(d => d.Archived == archived);
        if (activeOnly) q = q.Where(d => SalesRules.Open.Contains(d.Stage));
        if (search != null)
        {
            var text = SalesRules.Text(search, 200).ToLowerInvariant();
            q = q.Where(d => d.Name.ToLower().Contains(text) || visibleCustomers.Any(customer => customer.Id == d.CustomerId && customer.NormalizedName.Contains(text)));
        }
        if (classification != null) { if (classification == "unclassified") q=q.Where(d=>d.Classification==null); else { SalesRules.Classification(classification); q=q.Where(d=>d.Classification==classification); } }
        if (customerId != null) q = q.Where(d => d.CustomerId == customerId); if (companyId != null) q = q.Where(d => d.CompanyId == companyId); if (businessUnitId != null) q = q.Where(d => d.BusinessUnitId == businessUnitId);
        if (ownerId == Guid.Empty) q = q.Where(d => d.OwnerId == null);
        else if (ownerId != null) q = q.Where(d => d.OwnerId == ownerId);
        if (service != null) q = q.Where(d => d.Service == service); if (closeFrom != null) q = q.Where(d => d.CloseDate >= closeFrom); if (closeTo != null) q = q.Where(d => d.CloseDate <= closeTo);
        var stages = includeSummary ? await q.GroupBy(d => d.Stage).Select(g => new AmountGroup(g.Key, g.Count(), g.Sum(d => d.Stage == "trung" && d.ContractValue != 0 ? d.ContractValue : d.Value))).ToArrayAsync() : null;
        if (stage != null) q = q.Where(d => d.Stage == stage);
        var total = await q.CountAsync();
        q = sort switch { "updated" => q.OrderByDescending(d => d.UpdatedAt).ThenBy(d => d.Id), "value" => q.OrderByDescending(d => d.Value).ThenBy(d => d.Id), "close" => q.OrderBy(d => d.CloseDate).ThenBy(d => d.Id), _ => throw new SalesFault(400, "invalid_sort", "Trường sắp xếp không hợp lệ") };
        var items = await q.Skip((page - 1) * size).Take(size).Select(d => new OpportunityRow(d.Id, d.CustomerId, d.CompanyId, d.BusinessUnitId, d.OwnerId, d.Name, d.Stage, d.Value, d.CloseDate, d.NextAction, d.NextDate, d.Version, d.Classification,
            visibleCustomers.Where(customer => customer.Id == d.CustomerId).Select(customer => customer.Name).FirstOrDefault(), d.Team, d.Service, d.Source, d.SourceDetail, d.ContactName, d.ContactPosition, d.ContactPhone, d.ContactEmail, d.UpdatedAt, d.ContractValue)).ToArrayAsync();
        if (stages == null) return Results.Ok(new Page<OpportunityRow>(page, size, total, items));
        var findings = await alerts.Current(actor, resources: items.Select(item => item.Id).ToArray());
        return Results.Ok(new { PageNumber = page, PageSize = size, Total = total, Items = items, Stages = stages, TotalValue = stages.Where(s => stage == null || s.Key == stage).Sum(s => s.Value), Alerts = findings });
    }
}
