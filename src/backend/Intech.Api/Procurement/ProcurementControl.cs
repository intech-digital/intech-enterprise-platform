using System.Security.Claims;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementControl
{
    internal const string CreateEvaluation = "evaluation.create";

    internal static async Task<IQueryable<Proposal>> DraftQuoteProposals(ProcurementAccess access, ClaimsPrincipal principal, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(principal)!.Value;
        var actions = await QuoteActions(access, actor, ct);
        return DraftQuoteProposals(access, actor, actions);
    }

    private static async Task<ILookup<ProcurementAction, ProjectActionScope>> QuoteActions(ProcurementAccess access, Guid actor, CancellationToken ct) =>
        (await access.WorkspaceActions(actor, ct)).ToLookup(row => row.Action, row => new ProjectActionScope(row.ProjectId, row.Reach));

    private static IQueryable<Proposal> DraftQuoteProposals(ProcurementAccess access, Guid actor, ILookup<ProcurementAction, ProjectActionScope> actions)
    {
        var buying = access.Proposals(actor, actions[ProcurementAction.EvaluationWrite].ToArray());
        var readable = access.Proposals(actor, actions[ProcurementAction.ProposalRead].ToArray());
        var managed = access.Proposals(actor, [.. actions[ProcurementAction.ProposalWrite], .. actions[ProcurementAction.ProposalAssign]]);
        return buying.Union(managed).Where(row => readable.Any(item => item.Id == row.Id));
    }

    internal sealed record QuoteReadScope(IQueryable<Proposal> Proposals, IQueryable<EvaluationRevision> Listed,
        IQueryable<EvaluationRevision> Readable, IQueryable<EvaluationRevision> OwnDrafts);

    internal static async Task<QuoteReadScope> QuoteScope(ProcurementDbContext db, ProcurementAccess access, ClaimsPrincipal principal, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(principal)!.Value;
        var actions = await QuoteActions(access, actor, ct);
        var proposals = access.Proposals(actor, actions[ProcurementAction.ProposalRead].ToArray());
        var evaluable = access.Proposals(actor, actions[ProcurementAction.EvaluationRead].ToArray());
        var priced = access.Proposals(actor, actions[ProcurementAction.PriceRead].ToArray());
        var draftable = DraftQuoteProposals(access, actor, actions);
        var drafts = OwnQuoteDrafts(db, actor).Where(row => draftable.Any(proposal => proposal.Id == row.ProposalId));
        var shared = SharedQuoteRevisions(db);
        var visibleShared = db.Set<EvaluationRevision>().Where(row => shared.Contains(row.Id)
            && proposals.Any(proposal => proposal.Id == row.ProposalId));
        var evaluationRevisions = db.Set<EvaluationRevision>().Where(row => evaluable.Any(proposal => proposal.Id == row.ProposalId));
        var draftableShared = db.Set<EvaluationRevision>().Where(row => shared.Contains(row.Id)
            && draftable.Any(proposal => proposal.Id == row.ProposalId));
        var readable = visibleShared.Union(evaluationRevisions.Where(row => priced.Any(proposal => proposal.Id == row.ProposalId))).Union(drafts);
        return new(proposals.Union(evaluable).Union(draftable),
            visibleShared.Union(evaluationRevisions).Union(draftableShared).Union(drafts), readable, drafts);
    }

    internal static IQueryable<EvaluationRevision> OwnQuoteDrafts(ProcurementDbContext db, Guid actor) =>
        db.Set<EvaluationRevision>().Where(row => row.RecordedBy == actor
            && db.Set<CommandReceipt>().Any(receipt => receipt.ActorId == actor && receipt.Action == CreateEvaluation
                && receipt.TargetId == row.ProposalId && receipt.ResultId == row.EvaluationId)
            && !db.Set<ApprovalRound>().Any(round => round.EvaluationRevisionId == row.Id));

    internal static IQueryable<Guid> ClosedQuoteLines(ProcurementDbContext db) =>
        db.Set<PurchaseTracking>().Where(row => row.LegacyCancelled || row.DeliveredOn != null).Select(row => row.ProposalLineId)
            .Union(db.Set<ReceiptLine>().Select(row => row.ProposalLineId));

    internal sealed record Line(Guid Id, bool MayQuote, string? QuoteBlock, bool MayTrack, bool HasSelection,
        Guid? EvaluationRevisionId, string? Supplier, decimal? NormPrice, decimal? UnitPrice, decimal? Quantity,
        decimal? RemainingToApprove, ComparisonReference[] Comparisons);

    internal sealed record ComparisonReference(Guid Id, Guid RevisionId, string? Name, string State, bool MayOpen);

    internal static IQueryable<Guid> SharedQuoteRevisions(ProcurementDbContext db) =>
        db.Set<LegacyEvaluationEvidence>().Select(row => row.EvaluationRevisionId)
            .Union(db.Set<ApprovalRound>().Where(row => row.Workflow == ProcurementRounds.Evaluation && row.EvaluationRevisionId.HasValue)
                .Select(row => row.EvaluationRevisionId!.Value));

    internal static IQueryable<EvaluationRevision> LatestEvaluations(ProcurementDbContext db, Guid revisionId) =>
        db.Set<EvaluationRevision>().Where(row => row.ProposalRevisionId == revisionId
            && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == row.EvaluationId && next.Revision > row.Revision));

    internal static async Task<Line[]> Read(ProcurementDbContext db, Guid actor, Guid revisionId, Guid projectId, bool mayQuote,
        bool mayTrack, bool maySeeEvaluation, bool maySeePrice, CancellationToken ct)
    {
        var evaluations = LatestEvaluations(db, revisionId);
        var quotes = await (from evaluation in evaluations
                            join quote in db.Set<SupplierQuote>() on evaluation.Id equals quote.EvaluationRevisionId
                            join line in db.Set<QuoteLine>() on quote.Id equals line.QuoteId
                            where line.ProposalRevisionId == revisionId
                            select new { Evaluation = evaluation.Id, line.ProposalLineId, quote.Id, quote.Selected,
                                quote.SupplierSnapshot, quote.Currency, line.UnitPrice, line.Quantity }).ToArrayAsync(ct);
        var currentRounds = await db.Set<ApprovalRound>().Where(round => round.Workflow == ProcurementRounds.Evaluation
            && round.EvaluationRevisionId.HasValue && evaluations.Any(row => row.Id == round.EvaluationRevisionId)
            && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id))
            .ToArrayAsync(ct);
        var roundIds = currentRounds.Select(round => round.Id).ToArray();
        var steps = (await (from step in db.Set<ApprovalStep>()
                            join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                            from decision in matches.DefaultIfEmpty()
                            where roundIds.Contains(step.RoundId)
                            orderby step.Position
                            select new { step.RoundId, step.Position, step.AssigneeId, step.RoleSnapshot,
                                Outcome = decision == null ? null : decision.Outcome,
                                Actor = decision == null ? null : decision.ActorId }).ToArrayAsync(ct)).ToLookup(row => row.RoundId);
        var states = currentRounds.ToLookup(row => row.EvaluationRevisionId!.Value).ToDictionary(group => group.Key, group =>
        {
            if (group.Count() != 1) return "unresolved";
            var round = group.Single();
            return ProcurementRounds.State(round, steps[round.Id].Select(step =>
                new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot, step.Outcome, step.Actor)).ToArray(),
                ProcurementRounds.Evaluation);
        });
        var historical = await db.Set<LegacyEvaluationEvidence>().Where(row => evaluations.Any(item => item.Id == row.EvaluationRevisionId))
            .ToDictionaryAsync(row => row.EvaluationRevisionId, ct);
        var approved = states.Where(row => row.Value == "approved").Select(row => row.Key).ToHashSet();
        var drafts = OwnQuoteDrafts(db, actor);
        var shared = SharedQuoteRevisions(db);
        var records = await (from revision in evaluations
                             join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                             where maySeeEvaluation || shared.Contains(revision.Id) || mayQuote && drafts.Any(row => row.Id == revision.Id)
                             select new { revision.Id, revision.EvaluationId, evaluation.BusinessNumber, revision.Title, revision.RecordedAt,
                                 Shared = shared.Contains(revision.Id), Own = mayQuote && drafts.Any(row => row.Id == revision.Id) })
            .OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        var references = records.Select(row =>
        {
            var mayOpen = row.Shared || maySeeEvaluation && maySeePrice || row.Own;
            return new ComparisonReference(row.EvaluationId, row.Id, (mayOpen ? row.Title : null) ?? row.BusinessNumber,
                states.GetValueOrDefault(row.Id) ?? historical.GetValueOrDefault(row.Id)?.State ?? "draft", mayOpen);
        }).ToArray();
        var byLine = quotes.ToLookup(row => row.ProposalLineId);
        var lines = await (from line in db.Set<ProposalLine>()
                           join tracking in db.Set<PurchaseTracking>() on line.Id equals tracking.ProposalLineId into matches
                           from tracking in matches.DefaultIfEmpty()
                           where line.RevisionId == revisionId
                           select new { line.Id, line.MaterialId, line.RequestedQuantity,
                               Cancelled = tracking != null && tracking.LegacyCancelled }).ToArrayAsync(ct);
        var normPrices = new Dictionary<Guid, decimal?>();
        if (maySeePrice)
        {
            var norms = await ProcurementOperationalReports.EffectiveDashboardNorms(db, [projectId], ct);
            var materials = lines.Select(row => row.MaterialId).OfType<Guid>().Distinct().ToArray();
            var budget = await db.Set<NormLine>().Where(row => norms.Contains(row.RevisionId)
                && row.MaterialId.HasValue && materials.Contains(row.MaterialId.Value))
                .Select(row => new { row.MaterialId, row.Quantity, row.AmountSnapshot, row.ReferencePrice }).ToArrayAsync(ct);
            foreach (var group in budget.GroupBy(row => row.MaterialId!.Value))
            {
                var quantity = group.Sum(row => row.Quantity);
                if (quantity > 0 && group.All(row => row.AmountSnapshot.HasValue || row.ReferencePrice.HasValue))
                    normPrices[group.Key] = group.Sum(row => row.AmountSnapshot ?? row.Quantity * row.ReferencePrice) / quantity;
            }
        }
        return lines.Select(line =>
        {
            var candidates = byLine[line.Id].Where(row => row.Selected
                && (approved.Contains(row.Evaluation) || !states.ContainsKey(row.Evaluation)
                    && historical.GetValueOrDefault(row.Evaluation) is { State: "approved" } evidence && evidence.SelectedQuoteId == row.Id)).ToArray();
            var selected = candidates.Length == 1 ? candidates[0] : null;
            var quantity = candidates.All(row => row.Quantity is > 0) ? candidates.Sum(row => row.Quantity!.Value) : (decimal?)null;
            var split = candidates.Length > 1 && quantity is > 0 && quantity <= line.RequestedQuantity;
            var financial = maySeePrice && (selected?.Currency == "VND" || split && candidates.All(row => row.Currency == "VND" && row.UnitPrice.HasValue));
            var quoteBlock = line.Cancelled ? "cancelled"
                : !line.MaterialId.HasValue || line.RequestedQuantity is not > 0 ? "invalid_material" : null;
            var lineComparisons = byLine[line.Id].Select(row => row.Evaluation).ToHashSet();
            return new Line(line.Id,
                mayQuote && quoteBlock is null, mayQuote ? quoteBlock : null,
                mayTrack && !line.Cancelled && (selected != null && approved.Contains(selected.Evaluation)
                    || split && candidates.Any(row => approved.Contains(row.Evaluation))),
                maySeeEvaluation && (selected != null || split), maySeeEvaluation ? selected?.Evaluation : null,
                maySeeEvaluation ? split ? string.Join(", ", candidates.Select(row => row.SupplierSnapshot).Distinct()) : selected?.SupplierSnapshot : null,
                line.MaterialId.HasValue ? normPrices.GetValueOrDefault(line.MaterialId.Value) : null,
                financial ? split ? candidates.Sum(row => row.UnitPrice!.Value * row.Quantity!.Value) / quantity : selected?.UnitPrice : null,
                financial ? split ? quantity : selected?.Quantity : null,
                mayQuote && candidates.Length > 0 && line.RequestedQuantity.HasValue
                    ? Math.Max(0, line.RequestedQuantity.Value - (quantity ?? line.RequestedQuantity.Value)) : null,
                references.Where(row => lineComparisons.Contains(row.RevisionId)).ToArray());
        }).ToArray();
    }
}
