using System.Text.Json.Serialization;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementSupplierOrders
{
    private static void MapWrites(RouteGroupBuilder group)
    {
        group.MapPut("/supplier-orders/{proposalId:guid}/{supplierId:guid}", (Guid proposalId, Guid supplierId, OrderInput input, HttpContext http,
            ProcurementCommands commands) => commands.Run(http, "supplier_order.update", proposalId, new { supplierId, input }, c => CanWrite(c, proposalId), async c =>
            {
                var order = await Order(c, proposalId, supplierId, input.ExpectedVersion);
                var note = OptionalText(input.Note, 1200);
                if (order.Note != note) Log(c, order.Id, "note", detail: note);
                order.Note = note;
                return new(order.Id, proposalId, input.ExpectedVersion + 1);
            }));
        group.MapPut("/supplier-orders/{proposalId:guid}/{supplierId:guid}/needs", (Guid proposalId, Guid supplierId, NeedInput input, HttpContext http,
            ProcurementCommands commands) => commands.Run(http, "supplier_order.need", proposalId, new { supplierId, input }, c => CanWrite(c, proposalId), async c =>
            {
                var order = await Need(c, proposalId, supplierId, input.ExpectedVersion, input.Kind, input.Needed);
                return new(order.Id, proposalId, input.ExpectedVersion + 1);
            }));
        group.MapPut("/supplier-orders/needs", (NeedsInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier_order.need", Target(input.Orders?.Select(row => row.ProposalId).ToArray()), input, async c =>
            {
                Require(input.Orders is { Length: > 0 and <= 50 } && input.Orders.Select(row => (row.ProposalId, row.SupplierId)).Distinct().Count() == input.Orders.Length, "invalid_document_selection");
                foreach (var proposal in input.Orders!.Select(row => row.ProposalId).Distinct()) await CanWrite(c, proposal);
            }, async c =>
            {
                foreach (var row in input.Orders!.OrderBy(row => row.ProposalId).ThenBy(row => row.SupplierId))
                    await Need(c, row.ProposalId, row.SupplierId, row.ExpectedVersion, input.Kind, input.Needed);
                return new(Target(input.Orders!.Select(row => row.ProposalId).ToArray()));
            }));
        group.MapPut("/supplier-orders/{proposalId:guid}/{supplierId:guid}/unmark", (Guid proposalId, Guid supplierId, UnmarkInput input, HttpContext http,
            ProcurementCommands commands) => commands.Run(http, "supplier_order.unmark", proposalId, new { supplierId, input }, c => CanWrite(c, proposalId), async c =>
            {
                // The delivery note is part of the goods receipt, so it is not cleared here.
                Require(input.Kind is OrderDocumentKinds.Quotation or OrderDocumentKinds.Invoice, "invalid_document_kind");
                var order = await Order(c, proposalId, supplierId, input.ExpectedVersion);
                var quotes = (await Approved(c.Db, c.Db.Set<Proposal>().Where(row => row.Id == proposalId), c.Ct)).Where(row => row.SupplierId == supplierId)
                    .Select(row => row.QuoteId).ToArray();
                var rows = await c.Db.Set<PurchaseTracking>().AsTracking().Where(row => c.Db.Set<QuoteLine>().Any(share => share.ProposalLineId == row.ProposalLineId
                    && quotes.Contains(share.QuoteId))).ToArrayAsync(c.Ct);
                foreach (var row in rows.Where(row => (input.Kind == OrderDocumentKinds.Quotation ? row.QuoteStamped : row.InvoiceReceived) == true))
                {
                    var version = c.Advance(row, row.Version);
                    if (input.Kind == OrderDocumentKinds.Quotation) row.QuoteStamped = false; else row.InvoiceReceived = false;
                    ProcurementFulfillmentCommands.RecordTracking(c, row, "documents", version);
                }
                Log(c, order.Id, "unmarked", input.Kind);
                return new(order.Id, proposalId, input.ExpectedVersion + 1);
            }));
        group.MapPost("/supplier-orders/{proposalId:guid}/{supplierId:guid}/documents", (Guid proposalId, Guid supplierId, PaperInput input, HttpContext http,
            ProcurementCommands commands) => commands.Run(http, "supplier_order.document", proposalId, new { supplierId, input }, c => CanWrite(c, proposalId), async c =>
            {
                Require(OrderDocumentKinds.Find(input.Kind) is not null, "invalid_document_kind");
                var order = await Order(c, proposalId, supplierId, null);
                Require(await c.Db.Set<OrderDocument>().CountAsync(row => row.OrderId == order.Id && row.RemovedAt == null, c.Ct) < 200, "document_limit", 409);
                var document = new OrderDocument { Id = Guid.NewGuid(), OrderId = order.Id, Kind = input.Kind, Number = OptionalText(input.Number, 80),
                    IssuedOn = input.IssuedOn, Amount = input.Amount is { } amount ? Amount(amount) : null, Note = OptionalText(input.Note, 400),
                    RecordedBy = c.UserId, RecordedAt = c.Now, Version = 1 };
                c.Db.Add(document);
                return new(document.Id, order.Id, 1);
            }));
        group.MapPut("/supplier-orders/{proposalId:guid}/{supplierId:guid}/documents/{id:guid}", (Guid proposalId, Guid supplierId, Guid id, PaperEdit input,
            HttpContext http, ProcurementCommands commands) => commands.Run(http, "supplier_order.document_edit", id, new { proposalId, supplierId, input },
            c => CanWrite(c, proposalId), async c =>
            {
                var document = await OpenPaper(c, proposalId, supplierId, id);
                var version = c.Advance(document, input.ExpectedVersion);
                var number = OptionalText(input.Number, 80);
                var note = OptionalText(input.Note, 400);
                // Someone who cannot see the amount must not clear it, and the history never shows it.
                var seesAmount = await c.Access.Proposals(c.UserId, await c.Access.Scope(c.Actor, ProcurementAction.PriceRead, c.Ct)).AnyAsync(row => row.Id == proposalId, c.Ct);
                var amount = !seesAmount ? document.Amount : input.Amount is { } value ? Amount(value) : null;
                List<string> changes = [];
                if (document.Number != number) changes.Add($"Số chứng từ: {document.Number ?? "trống"} → {number ?? "trống"}");
                if (document.IssuedOn != input.IssuedOn) changes.Add($"Ngày: {DayText(document.IssuedOn)} → {DayText(input.IssuedOn)}");
                if (document.Amount != amount) changes.Add("Đã đổi số tiền");
                if (document.Note != note) changes.Add("Đã đổi ghi chú");
                (document.Number, document.IssuedOn, document.Amount, document.Note) = (number, input.IssuedOn, amount, note);
                if (changes.Count > 0) Log(c, document.OrderId, "edited", document.Kind, id, string.Join("; ", changes));
                return new(id, proposalId, version);
            }));
        group.MapPut("/supplier-orders/{proposalId:guid}/{supplierId:guid}/documents/{id:guid}/remove", (Guid proposalId, Guid supplierId, Guid id, RemoveInput input,
            HttpContext http, ProcurementCommands commands) => commands.Run(http, "supplier_order.document_remove", id, new { proposalId, supplierId, input },
            c => CanWrite(c, proposalId), async c =>
            {
                var document = await OpenPaper(c, proposalId, supplierId, id);
                var version = c.Advance(document, input.ExpectedVersion);
                document.RemovedAt = c.Now;
                document.RemovedBy = c.UserId;
                return new(id, proposalId, version);
            }));
        group.MapPost("/supplier-orders/handover", (HandoverInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier_order.handover", Target(input.DocumentIds), input,
                c => CanTouch(c, input.DocumentIds, ProcurementAction.TrackingWrite, ProcurementAction.AttachmentWrite), c => HandOver(c, input)));
        group.MapPost("/supplier-orders/decision", (PaperDecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier_order.decide", Target(input.DocumentIds), input, async c =>
            {
                Require(input.Party is "accounting" or "records", "invalid_document_party");
                await CanTouch(c, input.DocumentIds, input.Party == "records" ? ProcurementAction.QualityPapersReceive : ProcurementAction.OrderPapersReceive);
            }, c => Decide(c, input)));
    }

    private static async Task<SupplierOrder> Need(ProcurementCommandContext c, Guid proposalId, Guid supplierId, long expected, string kind, bool needed)
    {
        Require(OrderDocumentKinds.Find(kind) is not null, "invalid_document_kind");
        var order = await Order(c, proposalId, supplierId, expected);
        order.NeededKinds = Marked(order.NeededKinds, kind, needed);
        order.SkippedKinds = Marked(order.SkippedKinds, kind, !needed);
        Log(c, order.Id, needed ? "needed" : "skipped", kind);
        return order;
    }

    private static Guid Target(Guid[]? ids) => ids?.Order().FirstOrDefault() ?? Guid.Empty;

    private static string[] Marked(string[] kinds, string kind, bool on) => on ? [.. kinds.Where(row => row != kind), kind] : [.. kinds.Where(row => row != kind)];

    private static string DayText(DateOnly? day) => day?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "trống";

    private static void Log(ProcurementCommandContext c, Guid order, string action, string? kind = null, Guid? document = null, string? detail = null) =>
        c.Db.Add(new OrderEvent { Id = Guid.NewGuid(), OrderId = order, Action = action, Kind = kind, DocumentId = document,
            Detail = detail?.Length > 1200 ? detail[..1200] : detail, ActorId = c.UserId, At = c.Now });

    /// <summary>A paper that purchasing still holds: never handed over, or returned.</summary>
    private static async Task<OrderDocument> OpenPaper(ProcurementCommandContext c, Guid proposalId, Guid supplierId, Guid id)
    {
        var document = await (from row in c.Db.Set<OrderDocument>().AsTracking()
                              join order in c.Db.Set<SupplierOrder>() on row.OrderId equals order.Id
                              where row.Id == id && row.RemovedAt == null && order.ProposalId == proposalId && order.SupplierId == supplierId
                              select row).SingleOrDefaultAsync(c.Ct) ?? throw new ProcurementCommandFault(404, "resource_not_found");
        var last = await c.Db.Set<OrderHandover>().Where(row => row.DocumentId == id).OrderByDescending(row => row.Position).FirstOrDefaultAsync(c.Ct);
        Require(last is null || last.Outcome == Returned, "order_document_handed_over", 409);
        return document;
    }

    private static async Task CanWrite(ProcurementCommandContext c, Guid proposal)
    {
        await c.ProposalPermission(proposal, ProcurementAction.TrackingWrite, allowLegacy: true);
        await c.ProposalPermission(proposal, ProcurementAction.AttachmentWrite, allowLegacy: true);
    }

    private static async Task CanTouch(ProcurementCommandContext c, Guid[]? ids, params ProcurementAction[] actions)
    {
        Require(ids is { Length: > 0 and <= 200 } && ids.Distinct().Count() == ids.Length, "invalid_document_selection");
        var orders = await (from document in c.Db.Set<OrderDocument>()
                            join order in c.Db.Set<SupplierOrder>() on document.OrderId equals order.Id
                            where ids!.Contains(document.Id) && document.RemovedAt == null
                            select order.ProposalId).ToArrayAsync(c.Ct);
        Require(orders.Length == ids!.Length, "resource_not_found", 404);
        foreach (var proposal in orders.Distinct())
            foreach (var action in actions)
                await c.ProposalPermission(proposal, action, allowLegacy: true);
    }

    /// <summary>The record of an order that really exists in an approved comparison. It is created on first use.</summary>
    private static async Task<SupplierOrder> Order(ProcurementCommandContext c, Guid proposalId, Guid supplierId, long? expected)
    {
        var proposals = c.Db.Set<Proposal>().Where(row => row.Id == proposalId);
        ProcurementProposalCommands.Active(await proposals.SingleAsync(c.Ct));
        Require((await Approved(c.Db, proposals, c.Ct)).Any(row => row.SupplierId == supplierId), "resource_not_found", 404);
        var order = await c.Db.Set<SupplierOrder>().AsTracking().SingleOrDefaultAsync(row => row.ProposalId == proposalId && row.SupplierId == supplierId, c.Ct);
        if (order is null)
        {
            Require(expected is null or 0, "stale_version", 412);
            order = new SupplierOrder { Id = Guid.NewGuid(), ProposalId = proposalId, SupplierId = supplierId, Version = expected is null ? 0 : 1 };
            c.Db.Add(order);
        }
        else if (expected is { } version)
        {
            c.Advance(order, version);
        }
        return order;
    }

    private static async Task<CommandOutcome> HandOver(ProcurementCommandContext c, HandoverInput input)
    {
        var note = OptionalText(input.Note, 400);
        var rows = await (from document in c.Db.Set<OrderDocument>()
                          join order in c.Db.Set<SupplierOrder>() on document.OrderId equals order.Id
                          join proposal in c.Db.Set<Proposal>() on order.ProposalId equals proposal.Id
                          join project in c.Db.Set<Project>() on proposal.ProjectId equals project.Id
                          join supplier in c.Db.Set<Supplier>() on order.SupplierId equals supplier.Id
                          where input.DocumentIds.Contains(document.Id)
                          select new { document.Id, document.Kind, document.OrderId, Proposal = proposal, project.CompanyId, project.ShortName, Supplier = supplier.Name }).ToArrayAsync(c.Ct);
        var companyIds = rows.Select(row => row.CompanyId).Distinct().ToArray();
        var companies = await c.Core.Companies.Where(row => companyIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Code, c.Ct);
        var history = (await c.Db.Set<OrderHandover>().AsNoTracking().Where(row => input.DocumentIds.Contains(row.DocumentId)).ToArrayAsync(c.Ct)).ToLookup(row => row.DocumentId);
        foreach (var row in rows)
        {
            ProcurementProposalCommands.Active(row.Proposal);
            Require(history[row.Id].All(item => item.Outcome == Returned), "order_document_handed_over", 409);
            c.Db.Add(new OrderHandover { Id = Guid.NewGuid(), DocumentId = row.Id, Position = history[row.Id].Count(), SentBy = c.UserId, SentAt = c.Now, Note = note,
                OrderCode = Code(row.Proposal.OrderNumber, companies.GetValueOrDefault(row.CompanyId), row.ShortName, row.Supplier) });
        }
        foreach (var batch in rows.GroupBy(row => (row.Proposal.ProjectId, Records: OrderDocumentKinds.Find(row.Kind)?.Records == true)))
        {
            var action = batch.Key.Records ? ProcurementAction.QualityPapersReceive : ProcurementAction.OrderPapersReceive;
            foreach (var person in (await c.Access.Holders(batch.Key.ProjectId, Receiving(action), c.Ct)).Where(person => person != c.UserId))
                Notify(c, person, batch.Key.ProjectId, action, ProcurementNotificationSource.OrderPapers, batch.Select(row => (row.OrderId, row.Id)));
        }
        return new(Target(input.DocumentIds));
    }

    private static async Task<CommandOutcome> Decide(ProcurementCommandContext c, PaperDecisionInput input)
    {
        var reason = OptionalText(input.Reason, 1200);
        Require(input.Approve || reason is not null, "decision_reason_required");
        var kinds = await c.Db.Set<OrderDocument>().Where(row => input.DocumentIds.Contains(row.Id)).Select(row => row.Kind).ToArrayAsync(c.Ct);
        Require(kinds.All(kind => (OrderDocumentKinds.Find(kind)?.Records == true) == (input.Party == "records")), "invalid_document_party");
        var waiting = await c.Db.Set<OrderHandover>().AsTracking().Where(row => input.DocumentIds.Contains(row.DocumentId) && row.Outcome == null).ToArrayAsync(c.Ct);
        Require(waiting.Length == input.DocumentIds.Length, "order_document_not_waiting", 409);
        foreach (var row in waiting)
        {
            row.Outcome = input.Approve ? Received : Returned;
            row.DecidedBy = c.UserId;
            row.DecidedAt = c.Now;
            row.Reason = reason;
        }
        if (!input.Approve)
        {
            var papers = await (from document in c.Db.Set<OrderDocument>()
                                join order in c.Db.Set<SupplierOrder>() on document.OrderId equals order.Id
                                join proposal in c.Db.Set<Proposal>() on order.ProposalId equals proposal.Id
                                where input.DocumentIds.Contains(document.Id)
                                select new { document.Id, document.OrderId, proposal.ProjectId }).ToDictionaryAsync(row => row.Id, c.Ct);
            foreach (var batch in waiting.Where(row => row.SentBy != c.UserId).GroupBy(row => (row.SentBy, papers[row.DocumentId].ProjectId)))
                Notify(c, batch.Key.SentBy, batch.Key.ProjectId, ProcurementAction.TrackingWrite, ProcurementNotificationSource.OrderReturned,
                    batch.Select(row => (papers[row.DocumentId].OrderId, row.DocumentId)));
        }
        return new(Target(input.DocumentIds), State: input.Approve ? Received : Returned);
    }

    /// <summary>Everything a person needs to get the message, open the order and confirm its papers.</summary>
    private static ProcurementAction[] Receiving(ProcurementAction action) => [action, ProcurementAction.NotificationRead, ProcurementAction.ProposalRead,
        ProcurementAction.AttachmentRead, ProcurementAction.SupplierRead];

    private static void Notify(ProcurementCommandContext c, Guid person, Guid project, ProcurementAction action, string code, IEnumerable<(Guid Order, Guid Document)> papers)
    {
        var rows = papers.OrderBy(row => row.Order).ToArray();
        c.Db.Add(new ProcurementNotice { Id = Guid.NewGuid(), OrderId = rows[0].Order, DocumentIds = rows.Select(row => row.Document).ToArray(), RecipientId = person,
            ProjectIds = [project], RequiredAction = action, Code = code, RecordedAt = c.Now });
    }

    private sealed record OrderInput(long ExpectedVersion, string? Note);
    private sealed record NeedInput(long ExpectedVersion, string Kind, bool Needed);
    private sealed record OrderRef(Guid ProposalId, Guid SupplierId, long ExpectedVersion);
    private sealed record NeedsInput(OrderRef[] Orders, string Kind, bool Needed);
    private sealed record UnmarkInput(long ExpectedVersion, string Kind);
    private sealed record PaperEdit(long ExpectedVersion, string? Number, DateOnly? IssuedOn,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal? Amount, string? Note);
    private sealed record PaperInput(string Kind, string? Number, DateOnly? IssuedOn,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal? Amount, string? Note);
    private sealed record RemoveInput(long ExpectedVersion);
    private sealed record HandoverInput(Guid[] DocumentIds, string? Note = null);
    private sealed record PaperDecisionInput(string Party, Guid[] DocumentIds, bool Approve, string? Reason = null);
}
