using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementRegisterQueries
{
    internal static void MapRegisters(this RouteGroupBuilder group)
    {
        group.MapGet("/proposals/{id:guid}/evaluations", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, int? offset, int? limit, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
            if (!await scoped.AnyAsync(row => row.Id == id, ct)) return Results.NotFound();
            var query = from evaluation in db.Set<Evaluation>()
                        join rev in db.Set<EvaluationRevision>() on evaluation.Id equals rev.EvaluationId
                        where evaluation.ProposalId == id
                            && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == evaluation.Id && next.Revision > rev.Revision)
                        select new { evaluation.Id, evaluation.BusinessNumber, evaluation.Version, RevisionId = rev.Id, rev.Revision, rev.RecordedAt };
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id).Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
        group.MapGet("/proposals/{id:guid}/evaluations/{evaluationId:guid}/revisions", async (Guid id, Guid evaluationId,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
            if (!await scoped.AnyAsync(row => row.Id == id, ct)) return Results.NotFound();
            var items = await db.Set<EvaluationRevision>().Where(row => row.ProposalId == id && row.EvaluationId == evaluationId)
                .OrderByDescending(row => row.Revision).Take(100).Select(row => new { row.Id, row.Revision, row.RecordedAt }).ToArrayAsync(ct);
            return items.Length == 0 ? Results.NotFound() : Results.Ok(items);
        });
        group.MapGet("/payment-requests", async (HttpContext http, ProcurementAccess access, ProcurementDbContext db,
            int? offset, int? limit, DateOnly? fromDate, DateOnly? toDate, Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
            CancellationToken ct) =>
        {
            if (fromDate > toDate || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
            var allowed = await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct);
            var outside = from line in db.Set<PaymentRequestLine>()
                          join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                          join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                          where !allowed.Contains(proposal.ProjectId)
                          select line.RevisionId;
            var inside = from line in db.Set<PaymentRequestLine>()
                         join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                         join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                         join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                         where (!projectId.HasValue || project.Id == projectId) && (!companyId.HasValue || project.CompanyId == companyId)
                            && (!unitId.HasValue || project.BusinessUnitId == unitId) && (projectType == null || project.ProjectType == projectType)
                         select line.RevisionId;
            var query = from request in db.Set<PaymentRequest>()
                        join revision in db.Set<PaymentRequestRevision>() on request.Id equals revision.RequestId
                        where !outside.Contains(revision.Id)
                            && inside.Contains(revision.Id)
                            && !db.Set<PaymentRequestRevision>().Any(next => next.RequestId == request.Id && next.Revision > revision.Revision)
                            && (!fromDate.HasValue || revision.RequestedOn >= fromDate) && (!toDate.HasValue || revision.RequestedOn <= toDate)
                        select new { request.Id, request.BusinessNumber, request.Version, RevisionId = revision.Id, revision.RequestedOn,
                            Posted = db.Set<PaymentPosting>().Any(post => post.RequestRevisionId == revision.Id) };
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RequestedOn).ThenBy(row => row.Id).Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
        group.MapGet("/projects/{id:guid}/warehouses", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, int? offset, int? limit, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(id)) return Results.NotFound();
            var query = db.Set<Warehouse>().Where(row => row.ProjectId == id);
            var count = await query.CountAsync(ct);
            var items = await query.OrderBy(row => row.Code).ThenBy(row => row.Id).Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
        group.MapGet("/approvals/{roundId:guid}/my-step", CurrentStep);
        group.MapGet("/approval-inbox", async (Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
            var user = ProcurementAccess.Subject(http.User)!.Value;
            var scopes = (await access.WorkspaceActions(user, ct)).Where(row => row.Reach == ProcurementReach.Project).ToLookup(row => row.Action, row => row.ProjectId);
            var restricted = projectId.HasValue || companyId.HasValue || unitId.HasValue || projectType is not null;
            var matching = restricted ? (await db.Set<Project>().Where(project => (!projectId.HasValue || project.Id == projectId)
                && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                && (projectType == null || project.ProjectType == projectType)).Select(project => project.Id).ToArrayAsync(ct)).ToHashSet() : null;
            var targets = await Pending(db, user).OrderBy(row => row.Round.SubmittedAt).ThenBy(row => row.Round.Id).Take(501).ToArrayAsync(ct);
            if (targets.Length > 500) return Results.BadRequest(new { code = "approval_inbox_limit_exceeded" });
            var items = new List<ApprovalTask>();
            foreach (var entry in targets.GroupBy(row => row.Round.Id).Where(rows => rows.Count() == 1).Select(rows => rows.Single()))
            {
                var item = await ResolveTask(entry.Round, entry.Step, user, db, scopes, ct);
                if (item is not null && (matching is null || item.ProjectIds.Any(matching.Contains))) items.Add(item);
            }
            return Results.Ok(new { count = items.Count, items });
        });
    }

    private static IQueryable<PendingApproval> Pending(ProcurementDbContext db, Guid user) =>
        from round in db.Set<ApprovalRound>()
        join step in db.Set<ApprovalStep>() on round.Id equals step.RoundId
        where round.SubmittedAt != null && round.ClosedAt == null && step.AssigneeId == user
            && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id && next.Workflow == round.Workflow)
            && !db.Set<ApprovalDecision>().Any(decision => decision.StepId == step.Id)
            && !db.Set<ApprovalStep>().Any(prior => prior.RoundId == round.Id && prior.Position < step.Position
                && !db.Set<ApprovalDecision>().Any(decision => decision.StepId == prior.Id
                    && decision.Outcome == "approved" && decision.ActorId == prior.AssigneeId))
        select new PendingApproval { Round = round, Step = step };

    private static async Task<IResult> CurrentStep(Guid roundId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, CancellationToken ct)
    {
        var user = ProcurementAccess.Subject(http.User)!.Value;
        var target = await Pending(db, user).Where(row => row.Round.Id == roundId).Take(2).ToArrayAsync(ct);
        if (target.Length != 1) return Results.NotFound();
        var scopes = (await access.WorkspaceActions(user, ct)).Where(row => row.Reach == ProcurementReach.Project).ToLookup(row => row.Action, row => row.ProjectId);
        var task = await ResolveTask(target[0].Round, target[0].Step, user, db, scopes, ct);
        return task is null ? Results.NotFound() : Results.Ok(task);
    }

    private static async Task<ApprovalTask?> ResolveTask(ApprovalRound activeRound, ApprovalStep activeStep, Guid user,
        ProcurementDbContext db, ILookup<ProcurementAction, Guid> scopes, CancellationToken ct)
    {
        Guid? revisionId;
        Guid? proposalId = null;
        Guid? evaluationId = null;
        Guid[] projects;
        ProcurementAction grant;
        switch (activeRound.Workflow)
        {
            case ProcurementRounds.Norm:
            case ProcurementRounds.NormPricing:
            case ProcurementRounds.NormPricingFirst:
            case ProcurementRounds.NormSupplement:
                revisionId = activeRound.NormRevisionId;
                grant = ProcurementAction.NormApprove;
                projects = await db.Set<NormRevision>().Where(row => row.Id == revisionId
                        && !db.Set<NormRevision>().Any(next => next.ProjectId == row.ProjectId && next.Revision > row.Revision))
                    .Select(row => row.ProjectId).ToArrayAsync(ct);
                break;
            case ProcurementRounds.Catalog:
                revisionId = activeRound.CodeRequestRevisionId;
                grant = ProcurementAction.CatalogApprove;
                projects = await db.Set<CodeRequestRevision>().Where(row => row.Id == revisionId && row.ProjectId.HasValue)
                    .Select(row => row.ProjectId!.Value).ToArrayAsync(ct);
                break;
            case ProcurementRounds.Evaluation:
                revisionId = activeRound.EvaluationRevisionId;
                grant = ProcurementAction.EvaluationApprove;
                var evaluationTask = await (from revision in db.Set<EvaluationRevision>()
                                  join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                  where revision.Id == revisionId && proposal.RevokedAt == null && proposal.ArchivedAt == null
                                      && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                                      && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Id != revision.ProposalRevisionId
                                          && !db.Set<ProposalRevision>().Any(latest => latest.ProposalId == proposal.Id && latest.Revision > next.Revision))
                                  select new { proposal.Id, proposal.ProjectId, revision.EvaluationId }).SingleOrDefaultAsync(ct);
                if (evaluationTask is null) return null;
                projects = [evaluationTask.ProjectId];
                proposalId = evaluationTask.Id;
                evaluationId = evaluationTask.EvaluationId;
                break;
            case ProcurementRounds.Payment:
                revisionId = activeRound.PaymentRequestRevisionId;
                grant = ProcurementAction.PaymentApprove;
                projects = await (from line in db.Set<PaymentRequestLine>()
                                  join request in db.Set<PaymentRequestRevision>() on line.RevisionId equals request.Id
                                  join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                                  join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                                  where request.Id == revisionId
                                      && !db.Set<PaymentRequestRevision>().Any(next => next.RequestId == request.RequestId && next.Revision > request.Revision)
                                  select proposal.ProjectId).Distinct().ToArrayAsync(ct);
                break;
            case ProcurementApprovalAccess.ProposalWorkflow:
                if (activeStep.Position < 0 || activeStep.Position >= ProcurementApprovalAccess.ProposalSteps.Length || activeRound.SubmittedBy == user)
                    return null;
                revisionId = activeRound.ProposalRevisionId;
                grant = ProcurementApprovalAccess.ProposalSteps[activeStep.Position].Action;
                var proposalTask = await (from revision in db.Set<ProposalRevision>()
                                  join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                  where revision.Id == revisionId && proposal.RevokedAt == null && proposal.ArchivedAt == null
                                      && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Revision > revision.Revision)
                                      && !db.Set<Proposal>().Any(next => next.ReplacesProposalId == proposal.Id)
                                  select new { proposal.Id, proposal.ProjectId }).SingleOrDefaultAsync(ct);
                if (proposalTask is null) return null;
                projects = [proposalTask.ProjectId];
                proposalId = proposalTask.Id;
                break;
            default:
                return null;
        }
        if (!revisionId.HasValue || projects.Length == 0 || !projects.All(scopes[grant].Contains)) return null;
        return new ApprovalTask(activeRound.Id, activeStep.Id, revisionId.Value, activeRound.Workflow, activeRound.Version, activeStep.Position,
            activeStep.RoleSnapshot, activeRound.SubmittedAt, projects, proposalId, evaluationId);
    }

    private sealed class PendingApproval
    {
        public required ApprovalRound Round { get; init; }
        public required ApprovalStep Step { get; init; }
    }

    private sealed record ApprovalTask(Guid RoundId, Guid StepId, Guid RevisionId, string Workflow, long Version, int Position,
        string? RoleSnapshot, DateTimeOffset? SubmittedAt, Guid[] ProjectIds, Guid? ProposalId, Guid? EvaluationId);
}
