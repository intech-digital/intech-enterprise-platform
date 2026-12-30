using Intech.BuildingBlocks;
using System.Text.Json;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementSigningTimeline
{
    private const int InboxPageSize = 100;

    internal static void MapSigningTimeline(this RouteGroupBuilder group)
    {
        group.MapGet("/reports/signing-timeline", Read);
        group.MapGet("/reports/signing-timeline/legacy-quotations", LegacyQuotations);
    }

    private static async Task<IResult> LegacyQuotations(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? view, string? search, string? handler, DateOnly? fromDate, DateOnly? toDate, int? offset,
        bool? inbox, Guid? revisionId, bool? counts,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (search?.Length > 120 || handler?.Length > 120 || fromDate > toDate || toDate == DateOnly.MaxValue
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")
            || (view is not (null or "open" or "all" or "closed" or "rejected" or "done" or "mine") && !(inbox == true && view == "submitted"))
            || revisionId.HasValue && inbox != true || counts == true && (inbox != true || view != "all")) return Results.BadRequest();
        var subject = ProcurementAccess.Subject(http.User)!.Value;
        var report = inbox != true;
        var projects = report ? await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct) : [];
        if (report && projects.Length == 0) return Results.Forbid();
        if (report && projectId.HasValue && !projects.Contains(projectId.Value)) return Results.NotFound();
        var readable = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        var prices = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
        var start = BusinessMidnight(fromDate);
        var until = BusinessMidnight(toDate?.AddDays(1));
        var recent = clock.GetUtcNow().AddDays(-7);
        var term = search?.Trim().ToLowerInvariant() ?? "";
        var scoped = from evidence in db.Set<LegacyEvaluationEvidence>()
                          join revision in db.Set<EvaluationRevision>() on evidence.EvaluationRevisionId equals revision.Id
                          join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                          join proposal in readable on revision.ProposalId equals proposal.Id
                          join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                          where (!report || projects.Contains(project.Id)) && (!projectId.HasValue || projectId == project.Id)
                            && (!companyId.HasValue || companyId == project.CompanyId) && (!unitId.HasValue || unitId == project.BusinessUnitId)
                            && (projectType == null || projectType == project.ProjectType)
                            && (!report || proposal.ArchivedAt == null && proposal.RevokedAt == null)
                            && (!revisionId.HasValue || revision.Id == revisionId)
                            && !db.Set<ApprovalRound>().Any(round => round.EvaluationRevisionId == revision.Id && round.Workflow == ProcurementRounds.Evaluation)
                            && (view == "all" || view == "submitted" && evidence.SubmittedById == subject || view == "closed" && evidence.State == "approved"
                                || view == "rejected" && evidence.State == "rejected" || view == "done" && evidence.ApprovedAt >= recent
                                || (view == null || view == "open") && evidence.State == "pending"
                                    && (report || !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)))
                            && (!start.HasValue || evidence.SubmittedAt >= start) && (!until.HasValue || evidence.SubmittedAt < until)
                            && (term == "" || evaluation.BusinessNumber != null && evaluation.BusinessNumber.ToLower().Contains(term))
                          orderby evidence.SubmittedAt descending, revision.Id
                          select new { evidence, proposalId = proposal.Id, projectId = project.Id, projectName = project.Name, evaluation.BusinessNumber, evaluationId = evaluation.Id,
                              proposalNumber = proposal.BusinessNumber, subject = revision.Title,
                              supplierSummary = db.Set<SupplierQuote>().Where(quote => quote.EvaluationRevisionId == revision.Id && quote.Selected)
                                  .OrderBy(quote => quote.Position).Select(quote => quote.SupplierSnapshot).FirstOrDefault(),
                              totalAmount = prices.Any(root => root.Id == proposal.Id) ? db.Set<SupplierQuote>().Where(quote => quote.EvaluationRevisionId == revision.Id && quote.Selected)
                                  .OrderBy(quote => quote.Position).Select(quote => quote.Total).FirstOrDefault() : null,
                              Continued = db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision) };
        if (counts == true)
        {
            var summary = await scoped.GroupBy(_ => 1).Select(rows => new
            {
                scope = rows.Count(),
                submitted = rows.Count(row => row.evidence.SubmittedById == subject),
                active = rows.Count(row => row.evidence.State == "pending" && !row.Continued),
                approved = rows.Count(row => row.evidence.State == "approved"),
                returned = rows.Count(row => row.evidence.State == "rejected"),
            }).SingleOrDefaultAsync(ct);
            return Results.Ok(summary ?? new { scope = 0, submitted = 0, active = 0, approved = 0, returned = 0 });
        }
        var data = await scoped.Take(5001).ToArrayAsync(ct);
        if (data.Length > 5000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        if (!report)
            return Results.Ok(new { count = data.Length, items = data.Skip(Math.Max(0, offset ?? 0)).Take(InboxPageSize).Select(row => new
            {
                roundId = row.evidence.EvaluationRevisionId, revisionId = row.evidence.EvaluationRevisionId, workflow = "legacy_evaluation",
                row.proposalId, row.evaluationId, projectIds = new[] { row.projectId }, row.evidence.SubmittedByName, row.evidence.SubmittedAt,
                waitingSince = !row.Continued && row.evidence.State == "pending" ? row.evidence.SubmittedAt : null,
                title = row.BusinessNumber ?? "Bảng duyệt giá Legacy", row.proposalNumber, row.subject, row.supplierSummary, row.totalAmount,
                status = row.Continued ? "closed" : row.evidence.State,
                closedAt = row.evidence.ApprovedAt ?? (row.Continued || row.evidence.State == "rejected" ? row.evidence.SubmittedAt : null),
                steps = revisionId.HasValue ? ReadLegacySteps(row.evidence.Steps, !row.Continued && row.evidence.State == "pending") : null,
            }) });
        var items = data.Select(row =>
        {
            var steps = JsonSerializer.Deserialize<JsonElement>(row.evidence.Steps);
            var current = row.evidence.State == "pending" ? steps.EnumerateArray().FirstOrDefault(step =>
                step.GetProperty("outcome").ValueKind == JsonValueKind.Null) : default;
            return new { row.evidence.EvaluationRevisionId, row.evidence.State, row.evidence.SubmittedByName, row.evidence.SubmittedAt, row.supplierSummary,
                row.BusinessNumber, row.proposalId, row.projectId, row.projectName,
                handler = current.ValueKind == JsonValueKind.Object ? current.GetProperty("name").GetString() : null,
                role = current.ValueKind == JsonValueKind.Object ? current.GetProperty("role").GetString() : null,
                position = current.ValueKind == JsonValueKind.Object ? current.GetProperty("position").GetInt32() : (int?)null };
        }).Where(row => string.IsNullOrWhiteSpace(handler) || (row.handler + " " + row.role).Contains(handler.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return Results.Ok(new { count = items.Length, items = items.Skip(Math.Max(0, offset ?? 0)).Take(25) });
    }

    private static TimelineStep[] ReadLegacySteps(string json, bool pending)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(step =>
        {
            var outcome = step.GetProperty("outcome").GetString();
            var at = step.GetProperty("recordedAt");
            var current = pending && outcome == null;
            if (current) pending = false;
            return new TimelineStep(step.GetProperty("position").GetInt32(), step.GetProperty("role").GetString(),
                step.GetProperty("name").GetString(), outcome, at.ValueKind == JsonValueKind.String && at.TryGetDateTimeOffset(out var time) ? time : null,
                current, step.GetProperty("reason").GetString());
        }).ToArray();
    }

    private static async Task<IResult> Read(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string? view,
        string? workflow, int? offset, bool? inbox, bool? countOnly, bool? counts, Guid? roundId, bool? tracking,
        string? search, string? handler, DateOnly? fromDate, DateOnly? toDate,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core,
        TimeProvider clock, CancellationToken ct)
    {
        var historyView = view is "submitted" or "processed" or "scope" or "active" or "approved" or "returned";
        var trackingView = tracking == true;
        if (((inbox == true || countOnly == true || roundId.HasValue && !trackingView) && !historyView)
            || counts == true && (view != "scope" || trackingView)
            || !historyView && view is not (null or "open" or "mine" or "done")
                && !(trackingView && view is "all" or "rejected" or "closed")
            || workflow?.Length > 40 || search?.Length > 120 || handler?.Length > 120 || fromDate > toDate
            || fromDate == DateOnly.MinValue || toDate == DateOnly.MaxValue
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var report = !historyView || trackingView;
        var projects = report ? await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct) : [];
        if (report && projects.Length == 0) return Results.Forbid();
        var shown = db.Set<Project>().Where(row => (!report || projects.Contains(row.Id))
            && (!projectId.HasValue || row.Id == projectId) && (!companyId.HasValue || row.CompanyId == companyId)
            && (!unitId.HasValue || row.BusinessUnitId == unitId) && (projectType == null || row.ProjectType == projectType)).Select(row => row.Id);
        var proposalAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct))
            .Where(row => (!report || row.RevokedAt == null && row.ArchivedAt == null) && shown.Contains(row.ProjectId));
        var quoteAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct))
            .Where(row => (!report || row.RevokedAt == null && row.ArchivedAt == null) && shown.Contains(row.ProjectId));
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
        var query = rounds.Where(row => row.SubmittedAt.HasValue
            && (row.SubmittedBy.HasValue || historyView && !report && row.Workflow == "legacy_proposal")
            && (workflow == null || row.Workflow == workflow)
            && !rounds.Any(next => next.PreviousRoundId == row.Id && next.Workflow == row.Workflow)
            && (historyView || view == "all"
                || (view == "done" ? row.ClosedAt >= recent : view == "closed" || view == "rejected" ? row.ClosedAt != null : row.ClosedAt == null))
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

        var withdrawn = from revision in db.Set<ProposalRevision>()
                        join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                        where revision.LegacyState == "revoked" || proposal.RevokedAt != null
                        select (Guid?)revision.Id;
        IQueryable<ApprovalRound> ForView(IQueryable<ApprovalRound> scoped, string? status) => status switch
        {
            "submitted" => scoped.Where(round => round.SubmittedBy == actor),
            "processed" => scoped.Where(round => steps.Any(step => step.RoundId == round.Id
                && decisions.Any(decision => decision.StepId == step.Id && decision.ActorId == actor))),
            "active" => scoped.Where(round => round.ClosedAt == null && !withdrawn.Contains(round.ProposalRevisionId)),
            "approved" => scoped.Where(round => round.ClosedAt != null && steps.Any(step => step.RoundId == round.Id)
                && !steps.Any(step => step.RoundId == round.Id && !decisions.Any(decision => decision.StepId == step.Id && decision.Outcome == "approved"))),
            "returned" => scoped.Where(round => round.ClosedAt != null && steps.Any(step => step.RoundId == round.Id
                && decisions.Any(decision => decision.StepId == step.Id && decision.Outcome == "rejected"))),
            _ => scoped,
        };
        if (counts == true)
        {
            var totals = new Dictionary<string, int>();
            foreach (var status in new[] { "scope", "submitted", "active", "approved", "returned", "processed" })
                totals[status] = await ForView(query, status).CountAsync(ct);
            return Results.Ok(totals);
        }
        query = ForView(query, view);
        if (trackingView)
        {
            if (view is "rejected" or "closed")
                query = query.Where(round => steps.Any(step => step.RoundId == round.Id
                    && decisions.Any(decision => decision.StepId == step.Id && decision.Outcome == "rejected")) == (view == "rejected"));
            var from = BusinessMidnight(fromDate);
            var until = BusinessMidnight(toDate?.AddDays(1));
            if (from.HasValue) query = query.Where(row => row.SubmittedAt >= from.Value);
            if (until.HasValue) query = query.Where(row => row.SubmittedAt < until.Value);
            if (!string.IsNullOrWhiteSpace(handler))
            {
                var term = handler.Trim().ToLowerInvariant();
                var people = await core.Users.Where(row => row.DisplayName.ToLower().Contains(term)).Select(row => row.Id).ToArrayAsync(ct);
                query = query.Where(row => row.ClosedAt == null
                    && steps.Where(step => step.RoundId == row.Id && !decisions.Any(decision => decision.StepId == step.Id))
                        .OrderBy(step => step.Position).Take(1).Any(step => (step.AssigneeId != null && people.Contains(step.AssigneeId.Value))
                            || step.RoleSnapshot != null && step.RoleSnapshot.ToLower().Contains(term)));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                var proposalIds = proposalAccess.Where(row => row.BusinessNumber != null && row.BusinessNumber.ToLower().Contains(term)).Select(row => row.Id);
                query = query.Where(row =>
                    db.Set<ProposalRevision>().Any(rev => rev.Id == row.ProposalRevisionId && proposalIds.Contains(rev.ProposalId))
                    || db.Set<EvaluationRevision>().Any(rev => rev.Id == row.EvaluationRevisionId && db.Set<Evaluation>().Any(item =>
                        item.Id == rev.EvaluationId && item.BusinessNumber != null && item.BusinessNumber.ToLower().Contains(term)))
                    || db.Set<NormRevision>().Any(rev => rev.Id == row.NormRevisionId && rev.SourceNumber != null && rev.SourceNumber.ToLower().Contains(term))
                    || db.Set<CodeRequestRevision>().Any(rev => rev.Id == row.CodeRequestRevisionId && rev.ProposedCode.ToLower().Contains(term))
                    || db.Set<PaymentRequestRevision>().Any(rev => rev.Id == row.PaymentRequestRevisionId
                        && db.Set<PaymentRequest>().Any(item => item.Id == rev.RequestId && item.BusinessNumber != null
                            && item.BusinessNumber.ToLower().Contains(term))));
            }
        }
        if (roundId.HasValue) query = query.Where(row => row.Id == roundId);
        var count = await query.CountAsync(ct);
        if (countOnly == true) return Results.Ok(new { count });
        var active = await query.OrderBy(row => row.ClosedAt).ThenBy(row => row.SubmittedAt).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset ?? 0)).Take(inbox == true ? InboxPageSize : 25).ToArrayAsync(ct);
        var ids = active.Select(row => row.Id).ToArray();
        var activeProposalIds = active.Select(row => row.ProposalRevisionId).ToArray();
        var withdrawnIds = await withdrawn.Where(id => activeProposalIds.Contains(id)).ToArrayAsync(ct);
        var signers = (await ReadSteps(db, ids, roundId.HasValue && inbox != true, ct)).ToLookup(row => row.RoundId);
        if (inbox == true)
        {
            var records = await ProcurementApprovalHistory.ReadRecords(http, access, db, active, ct);
            var authors = await ReadNames(core, active.Select(row => row.SubmittedBy), ct);
            return Results.Ok(new { count, items = active.Select(row =>
            {
                var record = records[row.Id];
                var history = signers[row.Id].ToArray();
                var status = withdrawnIds.Contains(row.ProposalRevisionId) ? "revoked" : !row.ClosedAt.HasValue ? "pending"
                    : history.Any(step => step.Outcome == "rejected") ? "rejected"
                    : history.Length > 0 && history.All(step => step.Outcome == "approved") ? "approved" : "closed";
                return new
                {
                    RoundId = row.Id, row.Workflow, row.SubmittedAt, row.ClosedAt,
                    SubmittedByName = FindName(authors, row.SubmittedBy), record.RevisionId, record.ProjectIds,
                    record.ProposalId, record.EvaluationId, record.Title, record.ProposalNumber, record.TotalAmount,
                    record.SupplierSummary, record.Subject,
                    WaitingSince = status != "pending" ? null : history.Select(step => step.At).Append(row.SubmittedAt).Max(),
                    Status = status
                };
            }) });
        }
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
        var names = await ReadNames(core, signers.SelectMany(row => row).Select(row => row.AssigneeId)
            .Concat(active.Select(row => row.SubmittedBy)), ct);
        var trackingRecords = trackingView ? await ProcurementApprovalHistory.ReadRecords(http, access, db, active, ct) : null;

        return Results.Ok(new { count, items = active.Select(row =>
        {
            var history = signers[row.Id].ToArray();
            var revoked = withdrawnIds.Contains(row.ProposalRevisionId);
            var next = !revoked && row.ClosedAt == null ? history.FirstOrDefault(step => step.Outcome is null) : null;
            var time = history.Select(step => step.At).Append(row.SubmittedAt).Max();
            var record = trackingRecords?.GetValueOrDefault(row.Id);
            return new { row.Id, row.Workflow, row.SubmittedAt, row.ClosedAt, author = FindName(names, row.SubmittedBy),
                record, waitingSince = trackingView && next is not null ? time : null,
                signatureProjectId = signatures.GetValueOrDefault(row.Id),
                status = revoked ? "revoked" : row.ClosedAt.HasValue ? history.Any(step => step.Outcome == "rejected") ? "rejected" : "closed"
                    : ProcurementOperationalReports.StepAge(now, time, false).ToString(),
                mine = next?.AssigneeId == actor,
                steps = FormatSteps(history, names, next?.Position, includeReasons: roundId.HasValue) };
        }) });
    }

    private static DateTimeOffset? BusinessMidnight(DateOnly? day) => day.HasValue
        ? new DateTimeOffset(day.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime() : null;

    internal sealed record RecordedStep(Guid RoundId, Guid? AssigneeId, string? RoleSnapshot, int Position,
        string? Outcome, DateTimeOffset? At, string? Reason);

    internal sealed record TimelineStep(int Position, string? Role, string? Name, string? Outcome,
        DateTimeOffset? At, bool Current, string? Reason);

    internal static Task<RecordedStep[]> ReadSteps(ProcurementDbContext db, Guid[] ids, bool includeReasons, CancellationToken ct) =>
        (from step in db.Set<ApprovalStep>()
         join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
         from decision in matches.DefaultIfEmpty()
         where ids.Contains(step.RoundId)
         orderby step.Position
         select new RecordedStep(step.RoundId, step.AssigneeId, step.RoleSnapshot, step.Position,
             decision == null ? null : decision.Outcome, decision == null ? null : decision.RecordedAt,
             includeReasons && decision != null ? decision.Reason : null)).ToArrayAsync(ct);

    internal static Task<Dictionary<Guid, string>> ReadNames(FoundationDbContext core, IEnumerable<Guid?> people, CancellationToken ct)
    {
        var ids = people.OfType<Guid>().Distinct().ToArray();
        return core.Users.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
    }

    private static string? FindName(Dictionary<Guid, string> names, Guid? id) => id.HasValue ? names.GetValueOrDefault(id.Value) : null;

    internal static TimelineStep[] FormatSteps(IEnumerable<RecordedStep> steps, Dictionary<Guid, string> names, int? current, bool includeReasons) =>
        steps.Select(step => new TimelineStep(step.Position, step.RoleSnapshot, FindName(names, step.AssigneeId),
            step.Outcome, step.At, step.Position == current, includeReasons ? step.Reason : null)).ToArray();
}
