using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementFulfillmentCommands
{
    internal static void MapFulfillmentCommands(this RouteGroupBuilder group)
    {
        group.MapPut("/proposals/{id:guid}/lines/bulk-tracking",
            (Guid id, BulkTrackingInput input, HttpContext http, ProcurementCommands commands) =>
                commands.Run(http, "tracking.bulk", id, input, c => AuthorizeBulk(c, id, input.Field), c => UpdateBulk(c, id, input)));
        group.MapPut("/proposals/{id:guid}/lines/{lineId:guid}/order", (Guid id, Guid lineId, OrderInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "tracking.order", lineId, new { id, input }, c => c.ProposalPermission(id, ProcurementAction.TrackingWrite, allowLegacy: true), async c =>
            {
                await FulfillableLine(c, id, input.RevisionId, lineId, ProcurementAction.TrackingWrite);
                var row = await Tracking(c, lineId, input.ExpectedVersion);
                row.OrderedOn = input.OrderedOn;
                row.CommittedOn = input.CommittedOn;
                row.PromisedOn = input.PromisedOn;
                row.RequestedOn = input.RequestedOn;
                RecordTracking(c, row, "order", input.ExpectedVersion + 1);
                return new(lineId, Version: input.ExpectedVersion + 1);
            }));
        group.MapPut("/proposals/{id:guid}/lines/{lineId:guid}/delivery", (Guid id, Guid lineId, DeliveryInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "tracking.delivery", lineId, new { id, input }, c => c.ProposalPermission(id, ProcurementAction.DeliveryConfirm, allowLegacy: true), async c =>
            {
                await FulfillableLine(c, id, input.RevisionId, lineId, ProcurementAction.DeliveryConfirm);
                Require(input.DeliveredOn <= c.BusinessDate, "invalid_delivery_date");
                var row = await Tracking(c, lineId, input.ExpectedVersion);
                Require(!await c.Db.Set<ReceiptLine>().AnyAsync(line => line.ProposalLineId == lineId, c.Ct), "line_already_received", 409);
                row.DeliveredOn = input.DeliveredOn;
                RecordTracking(c, row, "delivery", input.ExpectedVersion + 1);
                return new(lineId, Version: input.ExpectedVersion + 1);
            }));
        group.MapPut("/proposals/{id:guid}/lines/{lineId:guid}/document-status",
            (Guid id, Guid lineId, DocumentStatusInput input, HttpContext http, ProcurementCommands commands) =>
                commands.Run(http, "tracking.document_status", lineId, new { id, input },
                    async c =>
                    {
                        await c.ProposalPermission(id, ProcurementAction.AttachmentWrite, allowLegacy: true);
                        await DocumentStatusPermission(c, id, lineId, input);
                    }, async c =>
                    {
                        await FulfillableLine(c, id, input.RevisionId, lineId, await DocumentStatusPermission(c, id, lineId, input));
                        var row = await Tracking(c, lineId, input.ExpectedVersion);
                        Require(row.DeliveredOn.HasValue || !input.InvoiceReceived && !input.Handover, "documents_require_delivery", 409);
                        if (!input.Handover && row.HandedOverAt.HasValue)
                            Require(!await c.Db.Set<ReceiptLine>().AnyAsync(line => line.ProposalLineId == lineId && line.Completes, c.Ct), "line_already_received", 409);
                        row.QuoteStamped = input.QuoteStamped;
                        row.InvoiceReceived = input.InvoiceReceived;
                        row.HandedOverAt = input.Handover ? row.HandedOverAt ?? c.Now : null;
                        RecordTracking(c, row, "documents", input.ExpectedVersion + 1);
                        return new(lineId, Version: input.ExpectedVersion + 1);
                    }));
        group.MapPost("/proposals/{id:guid}/receipts", (Guid id, ReceiveInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "receipt.confirm", id, input, c => c.ReceiptPermission(id), c => Receive(c, id, input)));

        group.MapPost("/projects/{id:guid}/inventory/movements", (Guid id, MovementInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stock.record", id, input, c => c.ProjectPermission(id, ProcurementAction.InventoryWrite), async c =>
            {
                var stock = await StockContext(c, id, input.MaterialId, input.WarehouseId);
                var day = input.BusinessDate ?? c.BusinessDate;
                Require(day <= c.BusinessDate, "invalid_stock_date");
                Require(input.Kind is "in" or "use" or "count", "unsupported_movement");
                var balance = await StockBalance(c.Db, id, input.MaterialId, input.WarehouseId, c.Ct);
                var qty = input.Kind == "count" ? Amount(input.Quantity) : Quantity(input.Quantity);
                var delta = input.Kind switch
                {
                    "in" => qty,
                    "use" => -qty,
                    _ => Round((qty - balance.OnHand) * 1000000m) / 1000000m
                };
                if (input.Kind == "count" && delta > 0 || input.Kind == "use" && qty > balance.OnHand + 0.000000001m)
                    Require(input.ConfirmVariance, "confirm_stock_variance");
                var movement = new StockMovement { Id = Guid.NewGuid(), ProjectId = id, MaterialId = input.MaterialId,
                    WarehouseId = input.WarehouseId, Kind = input.Kind, UnitSnapshot = stock.Unit, Quantity = delta,
                    StocktakeQuantity = input.Kind == "count" ? qty : null, BusinessDate = day, RecordedBy = c.UserId, RecordedAt = c.Now };
                c.Db.Add(movement);
                return new(movement.Id, Reason: OptionalText(input.Note, 1200));
            }));
        group.MapPost("/projects/{id:guid}/inventory/movements/{movementId:guid}/reverse",
            (Guid id, Guid movementId, MovementReverseInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stock.reverse", movementId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.InventoryWrite), async c =>
            {
                Require(input.Confirm, "confirm_stock_reverse");
                var move = await c.Db.Set<StockMovement>().SingleOrDefaultAsync(row => row.ProjectId == id && row.Id == movementId, c.Ct)
                    ?? throw new ProcurementCommandFault(404, "resource_not_found");
                Require(move.MaterialId.HasValue && move.ReversesMovementId == null && move.ReceiptId == null, "movement_not_reversible", 409);
                var last = await c.Db.Set<StockMovement>().Where(row => row.ProjectId == id && row.MaterialId == move.MaterialId
                        && row.WarehouseId == move.WarehouseId && row.ReceiptId == null && row.ReversesMovementId == null
                        && !c.Db.Set<StockMovement>().Any(reversal => reversal.ReversesMovementId == row.Id))
                    .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(c.Ct);
                Require(last == move.Id, "movement_not_latest", 409);
                var reversal = new StockMovement { Id = Guid.NewGuid(), ProjectId = id, WarehouseId = move.WarehouseId,
                    MaterialId = move.MaterialId, ReversesMovementId = move.Id, Kind = "reversal", UnitSnapshot = move.UnitSnapshot,
                    Quantity = -move.Quantity, BusinessDate = c.BusinessDate, RecordedBy = c.UserId, RecordedAt = c.Now };
                c.Db.Add(reversal);
                return new(reversal.Id, move.Id, Reason: OptionalText(input.Reason, 1200));
            }));
        group.MapPost("/projects/{id:guid}/inspections", (Guid id, InspectionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "inspection.record", id, input, c => c.ProjectPermission(id, ProcurementAction.InspectionWrite), async c =>
            {
                if (input.ProposalLineId.HasValue)
                {
                    Require(await (from line in c.Db.Set<ProposalLine>()
                                   join rev in c.Db.Set<ProposalRevision>() on line.RevisionId equals rev.Id
                                   join proposal in c.Db.Set<Proposal>() on rev.ProposalId equals proposal.Id
                                   where line.Id == input.ProposalLineId && proposal.ProjectId == id
                                   select line.Id).AnyAsync(c.Ct), "resource_not_found", 404);
                }
                var inspection = new Inspection { Id = Guid.NewGuid(), ProjectId = id, ProposalLineId = input.ProposalLineId,
                    Finding = Text(input.Finding, 4000), RecordedAt = c.Now, RecordedBy = c.UserId };
                if (input.AssetIds is { Length: > 0 })
                {
                    await c.ProjectPermission(id, ProcurementAction.AttachmentWrite);
                    await ValidateAssets(c, id, id, input.AssetIds, "procurement-inspection");
                    c.Db.AddRange(input.AssetIds.Select(assetId => new InspectionEvidence { InspectionId = inspection.Id, AssetId = assetId }));
                }
                c.Db.Add(inspection);
                return new(inspection.Id);
            }));
        group.MapGet("/projects/{id:guid}/inspections", async (Guid id, int? offset, int? limit, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var canInspect = (await access.ProjectIds(http.User, ProcurementAction.InspectionWrite, ct)).Contains(id) ||
                (await access.ProjectIds(http.User, ProcurementAction.InspectionApprove, ct)).Contains(id);
            if (!canInspect) return Results.NotFound();
            var canReadEvidence = (await access.ProjectIds(http.User, ProcurementAction.AttachmentRead, ct)).Contains(id);
            var records = db.Set<Inspection>().Where(row => row.ProjectId == id);
            var count = await records.CountAsync(ct);
            var items = await records.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.RecordedAt, row.Finding,
                    EvidenceCount = canReadEvidence ? db.Set<InspectionEvidence>().Count(evidence => evidence.InspectionId == row.Id) : (int?)null })
                .ToArrayAsync(ct);
            return Results.Ok(new { items, count });
        });
        group.MapGet("/projects/{id:guid}/inventory/{materialId:guid}", async (Guid id, Guid materialId, Guid? warehouseId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(id)) return Results.NotFound();
            var policy = await db.Set<ProjectMaterial>().SingleOrDefaultAsync(row => row.ProjectId == id && row.MaterialId == materialId, ct);
            if (policy is null || warehouseId.HasValue && !await db.Set<Warehouse>().AnyAsync(row => row.Id == warehouseId && row.ProjectId == id, ct))
                return Results.NotFound();
            var stock = await StockBalance(db, id, materialId, warehouseId, ct);
            var threshold = policy.LowStockThreshold ?? stock.Received * 0.2m;
            return Results.Ok(new { stock.Received, stock.Used, stock.OnHand, threshold, LowStock = stock.OnHand <= threshold,
                policy.OrderBy, policy.Version, policy.IsAvailableFromStock, policy.LowStockThreshold });
        });
    }

    private static async Task AuthorizeBulk(ProcurementCommandContext c, Guid id, string? field)
    {
        var permission = field switch
        {
            "deliveredOn" => ProcurementAction.DeliveryConfirm,
            "handover" => ProcurementAction.HandoverWrite,
            "requestedOn" or "orderedOn" or "committedOn" or "promisedOn" or "quoteStamped" or "invoiceReceived"
                => ProcurementAction.TrackingWrite,
            _ => throw new ProcurementCommandFault(400, "invalid_tracking_field")
        };
        await c.ProposalPermission(id, permission, allowLegacy: true);
        if (field is "quoteStamped" or "invoiceReceived" or "handover")
            await c.ProposalPermission(id, ProcurementAction.AttachmentWrite, allowLegacy: true);
    }

    // Order documents and the handover record are separate rights, so only the changed part is checked.
    private static async Task<ProcurementAction> DocumentStatusPermission(ProcurementCommandContext c, Guid id, Guid lineId, DocumentStatusInput input)
    {
        var current = await c.Db.Set<PurchaseTracking>().AsNoTracking().Where(row => row.ProposalLineId == lineId)
            .Select(row => new { row.QuoteStamped, row.InvoiceReceived, row.HandedOverAt }).SingleOrDefaultAsync(c.Ct);
        var handover = input.Handover != (current?.HandedOverAt).HasValue;
        var documents = input.QuoteStamped != (current?.QuoteStamped ?? false) || input.InvoiceReceived != (current?.InvoiceReceived ?? false);
        if (handover) await c.ProposalPermission(id, ProcurementAction.HandoverWrite, allowLegacy: true);
        if (documents || !handover) await c.ProposalPermission(id, ProcurementAction.TrackingWrite, allowLegacy: true);
        return handover ? ProcurementAction.HandoverWrite : ProcurementAction.TrackingWrite;
    }

    private static async Task<CommandOutcome> UpdateBulk(ProcurementCommandContext c, Guid id, BulkTrackingInput input)
    {
        var lines = input.Lines;
        Require(lines is { Length: > 0 and <= 500 } && lines.All(line => line != null && line.ExpectedVersion >= 0)
            && lines.Select(line => line.Id).Distinct().Count() == lines.Length, "invalid_tracking_lines");
        var document = input.Field is "quoteStamped" or "invoiceReceived" or "handover";
        Require(document ? input.Flag.HasValue && !input.Date.HasValue : !input.Flag.HasValue, "invalid_tracking_value");
        if (input.Field == "deliveredOn")
            Require(input.Date.HasValue && input.Date <= c.BusinessDate, "invalid_delivery_date");

        var legacy = await ProcurementQuotationCommands.RequireApprovedProposal(c, id, input.RevisionId, allowLegacy: true);
        var ids = lines!.Select(line => line.Id).ToArray();
        Require(await c.Db.Set<ProposalLine>().CountAsync(row => ids.Contains(row.Id) && row.RevisionId == input.RevisionId, c.Ct) == ids.Length,
            "resource_not_found", 404);
        if (legacy || input.Field is not ("requestedOn" or "committedOn"))
            await RequireApprovedLines(c, input.RevisionId, ids);
        var tracking = await c.Db.Set<PurchaseTracking>().Where(row => ids.Contains(row.ProposalLineId)).ToDictionaryAsync(row => row.ProposalLineId, c.Ct);
        var receipts = await c.Db.Set<ReceiptLine>().Where(row => ids.Contains(row.ProposalLineId))
            .Select(row => new { row.ProposalLineId, row.Completes }).ToArrayAsync(c.Ct);
        // Invoices often arrive after the goods, so papers stay open. Dates close with the receipt.
        var closed = receipts.Where(row => row.Completes || input.Field == "deliveredOn").Select(row => row.ProposalLineId).ToHashSet();
        var papersOpen = input.Field is "quoteStamped" or "invoiceReceived" || input.Field == "handover" && input.Flag == true;
        foreach (var line in lines!)
        {
            if (!tracking.TryGetValue(line.Id, out var row))
            {
                Require(line.ExpectedVersion == 0, "stale_version", 412);
                row = new PurchaseTracking { ProposalLineId = line.Id, Version = 1 };
                c.Db.Add(row);
            }
            else
            {
                c.Advance(row, line.ExpectedVersion);
            }
            Require(!row.LegacyCancelled && (papersOpen || !closed.Contains(line.Id)), "line_tracking_closed", 409);
            Require(row.DeliveredOn.HasValue || input.Field is not ("invoiceReceived" or "handover") || input.Flag == false,
                "documents_require_delivery", 409);
            switch (input.Field)
            {
                case "requestedOn": row.RequestedOn = input.Date; break;
                case "orderedOn": row.OrderedOn = input.Date; break;
                case "committedOn": row.CommittedOn = input.Date; break;
                case "promisedOn": row.PromisedOn = input.Date; break;
                case "deliveredOn": row.DeliveredOn = input.Date; break;
                case "quoteStamped": row.QuoteStamped = input.Flag; break;
                case "invoiceReceived": row.InvoiceReceived = input.Flag; break;
                case "handover": row.HandedOverAt = input.Flag == true ? row.HandedOverAt ?? c.Now : null; break;
            }
            RecordTracking(c, row, document ? "documents" : input.Field == "deliveredOn" ? "delivery" : "order", line.ExpectedVersion + 1);
        }
        return new(id, input.RevisionId);
    }

    private static async Task<CommandOutcome> Receive(ProcurementCommandContext c, Guid proposalId, ReceiveInput input)
    {
        var proposal = await c.ReceiptPermission(proposalId);
        ProcurementProposalCommands.Active(proposal);
        await ProcurementQuotationCommands.RequireApprovedProposal(c, proposalId, input.RevisionId);
        await c.ProposalPermission(proposalId, ProcurementAction.AttachmentWrite);
        Require(input.LineIds is { Length: > 0 and <= 100 }
            && input.LineIds.Distinct().Count() == input.LineIds.Length, "invalid_receipt_lines");
        await ValidateAssets(c, proposal.ProjectId, input.RevisionId, input.AssetIds, "procurement-receipt");
        var lineIds = input.LineIds!;
        var lines = await c.Db.Set<ProposalLine>().Where(row => row.RevisionId == input.RevisionId && lineIds.Contains(row.Id)).ToArrayAsync(c.Ct);
        Require(lines.Length == lineIds.Length, "receipt_line_outside_revision");
        await RequireApprovedLines(c, input.RevisionId, lineIds);
        var earlier = (await c.Db.Set<ReceiptLine>().AsNoTracking().Where(row => lineIds.Contains(row.ProposalLineId)).ToArrayAsync(c.Ct)).ToLookup(row => row.ProposalLineId);
        Require(!earlier.Any(rows => rows.Any(row => row.Completes)), "line_already_received", 409);
        Require(input.Quantities is null || input.Quantities.Keys.All(lineIds.Contains), "invalid_receipt_lines");
        var received = lines.Select(line =>
        {
            var part = input.Quantities is not null && input.Quantities.TryGetValue(line.Id, out var typed) ? Quantity(typed) : (decimal?)null;
            var remaining = line.RequestedQuantity - earlier[line.Id].Sum(row => row.Quantity ?? 0);
            Require(!part.HasValue || part <= remaining, "receipt_quantity_exceeds_remaining", 409);
            return (Line: line.Id, Quantity: part ?? remaining, Completes: !part.HasValue || part == remaining);
        }).ToDictionary(row => row.Line);
        var tracking = await c.Db.Set<PurchaseTracking>().Where(row => lineIds.Contains(row.ProposalLineId)).ToArrayAsync(c.Ct);
        Require(tracking.Length == lines.Length && tracking.All(row => row.DeliveredOn.HasValue), "line_not_delivered", 409);
        var receipt = new Receipt { Id = Guid.NewGuid(), ProposalRevisionId = input.RevisionId, ConfirmedBy = c.UserId,
            ConfirmedAt = c.Now, Note = OptionalText(input.Note, 1200) };
        c.Db.Add(receipt);
        c.Db.AddRange(received.Values.Select(row => new ReceiptLine { ReceiptId = receipt.Id, ProposalRevisionId = input.RevisionId, ProposalLineId = row.Line,
            Quantity = row.Quantity, Completes = row.Completes }));
        c.Db.AddRange(input.AssetIds.Select(assetId => new ReceiptEvidence { ReceiptId = receipt.Id, AssetId = assetId }));
        foreach (var row in tracking)
        {
            var version = c.Advance(row, row.Version);
            var complete = received[row.ProposalLineId].Completes;
            if (complete) row.HandedOverAt = c.Now;
            RecordTracking(c, row, complete ? "receipt" : "receipt_partial", version);
        }
        return new(receipt.Id, input.RevisionId);
    }

    private static async Task ValidateAssets(ProcurementCommandContext c, Guid projectId, Guid targetId, Guid[]? assetIds, string type)
    {
        Require(assetIds is { Length: > 0 and <= 25 } && assetIds.Distinct().Count() == assetIds.Length, "invalid_attachment_references");
        var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == projectId, c.Ct);
        var count = await c.Core.Files.CountAsync(file => assetIds!.Contains(file.Id) && file.CompanyId == project.CompanyId
            && file.BusinessUnitId == project.BusinessUnitId && file.State == "Ready"
            && file.ResourceType == type && file.OwnerId == c.UserId, c.Ct);
        Require(count == assetIds!.Length, "attachment_access_denied", 403);
        Require(!await c.Db.Set<ProcurementDocument>().AnyAsync(row => assetIds.Contains(row.Id)
            && (row.ProjectId != projectId || row.TargetId != targetId || row.ArchivedAt != null), c.Ct), "attachment_access_denied", 403);
    }

    private static async Task FulfillableLine(ProcurementCommandContext c, Guid id, Guid revisionId, Guid lineId, ProcurementAction action)
    {
        var proposal = await c.ProposalPermission(id, action, allowLegacy: true);
        ProcurementProposalCommands.Active(proposal);
        await ProcurementQuotationCommands.RequireApprovedProposal(c, id, revisionId, allowLegacy: true);
        Require(await c.Db.Set<ProposalLine>().AnyAsync(row => row.Id == lineId && row.RevisionId == revisionId, c.Ct),
            "resource_not_found", 404);
        await RequireApprovedLines(c, revisionId, [lineId]);
    }

    private static async Task RequireApprovedLines(ProcurementCommandContext c, Guid revisionId, Guid[] lineIds)
    {
        var lines = await c.Db.Set<ProposalLine>().Where(row => row.RevisionId == revisionId && lineIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.RequestedQuantity, c.Ct);
        var approved = (await ProcurementQuotationCommands.ApprovedAllocations(c, lineIds)).ToLookup(row => row.LineId);
        Require(lineIds.All(id => lines.TryGetValue(id, out var requested) && approved[id].Any(row => row.Native)
            && (approved[id].Count() == 1 || approved[id].All(row => row.Quantity is > 0) && approved[id].Sum(row => row.Quantity) <= requested)),
            "approved_quote_unresolved", 409);
    }

    private sealed record BulkTrackingInput(Guid RevisionId, string Field, DateOnly? Date, bool? Flag, BulkTrackingLine[] Lines);
    private sealed record BulkTrackingLine(Guid Id, long ExpectedVersion);

    private static async Task<PurchaseTracking> Tracking(ProcurementCommandContext c, Guid lineId, long expectedVersion)
    {
        var row = await c.Db.Set<PurchaseTracking>().SingleOrDefaultAsync(row => row.ProposalLineId == lineId, c.Ct);
        if (row is null)
        {
            Require(expectedVersion == 0, "stale_version", 412);
            row = new PurchaseTracking { ProposalLineId = lineId, Version = 1 };
            c.Db.Add(row);
        }
        else
        {
            Require(!row.LegacyCancelled, "line_tracking_closed", 409);
            c.Advance(row, expectedVersion);
        }
        return row;
    }

    internal static void RecordTracking(ProcurementCommandContext c, PurchaseTracking row, string action, long version) =>
        c.Db.Add(new TrackingEvent { Id = Guid.NewGuid(), ProposalLineId = row.ProposalLineId, Version = version,
            Action = action, ActorId = c.UserId, RecordedAt = c.Now, RequestedOn = row.RequestedOn, OrderedOn = row.OrderedOn,
            PromisedOn = row.PromisedOn, CommittedOn = row.CommittedOn, DeliveredOn = row.DeliveredOn, HandedOverAt = row.HandedOverAt });

    private static async Task<ProcurementNormCommands.CatalogItem> StockContext(ProcurementCommandContext c, Guid id, Guid material, Guid? warehouse)
    {
        var items = await ProcurementNormCommands.Catalog(c, id, [material]);
        Require(!warehouse.HasValue || await c.Db.Set<Warehouse>().AnyAsync(row => row.Id == warehouse && row.ProjectId == id, c.Ct),
            "warehouse_outside_project");
        return items[material];
    }

    /// <summary>Receipts of lines that still wait for the rest. Only the received part of those lines is stock.</summary>
    internal static IQueryable<ReceiptLine> PartlyReceived(ProcurementDbContext db) => db.Set<ReceiptLine>()
        .Where(row => !db.Set<ReceiptLine>().Any(done => done.ProposalLineId == row.ProposalLineId && done.Completes));

    internal static async Task<StockTotals> StockBalance(ProcurementDbContext db, Guid project, Guid material, Guid? warehouse, CancellationToken ct)
    {
        var delivered = warehouse.HasValue ? 0 :
            await (from line in db.Set<ProposalLine>()
                   join tracking in db.Set<PurchaseTracking>() on line.Id equals tracking.ProposalLineId
                   join rev in db.Set<ProposalRevision>() on line.RevisionId equals rev.Id
                   join proposal in db.Set<Proposal>() on rev.ProposalId equals proposal.Id
                   where proposal.ProjectId == project && proposal.RevokedAt == null && proposal.ArchivedAt == null
                       && line.MaterialId == material && tracking.DeliveredOn != null && !PartlyReceived(db).Any(row => row.ProposalLineId == line.Id)
                   select line.RequestedQuantity ?? 0).SumAsync(ct)
            + await (from receipt in PartlyReceived(db)
                     join line in db.Set<ProposalLine>() on receipt.ProposalLineId equals line.Id
                     join rev in db.Set<ProposalRevision>() on line.RevisionId equals rev.Id
                     join proposal in db.Set<Proposal>() on rev.ProposalId equals proposal.Id
                     where proposal.ProjectId == project && proposal.RevokedAt == null && proposal.ArchivedAt == null && line.MaterialId == material
                     select receipt.Quantity ?? 0).SumAsync(ct);
        var movements = await db.Set<StockMovement>().Where(row => row.ProjectId == project && row.MaterialId == material
                && (!warehouse.HasValue || row.WarehouseId == warehouse) && row.ReceiptId == null)
            .Select(row => new { row.Id, row.ReversesMovementId, row.Quantity }).ToArrayAsync(ct);
        var reversed = movements.Where(row => row.ReversesMovementId.HasValue).Select(row => row.ReversesMovementId!.Value).ToHashSet();
        var active = movements.Where(row => row.ReversesMovementId == null && !reversed.Contains(row.Id)).ToArray();
        var received = delivered + active.Where(row => row.Quantity > 0).Sum(row => row.Quantity);
        var used = -active.Where(row => row.Quantity < 0).Sum(row => row.Quantity);
        return new(received, used, received - used);
    }

    private sealed record OrderInput(Guid RevisionId, long ExpectedVersion, DateOnly? RequestedOn, DateOnly? OrderedOn, DateOnly? CommittedOn, DateOnly? PromisedOn);
    private sealed record DeliveryInput(Guid RevisionId, long ExpectedVersion, DateOnly DeliveredOn);
    private sealed record DocumentStatusInput(Guid RevisionId, long ExpectedVersion, bool QuoteStamped, bool InvoiceReceived, bool Handover);
    private sealed record ReceiveInput(Guid RevisionId, Guid[] LineIds, Guid[] AssetIds, string? Note, Dictionary<Guid, decimal>? Quantities = null);
    private sealed record MovementInput(Guid MaterialId, Guid? WarehouseId, string Kind, decimal Quantity, DateOnly? BusinessDate, bool ConfirmVariance, string? Note);
    private sealed record MovementReverseInput(bool Confirm, string? Reason);
    private sealed record InspectionInput(Guid? ProposalLineId, string Finding, Guid[]? AssetIds);
    internal sealed record StockTotals(decimal Received, decimal Used, decimal OnHand);
}
