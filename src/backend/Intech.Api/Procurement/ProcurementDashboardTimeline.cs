using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static partial class ProcurementOperationalReports
{
    internal enum TimelineStatus { OnTime, Risk, Late }
    private enum TimelineStage { SignProposal, Resubmit, AssignBuyer, CompareSuppliers, ApprovePrices, PlaceOrder, AwaitDelivery, ConfirmReceipt, Complete }
    private sealed record TimelineRowState(TimelineStage Stage, TimelineStatus Status, bool Mine = false);

    private static async Task<Dictionary<Guid, TimelineRowState>> TimelineStatuses(ProcurementDbContext db, ProposalRow[] proposals,
        ILookup<Guid, TrackingLine> byRevision, Dictionary<Guid, WorkflowState> states, IQueryable<Proposal> quoteReadable,
        Guid actor, DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        var revisionIds = proposals.Select(row => row.RevisionId).ToArray();
        var proposalIds = proposals.Select(row => row.Id).ToArray();
        var lineIds = byRevision.SelectMany(rows => rows).Select(row => row.Id).ToArray();
        var assignments = await db.Set<CommandReceipt>().Where(row => row.Action == ProcurementProposalCommands.AssignAction
                && proposalIds.Contains(row.TargetId) && row.ResultId == row.TargetId)
            .GroupBy(row => row.TargetId).ToDictionaryAsync(rows => rows.Key, rows => rows.Max(row => (DateTimeOffset?)row.RecordedAt), ct);
        var buyerRows = (await db.Set<ProposalBuyer>().Where(row => proposalIds.Contains(row.ProposalId))
            .OrderBy(row => row.Position).ToArrayAsync(ct)).ToLookup(row => row.ProposalId);
        var tracked = await db.Set<TrackingEvent>().Where(row => lineIds.Contains(row.ProposalLineId))
            .GroupBy(row => row.ProposalLineId).ToDictionaryAsync(rows => rows.Key,
                rows => rows.Max(row => (DateTimeOffset?)row.RecordedAt), ct);
        var deliveries = await db.Set<TrackingEvent>().Where(row => lineIds.Contains(row.ProposalLineId) && row.DeliveredOn.HasValue)
            .GroupBy(row => row.ProposalLineId).ToDictionaryAsync(rows => rows.Key,
                rows => rows.Max(row => (DateTimeOffset?)row.RecordedAt), ct);
        var evaluations = db.Set<EvaluationRevision>();
        var evaluationDates = await evaluations.Where(revision => revisionIds.Contains(revision.ProposalRevisionId)
                && quoteReadable.Any(row => row.Id == revision.ProposalId))
            .GroupBy(row => row.ProposalRevisionId).ToDictionaryAsync(rows => rows.Key, rows => rows.Max(row => row.RecordedAt), ct);
        var quoteRows = await (from line in db.Set<QuoteLine>()
                              join quote in db.Set<SupplierQuote>() on line.QuoteId equals quote.Id
                              join revision in evaluations on quote.EvaluationRevisionId equals revision.Id
                              where lineIds.Contains(line.ProposalLineId) && quote.Selected
                                  && quoteReadable.Any(row => row.Id == revision.ProposalId)
                                  && !evaluations.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                              select new { line.ProposalLineId, revision.Id, revision.RecordedAt })
            .Distinct().ToArrayAsync(ct);
        var quotes = quoteRows.ToLookup(row => row.ProposalLineId);
        var approvalIds = quoteRows.Select(row => row.Id).Distinct().ToArray();
        var evaluationRounds = await DashboardRounds(db, approvalIds, norm: false, ct);
        return proposals.ToDictionary(proposal => proposal.Id, proposal =>
        {
            var workflow = states[proposal.RevisionId];
            var signed = workflow.LastActivity ?? Midnight(proposal.BusinessDate);
            if (workflow.Status != "approved")
                return new TimelineRowState(workflow.Status == "rejected" ? TimelineStage.Resubmit : TimelineStage.SignProposal, StepAge(now, signed, false),
                    (workflow.Status == "rejected" ? proposal.Author : workflow.NextAssignee) == actor);

            var lines = byRevision[proposal.RevisionId];
            if (lines.All(line => line.Received))
                return new TimelineRowState(TimelineStage.Complete,
                    lines.Any(line => line.DeliveredOn > line.NeededOn) ? TimelineStatus.Late : TimelineStatus.OnTime);
            var active = lines.Where(line => !line.Received).Select(line => Classify(line, proposal, signed)).ToArray();
            var stage = active.Min(row => row.Stage);
            return new TimelineRowState(stage, active.Max(row => row.Status), active.Any(row => row.Stage == stage && row.Mine));
        });

        TimelineRowState Classify(TrackingLine line, ProposalRow proposal, DateTimeOffset? signed)
        {
            if (line.DeliveredOn is DateOnly delivered)
                return new(TimelineStage.ConfirmReceipt, StepAge(now, Latest(AtLocalClose(delivered), deliveries.GetValueOrDefault(line.Id)), false), proposal.Author == actor);
            var overdue = line.NeededOn < today;
            var risk = line.NeededOn >= today &&
                (line.PromisedOn > line.NeededOn || !line.OrderedOn.HasValue && line.NeededOn <= today.AddDays(3));
            TimelineStatus Age(DateTimeOffset? since) => overdue ? TimelineStatus.Late : StepAge(now, since, risk);
            var buyer = buyerRows[proposal.Id].FirstOrDefault();
            var isBuyer = buyer?.BuyerId == actor;
            if (line.OrderedOn.HasValue)
                return new(TimelineStage.AwaitDelivery, overdue ? TimelineStatus.Late
                    : risk || !line.PromisedOn.HasValue ? TimelineStatus.Risk : TimelineStatus.OnTime, isBuyer);
            if (buyer is null) return new(TimelineStage.AssignBuyer, Age(signed));
            var trackAt = tracked.GetValueOrDefault(line.Id);
            var selected = quotes[line.Id].Take(2).ToArray();
            if (selected.Length != 1)
                return new(TimelineStage.CompareSuppliers, Age(Latest(assignments.GetValueOrDefault(proposal.Id), trackAt,
                    evaluationDates.GetValueOrDefault(proposal.RevisionId))), isBuyer);
            var quote = selected[0];
            var signature = evaluationRounds.GetValueOrDefault(quote.Id);
            return signature?.Status switch
            {
                "approved" => new(TimelineStage.PlaceOrder, Age(Latest(signature.LastActivity, trackAt)), isBuyer),
                "rejected" => new(TimelineStage.ApprovePrices, Age(Latest(signature.LastActivity, quote.RecordedAt)), isBuyer),
                "pending" => new(TimelineStage.ApprovePrices, Age(signature.LastActivity), signature.NextAssignee == actor),
                _ => new(TimelineStage.ApprovePrices, Age(Latest(quote.RecordedAt, trackAt)), isBuyer)
            };
        }
    }

    internal static TimelineStatus StepAge(DateTimeOffset now, DateTimeOffset? since, bool scheduleRisk)
    {
        var elapsed = now - since;
        if (elapsed > TimeSpan.FromHours(24)) return TimelineStatus.Late;
        return scheduleRisk || elapsed >= TimeSpan.FromHours(12) ? TimelineStatus.Risk : TimelineStatus.OnTime;
    }

    private static DateTimeOffset? Midnight(DateOnly? day) =>
        day.HasValue ? new DateTimeOffset(day.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
    private static DateTimeOffset AtLocalClose(DateOnly day) => new(day.ToDateTime(new TimeOnly(17, 0)), TimeSpan.FromHours(7));
    private static DateTimeOffset? Latest(params DateTimeOffset?[] values) => values.Max();

    internal static async Task<Guid[]> EffectiveDashboardNorms(ProcurementDbContext db, Guid[] projects, CancellationToken ct)
    {
        var revisions = await db.Set<NormRevision>().Where(row => projects.Contains(row.ProjectId))
            .OrderByDescending(row => row.Revision).ToArrayAsync(ct);
        var rounds = await DashboardRounds(db, revisions.Select(row => row.Id).ToArray(), norm: true, ct);
        var imported = (await (from link in db.Set<SourceLink>()
                              join source in db.Set<SourceRecord>() on link.SourceRecordId equals source.Id
                              where projects.Contains(link.TargetId) && source.Disposition == "project_norm_snapshot"
                              select link.TargetId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var effective = new List<Guid>();
        foreach (var group in revisions.GroupBy(row => row.ProjectId))
        {
            var byId = group.ToDictionary(row => row.Id);
            var revision = group.First();
            while (revision is not null)
            {
                var approval = rounds.GetValueOrDefault(revision.Id);
                if (approval?.Status == "approved" || approval is null && revision.Revision == 1
                    && revision.RecordedBy is null && imported.Contains(revision.ProjectId))
                {
                    effective.Add(revision.Id);
                    break;
                }
                if (approval?.Workflow is not (ProcurementRounds.NormSupplement or ProcurementRounds.NormPricing or ProcurementRounds.NormPricingFirst)
                    || !revision.PreviousRevisionId.HasValue)
                    break;
                var previous = byId.GetValueOrDefault(revision.PreviousRevisionId.Value);
                if (previous is null || previous.Revision >= revision.Revision) break;
                revision = previous;
            }
        }
        return effective.ToArray();
    }

    internal static async Task<Dictionary<Guid, DashboardRound>> DashboardRounds(ProcurementDbContext db, Guid[] revisions, bool norm, CancellationToken ct)
    {
        var rounds = db.Set<ApprovalRound>();
        var query = norm ? rounds.Where(row => row.NormRevisionId.HasValue && revisions.Contains(row.NormRevisionId.Value)
                && (row.Workflow == ProcurementRounds.Norm || row.Workflow == ProcurementRounds.NormSupplement
                    || row.Workflow == ProcurementRounds.NormPricing || row.Workflow == ProcurementRounds.NormPricingFirst))
            : rounds.Where(row => row.EvaluationRevisionId.HasValue && revisions.Contains(row.EvaluationRevisionId.Value)
                && row.Workflow == ProcurementRounds.Evaluation);
        var current = await query.Where(row => !rounds.Any(next => next.PreviousRoundId == row.Id && next.Workflow == row.Workflow))
            .ToArrayAsync(ct);
        var ids = current.Select(row => row.Id).ToArray();
        var steps = await (from step in db.Set<ApprovalStep>()
                           join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into decisions
                           from decision in decisions.DefaultIfEmpty()
                           where ids.Contains(step.RoundId)
                           orderby step.Position
                           select new { step.RoundId, At = decision == null ? null : decision.RecordedAt,
                               Step = new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot,
                                   decision == null ? null : decision.Outcome, decision == null ? null : decision.ActorId) }).ToArrayAsync(ct);
        var byRound = steps.ToLookup(row => row.RoundId);
        return current.GroupBy(row => (row.NormRevisionId ?? row.EvaluationRevisionId)!.Value).ToDictionary(group => group.Key, group =>
        {
            var candidates = group.Take(2).ToArray();
            if (candidates.Length != 1) return new DashboardRound("", "unresolved", null);
            var round = candidates[0];
            var outcomes = byRound[round.Id].ToArray();
            var status = round.Workflow == ProcurementRounds.NormPricingFirst && round.SubmittedAt is null
                ? "pricing" : ProcurementRounds.State(round, outcomes.Select(row => row.Step).ToArray(), round.Workflow);
            return new DashboardRound(round.Workflow, status, outcomes.Select(row => row.At).Append(round.SubmittedAt).Max(),
                status == "pending" ? outcomes.FirstOrDefault(row => row.Step.Outcome == null)?.Step.AssigneeId : null);
        });
    }

    internal sealed record DashboardRound(string Workflow, string Status, DateTimeOffset? LastActivity, Guid? NextAssignee = null);
}
