using System.Globalization;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementPaymentCommands
{
    private const string Workflow = ProcurementRounds.Payment;

    internal static void MapPaymentCommands(this RouteGroupBuilder group)
    {
        group.MapPost("/payment-requests", (PaymentRequestInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.submit", Guid.Empty, input,
                async c => { await ScopedEvaluations(c, input.Items?.Select(row => row?.EvaluationRevisionId ?? Guid.Empty).ToArray(), ProcurementAction.PaymentWrite); },
                c => Submit(c, input)));
        group.MapPost("/payment-revisions/{id:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid roundId, Guid stepId, DecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.decide", roundId, new { id, stepId, input }, async c =>
            {
                await ScopedPayment(c, id, ProcurementAction.PaymentApprove);
                Require(await c.Db.Set<ApprovalStep>().AnyAsync(row => row.RoundId == roundId && row.Id == stepId && row.AssigneeId == c.UserId, c.Ct),
                    "approval_step_denied", 403);
            }, async c =>
            {
                var request = await ScopedPayment(c, id, ProcurementAction.PaymentApprove);
                await RequireCurrent(c, request.Revision);
                var approval = await ProcurementRounds.Current(c, id, Workflow);
                Require(approval.State == "pending" && approval.Round?.Id == roundId, "invalid_payment_round", 409);
                var projects = request.Evaluations.Select(row => row.ProjectId).Distinct().ToArray();
                if (input.Approve)
                    await VerifyPaymentSignature(c, projects, input.SignatureId);
                return await ProcurementRounds.Decide(c, approval.Round!, stepId, input, Guid.Empty, verifySignature: false, allProjects: projects);
            }));
        group.MapPost("/payment-revisions/{id:guid}/post", (Guid id, PaymentPostInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.post", id, input, async c => { await ScopedPayment(c, id, ProcurementAction.PaymentPost); },
                c => Post(c, id, input)));
        group.MapPut("/evaluation-revisions/{id:guid}/payment-due", (Guid id, PaymentDueInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.due", id, input, async c => { await ScopedEvaluations(c, [id], ProcurementAction.PaymentWrite); }, async c =>
            {
                var row = (await ScopedEvaluations(c, [id], ProcurementAction.PaymentWrite)).Single();
                await Approved(c, row, profile: false);
                var due = await c.Db.Set<PaymentSchedule>().SingleOrDefaultAsync(schedule => schedule.EvaluationId == row.EvaluationId, c.Ct);
                if (due is null)
                {
                    Require(input.ExpectedVersion == 0, "stale_version", 412);
                    due = new PaymentSchedule { EvaluationId = row.EvaluationId, Version = 1, DueOn = input.DueOn };
                    c.Db.Add(due);
                }
                else
                {
                    c.Advance(due, input.ExpectedVersion);
                    due.DueOn = input.DueOn;
                }
                return new(row.EvaluationId, Version: input.ExpectedVersion + 1);
            }));
        group.MapPost("/evaluation-revisions/{id:guid}/payment-entries", (Guid id, DirectPaymentInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.record_direct", id, input, async c => { await ScopedEvaluations(c, [id], ProcurementAction.PaymentPost); }, async c =>
            {
                var row = (await ScopedEvaluations(c, [id], ProcurementAction.PaymentPost)).Single();
                var quote = await Approved(c, row, profile: false);
                Require(input.Kind is "tam-ung" or "thanh-toan", "invalid_payment_kind");
                var day = input.PaidOn ?? c.BusinessDate;
                Require(day <= c.BusinessDate, "invalid_payment_date");
                var entry = new PaymentEntry { Id = Guid.NewGuid(), EvaluationRevisionId = id, Amount = Quantity(input.Amount),
                    Currency = quote.Currency, Kind = input.Kind, PaidOn = day, RecordedBy = c.UserId, RecordedAt = c.Now };
                c.Db.Add(entry);
                return new(entry.Id, id, Reason: OptionalText(input.Note, 1200));
            }));
        group.MapPost("/evaluation-revisions/{id:guid}/payment-entries/{entryId:guid}/reverse",
            (Guid id, Guid entryId, ReversePaymentInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "payment.reverse_direct", entryId, new { id, input },
                async c => { await ScopedEvaluations(c, [id], ProcurementAction.PaymentPost); },
                async c =>
                {
                    var evaluation = (await ScopedEvaluations(c, [id], ProcurementAction.PaymentPost)).Single();
                    await Approved(c, evaluation, profile: false);
                    var entry = await c.Db.Set<PaymentEntry>().SingleOrDefaultAsync(row => row.Id == entryId && row.EvaluationRevisionId == id, c.Ct)
                        ?? throw new ProcurementCommandFault(404, "resource_not_found");
                    Require(input.Confirm && entry.PostingId == null && entry.ReversesEntryId == null && entry.Amount > 0
                        && !await c.Db.Set<PaymentEntry>().AnyAsync(row => row.ReversesEntryId == entryId, c.Ct),
                        "payment_entry_requires_review", 409);
                    var reversal = new PaymentEntry { Id = Guid.NewGuid(), EvaluationRevisionId = id, Amount = -entry.Amount,
                        ReversesEntryId = entry.Id, Currency = entry.Currency, Kind = entry.Kind, PaidOn = c.BusinessDate,
                        RecordedBy = c.UserId, RecordedAt = c.Now };
                    c.Db.Add(reversal);
                    return new(reversal.Id, entryId, Reason: OptionalText(input.Reason, 1200));
                }));
        group.MapGet("/evaluation-revisions/{id:guid}/ledger", async (Guid id, int? offset, int? limit, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var paid = (await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct))
                .Intersect(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).ToArray();
            var target = await (from revision in db.Set<EvaluationRevision>()
                                join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                join quote in db.Set<SupplierQuote>() on revision.Id equals quote.EvaluationRevisionId
                                where revision.Id == id && paid.Contains(proposal.ProjectId) && quote.Selected
                                    && proposal.RevokedAt == null && proposal.ArchivedAt == null
                                    && !db.Set<EvaluationRevision>().Any(newer => newer.EvaluationId == revision.EvaluationId && newer.Revision > revision.Revision)
                                select new { revision.EvaluationId, quote.Total, quote.Currency }).SingleOrDefaultAsync(ct);
            if (target?.Total == null) return Results.NotFound();
            var effective = await (from approval in db.Set<ApprovalRound>()
                                   where approval.Workflow == WorkflowEvaluation && approval.EvaluationRevisionId == id
                                       && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == approval.Id && next.Workflow == WorkflowEvaluation)
                                       && db.Set<ApprovalStep>().Any(step => step.RoundId == approval.Id)
                                       && !db.Set<ApprovalStep>().Any(step => step.RoundId == approval.Id
                                           && !db.Set<ApprovalDecision>().Any(decision => decision.StepId == step.Id && decision.Outcome == "approved"))
                                   select approval.Id).Take(2).ToArrayAsync(ct);
            if (effective.Length != 1) return Results.NotFound();
            var entries = db.Set<PaymentEntry>().Where(row => row.EvaluationRevisionId == id);
            var totalPaid = await entries.SumAsync(row => row.Amount, ct);
            var outstanding = Round(target.Total.Value - totalPaid);
            var count = await entries.CountAsync(ct);
            var items = await entries.OrderByDescending(row => row.PaidOn).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.Amount, row.Kind, row.PaidOn, row.ReversesEntryId }).ToArrayAsync(ct);
            var schedule = await db.Set<PaymentSchedule>().Where(row => row.EvaluationId == target.EvaluationId).Select(row => new { row.DueOn, row.Version }).SingleOrDefaultAsync(ct);
            var due = schedule?.DueOn;
            var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
            var status = outstanding <= 0 ? "paid" : due < today ? "overdue" : due <= today.AddDays(7) ? "soon" : "open";
            return Results.Ok(new { target.Total, target.Currency, totalPaid, outstanding, due, DueVersion = schedule?.Version ?? 0, status, count, items });
        });
    }

    private const string WorkflowEvaluation = ProcurementRounds.Evaluation;

    private static async Task<CommandOutcome> Submit(ProcurementCommandContext c, PaymentRequestInput input)
    {
        Require(input.Items is { Length: > 0 and <= 50 } && input.Items.All(row => row is not null), "invalid_payment_lines");
        Require(input.Kind is "tam-ung" or "thanh-toan", "invalid_payment_kind");
        Require(input.Signers is { Length: >= 1 and <= 3 }
            && input.Signers.Distinct().Count() == input.Signers.Length, "invalid_signers");
        var evaluations = await ScopedEvaluations(c, input.Items!.Select(row => row.EvaluationRevisionId).ToArray(), ProcurementAction.PaymentWrite);
        foreach (var project in evaluations.Select(row => row.ProjectId).Distinct())
            await ProcurementRounds.RequireSigners(c, project, input.Signers,
                Enumerable.Repeat(ProcurementAction.PaymentApprove, input.Signers!.Length).ToArray(), false);

        var id = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        Supplier? supplier = null;
        var lines = new List<PaymentRequestLine>();
        foreach (var evaluation in evaluations)
        {
            var selected = await Approved(c, evaluation, profile: true);
            var currentSupplier = await ProcurementQuotationCommands.SelectedSupplier(c, evaluation.Id, evaluation.ProjectId);
            supplier ??= currentSupplier;
            Require(supplier.Id == currentSupplier.Id && selected.Currency == "VND", "mixed_supplier_or_currency");
            Require(!string.IsNullOrWhiteSpace(currentSupplier.FullName) && !string.IsNullOrWhiteSpace(currentSupplier.TaxCode),
                "supplier_legal_profile_required", 409);
            var total = selected.Total!.Value;
            var outstanding = Round(total - await Paid(c, evaluation.Id));
            var requested = input.Items!.Single(row => row.EvaluationRevisionId == evaluation.Id).Amount ?? outstanding;
            Require(outstanding > 0 && Quantity(requested) <= outstanding + 1 && Round(requested) > 0, "payment_amount_exceeds_outstanding", 409);
            lines.Add(new PaymentRequestLine { Id = Guid.NewGuid(), RevisionId = revisionId, EvaluationRevisionId = evaluation.Id,
                TotalSnapshot = Round(total), OutstandingSnapshot = outstanding, Amount = Round(requested) });
        }
        var prefix = "ĐNTT-" + c.Now.ToString("yyMMdd", CultureInfo.InvariantCulture) + "-";
        var count = await c.Db.Set<PaymentRequest>().CountAsync(row => row.BusinessNumber != null && row.BusinessNumber.StartsWith(prefix), c.Ct);
        var root = new PaymentRequest { Id = id, BusinessNumber = prefix + (count + 1).ToString("D2", CultureInfo.InvariantCulture) };
        var revision = new PaymentRequestRevision { Id = revisionId, RequestId = id, Revision = 1,
            SupplierId = supplier!.Id, SupplierSnapshot = supplier.Name, SupplierFullName = supplier.FullName,
            SupplierTaxCode = supplier.TaxCode, SupplierAddress = supplier.Address, SupplierBankAccount = supplier.BankAccount, SupplierBank = supplier.Bank,
            Kind = input.Kind, Currency = "VND", Note = OptionalText(input.Note, 1200), RequestedOn = input.PayDate ?? c.BusinessDate,
            RecordedBy = c.UserId, RecordedAt = c.Now };
        c.Db.AddRange(root, revision);
        c.Db.AddRange(lines);
        ProcurementRounds.Start(c, Workflow, revision.Id, input.Signers!, evaluations.Select(row => row.ProjectId).Distinct().ToArray());
        return new(id, revisionId, 0, "pending");
    }

    private static async Task<CommandOutcome> Post(ProcurementCommandContext c, Guid id, PaymentPostInput input)
    {
        var target = await ScopedPayment(c, id, ProcurementAction.PaymentPost);
        var revision = target.Revision;
        await RequireCurrent(c, revision);
        var root = await c.Db.Set<PaymentRequest>().SingleAsync(row => row.Id == revision.RequestId, c.Ct);
        var version = c.Advance(root, input.ExpectedVersion);
        var state = await ProcurementRounds.Current(c, id, Workflow);
        Require(input.Confirm && state.State == "approved", "payment_not_approved_or_confirmed", 409);
        Require(!await c.Db.Set<PaymentPosting>().AnyAsync(row => row.RequestId == revision.RequestId, c.Ct), "payment_already_posted", 409);

        // Evaluate all amounts before writing and in stable evaluation order. PostgreSQL SERIALIZABLE
        // detects races with ledger changes and concurrent postings even across different requests.
        foreach (var evaluation in target.Evaluations)
        {
            var quote = await Approved(c, evaluation, profile: false);
            var line = target.Lines.Single(row => row.EvaluationRevisionId == evaluation.Id);
            Require(revision.Currency == "VND" && quote.Currency == revision.Currency && quote.SupplierId == revision.SupplierId
                && line.TotalSnapshot == Round(quote.Total!.Value)
                && line.OutstandingSnapshot == Round(quote.Total.Value - await Paid(c, evaluation.Id))
                && line.Amount > 0 && line.Amount <= line.OutstandingSnapshot + 1, "payment_requires_reconciliation", 409);
        }
        var posting = new PaymentPosting { Id = Guid.NewGuid(), RequestId = revision.RequestId, RequestRevisionId = id,
            RecordedBy = c.UserId, RecordedAt = c.Now };
        c.Db.Add(posting);
        var day = revision.RequestedOn <= c.BusinessDate ? revision.RequestedOn : c.BusinessDate;
        c.Db.AddRange(target.Lines.Select(line => new PaymentEntry { Id = Guid.NewGuid(), EvaluationRevisionId = line.EvaluationRevisionId,
            Amount = line.Amount, PostingId = posting.Id, RequestRevisionId = id, RequestLineId = line.Id,
            Currency = revision.Currency, Kind = revision.Kind, PaidOn = day ?? c.BusinessDate, RecordedBy = c.UserId, RecordedAt = c.Now }));
        return new(posting.Id, id, version, "posted");
    }

    private static async Task<PaymentTarget> ScopedPayment(ProcurementCommandContext c, Guid id, ProcurementAction action)
    {
        var lines = await c.Db.Set<PaymentRequestLine>().Where(row => row.RevisionId == id).ToArrayAsync(c.Ct);
        var evaluations = await ScopedEvaluations(c, lines.Select(row => row.EvaluationRevisionId).ToArray(), action);
        var revision = await c.Db.Set<PaymentRequestRevision>().SingleAsync(row => row.Id == id, c.Ct);
        return new(revision, lines, evaluations);
    }

    private static async Task<EvaluationTarget[]> ScopedEvaluations(ProcurementCommandContext c, Guid[]? ids, ProcurementAction action)
    {
        Require(ids is { Length: > 0 and <= 50 } && ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Length,
            "payment_resource_not_found", 404);
        var projects = await c.Access.ProjectIds(c.Actor, action, c.Ct);
        var rows = await (from revision in c.Db.Set<EvaluationRevision>()
                          join proposal in c.Db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                          where ids!.Contains(revision.Id) && projects.Contains(proposal.ProjectId)
                          orderby revision.Id
                          select new { revision.Id, revision.EvaluationId, revision.ProposalId, revision.ProposalRevisionId, proposal.ProjectId })
            .ToArrayAsync(c.Ct);
        Require(rows.Length == ids!.Length && rows.Select(row => row.EvaluationId).Distinct().Count() == rows.Length, "payment_resource_not_found", 404);
        return rows.Select(row => new EvaluationTarget(row.Id, row.EvaluationId, row.ProposalId, row.ProposalRevisionId, row.ProjectId)).ToArray();
    }

    private static async Task RequireCurrent(ProcurementCommandContext c, PaymentRequestRevision revision)
    {
        Require(!await c.Db.Set<PaymentRequestRevision>().AnyAsync(row => row.RequestId == revision.RequestId
            && row.Revision > revision.Revision, c.Ct), "payment_revision_not_current", 412);
    }

    private static async Task<SupplierQuote> Approved(ProcurementCommandContext c, EvaluationTarget evaluation, bool profile)
    {
        await ProcurementQuotationCommands.LatestEvaluation(c, evaluation.ProposalId, evaluation.EvaluationId, evaluation.Id);
        var proposal = await c.Db.Set<Proposal>().SingleAsync(row => row.Id == evaluation.ProposalId, c.Ct);
        ProcurementProposalCommands.Active(proposal);
        await ProcurementQuotationCommands.RequireApprovedProposal(c, evaluation.ProposalId, evaluation.ProposalRevisionId);
        return await ProcurementQuotationCommands.ApprovedQuote(c, evaluation.Id, evaluation.ProjectId, profile);
    }

    private static Task<decimal> Paid(ProcurementCommandContext c, Guid evaluationRevision) =>
        c.Db.Set<PaymentEntry>().Where(row => row.EvaluationRevisionId == evaluationRevision).SumAsync(row => row.Amount, c.Ct);

    private static async Task VerifyPaymentSignature(ProcurementCommandContext c, Guid[] projects, Guid? id)
    {
        var asset = await c.Core.Files.SingleOrDefaultAsync(row => row.Id == id && row.OwnerId == c.UserId && row.State == "Ready"
            && (row.ResourceType == ProcurementApprovalAccess.SignatureResource
                || row.ResourceType == Intech.BuildingBlocks.Core.StoredFile.AccountSignatureResource), c.Ct);
        Require(asset is not null && (asset.ResourceType == Intech.BuildingBlocks.Core.StoredFile.AccountSignatureResource
            || await c.Db.Set<Project>().AnyAsync(row => projects.Contains(row.Id) && row.CompanyId == asset.CompanyId
                && row.BusinessUnitId == asset.BusinessUnitId, c.Ct)), "signature_scope_denied", 403);
        Require(!await c.Db.Set<ProcurementDocument>().AnyAsync(row => row.Id == id
            && (!projects.Contains(row.ProjectId) || row.TargetId != c.UserId || row.ArchivedAt != null), c.Ct), "signature_scope_denied", 403);
    }

    private sealed record PaymentRequestInput(string Kind, DateOnly? PayDate, string? Note, PaymentItemInput[] Items, Guid[] Signers);
    private sealed record PaymentItemInput(Guid EvaluationRevisionId, decimal? Amount);
    private sealed record PaymentPostInput(long ExpectedVersion, bool Confirm);
    private sealed record DirectPaymentInput(string Kind, decimal Amount, DateOnly? PaidOn, string? Note);
    private sealed record ReversePaymentInput(bool Confirm, string? Reason);
    private sealed record PaymentDueInput(long ExpectedVersion, DateOnly? DueOn);
    private sealed record EvaluationTarget(Guid Id, Guid EvaluationId, Guid ProposalId, Guid ProposalRevisionId, Guid ProjectId);
    private sealed record PaymentTarget(PaymentRequestRevision Revision, PaymentRequestLine[] Lines, EvaluationTarget[] Evaluations);
}
