using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementRegisterQueries
{
    internal static void MapRegisters(this RouteGroupBuilder group)
    {
        group.MapLegacyPaymentEvidence();
        group.MapGet("/proposals/{id:guid}/evaluations", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, int? offset, int? limit, Guid? evaluationId, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
            var canRead = await scoped.AnyAsync(row => row.Id == id, ct);
            var draftScope = await ProcurementControl.DraftQuoteProposals(access, http.User, ct);
            var canDraft = await draftScope.AnyAsync(row => row.Id == id, ct);
            if (!canRead && !canDraft) return Results.NotFound();
            var priced = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
            var canReadPrices = canRead && await priced.AnyAsync(row => row.Id == id, ct);
            var drafts = ProcurementControl.OwnQuoteDrafts(db, actor);
            var sharedRevisions = db.Set<LegacyEvaluationEvidence>().Select(row => row.EvaluationRevisionId)
                .Union(db.Set<ApprovalRound>().Where(row => row.Workflow == ProcurementRounds.Evaluation && row.EvaluationRevisionId.HasValue)
                    .Select(row => row.EvaluationRevisionId!.Value));
            var query = from evaluation in db.Set<Evaluation>()
                        join rev in db.Set<EvaluationRevision>() on evaluation.Id equals rev.EvaluationId
                        where evaluation.ProposalId == id && (!evaluationId.HasValue || evaluation.Id == evaluationId.Value)
                            && (canRead || canDraft && (drafts.Any(row => row.Id == rev.Id) || sharedRevisions.Contains(rev.Id)))
                            && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == evaluation.Id && next.Revision > rev.Revision)
                        select new { evaluation.Id, evaluation.BusinessNumber, evaluation.Version, RevisionId = rev.Id, rev.ProposalRevisionId,
                            rev.Revision, rev.RecordedAt, rev.Title, MayReadDraft = canDraft && drafts.Any(row => row.Id == rev.Id) };
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id).Skip(Math.Max(0, offset ?? 0))
                .Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            var ids = items.Select(row => row.RevisionId).ToArray();
            var legacyStates = await db.Set<LegacyEvaluationEvidence>().Where(row => ids.Contains(row.EvaluationRevisionId))
                .ToDictionaryAsync(row => row.EvaluationRevisionId, row => row.State, ct);
            return Results.Ok(new { count, items = items.Select(row => new { row.Id, row.BusinessNumber, row.Version, row.RevisionId,
                row.ProposalRevisionId, row.Revision, row.RecordedAt, Title = canReadPrices || row.MayReadDraft ? row.Title : null,
                LegacyState = legacyStates.GetValueOrDefault(row.RevisionId), row.MayReadDraft, MayReadComparison = canReadPrices || row.MayReadDraft }) });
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
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct) =>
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
            var submitters = targets.Select(entry => entry.Round.SubmittedBy).OfType<Guid>().Distinct().ToArray();
            var submitterNames = submitters.Length == 0 ? new Dictionary<Guid, string>()
                : await core.Users.Where(person => submitters.Contains(person.Id)).ToDictionaryAsync(person => person.Id, person => person.DisplayName, ct);
            var stepIds = targets.Select(entry => entry.Step.Id).ToArray();
            var waitingSince = await (from step in db.Set<ApprovalStep>()
                                      join prior in db.Set<ApprovalStep>() on step.RoundId equals prior.RoundId
                                      join decision in db.Set<ApprovalDecision>() on prior.Id equals decision.StepId
                                      where stepIds.Contains(step.Id) && prior.Position < step.Position
                                          && decision.Outcome == "approved" && decision.ActorId == prior.AssigneeId
                                      group decision by step.Id into history
                                      select new { Id = history.Key, At = history.Max(row => row.RecordedAt) })
                .ToDictionaryAsync(row => row.Id, row => row.At, ct);
            var items = new List<ApprovalTask>();
            foreach (var entry in targets.GroupBy(row => row.Round.Id).Where(rows => rows.Count() == 1).Select(rows => rows.Single()))
            {
                var item = await ResolveTask(entry.Round, entry.Step, user, db, scopes, submitterNames, ct);
                if (item is not null && (matching is null || item.ProjectIds.Any(matching.Contains)))
                    items.Add(item with { WaitingSince = waitingSince.GetValueOrDefault(item.StepId) ?? item.SubmittedAt });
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
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        var user = ProcurementAccess.Subject(http.User)!.Value;
        var target = await Pending(db, user).Where(row => row.Round.Id == roundId).Take(2).ToArrayAsync(ct);
        if (target.Length != 1) return Results.NotFound();
        var scopes = (await access.WorkspaceActions(user, ct)).Where(row => row.Reach == ProcurementReach.Project).ToLookup(row => row.Action, row => row.ProjectId);
        var submitterNames = target[0].Round.SubmittedBy is Guid submitterId
            ? await core.Users.Where(person => person.Id == submitterId).ToDictionaryAsync(person => person.Id, person => person.DisplayName, ct)
            : new Dictionary<Guid, string>();
        var task = await ResolveTask(target[0].Round, target[0].Step, user, db, scopes, submitterNames, ct);
        if (task is null) return Results.NotFound();
        var timeline = await ProcurementSigningTimeline.ReadSteps(db, [roundId], includeReasons: true, ct);
        var names = await ProcurementSigningTimeline.ReadNames(core, timeline.Select(row => row.AssigneeId), ct);
        return Results.Ok(task with
        {
            Timeline = ProcurementSigningTimeline.FormatSteps(timeline, names, task.Position, includeReasons: true)
        });
    }

    private static async Task<ApprovalTask?> ResolveTask(ApprovalRound activeRound, ApprovalStep activeStep, Guid user,
        ProcurementDbContext db, ILookup<ProcurementAction, Guid> scopes, Dictionary<Guid, string> submitterNames, CancellationToken ct)
    {
        Guid? revisionId;
        Guid? proposalId = null;
        Guid? evaluationId = null;
        Guid[] projects;
        ProcurementAction grant;
        string? title = null;
        string? proposalNumber = null;
        string? supplierSummary = null;
        string? engineerName = null;
        string? engineerPhone = null;
        string? deliveryAddress = null;
        bool? urgent = null;
        int? itemCount = null;
        decimal? totalAmount = null;
        switch (activeRound.Workflow)
        {
            case ProcurementRounds.Norm:
            case ProcurementRounds.NormPricing:
            case ProcurementRounds.NormPricingFirst:
            case ProcurementRounds.NormSupplement:
                revisionId = activeRound.NormRevisionId;
                grant = ProcurementAction.NormApprove;
                var normInfo = await db.Set<NormRevision>().Where(row => row.Id == revisionId
                        && !db.Set<NormRevision>().Any(next => next.ProjectId == row.ProjectId && next.Revision > row.Revision))
                    .Select(row => new { row.ProjectId, row.Revision, row.SourceNumber,
                        Count = db.Set<NormLine>().Count(line => line.RevisionId == row.Id) })
                    .SingleOrDefaultAsync(ct);
                if (normInfo is null) return null;
                projects = [normInfo.ProjectId];
                title = normInfo.SourceNumber ?? $"ĐM v{normInfo.Revision}";
                itemCount = normInfo.Count;
                break;
            case ProcurementRounds.Catalog:
                revisionId = activeRound.CodeRequestRevisionId;
                grant = ProcurementAction.CatalogApprove;
                var codeInfo = await db.Set<CodeRequestRevision>().Where(row => row.Id == revisionId && row.ProjectId.HasValue)
                    .Select(row => new { ProjectId = row.ProjectId!.Value, Anchor = row.BatchAnchorRevisionId ?? row.Id, row.ProposedCode, row.Description })
                    .SingleOrDefaultAsync(ct);
                if (codeInfo is null) return null;
                projects = [codeInfo.ProjectId];
                itemCount = await db.Set<CodeRequestRevision>().CountAsync(row => row.ProjectId == codeInfo.ProjectId
                    && (row.Id == codeInfo.Anchor || row.BatchAnchorRevisionId == codeInfo.Anchor), ct);
                title = itemCount > 1 ? $"{codeInfo.ProposedCode} (+{itemCount - 1} mã)" : codeInfo.ProposedCode;
                break;
            case ProcurementRounds.Evaluation:
                revisionId = activeRound.EvaluationRevisionId;
                grant = ProcurementAction.EvaluationApprove;
                var evaluationTask = await (from revision in db.Set<EvaluationRevision>()
                                  join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                                  join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                  join propRev in db.Set<ProposalRevision>() on revision.ProposalRevisionId equals propRev.Id
                                  where revision.Id == revisionId && proposal.RevokedAt == null && proposal.ArchivedAt == null
                                      && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                                      && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Id != revision.ProposalRevisionId
                                          && !db.Set<ProposalRevision>().Any(latest => latest.ProposalId == proposal.Id && latest.Revision > next.Revision))
                                  select new { proposal.Id, proposal.ProjectId, proposal.BusinessNumber, revision.EvaluationId,
                                      EvalNumber = evaluation.BusinessNumber, revision.Revision,
                                      propRev.EngineerName, propRev.EngineerPhone, propRev.DeliveryAddress, propRev.Urgent }).SingleOrDefaultAsync(ct);
                if (evaluationTask is null) return null;
                projects = [evaluationTask.ProjectId];
                proposalId = evaluationTask.Id;
                evaluationId = evaluationTask.EvaluationId;
                proposalNumber = evaluationTask.BusinessNumber;
                title = evaluationTask.EvalNumber ?? (proposalNumber is not null ? $"PDG-{proposalNumber}" : $"Bảng giá v{evaluationTask.Revision}");
                engineerName = evaluationTask.EngineerName;
                engineerPhone = evaluationTask.EngineerPhone;
                deliveryAddress = evaluationTask.DeliveryAddress;
                urgent = evaluationTask.Urgent;
                var quotes = await db.Set<SupplierQuote>().Where(row => row.EvaluationRevisionId == revisionId)
                    .OrderByDescending(row => row.Selected).ThenBy(row => row.Position)
                    .Select(row => new { row.SupplierSnapshot, row.Selected, row.Total }).ToArrayAsync(ct);
                itemCount = quotes.Length;
                var chosen = quotes.FirstOrDefault(row => row.Selected);
                supplierSummary = chosen?.SupplierSnapshot ?? (quotes.Length > 0 ? string.Join(", ", quotes.Select(q => q.SupplierSnapshot).Take(2)) : null);
                if (chosen is not null && scopes[ProcurementAction.PriceRead].Contains(evaluationTask.ProjectId))
                    totalAmount = chosen.Total;
                break;
            case ProcurementRounds.Payment:
                revisionId = activeRound.PaymentRequestRevisionId;
                grant = ProcurementAction.PaymentApprove;
                var paymentLines = await (from line in db.Set<PaymentRequestLine>()
                                  join request in db.Set<PaymentRequestRevision>() on line.RevisionId equals request.Id
                                  join reqHeader in db.Set<PaymentRequest>() on request.RequestId equals reqHeader.Id
                                  join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                                  join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                                  where request.Id == revisionId
                                      && !db.Set<PaymentRequestRevision>().Any(next => next.RequestId == request.RequestId && next.Revision > request.Revision)
                                  select new { proposal.ProjectId, reqHeader.BusinessNumber, request.Revision, line.Amount }).ToArrayAsync(ct);
                projects = paymentLines.Select(row => row.ProjectId).Distinct().ToArray();
                if (paymentLines.Length > 0)
                {
                    title = paymentLines[0].BusinessNumber ?? $"ĐNTT v{paymentLines[0].Revision}";
                    itemCount = paymentLines.Length;
                    if (projects.All(scopes[ProcurementAction.PriceRead].Contains))
                        totalAmount = paymentLines.Sum(row => row.Amount);
                }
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
                                  select new { proposal.Id, proposal.ProjectId, proposal.BusinessNumber, revision.Revision,
                                      revision.EngineerName, revision.EngineerPhone, revision.DeliveryAddress, revision.Urgent,
                                      Count = db.Set<ProposalLine>().Count(line => line.RevisionId == revision.Id) }).SingleOrDefaultAsync(ct);
                if (proposalTask is null) return null;
                projects = [proposalTask.ProjectId];
                proposalId = proposalTask.Id;
                proposalNumber = proposalTask.BusinessNumber;
                title = proposalNumber ?? $"Đề xuất v{proposalTask.Revision}";
                engineerName = proposalTask.EngineerName;
                engineerPhone = proposalTask.EngineerPhone;
                deliveryAddress = proposalTask.DeliveryAddress;
                urgent = proposalTask.Urgent;
                itemCount = proposalTask.Count;
                break;
            default:
                return null;
        }
        if (!revisionId.HasValue || projects.Length == 0 || !projects.All(scopes[grant].Contains)) return null;
        var submittedByName = activeRound.SubmittedBy is Guid by ? submitterNames.GetValueOrDefault(by) : null;
        return new ApprovalTask(activeRound.Id, activeStep.Id, revisionId.Value, activeRound.Workflow, activeRound.Version, activeStep.Position,
            activeStep.RoleSnapshot, activeRound.SubmittedAt, projects, proposalId, evaluationId,
            title, proposalNumber, submittedByName, itemCount, supplierSummary, totalAmount,
            engineerName, engineerPhone, deliveryAddress, urgent);
    }

    private sealed class PendingApproval
    {
        public required ApprovalRound Round { get; init; }
        public required ApprovalStep Step { get; init; }
    }

    private sealed record ApprovalTask(Guid RoundId, Guid StepId, Guid RevisionId, string Workflow, long Version, int Position,
        string? RoleSnapshot, DateTimeOffset? SubmittedAt, Guid[] ProjectIds, Guid? ProposalId, Guid? EvaluationId,
        string? Title, string? ProposalNumber, string? SubmittedByName, int? ItemCount, string? SupplierSummary, decimal? TotalAmount,
        string? EngineerName, string? EngineerPhone, string? DeliveryAddress, bool? Urgent,
        DateTimeOffset? WaitingSince = null, ProcurementSigningTimeline.TimelineStep[]? Timeline = null);
}
