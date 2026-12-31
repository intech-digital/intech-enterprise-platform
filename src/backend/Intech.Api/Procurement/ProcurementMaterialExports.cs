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
        if (search?.Length > 120 || status is not (null or "all" or "low" or "out" or "none" or "ok" or "available" or "over-norm" or "not-proposed"))
            return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(id)
            || !(await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct)).Contains(id)
            || export && !(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).Contains(id)) return Results.NotFound();
        var canReadNorm = (await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id);
        var canReadProposals = (await access.ProjectIds(http.User, ProcurementAction.ProposalRead, ct)).Contains(id);
        var norms = canReadNorm
            ? await ProcurementOperationalReports.EffectiveDashboardNorms(db, [id], ct)
            : [];
        var approved = Array.Empty<Guid>();
        var pending = Array.Empty<Guid>();
        if (canReadProposals)
        {
            var proposals = await ProcurementOperationalReports.VisibleProposals(db, db.Set<Proposal>().Where(row => row.RevokedAt == null),
                [id], id, null, null, null).Take(5001).ToArrayAsync(ct);
            if (proposals.Length > 5000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
            var states = await ProcurementOperationalReports.States(db, proposals, ct);
            approved = proposals.Where(row => states[row.RevisionId].Status == "approved").Select(row => row.RevisionId).ToArray();
            pending = proposals.Where(row => states[row.RevisionId].Status == "pending").Select(row => row.RevisionId).ToArray();
        }
        var stock = InventoryRows(db, id);
        var partial = ProcurementFulfillmentCommands.PartlyReceived(db);
        var budget = db.Set<NormLine>().Where(row => norms.Contains(row.RevisionId));
        var requests = from line in db.Set<ProposalLine>()
                       join track in db.Set<PurchaseTracking>() on line.Id equals track.ProposalLineId into matches
                       from track in matches.DefaultIfEmpty()
                       where (approved.Contains(line.RevisionId) || pending.Contains(line.RevisionId))
                           && (track == null || !track.LegacyCancelled)
                       select new { line.Id, line.MaterialId, line.RequestedQuantity, line.RevisionId, line.NormQuantity,
                           DeliveredOn = track == null ? null : track.DeliveredOn };
        var query = from row in stock
                    let norm = budget.Where(line => line.MaterialId == row.Id).Sum(line => line.Quantity)
                    let hasNorm = budget.Any(line => line.MaterialId == row.Id)
                    let committed = requests.Where(line => line.MaterialId == row.Id && (approved.Contains(line.RevisionId) || line.NormQuantity > 0))
                        .Sum(line => line.RequestedQuantity ?? 0)
                    let incoming = requests.Where(line => line.MaterialId == row.Id && approved.Contains(line.RevisionId) && line.DeliveredOn == null)
                        .Sum(line => line.RequestedQuantity ?? 0)
                    let awaited = requests.Where(line => line.MaterialId == row.Id && approved.Contains(line.RevisionId) && line.DeliveredOn != null
                        && partial.Any(receipt => receipt.ProposalLineId == line.Id)).Sum(line => line.RequestedQuantity ?? 0)
                    let arrived = (from receipt in partial
                                   join line in requests on receipt.ProposalLineId equals line.Id
                                   where line.MaterialId == row.Id && approved.Contains(line.RevisionId)
                                   select receipt.Quantity ?? 0).Sum()
                    select new InventoryRow { Id = row.Id, Code = row.Code, Name = row.Name, Unit = row.Unit, Received = row.Received,
                        Used = row.Used, OnHand = row.OnHand, Threshold = row.Threshold, Available = row.Available, OrderBy = row.OrderBy,
                        Status = row.Status, Norm = hasNorm ? norm : null, Incoming = canReadProposals ? incoming + awaited - arrived : null,
                        Unrequested = canReadProposals && hasNorm ? (row.Available || norm <= committed ? 0 : norm - committed) : null };
        var scoped = query;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(row => row.Code.ToLower().Contains(term) || row.Name.ToLower().Contains(term));
        }
        if (status == "available") query = query.Where(row => row.Available);
        else if (status == "over-norm") query = query.Where(row => row.Used > row.Norm);
        else if (status == "not-proposed") query = query.Where(row => row.Unrequested > 0);
        else if (status is not (null or "all")) query = query.Where(row => row.Status == status);
        var ordered = query.OrderBy(row => row.Code).ThenBy(row => row.Id);
        if (!export)
        {
            var onSite = await stock.CountAsync(row => row.Status != "none", ct);
            var low = await stock.CountAsync(row => row.Status == "low", ct);
            var outOfStock = await stock.CountAsync(row => row.Status == "out", ct);
            int? unrequested = canReadNorm && canReadProposals ? await scoped.CountAsync(row => row.Unrequested > 0, ct) : null;
            return Results.Ok(new { count = await query.CountAsync(ct), items = await ordered.Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct), summary = new { onSite, low, outOfStock, unrequested } });
        }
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
        var partial = ProcurementFulfillmentCommands.PartlyReceived(db);
        var parts = from receipt in partial
                    join line in delivered on receipt.ProposalLineId equals line.Id
                    select new { line.MaterialId, receipt.Quantity };
        var whole = delivered.Where(line => !partial.Any(row => row.ProposalLineId == line.Id));
        return from link in db.Set<ProjectMaterial>()
                    join material in db.Set<Material>() on link.MaterialId equals material.Id
                    join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                    join project in db.Set<Project>() on link.ProjectId equals project.Id
                    where link.ProjectId == id
                    let received = whole.Where(row => row.MaterialId == material.Id).Sum(row => row.RequestedQuantity ?? 0)
                        + parts.Where(row => row.MaterialId == material.Id).Sum(row => row.Quantity ?? 0)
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
            "Ngưỡng cảnh báo", "Hàng có sẵn", "Hạn đặt hàng", "Tình trạng", "Định mức", "Đang về", "Định mức chưa đề xuất"]];
        cells.AddRange(stock.Select(row => new object?[] { row.Code, row.Name, row.Unit, row.Received, row.Used, row.OnHand, row.Threshold,
            row.Available ? "Có" : "", row.OrderBy, row.Status, row.Norm, row.Incoming, row.Unrequested }));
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
        public decimal? Norm { get; init; }
        public decimal? Incoming { get; init; }
        public decimal? Unrequested { get; init; }
    }
}
