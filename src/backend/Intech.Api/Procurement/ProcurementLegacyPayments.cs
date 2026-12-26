using System.Text.Json;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementLegacyPayments
{
    internal static void MapLegacyPaymentEvidence(this RouteGroupBuilder group)
    {
        group.MapGet("/legacy-payment-requests", List);
        group.MapGet("/legacy-payment-requests/{id:guid}", Detail);
    }

    private static async Task<IResult> List(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, int? offset,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var allowed = await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct);
        if (allowed.Length == 0) return Results.Forbid();
        if (projectId.HasValue && !allowed.Contains(projectId.Value)) return Results.NotFound();
        var matching = await db.Set<Project>().Where(row => allowed.Contains(row.Id) && row.ArchivedAt == null
            && (!projectId.HasValue || row.Id == projectId) && (!companyId.HasValue || row.CompanyId == companyId)
            && (!unitId.HasValue || row.BusinessUnitId == unitId) && (projectType == null || row.ProjectType == projectType))
            .Select(row => row.Id).ToArrayAsync(ct);
        var visible = db.Set<LegacyPaymentEvidence>().Where(row => row.ProjectIds.All(id => allowed.Contains(id))
            && row.ProjectIds.Any(id => matching.Contains(id)));
        var count = await visible.CountAsync(ct);
        var prices = await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct);
        var items = await visible.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset ?? 0)).Take(25).Select(row => new { row.Id, row.BusinessNumber, row.Supplier, row.Kind,
                row.RequestedOn, row.Recorded, Amount = row.ProjectIds.All(id => prices.Contains(id)) ? (decimal?)row.Amount : null })
            .ToArrayAsync(ct);
        return Results.Ok(new { count, items });
    }

    private static async Task<IResult> Detail(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var allowed = await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct);
        var row = await db.Set<LegacyPaymentEvidence>()
            .SingleOrDefaultAsync(item => item.Id == id && item.ProjectIds.Length > 0 && item.ProjectIds.All(id => allowed.Contains(id)), ct);
        if (row is null) return Results.NotFound();
        var prices = await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct);
        var showPrice = row.ProjectIds.All(prices.Contains);
        var details = JsonSerializer.Deserialize<Evidence>(row.SourceDetails)!;
        return Results.Ok(new { row.Id, row.BusinessNumber, row.Supplier, row.Kind, row.Recorded, row.CreatedAt, row.RequestedOn,
            row.SourceRevision, Amount = showPrice ? (decimal?)row.Amount : null, details.Requester,
            Lines = details.Lines.Select((line, position) => new { position, line.ProjectId, line.Number, line.EvaluationRevisionId, line.LedgerVerified,
                Amount = showPrice ? line.Amount : null, Before = showPrice ? line.Before : null }),
            Steps = details.Steps.Select((step, position) => new { position, step.Person, step.At, step.State }) });
    }

    private sealed record Evidence(string? Requester, Line[] Lines, Step[] Steps);
    private sealed record Line(Guid ProjectId, string? Number, Guid EvaluationRevisionId, bool LedgerVerified, decimal? Amount, decimal? Before);
    private sealed record Step(string? Person, DateTimeOffset? At, string State);
}
