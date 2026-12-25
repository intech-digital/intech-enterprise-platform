using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementMaterialExports
{
    internal static void MapMaterialExports(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/norms/{revisionId:guid}/export", ExportNorm);
        group.MapGet("/projects/{id:guid}/inventory-register", (Guid id, string? search, string? status, int? offset, int? limit,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
            Inventory(id, search, status, offset, limit, false, http, access, db, ct));
        group.MapGet("/projects/{id:guid}/inventory-register/export", (Guid id, string? search, string? status,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
            Inventory(id, search, status, null, null, true, http, access, db, ct));
    }

    private static async Task<IResult> ExportNorm(Guid id, Guid revisionId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)
            || !(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).Contains(id)) return Results.NotFound();
        var showPrice = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id);
        var number = await db.Set<NormRevision>().Where(row => row.Id == revisionId && row.ProjectId == id)
            .Select(row => (int?)row.Revision).SingleOrDefaultAsync(ct);
        if (!number.HasValue) return Results.NotFound();
        var lines = await db.Set<NormLine>().Where(row => row.RevisionId == revisionId).OrderBy(row => row.Position).Take(2001)
            .Select(row => new { row.MaterialCode, row.UnitSnapshot, row.Quantity, Price = showPrice ? row.ReferencePrice : null }).ToArrayAsync(ct);
        if (lines.Length > 2000) return Results.BadRequest(new { code = "export_limit_exceeded" });
        List<object?[]> rows = [["ĐỊNH MỨC DỰ ÁN", number], [], ["TT", "Mã Hàng", "Đơn vị", "KL duyệt mua", "Đơn giá"]];
        rows.AddRange(lines.Select((line, i) => new object?[] { i + 1, line.MaterialCode, line.UnitSnapshot, line.Quantity, line.Price }));
        return Results.File(ProcurementWorkbook.Write([new("Định mức", rows)]), ProcurementWorkbook.ContentType, "Dinh muc du an.xlsx");
    }

    private static async Task<IResult> Inventory(Guid id, string? search, string? status, int? offset, int? limit, bool export,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (search?.Length > 120 || status is not (null or "all" or "low" or "out" or "none" or "ok" or "available")) return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(id)
            || !(await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct)).Contains(id)
            || export && !(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).Contains(id)) return Results.NotFound();
        var query = InventoryRows(db, id);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(row => row.Code.ToLower().Contains(term) || row.Name.ToLower().Contains(term));
        }
        if (status == "available") query = query.Where(row => row.Available);
        else if (status is not (null or "all")) query = query.Where(row => row.Status == status);
        var ordered = query.OrderBy(row => row.Code).ThenBy(row => row.Id);
        if (!export)
            return Results.Ok(new { count = await query.CountAsync(ct), items = await ordered.Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct) });
        return await ExportInventory(ordered, ct);
    }

    internal static IQueryable<InventoryRow> InventoryRows(ProcurementDbContext db, Guid id)
    {
        var moves = db.Set<StockMovement>().Where(row => row.ProjectId == id && row.ReceiptId == null);
        var usable = moves.Where(row => row.ReversesMovementId == null && !moves.Any(reversal => reversal.ReversesMovementId == row.Id));
        var delivered = from line in db.Set<ProposalLine>()
                        join rev in db.Set<ProposalRevision>() on line.RevisionId equals rev.Id
                        join proposal in db.Set<Proposal>() on rev.ProposalId equals proposal.Id
                        join track in db.Set<PurchaseTracking>() on line.Id equals track.ProposalLineId
                        where proposal.ProjectId == id && proposal.RevokedAt == null && proposal.ArchivedAt == null && track.DeliveredOn.HasValue
                        select line;
        return from link in db.Set<ProjectMaterial>()
                    join material in db.Set<Material>() on link.MaterialId equals material.Id
                    join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                    join project in db.Set<Project>() on link.ProjectId equals project.Id
                    where link.ProjectId == id
                    let received = delivered.Where(row => row.MaterialId == material.Id).Sum(row => row.RequestedQuantity ?? 0)
                        + usable.Where(row => row.MaterialId == material.Id && row.Quantity > 0).Sum(row => row.Quantity)
                    let used = -usable.Where(row => row.MaterialId == material.Id && row.Quantity < 0).Sum(row => row.Quantity)
                    let threshold = link.LowStockThreshold ?? received * 0.2m
                    let balance = received - used
                    let available = project.HasNorm == true && link.IsAvailableFromStock == true
                    let onSite = received > 0 || usable.Any(row => row.MaterialId == material.Id)
                    select new InventoryRow { Id = material.Id, Code = material.Code, Name = material.Name, Unit = unit.Code,
                        Received = received, Used = used, OnHand = balance, Threshold = threshold, Available = available, OrderBy = link.OrderBy,
                        Status = !onSite ? "none" : balance <= 0 ? "out" : balance <= threshold ? "low" : "ok" };
    }

    private static async Task<IResult> ExportInventory(IOrderedQueryable<InventoryRow> ordered, CancellationToken ct)
    {
        var stock = await ordered.Take(2001).ToArrayAsync(ct);
        if (stock.Length > 2000) return Results.BadRequest(new { code = "export_limit_exceeded" });
        List<object?[]> cells = [["TỒN VẬT TƯ TẠI CÔNG TRÌNH"], [], ["Mã hàng", "Nội dung", "ĐVT", "Đã nhận", "Đã dùng", "Còn tại CT",
            "Ngưỡng cảnh báo", "Hàng có sẵn", "Hạn đặt hàng", "Tình trạng"]];
        cells.AddRange(stock.Select(row => new object?[] { row.Code, row.Name, row.Unit, row.Received, row.Used, row.OnHand, row.Threshold,
            row.Available ? "Có" : "", row.OrderBy, row.Status }));
        return Results.File(ProcurementWorkbook.Write([new("Tồn vật tư", cells)]), ProcurementWorkbook.ContentType, "Ton vat tu.xlsx");
    }

    internal sealed class InventoryRow
    {
        public Guid Id { get; init; }
        public required string Code { get; init; }
        public required string Name { get; init; }
        public required string Unit { get; init; }
        public decimal Received { get; init; }
        public decimal Used { get; init; }
        public decimal OnHand { get; init; }
        public decimal Threshold { get; init; }
        public bool Available { get; init; }
        public DateOnly? OrderBy { get; init; }
        public required string Status { get; init; }
    }
}
