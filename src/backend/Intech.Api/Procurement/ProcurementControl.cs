using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementControl
{
    internal sealed record Line(Guid Id, bool MayQuote, string? QuoteBlock, bool MayTrack, bool HasSelection,
        Guid? EvaluationRevisionId, string? Supplier, decimal? NormPrice, decimal? UnitPrice, decimal? Quantity);

    internal static IQueryable<EvaluationRevision> LatestEvaluations(ProcurementDbContext db, Guid revisionId) =>
        db.Set<EvaluationRevision>().Where(row => row.ProposalRevisionId == revisionId
            && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == row.EvaluationId && next.Revision > row.Revision));

    internal static async Task<Line[]> Read(ProcurementDbContext db, Guid revisionId, Guid projectId, bool mayQuote,
        bool mayTrack, bool maySeeEvaluation, bool maySeePrice, CancellationToken ct)
    {
        var evaluations = LatestEvaluations(db, revisionId);
        var quotes = await (from evaluation in evaluations
                            join quote in db.Set<SupplierQuote>() on evaluation.Id equals quote.EvaluationRevisionId
                            join line in db.Set<QuoteLine>() on quote.Id equals line.QuoteId
                            where line.ProposalRevisionId == revisionId
                            select new { Evaluation = evaluation.Id, line.ProposalLineId, quote.Id, quote.Selected,
                                quote.SupplierSnapshot, quote.Currency, line.UnitPrice, line.Quantity }).ToArrayAsync(ct);
        var approvedRounds = await db.Set<ApprovalRound>().Where(round => round.Workflow == ProcurementRounds.Evaluation
            && round.EvaluationRevisionId.HasValue && evaluations.Any(row => row.Id == round.EvaluationRevisionId)
            && round.ClosedAt != null && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id))
            .ToArrayAsync(ct);
        var roundIds = approvedRounds.Select(round => round.Id).ToArray();
        var steps = (await (from step in db.Set<ApprovalStep>()
                            join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                            from decision in matches.DefaultIfEmpty()
                            where roundIds.Contains(step.RoundId)
                            orderby step.Position
                            select new { step.RoundId, step.Position, step.AssigneeId, step.RoleSnapshot,
                                Outcome = decision == null ? null : decision.Outcome,
                                Actor = decision == null ? null : decision.ActorId }).ToArrayAsync(ct)).ToLookup(row => row.RoundId);
        var approved = approvedRounds.GroupBy(round => round.EvaluationRevisionId!.Value).Where(group => group.Count() == 1)
            .Select(group => group.Single()).Where(round => ProcurementRounds.State(round, steps[round.Id]
                .Select(step => new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot, step.Outcome, step.Actor))
                .ToArray(), ProcurementRounds.Evaluation) == "approved").Select(round => round.EvaluationRevisionId!.Value).ToHashSet();
        var historical = await db.Set<LegacyEvaluationEvidence>().Where(row => row.State == "approved"
            && evaluations.Any(item => item.Id == row.EvaluationRevisionId))
            .Select(row => new { row.EvaluationRevisionId, row.SelectedQuoteId }).ToArrayAsync(ct);
        var historicApproved = historical.ToDictionary(row => row.EvaluationRevisionId, row => row.SelectedQuoteId);
        var byLine = quotes.ToLookup(row => row.ProposalLineId);
        var lines = await (from line in db.Set<ProposalLine>()
                           join tracking in db.Set<PurchaseTracking>() on line.Id equals tracking.ProposalLineId into matches
                           from tracking in matches.DefaultIfEmpty()
                           where line.RevisionId == revisionId
                           select new { line.Id, line.MaterialId, line.RequestedQuantity,
                               Cancelled = tracking != null && tracking.LegacyCancelled,
                               Started = tracking != null && (tracking.OrderedOn != null || tracking.DeliveredOn != null)
                                    || db.Set<ReceiptLine>().Any(row => row.ProposalLineId == line.Id) }).ToArrayAsync(ct);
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
                && (approved.Contains(row.Evaluation) || historicApproved.GetValueOrDefault(row.Evaluation) == row.Id)).Take(2).ToArray();
            var selected = candidates.Length == 1 ? candidates[0] : null;
            var financial = maySeePrice && selected?.Currency == "VND";
            var quoteBlock = line.Cancelled ? "cancelled" : line.Started ? "started" : byLine[line.Id].Any() ? "compared"
                : !line.MaterialId.HasValue || line.RequestedQuantity is not > 0 ? "invalid_material" : null;
            return new Line(line.Id,
                mayQuote && quoteBlock is null, mayQuote ? quoteBlock : null,
                mayTrack && !line.Cancelled && selected != null && approved.Contains(selected.Evaluation),
                maySeeEvaluation && selected != null, maySeeEvaluation ? selected?.Evaluation : null,
                maySeeEvaluation ? selected?.SupplierSnapshot : null,
                line.MaterialId.HasValue ? normPrices.GetValueOrDefault(line.MaterialId.Value) : null,
                financial ? selected?.UnitPrice : null, financial ? selected?.Quantity : null);
        }).ToArray();
    }
}
