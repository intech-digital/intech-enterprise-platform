using System.Globalization;
using System.Text;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using System.Text.Json.Serialization;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

/// <summary>
/// An order is everything one supplier delivers for one proposal. It follows from the approved comparisons,
/// so nobody creates it by hand. Missing papers are only reported and never stop another step.
/// </summary>
internal static partial class ProcurementSupplierOrders
{
    private const string NotNeeded = "none";
    private const string Missing = "missing";
    private const string Received = "received";
    private const string Returned = "returned";
    private const int OrderLimit = 5000;
    private const int HistoryLimit = 500;

    internal static void MapSupplierOrders(this RouteGroupBuilder group)
    {
        group.MapGet("/supplier-orders", List);
        group.MapGet("/supplier-orders/export", Export);
        group.MapGet("/supplier-orders/waiting", Waiting);
        group.MapGet("/supplier-orders/{proposalId:guid}/{supplierId:guid}", Detail);
        MapWrites(group);
    }

    internal static string? OrderNumber(string? value) => OptionalText(value, 40);

    /// <summary>The Excel rule: order number and company code, project short name, supplier name, joined by "_".</summary>
    internal static string? Code(string? number, string? company, string? project, string supplier)
    {
        var (order, owner, site, seller) = (Part(number), Part(company), Part(project), Part(supplier));
        if (order.Length == 0 || site.Length == 0 || seller.Length == 0) return null;
        // Some people type the company code with the number.
        return $"{order}{(order.EndsWith(owner, StringComparison.Ordinal) ? "" : owner)}_{site}_{seller}";
    }

    private static string Part(string? value)
    {
        var text = new StringBuilder();
        foreach (var letter in (value ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark && letter != '_' && !char.IsWhiteSpace(letter) && !char.IsControl(letter))
                text.Append(letter is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(letter));
        return text.ToString();
    }

    /// <summary>What the checklists of the supplier orders say about single proposal lines.</summary>
    /// <param name="Quotation">Lines that lack no stamped quotation: recorded, or not applicable. The next two sets work the same way.</param>
    /// <param name="Others">Lines whose order still misses another needed paper, such as the contract or CO/CQ.</param>
    /// <param name="Skipped">Lines for which a kind was marked as not applicable.</param>
    /// <param name="Ordered">Lines that belong to a supplier order. Only filled on request.</param>
    internal sealed record LineEvidence(IReadOnlySet<Guid> Quotation, IReadOnlySet<Guid> Invoice, IReadOnlySet<Guid> Handover, IReadOnlySet<Guid> Others,
        IReadOnlyDictionary<string, HashSet<Guid>> Skipped, IReadOnlySet<Guid> Ordered);

    private static readonly string[] LineKinds = [OrderDocumentKinds.Quotation, OrderDocumentKinds.Invoice, OrderDocumentKinds.DeliveryNote];

    /// <summary>The order checklist seen from the proposal lines. A split line needs the paper from every supplier.</summary>
    internal static async Task<LineEvidence> Evidence(ProcurementDbContext db, Guid[] proposalIds, CancellationToken ct, bool withOrders = false)
    {
        var saved = await db.Set<SupplierOrder>().AsNoTracking().Where(row => proposalIds.Contains(row.ProposalId)).ToArrayAsync(ct);
        var proposals = withOrders ? proposalIds : saved.Select(row => row.ProposalId).Distinct().ToArray();
        var savedIds = saved.Select(row => row.Id).ToArray();
        var papers = (await db.Set<OrderDocument>().Where(row => savedIds.Contains(row.OrderId) && row.RemovedAt == null)
            .Select(row => new { row.OrderId, row.Kind }).Distinct().ToArrayAsync(ct)).Select(row => (row.OrderId, row.Kind)).ToHashSet();
        var orders = saved.ToDictionary(row => (row.ProposalId, row.SupplierId));
        var quotes = proposals.Length == 0 ? [] : (await Approved(db, db.Set<Proposal>().Where(row => proposals.Contains(row.Id)), ct, limit: null))
            .ToDictionary(row => row.QuoteId, row => (row.ProposalId, row.SupplierId));
        var quoteIds = quotes.Keys.ToArray();
        var lines = (await (from share in db.Set<QuoteLine>()
                            join track in db.Set<PurchaseTracking>() on share.ProposalLineId equals track.ProposalLineId into matches
                            from track in matches.DefaultIfEmpty()
                            where quoteIds.Contains(share.QuoteId) && (track == null || !track.LegacyCancelled)
                            select new { share.QuoteId, share.ProposalLineId, Delivered = track != null && track.DeliveredOn.HasValue }).ToArrayAsync(ct))
            .Select(row => (Order: quotes[row.QuoteId], Line: row.ProposalLineId, row.Delivered)).ToArray();
        var delivered = lines.Where(row => row.Delivered).Select(row => row.Order).ToHashSet();
        var byLine = lines.ToLookup(row => row.Line, row => row.Order);
        bool Has((Guid, Guid) key, string kind) => orders.TryGetValue(key, out var order) && papers.Contains((order.Id, kind));
        bool Skips((Guid, Guid) key, string kind) => orders.TryGetValue(key, out var order) && order.SkippedKinds.Contains(kind) && !papers.Contains((order.Id, kind));
        bool Lacks((Guid, Guid) key) => orders.TryGetValue(key, out var order) && order.NeededKinds.Except(LineKinds).Any(kind => !Has(key, kind)
            && !(kind == OrderDocumentKinds.Contract && Has(key, OrderDocumentKinds.FrameworkContract))
            && (OrderDocumentKinds.Find(kind)?.AfterDelivery != true || delivered.Contains(key)));
        HashSet<Guid> Lines(Func<IGrouping<Guid, (Guid, Guid)>, bool> filter) => byLine.Where(filter).Select(line => line.Key).ToHashSet();
        HashSet<Guid> Settled(string kind) => Lines(line => line.All(key => Has(key, kind) || Skips(key, kind)));
        return new(Settled(OrderDocumentKinds.Quotation), Settled(OrderDocumentKinds.Invoice), Settled(OrderDocumentKinds.DeliveryNote), Lines(line => line.Any(Lacks)),
            LineKinds.ToDictionary(kind => kind, kind => Lines(line => line.All(key => Skips(key, kind)))), withOrders ? Lines(_ => true) : []);
    }

    internal sealed record CoverageOrder(Guid ProjectId, Guid ProposalId, Guid RevisionId, Guid? SupplierId, string? Code, string? OrderNumber, string? ProposalNumber,
        string? Supplier, CheckView[] Checklist, string[] Missing);

    /// <summary>Every supplier order of these proposals with its checklist, and the lines the orders cover. The supplier stays hidden without the right to read it.</summary>
    internal static async Task<(CoverageOrder[] Orders, HashSet<Guid> Lines)> Checklists(Guid[] proposalIds, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        var orders = await Load(db.Set<Proposal>().Where(row => proposalIds.Contains(row.Id)), http, access, db, core, ct);
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var named = (await access.Proposals(actor, await access.Scope(http.User, ProcurementAction.SupplierRead, ct))
            .Where(row => proposalIds.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        return (orders.Select(row => named.Contains(row.ProposalId)
                ? new CoverageOrder(row.ProjectId, row.ProposalId, row.RevisionId, row.SupplierId, row.Code, row.OrderNumber, row.ProposalNumber, row.Supplier, row.Checklist, row.Missing)
                : new CoverageOrder(row.ProjectId, row.ProposalId, row.RevisionId, null, null, row.OrderNumber, row.ProposalNumber, null, row.Checklist, row.Missing)).ToArray(),
            orders.SelectMany(row => row.LineIds).ToHashSet());
    }

    /// <summary>Lines that were ordered or delivered without an approved comparison. They only have the three papers that are ticked per line.</summary>
    internal static CheckView[] LineChecklist(bool quotation, bool? invoice, bool? handover) => LineKinds.Select((key, index) =>
    {
        var kind = OrderDocumentKinds.Find(key)!;
        var have = index == 0 ? quotation : index == 1 ? invoice : handover;
        return new CheckView(key, kind.Name, "accounting", true, true, have switch { true => "have", false => Missing, null => "later" }, have == true);
    }).ToArray();

    private sealed record Purchase(Guid ProposalId, Guid ProposalRevisionId, Guid EvaluationRevisionId, Guid QuoteId, Guid SupplierId, string? Currency,
        decimal? Total, decimal? Paid, DateOnly? Due, DateTimeOffset? ApprovedAt);

    /// <summary>Selected quotes of the approved comparisons, with the same approval rules as the payment control report.</summary>
    private static async Task<Purchase[]> Approved(ProcurementDbContext db, IQueryable<Proposal> proposals, CancellationToken ct, int? limit = OrderLimit)
    {
        var steps = db.Set<ApprovalStep>();
        var decisions = db.Set<ApprovalDecision>();
        var rounds = db.Set<ApprovalRound>();
        var revisions = db.Set<EvaluationRevision>();
        var quotes = db.Set<SupplierQuote>();
        var active = proposals.Where(row => row.RevokedAt == null && row.ArchivedAt == null);
        var current = rounds.Where(round => round.Workflow == ProcurementRounds.Evaluation && round.EvaluationRevisionId.HasValue
            && !rounds.Any(next => next.PreviousRoundId == round.Id && next.Workflow == round.Workflow));
        var effective = current.Where(round => round.SubmittedBy.HasValue && round.SubmittedAt.HasValue && round.ClosedAt.HasValue
            && !current.Any(other => other.EvaluationRevisionId == round.EvaluationRevisionId && other.Id != round.Id)
            && steps.Any(step => step.RoundId == round.Id)
            && !steps.Any(step => step.RoundId == round.Id && (!step.AssigneeId.HasValue
                || !decisions.Any(decision => decision.StepId == step.Id && decision.Outcome == "approved" && decision.ActorId == step.AssigneeId))));
        var native = await (from revision in revisions
                            join proposal in active on revision.ProposalId equals proposal.Id
                            join quote in quotes on revision.Id equals quote.EvaluationRevisionId
                            join approval in effective on revision.Id equals approval.EvaluationRevisionId
                            where quote.Selected && quote.SupplierId.HasValue
                                && !quotes.Any(other => other.EvaluationRevisionId == revision.Id && other.Selected && other.Id != quote.Id)
                                && !revisions.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                                && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id
                                    && next.Revision > db.Set<ProposalRevision>().Where(row => row.Id == revision.ProposalRevisionId).Select(row => row.Revision).First())
                            select new Purchase(proposal.Id, revision.ProposalRevisionId, revision.Id, quote.Id, quote.SupplierId!.Value, quote.Currency, quote.Total,
                                db.Set<PaymentEntry>().Where(line => line.EvaluationRevisionId == revision.Id).Sum(line => line.Amount),
                                db.Set<PaymentSchedule>().Where(row => row.EvaluationId == revision.EvaluationId).Select(row => row.DueOn).SingleOrDefault(),
                                approval.ClosedAt)).Take((limit ?? int.MaxValue - 1) + 1).ToArrayAsync(ct);
        var legacy = await (from evidence in db.Set<LegacyEvaluationEvidence>()
                            join revision in revisions on evidence.EvaluationRevisionId equals revision.Id
                            join proposal in active on revision.ProposalId equals proposal.Id
                            join quote in quotes on evidence.SelectedQuoteId equals quote.Id
                            where evidence.State == "approved" && quote.EvaluationRevisionId == revision.Id && quote.Selected && quote.SupplierId.HasValue
                                && !effective.Any(round => round.EvaluationRevisionId == revision.Id)
                                && !revisions.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                            select new Purchase(proposal.Id, revision.ProposalRevisionId, revision.Id, quote.Id, quote.SupplierId!.Value, quote.Currency,
                                evidence.DocumentedTotal, evidence.DocumentedPaid, evidence.DueOn, evidence.ApprovedAt)).Take((limit ?? int.MaxValue - 1) + 1).ToArrayAsync(ct);
        Require(limit is null || native.Length + legacy.Length <= limit, "report_period_or_scope_too_large");
        return [.. native, .. legacy];
    }

    private sealed record DocumentView(Guid Id, string Kind, string KindName, string Party, string? Number, DateOnly? IssuedOn, decimal? Amount, string? Note,
        long Version, DateTimeOffset RecordedAt, string? RecordedBy, int Files, string State, HandoverView[] History);
    /// <summary>One checklist row. Status: have, missing, later (after delivery), none (not applicable) or optional (nobody asked for it).</summary>
    internal sealed record CheckView(string Kind, string Name, string Party, bool Usual, bool? Needed, string Status, bool Ticked);
    private sealed record EventView(DateTimeOffset At, string? Actor, string Action, string? Kind, string? Number, string? Detail);
    private sealed record HandoverView(string? OrderCode, DateTimeOffset SentAt, string? SentBy, string? Note, string? Outcome, DateTimeOffset? DecidedAt,
        string? DecidedBy, string? Reason);
    private sealed record LineView(Guid Id, string? Code, string Description, string? Unit, decimal? Requested, decimal? Received, bool Complete,
        DateOnly? OrderedOn, DateOnly? DeliveredOn);
    private sealed record OrderView(Guid ProposalId, Guid RevisionId, Guid SupplierId, long Version, long ProposalVersion, string? Code, string? OrderNumber,
        string? ProposalNumber, Guid ProjectId, string ProjectCode, string ProjectName, string? ShortName, string? CompanyCode, string Supplier,
        DateTimeOffset? ApprovedAt, string? Note, int Lines, int Ordered, int Delivered, int Partial, int Received,
        CheckView[] Checklist, string[] Missing, string Accounting, string Records, bool MoneyVisible, decimal? Total,
        decimal? Paid, DateOnly? DueOn, string? Payment, bool Done, bool CanWrite, bool CanConfirmAccounting, bool CanConfirmRecords, DocumentView[] Documents)
    {
        public bool Duplicate { get; init; }
        /// <summary>Lines that are not delivered although the promised or needed date has passed.</summary>
        public int Late { get; init; }
        /// <summary>The first date on which open lines are expected.</summary>
        public DateOnly? ExpectedOn { get; init; }
        /// <summary>Goods, papers and payment are all finished. Never true for somebody who may not see the payment.</summary>
        public bool Finished { get; init; }
        [JsonIgnore] public Guid[] LineIds { get; init; } = [];
    }

    private static async Task<IQueryable<Proposal>> Readable(HttpContext http, ProcurementAccess access, CancellationToken ct, params ProcurementAction[] more)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var result = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        foreach (var action in more.Prepend(ProcurementAction.SupplierRead).Prepend(ProcurementAction.AttachmentRead))
        {
            var allowed = access.Proposals(actor, await access.Scope(http.User, action, ct)).Select(row => row.Id);
            result = result.Where(row => allowed.Contains(row.Id));
        }
        return result;
    }

    private static async Task<OrderView[]> Load(IQueryable<Proposal> proposals, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var today = Day(http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow());
        var purchases = await Approved(db, proposals, ct);
        var proposalIds = purchases.Select(row => row.ProposalId).Distinct().ToArray();
        var roots = await (from proposal in db.Set<Proposal>()
                           join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                           where proposalIds.Contains(proposal.Id)
                           select new { proposal.Id, proposal.Version, proposal.BusinessNumber, proposal.OrderNumber, proposal.ProjectId, project.CompanyId,
                               ProjectCode = project.Code, ProjectName = project.Name, project.ShortName }).ToDictionaryAsync(row => row.Id, ct);
        var companyIds = roots.Values.Select(row => row.CompanyId).Distinct().ToArray();
        var companies = await core.Companies.Where(row => companyIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Code, ct);
        var supplierIds = purchases.Select(row => row.SupplierId).Distinct().ToArray();
        var suppliers = await db.Set<Supplier>().Where(row => supplierIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        async Task<HashSet<Guid>> Granted(ProcurementAction action)
        {
            var allowed = access.Proposals(actor, await access.Scope(http.User, action, ct));
            return (await allowed.Where(row => proposalIds.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        }
        var tracking = await Granted(ProcurementAction.TrackingWrite);
        tracking.IntersectWith(await Granted(ProcurementAction.AttachmentWrite));
        var price = await Granted(ProcurementAction.PriceRead);
        var payment = await Granted(ProcurementAction.PaymentRead);
        var accounting = await Granted(ProcurementAction.OrderPapersReceive);
        var records = await Granted(ProcurementAction.QualityPapersReceive);

        var quoteOrders = purchases.ToDictionary(row => row.QuoteId, row => (row.ProposalId, row.SupplierId));
        var quoteIds = quoteOrders.Keys.ToArray();
        var lines = (await (from share in db.Set<QuoteLine>()
                            join track in db.Set<PurchaseTracking>() on share.ProposalLineId equals track.ProposalLineId into matches
                            from track in matches.DefaultIfEmpty()
                            where quoteIds.Contains(share.QuoteId) && (track == null || !track.LegacyCancelled)
                            select new { share.QuoteId, share.ProposalLineId, Ordered = track != null && track.OrderedOn.HasValue,
                                Expected = (track == null ? null : track.PromisedOn ?? track.RequestedOn)
                                    ?? db.Set<ProposalLine>().Where(row => row.Id == share.ProposalLineId).Select(row => row.RequiredOn).FirstOrDefault(),
                                Delivered = track != null && track.DeliveredOn.HasValue, Quote = track != null && track.QuoteStamped == true,
                                Invoice = track != null && track.InvoiceReceived == true, Handover = track != null && track.HandedOverAt.HasValue,
                                Received = db.Set<ReceiptLine>().Any(row => row.ProposalLineId == share.ProposalLineId && row.Completes),
                                Partial = db.Set<ReceiptLine>().Any(row => row.ProposalLineId == share.ProposalLineId) }).ToArrayAsync(ct))
            .GroupBy(row => (quoteOrders[row.QuoteId], row.ProposalLineId)).Select(rows => rows.First()).ToLookup(row => quoteOrders[row.QuoteId]);

        var saved = await db.Set<SupplierOrder>().AsNoTracking().Where(row => proposalIds.Contains(row.ProposalId)).ToArrayAsync(ct);
        var savedByOrder = saved.ToDictionary(row => (row.ProposalId, row.SupplierId));
        var savedIds = saved.Select(row => row.Id).ToArray();
        var papers = await db.Set<OrderDocument>().AsNoTracking().Where(row => savedIds.Contains(row.OrderId) && row.RemovedAt == null)
            .OrderBy(row => row.RecordedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        var paperIds = papers.Select(row => row.Id).ToArray();
        var handovers = (await db.Set<OrderHandover>().AsNoTracking().Where(row => paperIds.Contains(row.DocumentId)).ToArrayAsync(ct)).ToLookup(row => row.DocumentId);
        // A finished upload has version 1 or later; a reservation still has version 0.
        var files = await db.Set<ProcurementDocument>().Where(row => row.Kind == "order" && paperIds.Contains(row.TargetId) && row.ArchivedAt == null && row.Version > 0)
            .GroupBy(row => row.TargetId).Select(rows => new { rows.Key, Count = rows.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, ct);
        var people = papers.Select(row => row.RecordedBy).Concat(handovers.SelectMany(rows => rows).SelectMany(row => new[] { row.SentBy, row.DecidedBy ?? row.SentBy }))
            .Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        var papersByOrder = papers.ToLookup(row => row.OrderId);

        var orders = purchases.GroupBy(row => (row.ProposalId, row.SupplierId)).Select(rows =>
        {
            var root = roots[rows.Key.ProposalId];
            var order = savedByOrder.GetValueOrDefault(rows.Key);
            var goods = lines[rows.Key].ToArray();
            var delivered = goods.Where(row => row.Delivered).ToArray();
            var money = price.Contains(root.Id) && payment.Contains(root.Id);
            var documents = (order is null ? [] : papersByOrder[order.Id]).Select(row =>
            {
                var history = handovers[row.Id].OrderByDescending(item => item.Position).ToArray();
                var kind = OrderDocumentKinds.Find(row.Kind);
                return new DocumentView(row.Id, row.Kind, kind?.Name ?? row.Kind, kind?.Records == true ? "records" : "accounting", row.Number, row.IssuedOn,
                    price.Contains(root.Id) ? row.Amount : null, row.Note, row.Version, row.RecordedAt, names.GetValueOrDefault(row.RecordedBy),
                    files.GetValueOrDefault(row.Id), history.Length == 0 ? "unsent" : history[0].Outcome ?? "waiting",
                    history.Select(item => new HandoverView(item.OrderCode, item.SentAt, names.GetValueOrDefault(item.SentBy), item.Note, item.Outcome, item.DecidedAt,
                        item.DecidedBy is Guid person ? names.GetValueOrDefault(person) : null, item.Reason)).ToArray());
            }).ToArray();
            bool Has(params string[] kinds) => documents.Any(row => kinds.Contains(row.Kind));
            var quotation = goods.Length > 0 && goods.All(row => row.Quote);
            var invoice = delivered.Length > 0 && delivered.All(row => row.Invoice);
            var note = delivered.Length > 0 && delivered.All(row => row.Handover);
            var checklist = OrderDocumentKinds.All.Select(kind =>
            {
                var ticked = kind.Key switch { OrderDocumentKinds.Quotation => quotation, OrderDocumentKinds.Invoice => invoice, OrderDocumentKinds.DeliveryNote => note, _ => false };
                bool? needed = order?.NeededKinds.Contains(kind.Key) == true ? true : order?.SkippedKinds.Contains(kind.Key) == true ? false
                    : kind.Key is OrderDocumentKinds.Quotation or OrderDocumentKinds.Invoice or OrderDocumentKinds.DeliveryNote ? true : null;
                // A framework agreement stands in for the contract of a single order.
                var have = ticked || Has(kind.Key) || kind.Key == OrderDocumentKinds.Contract && Has(OrderDocumentKinds.FrameworkContract);
                var status = have ? "have" : needed switch
                {
                    true => kind.AfterDelivery && delivered.Length == 0 ? "later" : Missing,
                    false => NotNeeded,
                    null => "optional"
                };
                return new CheckView(kind.Key, kind.Name, kind.Records ? "records" : "accounting", kind.Usual, needed, status, ticked);
            }).ToArray();
            var missing = checklist.Where(row => row.Status == Missing).Select(row => row.Kind).ToArray();
            var open = goods.Where(row => !row.Delivered && !row.Received).ToArray();
            var recordsPending = checklist.Any(row => row.Party == "records" && row.Needed == true);
            var toAccounting = PartyState(documents.Where(row => row.Party == "accounting"));
            var toRecords = PartyState(documents.Where(row => row.Party == "records"));
            var known = rows.All(row => row.Total.HasValue && row.Paid.HasValue && row.Currency == "VND");
            decimal? total = known ? rows.Sum(row => row.Total) : null;
            decimal? paid = known ? rows.Sum(row => row.Paid) : null;
            var received = goods.Count(row => row.Received);
            var companyCode = companies.GetValueOrDefault(root.CompanyId);
            var done = goods.Length > 0 && received == goods.Length && missing.Length == 0 && toAccounting == Received
                && (toRecords == Received || toRecords == "empty" && !recordsPending);
            var paymentState = !money || !known ? null : IsPaid(total, paid) ? "paid" : paid > 0 ? "part" : "open";
            return new OrderView(root.Id, rows.OrderByDescending(row => row.ApprovedAt).First().ProposalRevisionId, rows.Key.SupplierId, order?.Version ?? 0, root.Version,
                Code(root.OrderNumber, companyCode, root.ShortName, suppliers[rows.Key.SupplierId]), root.OrderNumber, root.BusinessNumber, root.ProjectId, root.ProjectCode,
                root.ProjectName, root.ShortName, companyCode, suppliers[rows.Key.SupplierId], rows.Max(row => row.ApprovedAt), order?.Note, goods.Length, goods.Count(row => row.Ordered || row.Delivered), delivered.Length, goods.Count(row => row.Partial && !row.Received), received,
                checklist, missing, toAccounting, toRecords, money, money ? total : null, money ? paid : null,
                money ? rows.Where(row => !IsPaid(row.Total, row.Paid)).Min(row => row.Due) : null,
                paymentState, done,
                tracking.Contains(root.Id), accounting.Contains(root.Id), records.Contains(root.Id), documents) {
                    LineIds = goods.Select(row => row.ProposalLineId).ToArray(), Late = open.Count(row => row.Expected < today),
                    ExpectedOn = open.Min(row => row.Expected), Finished = done && paymentState == "paid"
                };
        }).Where(row => row.Lines > 0).OrderBy(row => row.ProjectCode, StringComparer.Ordinal).ThenByDescending(row => row.ApprovedAt)
            .ThenBy(row => row.Supplier, StringComparer.Ordinal).ThenBy(row => row.ProposalId).ToArray();
        var repeated = orders.Where(row => row.Code != null).GroupBy(row => row.Code).Where(rows => rows.Count() > 1).Select(rows => rows.Key).ToHashSet();
        return orders.Select(row => row with { Duplicate = repeated.Contains(row.Code) }).ToArray();
    }

    private static bool IsPaid(decimal? total, decimal? paid) => total.HasValue && Round(total.Value - (paid ?? 0)) <= 0;

    private static string PartyState(IEnumerable<DocumentView> documents)
    {
        var states = documents.Select(row => row.State).ToHashSet();
        return states.Count == 0 ? "empty" : states.Contains(Returned) ? Returned : states.Contains("unsent") ? "unsent" : states.Contains("waiting") ? "waiting" : Received;
    }

    private static readonly Dictionary<string, Func<OrderView, bool>> Views = new(StringComparer.Ordinal)
    {
        ["all"] = _ => true,
        ["missing"] = row => row.Missing.Length > 0,
        ["receiving"] = row => row.Delivered > row.Received,
        ["unsent"] = row => row.Documents.Any(item => item.State == "unsent"),
        ["accounting"] = row => row.Documents.Any(item => item.Party == "accounting" && item.State == "waiting"),
        ["records"] = row => row.Documents.Any(item => item.Party == "records" && item.State == "waiting"),
        ["returned"] = row => row.Documents.Any(item => item.State == Returned),
        ["mine"] = row => row.Documents.Any(item => item.State == "waiting" && (item.Party == "records" ? row.CanConfirmRecords : row.CanConfirmAccounting)),
        ["done"] = row => row.Done,
        ["nofile"] = row => row.Documents.Any(item => item.Files == 0),
        // What an order still waits for, in the order the director follows it.
        ["papers"] = row => row.Checklist.Any(item => item.Kind is OrderDocumentKinds.Contract or OrderDocumentKinds.Quotation && item.Status is Missing or "optional"),
        ["payment"] = row => row.Payment is "open" or "part",
        ["delivery"] = row => row.Delivered < row.Lines,
        ["late"] = row => row.Late > 0,
        ["closing"] = row => row.Received == row.Lines && !row.Done,
        ["finished"] = row => row.Finished
    };

    private static async Task<(OrderView[]? Orders, IResult? Problem)> Filtered(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string? search,
        bool export, HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (search?.Length > 120 || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return (null, Results.BadRequest());
        ProcurementAction[] more = export ? [ProcurementAction.ReportExport] : [];
        foreach (var action in more.Append(ProcurementAction.ProposalRead).Append(ProcurementAction.AttachmentRead).Append(ProcurementAction.SupplierRead))
            if ((await access.Scope(http.User, action, ct)).Length == 0) return (null, Results.Forbid());
        var projects = db.Set<Project>().Where(row => row.ArchivedAt == null && (!projectId.HasValue || row.Id == projectId)
            && (!companyId.HasValue || row.CompanyId == companyId) && (!unitId.HasValue || row.BusinessUnitId == unitId)
            && (projectType == null || row.ProjectType == projectType));
        var proposals = (await Readable(http, access, ct, more)).Where(row => projects.Any(project => project.Id == row.ProjectId));
        OrderView[] orders;
        try { orders = await Load(proposals, http, access, db, core, ct); }
        catch (ProcurementCommandFault fault) { return (null, Results.BadRequest(new { code = fault.Code })); }
        var term = search?.Trim() ?? "";
        if (term.Length > 0)
        {
            var plain = Part(term);
            orders = orders.Where(row => new[] { row.Supplier, row.ProjectName, row.ProjectCode, row.ShortName, row.ProposalNumber, row.OrderNumber }
                    .Concat(row.Documents.Select(item => item.Number)).Any(text => text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)
                || plain.Length > 0 && row.Code?.Contains(string.Join('_', term.Split('_').Select(Part)), StringComparison.Ordinal) == true).ToArray();
        }
        return (orders, null);
    }

    private static async Task<IResult> List(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string? search, string? view, string? missing,
        Guid? proposalId, int? offset, HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!Views.TryGetValue(view ?? "all", out var filter)) return Results.BadRequest();
        var (orders, problem) = await Filtered(projectId, companyId, unitId, projectType, search, false, http, access, db, core, ct);
        if (problem is not null) return problem;
        if (proposalId is Guid only) orders = orders!.Where(row => row.ProposalId == only).ToArray();
        var selected = orders!.Where(filter).Where(row => missing is null || row.Missing.Contains(missing)).ToArray();
        var page = selected.Skip(Math.Max(0, offset ?? 0)).Take(25).ToArray();
        // Who can take the open papers of this page, so the list shows at once where nobody holds the right.
        List<object> receivers = [];
        foreach (var (project, party) in page.Where(row => row.CanWrite)
            .SelectMany(row => row.Documents.Where(item => item.State != Received).Select(item => (row.ProjectId, item.Party))).Distinct())
            receivers.Add(new { ProjectId = project, Party = party, Names = await Receivers(project, party == "records", access, core, ct) });
        return Results.Ok(new { count = selected.Length, summary = Views.ToDictionary(row => row.Key, row => orders!.Count(row.Value)),
            missingKinds = OrderDocumentKinds.All.Select(kind => new { kind.Key, kind.Name, Count = orders!.Count(row => row.Missing.Contains(kind.Key)) }).Where(row => row.Count > 0),
            items = page, receivers });
    }

    private static async Task<string[]> Receivers(Guid project, bool records, ProcurementAccess access, FoundationDbContext core, CancellationToken ct)
    {
        var ids = await access.Holders(project, Receiving(records ? ProcurementAction.QualityPapersReceive : ProcurementAction.OrderPapersReceive), ct);
        return await core.Users.Where(row => ids.Contains(row.Id)).OrderBy(row => row.DisplayName).Select(row => row.DisplayName).ToArrayAsync(ct);
    }

    /// <summary>How many papers wait for the reader. Zero for accounts with full authority: they may confirm, but nobody waits for them.</summary>
    private static async Task<IResult> Waiting(HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        if (await access.HasFullAuthority(actor, ct)) return Results.Ok(new { count = 0 });
        var readable = (await Readable(http, access, ct)).Where(row => row.RevokedAt == null && row.ArchivedAt == null).Select(row => row.Id);
        var records = OrderDocumentKinds.All.Where(kind => kind.Records).Select(kind => kind.Key).ToArray();
        var count = 0;
        foreach (var quality in new[] { false, true })
        {
            var allowed = access.Proposals(actor, await access.Scope(http.User, quality ? ProcurementAction.QualityPapersReceive : ProcurementAction.OrderPapersReceive, ct)).Select(row => row.Id);
            count += await (from step in db.Set<OrderHandover>()
                            join document in db.Set<OrderDocument>() on step.DocumentId equals document.Id
                            join order in db.Set<SupplierOrder>() on document.OrderId equals order.Id
                            where step.Outcome == null && document.RemovedAt == null && records.Contains(document.Kind) == quality
                                && allowed.Contains(order.ProposalId) && readable.Contains(order.ProposalId)
                            select step.Id).CountAsync(ct);
        }
        return Results.Ok(new { count });
    }

    private static async Task<IResult> Detail(Guid proposalId, Guid supplierId, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        var order = (await Load((await Readable(http, access, ct)).Where(row => row.Id == proposalId), http, access, db, core, ct))
            .SingleOrDefault(row => row.SupplierId == supplierId);
        if (order is null) return Results.NotFound();
        var quoteIds = (await Approved(db, db.Set<Proposal>().Where(row => row.Id == proposalId), ct)).Where(row => row.SupplierId == supplierId)
            .Select(row => row.QuoteId).ToArray();
        var lines = await (from line in db.Set<ProposalLine>()
                           join material in db.Set<Material>() on line.MaterialId equals material.Id into materials
                           from material in materials.DefaultIfEmpty()
                           join track in db.Set<PurchaseTracking>() on line.Id equals track.ProposalLineId into matches
                           from track in matches.DefaultIfEmpty()
                           where db.Set<QuoteLine>().Any(share => share.ProposalLineId == line.Id && quoteIds.Contains(share.QuoteId))
                               && (track == null || !track.LegacyCancelled)
                           orderby line.Position
                           select new LineView(line.Id, material == null ? null : material.Code, line.Description, line.UnitSnapshot, line.RequestedQuantity,
                               db.Set<ReceiptLine>().Where(row => row.ProposalLineId == line.Id).Sum(row => row.Quantity ?? (row.Completes ? line.RequestedQuantity : null)),
                               db.Set<ReceiptLine>().Any(row => row.ProposalLineId == line.Id && row.Completes),
                               track == null ? null : track.OrderedOn, track == null ? null : track.DeliveredOn)).ToArrayAsync(ct);
        var lineIds = lines.Select(row => row.Id).ToArray();
        var receipts = await db.Set<Receipt>().Where(row => db.Set<ReceiptLine>().Any(line => line.ReceiptId == row.Id && lineIds.Contains(line.ProposalLineId)))
            .OrderByDescending(row => row.ConfirmedAt).ThenBy(row => row.Id).Take(100)
            .Select(row => new { row.Id, row.ConfirmedAt, row.ConfirmedBy, row.Note, Files = db.Set<ReceiptEvidence>().Count(file => file.ReceiptId == row.Id),
                Lines = db.Set<ReceiptLine>().Count(line => line.ReceiptId == row.Id && lineIds.Contains(line.ProposalLineId)) }).ToArrayAsync(ct);
        // The photos and records the engineer sent with the receipt, so nobody has to upload them again.
        var receiptIds = receipts.Select(row => row.Id).ToArray();
        var proof = await (from file in db.Set<ReceiptEvidence>()
                           join document in db.Set<ProcurementDocument>() on file.AssetId equals document.Id
                           where receiptIds.Contains(file.ReceiptId) && document.Kind == "receipt" && document.Version > 0
                           select new { file.ReceiptId, file.AssetId, document.TargetId }).ToArrayAsync(ct);
        var proofIds = proof.Select(row => row.AssetId).Distinct().ToArray();
        var assets = await core.Files.Where(row => proofIds.Contains(row.Id) && row.State == "Ready").Select(row => new { row.Id, row.Name, row.ContentType }).ToDictionaryAsync(row => row.Id, ct);
        var recorded = await db.Set<SupplierOrder>().Where(row => row.ProposalId == proposalId && row.SupplierId == supplierId).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        // Removed papers stay in the history.
        var papers = await db.Set<OrderDocument>().AsNoTracking().Where(row => row.OrderId == recorded).ToDictionaryAsync(row => row.Id, ct);
        var paperIds = papers.Keys.ToArray();
        var handovers = await db.Set<OrderHandover>().AsNoTracking().Where(row => paperIds.Contains(row.DocumentId)).ToArrayAsync(ct);
        var changes = await db.Set<OrderEvent>().AsNoTracking().Where(row => row.OrderId == recorded).OrderByDescending(row => row.At).Take(HistoryLimit).ToArrayAsync(ct);
        var uploads = await db.Set<ProcurementDocument>().Where(row => row.Kind == "order" && paperIds.Contains(row.TargetId) && row.Version > 0)
            .Select(row => new { row.Id, row.TargetId, row.CreatedAt }).ToArrayAsync(ct);
        var uploadIds = uploads.Select(row => row.Id).ToArray();
        var owners = await core.Files.Where(row => uploadIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.OwnerId, ct);
        List<(DateTimeOffset? At, Guid? Actor, string Action, OrderDocument? Paper, string? Kind, string? Detail)> history = [];
        foreach (var row in papers.Values)
        {
            history.Add((row.RecordedAt, row.RecordedBy, "added", row, row.Kind, null));
            if (row.RemovedAt is not null) history.Add((row.RemovedAt, row.RemovedBy, "removed", row, row.Kind, null));
        }
        foreach (var row in handovers)
        {
            var paper = papers[row.DocumentId];
            history.Add((row.SentAt, row.SentBy, "sent", paper, paper.Kind, row.Note));
            if (row.DecidedAt is not null) history.Add((row.DecidedAt, row.DecidedBy, row.Outcome!, paper, paper.Kind, row.Reason));
        }
        history.AddRange(changes.Select(row => ((DateTimeOffset?)row.At, (Guid?)row.ActorId, row.Action, row.DocumentId is Guid id ? papers.GetValueOrDefault(id) : null, row.Kind, row.Detail)));
        history.AddRange(uploads.Select(row => ((DateTimeOffset?)row.CreatedAt, owners.TryGetValue(row.Id, out var owner) ? owner : (Guid?)null, "file",
            (OrderDocument?)papers[row.TargetId], (string?)papers[row.TargetId].Kind, (string?)null)));
        history.AddRange(receipts.Select(row => (row.ConfirmedAt, row.ConfirmedBy, "goods", (OrderDocument?)null, (string?)null, row.Note)));
        var people = history.Select(row => row.Actor).OfType<Guid>().Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        // Who gets a message when papers are handed over, so the sender sees at once that nobody can confirm yet.
        var receivers = order.CanWrite ? new { Accounting = await Receivers(order.ProjectId, false, access, core, ct), Records = await Receivers(order.ProjectId, true, access, core, ct) } : null;
        return Results.Ok(new { order, receivers, lines, receipts = receipts.Select(row => new { row.Id, row.ConfirmedAt, row.Note, row.Files, row.Lines,
            ConfirmedBy = row.ConfirmedBy is Guid person ? names.GetValueOrDefault(person) : null,
            Evidence = proof.Where(file => file.ReceiptId == row.Id && assets.ContainsKey(file.AssetId)).Select(file => new { file.TargetId, assets[file.AssetId].Id, assets[file.AssetId].Name, assets[file.AssetId].ContentType }) }),
            history = history.Where(row => row.At.HasValue).OrderByDescending(row => row.At).Take(HistoryLimit).Select(row => new EventView(row.At!.Value,
                row.Actor is Guid person ? names.GetValueOrDefault(person) : null, row.Action, row.Kind, row.Paper?.Number, row.Detail)) });
    }

    private static async Task<IResult> Export(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct)
    {
        var (orders, problem) = await Filtered(projectId, companyId, unitId, projectType, null, true, http, access, db, core, ct);
        if (problem is not null) return problem;
        List<object?[]> summary = [["Mã đơn hàng", "Số lệnh", "SBU", "Dự án", "Tên viết tắt", "NCC", "Đề xuất", "Giá trị sau thuế", "Đã thanh toán", "Còn lại",
            "Hạn thanh toán", "Số dòng", "Đã giao", "Đã nhận đủ", "Còn thiếu", "Kế toán", "Admin", "Hoàn tất hồ sơ", "Ghi chú"]];
        List<object?[]> ledger = [["Mã đơn hàng", "Số lệnh", "SBU", "Dự án", "Mã NCC", "Ngày bàn giao", "Ngày hồ sơ", "Số chứng từ", "Loại chứng từ",
            "Thành tiền sau thuế", "Người bàn giao", "Nơi nhận", "Trạng thái", "Ngày xác nhận", "Người xác nhận", "Lý do trả lại", "Ghi chú"]];
        List<object?[]> checklist = [["Mã đơn hàng", "Số lệnh", "Dự án", "NCC", .. OrderDocumentKinds.All.Select(kind => kind.Name)]];
        foreach (var row in orders!)
        {
            checklist.Add([row.Code, row.OrderNumber, row.ProjectName, row.Supplier, .. row.Checklist.Select(item => CheckLabel(item.Status))]);
            summary.Add([row.Code, row.OrderNumber, row.CompanyCode, row.ProjectName, row.ShortName, row.Supplier, row.ProposalNumber, row.Total, row.Paid,
                row.Total - row.Paid, row.DueOn, row.Lines, row.Delivered, row.Received,
                string.Join("; ", row.Missing.Select(kind => OrderDocumentKinds.Find(kind)!.Name)), StateLabel(row.Accounting, "accounting"), StateLabel(row.Records, "records"),
                row.Done ? "Có" : "Chưa", row.Note]);
            foreach (var item in row.Documents)
                foreach (var step in item.History.Length == 0 ? [null] : item.History.Reverse().Cast<HandoverView?>())
                    ledger.Add([step?.OrderCode ?? row.Code, row.OrderNumber, row.CompanyCode, row.ProjectName, row.Supplier, Day(step?.SentAt), item.IssuedOn, item.Number,
                        item.KindName, item.Amount, step?.SentBy, item.Party == "records" ? "Admin" : "Kế toán", StateLabel(step is null ? "unsent" : step.Outcome ?? "waiting", item.Party),
                        Day(step?.DecidedAt), step?.DecidedBy, step?.Reason, item.Note]);
        }
        var today = Day(time.GetUtcNow());
        return Results.File(ProcurementWorkbook.Write([
            new("Tổng hợp đơn hàng", summary, summary[0].Select((_, i) => new ProcurementWorkbook.TemplateColumn(i is 0 or 3 or 5 or 14 or 18 ? 30 : 16)).ToArray(), 1),
            new("Bảng kiểm chứng từ", checklist, checklist[0].Select((_, i) => new ProcurementWorkbook.TemplateColumn(i is 0 or 2 or 3 ? 30 : 18)).ToArray(), 1),
            new("Sổ bàn giao", ledger, ledger[0].Select((_, i) => new ProcurementWorkbook.TemplateColumn(i is 0 or 3 or 8 or 15 or 16 ? 30 : 16)).ToArray(), 1)]),
            ProcurementWorkbook.ContentType, $"Don hang va chung tu {today:yyyy-MM-dd}.xlsx");
    }

    private static DateOnly? Day(DateTimeOffset? value) => value is { } at ? DateOnly.FromDateTime(at.ToOffset(TimeSpan.FromHours(7)).DateTime) : null;
    private static string? CheckLabel(string status) => status switch
    {
        "have" => "Đã có", Missing => "Còn thiếu", "later" => "Chờ giao hàng", NotNeeded => "Không áp dụng", _ => null
    };
    private static string StateLabel(string state, string party) => state switch
    {
        "unsent" => "Chờ mua hàng bàn giao", "waiting" => party == "records" ? "Chờ admin xác nhận" : "Chờ kế toán xác nhận", Received => "Đã nhận", Returned => "Trả lại", _ => "Chưa có"
    };
}
