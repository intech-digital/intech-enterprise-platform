using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementSigningTimeline
{
    internal static void MapSigningTimeline(this RouteGroupBuilder group) => group.MapGet("/reports/signing-timeline", Read);

    private static async Task<IResult> Read(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string? view,
        string? workflow, int? offset, HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core,
        TimeProvider clock, CancellationToken ct)
    {
        if (view is not (null or "open" or "mine" or "done" or "submitted" or "processed") || workflow?.Length > 40
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var projects = await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct);
        if (projects.Length == 0) return Results.Forbid();
        var shown = db.Set<Project>().Where(row => projects.Contains(row.Id)
            && (!projectId.HasValue || row.Id == projectId) && (!companyId.HasValue || row.CompanyId == companyId)
            && (!unitId.HasValue || row.BusinessUnitId == unitId) && (projectType == null || row.ProjectType == projectType)).Select(row => row.Id);
        var proposalAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct))
            .Where(row => row.RevokedAt == null && row.ArchivedAt == null && shown.Contains(row.ProjectId));
        var quoteAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct))
            .Where(row => row.RevokedAt == null && row.ArchivedAt == null && shown.Contains(row.ProjectId));
        var norms = await access.ProjectIds(http.User, ProcurementAction.NormRead, ct);
        var catalog = await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct);
        var payments = await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct);
        var now = clock.GetUtcNow();
        var recent = now.AddDays(-7);
        var decisions = db.Set<ApprovalDecision>();
        var steps = db.Set<ApprovalStep>();
        var rounds = db.Set<ApprovalRound>();
        var paymentScopes = from line in db.Set<PaymentRequestLine>()
                            join quote in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals quote.Id
                            join proposal in db.Set<Proposal>() on quote.ProposalId equals proposal.Id
                            select new { line.RevisionId, proposal.ProjectId };
        var query = rounds.Where(row => row.SubmittedAt.HasValue && row.SubmittedBy.HasValue && (workflow == null || row.Workflow == workflow)
            && !rounds.Any(next => next.PreviousRoundId == row.Id && next.Workflow == row.Workflow)
            && (view == "submitted" || view == "processed" || (view == "done" ? row.ClosedAt >= recent : row.ClosedAt == null))
            && (row.ProposalRevisionId.HasValue && db.Set<ProposalRevision>().Any(rev => rev.Id == row.ProposalRevisionId && proposalAccess.Any(root => root.Id == rev.ProposalId))
                || row.EvaluationRevisionId.HasValue && db.Set<EvaluationRevision>().Any(rev => rev.Id == row.EvaluationRevisionId && quoteAccess.Any(root => root.Id == rev.ProposalId))
                || row.NormRevisionId.HasValue && db.Set<NormRevision>().Any(rev => rev.Id == row.NormRevisionId && shown.Contains(rev.ProjectId) && norms.Contains(rev.ProjectId))
                || row.CodeRequestRevisionId.HasValue && db.Set<CodeRequestRevision>().Any(rev => rev.Id == row.CodeRequestRevisionId
                    && rev.ProjectId.HasValue && shown.Contains(rev.ProjectId.Value) && catalog.Contains(rev.ProjectId.Value))
                || row.PaymentRequestRevisionId.HasValue
                    && paymentScopes.Any(line => line.RevisionId == row.PaymentRequestRevisionId && shown.Contains(line.ProjectId))
                    && !paymentScopes.Any(line => line.RevisionId == row.PaymentRequestRevisionId && !payments.Contains(line.ProjectId))));
        if (view == "mine")
            query = query.Where(round => steps.Any(step => step.RoundId == round.Id && step.AssigneeId == actor
                && !decisions.Any(decision => decision.StepId == step.Id)
                && !steps.Any(prior => prior.RoundId == round.Id && prior.Position < step.Position
                    && !decisions.Any(decision => decision.StepId == prior.Id && decision.Outcome == "approved" && decision.ActorId == prior.AssigneeId))));

        if (view == "submitted") query = query.Where(round => round.SubmittedBy == actor);
        if (view == "processed") query = query.Where(round => steps.Any(step => step.RoundId == round.Id
            && decisions.Any(decision => decision.StepId == step.Id && decision.ActorId == actor)));
        var count = await query.CountAsync(ct);
        var active = await query.OrderBy(row => row.ClosedAt).ThenBy(row => row.SubmittedAt).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset ?? 0)).Take(25).ToArrayAsync(ct);
        var ids = active.Select(row => row.Id).ToArray();
        var signatureScope = await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct);
        var signatureProjects = shown.Where(id => signatureScope.Contains(id));
        var signatures = (await rounds.Where(row => ids.Contains(row.Id) && (row.SubmitterSignatureAssetId != null
            || steps.Any(step => step.RoundId == row.Id && decisions.Any(decision => decision.StepId == step.Id
                && decision.SignatureAssetId != null && decision.Outcome == "approved" && decision.ActorId == step.AssigneeId)))).Select(row => new
        {
            row.Id,
            ProposalProject = (from revision in db.Set<ProposalRevision>()
                               join proposal in proposalAccess on revision.ProposalId equals proposal.Id
                               where row.ProposalRevisionId == revision.Id && signatureProjects.Contains(proposal.ProjectId)
                               select (Guid?)proposal.ProjectId).FirstOrDefault(),
            QuoteProject = (from revision in db.Set<EvaluationRevision>()
                            join proposal in quoteAccess on revision.ProposalId equals proposal.Id
                            where row.EvaluationRevisionId == revision.Id && signatureProjects.Contains(proposal.ProjectId)
                            select (Guid?)proposal.ProjectId).FirstOrDefault(),
            NormProject = db.Set<NormRevision>().Where(revision => row.NormRevisionId == revision.Id && signatureProjects.Contains(revision.ProjectId))
                .Select(revision => (Guid?)revision.ProjectId).FirstOrDefault(),
            CatalogProject = db.Set<CodeRequestRevision>().Where(revision => row.CodeRequestRevisionId == revision.Id
                && revision.ProjectId.HasValue && signatureProjects.Contains(revision.ProjectId.Value)).Select(revision => revision.ProjectId).FirstOrDefault(),
            PaymentProject = paymentScopes.Where(line => row.PaymentRequestRevisionId == line.RevisionId && signatureProjects.Contains(line.ProjectId))
                .OrderBy(line => line.ProjectId).Select(line => (Guid?)line.ProjectId).FirstOrDefault(),
        }).ToArrayAsync(ct)).ToDictionary(row => row.Id, row => row.ProposalProject ?? row.QuoteProject
            ?? row.NormProject ?? row.CatalogProject ?? row.PaymentProject);
        var signers = (await (from step in steps
                              join decision in decisions on step.Id equals decision.StepId into matches
                              from decision in matches.DefaultIfEmpty()
                              where ids.Contains(step.RoundId)
                              orderby step.Position
                              select new
                              {
                                  step.RoundId, step.AssigneeId, step.RoleSnapshot, step.Position,
                                  Outcome = decision == null ? null : decision.Outcome,
                                  At = decision == null ? null : decision.RecordedAt
                              }).ToArrayAsync(ct)).ToLookup(row => row.RoundId);
        var people = signers.SelectMany(row => row).Select(row => row.AssigneeId)
            .Concat(active.Select(row => row.SubmittedBy)).OfType<Guid>().Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        string? Name(Guid? id) => id.HasValue ? names.GetValueOrDefault(id.Value) : null;

        return Results.Ok(new { count, items = active.Select(row =>
        {
            var history = signers[row.Id].ToArray();
            var next = row.ClosedAt == null ? history.FirstOrDefault(step => step.Outcome is null) : null;
            var time = history.Select(step => step.At).Append(row.SubmittedAt).Max();
            return new { row.Id, row.Workflow, row.SubmittedAt, row.ClosedAt, author = Name(row.SubmittedBy),
                signatureProjectId = signatures.GetValueOrDefault(row.Id),
                status = row.ClosedAt.HasValue ? history.Any(step => step.Outcome == "rejected") ? "rejected" : "closed"
                    : ProcurementOperationalReports.StepAge(now, time, false).ToString(),
                mine = next?.AssigneeId == actor,
                steps = history.Select(step => new { step.Position, role = step.RoleSnapshot, name = Name(step.AssigneeId), step.Outcome, step.At,
                    current = next != null && next.Position == step.Position }) };
        }) });
    }
}
