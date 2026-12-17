using Intech.BuildingBlocks;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record CustomerTransfer(bool Synthetic, int SchemaVersion, CustomerInput[] Customers);
public static class SalesTransferEndpoints
{
    public static void MapSalesTransfer(this WebApplication app)
    {
        var group = app.MapGroup("/api/sales/transfer").RequireAuthorization("Admin").WithTags("Sales synthetic transfer");
        group.MapGet("/customers", async (SalesService service, HttpContext ctx, int page = 1, int size = 50, Guid? companyId = null) => {
            SalesService.Bounds(page, size); var a = await SalesEndpoints.Actor(ctx); var q = service.Customers(a).AsNoTracking().Where(c => !c.Archived); if (companyId != null) q = q.Where(c => c.CompanyId == companyId);
            var total = await q.CountAsync(); var rows = await q.OrderBy(c => c.Id).Skip((page - 1) * size).Take(size).Select(c => new CustomerInput(c.CompanyId, c.BusinessUnitId, c.OwnerId, c.Name, c.TaxCode, c.Phone, c.Address, c.Industry, c.Region, c.Source, c.SourceDetail, c.ContactName, c.ContactPosition, c.ContactPhone, c.Email, c.Note)).ToArrayAsync();
            return Results.Ok(new { synthetic = app.Environment.IsEnvironment("Demo") || app.Environment.IsEnvironment("Test"), schemaVersion = 1, page, size, total, customers = rows });
        });
        group.MapPost("/preview", async (CustomerTransfer input, SalesService service, SalesDbContext db, HttpContext ctx) => {
            var rows = await Validate(input, app, service, db, await SalesEndpoints.Actor(ctx));
            return Results.Ok(new { valid = true, count = rows.Count, rows = rows.Select(c => new { c.Name, c.CompanyId, c.OwnerId, c.TaxCode }), warning = "Preview không khóa dữ liệu. Khi nhập vẫn kiểm tra lại quyền, duplicate và constraint." });
        });
        group.MapPost("/import", async (CustomerTransfer input, SalesService service, SalesDbContext db, HttpContext ctx) => {
            var a = await SalesEndpoints.Actor(ctx); await Validate(input, app, service, db, a);
            await using var transaction = await db.Database.BeginTransactionAsync();
            foreach (var customer in input.Customers) await service.CreateCustomer(customer, a);
            await transaction.CommitAsync(); return Results.Ok(new { imported = input.Customers.Length });
        });
        var assistant = app.MapGroup("/api/sales/assistant").RequireAuthorization().WithTags("Sales assistant");
        assistant.MapGet("/status", (ISalesAssistantProvider provider) => Results.Ok(new { available = provider.Available, dailyLimit = SalesAssistantLimits.Daily, maxMessages = SalesAssistantLimits.Messages, maxMessageChars = SalesAssistantLimits.MessageChars, message = "Chỉ gửi nội dung khi bạn đồng ý. Chat không được lưu, bản tóm tắt chỉ lưu sau khi duyệt." }));
        assistant.MapPost("/chat", async (AssistantInput i, SalesAssistant service, HttpContext c) => Results.Ok(new { reply = await service.Chat(i, await SalesEndpoints.Actor(c), c.RequestAborted) }));
        assistant.MapGet("/summaries", async (SalesAssistant service, HttpContext c, int page = 1, int size = 20) => { SalesService.Bounds(page, size); var q = service.Summaries(await SalesEndpoints.Actor(c)); return Results.Ok(new Page<CareSummary>(page, size, await q.CountAsync(), await q.OrderByDescending(s => s.ConsentedAt).ThenBy(s => s.Id).Skip((page - 1) * size).Take(size).ToArrayAsync())); });
        assistant.MapPost("/summaries", async (SummaryInput i, SalesAssistant service, HttpContext c) => Results.Ok(await service.Submit(i, await SalesEndpoints.Actor(c))));
    }
    private static async Task<List<Customer>> Validate(CustomerTransfer input, WebApplication app, SalesService service, SalesDbContext db, SalesActor a)
    {
        if (!(app.Environment.IsEnvironment("Demo") || app.Environment.IsEnvironment("Test")) || !input.Synthetic || input.SchemaVersion != 1 || input.Customers is null || input.Customers.Length is < 1 or > 50) throw new SalesFault(400, "synthetic_transfer_only", "Chỉ nhập 1–50 khách hàng giả lập trong Demo/Test; không restore/reset hoặc dữ liệu thật");
        List<Customer> rows = [];
        foreach (var inputRow in input.Customers)
        {
            if (inputRow is null) throw new SalesFault(400, "invalid_customer", "Thiếu thông tin khách hàng");
            var c = await service.ValidateCustomer(inputRow, a);
            if (rows.Any(r => r.CompanyId == c.CompanyId && (r.NormalizedName == c.NormalizedName || r.TaxCode == c.TaxCode)) || await db.Customers.AnyAsync(r => r.CompanyId == c.CompanyId && (r.NormalizedName == c.NormalizedName || r.TaxCode == c.TaxCode))) throw new SalesFault(409, "customer_duplicate", "Tên hoặc mã số thuế trùng trong công ty; không gộp tự động"); rows.Add(c);
        }
        return rows;
    }
}
