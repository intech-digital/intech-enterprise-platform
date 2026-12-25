using System.Globalization;
using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementPeriodReport
{
    internal static void MapPeriodReport(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/reports/approval-period", Read);
    }

    private static async Task<IResult> Read(Guid id, string month, bool? mine, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, TimeProvider clock, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            || start.Year is < 2000 or > 2200) return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct)).Contains(id)) return Results.NotFound();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var proposals = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct))
            .Where(row => row.ProjectId == id && row.ArchivedAt == null && row.RevokedAt == null);
        var priced = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        var rounds = db.Set<ApprovalRound>();
        var revisions = db.Set<ProposalRevision>();
        var quotes = db.Set<EvaluationRevision>();
        var proposalRounds = from round in rounds join revision in revisions on round.ProposalRevisionId equals revision.Id
                             join proposal in proposals on revision.ProposalId equals proposal.Id
                             where round.Workflow == "proposal"
                                 && !revisions.Any(row => row.ProposalId == proposal.Id && row.Revision > revision.Revision)
                             select round;
        var quoteRounds = from round in rounds join revision in quotes on round.EvaluationRevisionId equals revision.Id
                          join proposal in proposals on revision.ProposalId equals proposal.Id
                          where round.Workflow == "evaluation" && priced.Any(row => row.Id == proposal.Id)
                            && !quotes.Any(row => row.EvaluationId == revision.EvaluationId && row.Revision > revision.Revision)
                          select round;
        var first = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var last = new DateTimeOffset(start.AddMonths(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var selected = await proposalRounds.Concat(quoteRounds).Where(round => round.SubmittedAt.HasValue && round.SubmittedAt < last
                && (round.ClosedAt == null || round.ClosedAt >= first) && !rounds.Any(next => next.PreviousRoundId == round.Id))
            .OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id).Take(5001).ToArrayAsync(ct);
        if (selected.Length > 5000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var ids = selected.Select(row => row.Id).ToArray();
        var steps = await (from step in db.Set<ApprovalStep>()
                           join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                           from decision in matches.DefaultIfEmpty()
                           where ids.Contains(step.RoundId) orderby step.Position
                           select new { step.RoundId, step.AssigneeId, Actor = decision == null ? null : decision.ActorId,
                               Recorded = decision == null ? null : decision.RecordedAt, Outcome = decision == null ? null : decision.Outcome })
            .Take(50001).ToArrayAsync(ct);
        if (steps.Length > 50000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var byRound = steps.ToLookup(step => step.RoundId);
        var metrics = new List<StepTime>();
        var now = clock.GetUtcNow();
        foreach (var round in selected)
        {
            if (round.SubmittedAt is not DateTimeOffset from) continue;
            foreach (var step in byRound[round.Id])
            {
                if (step.AssigneeId is not Guid assignee) break;
                if (step.Outcome is null)
                {
                    if (round.ClosedAt == null && from >= first && from < last)
                        metrics.Add(new(assignee, round.Workflow, Pending: true, Math.Max(0, (now - from).TotalHours)));
                    break;
                }
                if (step.Recorded is not DateTimeOffset at || step.Actor != assignee || step.Outcome is not ("approved" or "rejected")) break;
                if (at >= first && at < last)
                    metrics.Add(new(assignee, round.Workflow, Pending: false, Math.Max(0, (at - from).TotalHours)));
                if (step.Outcome == "rejected") break;
                from = at;
            }
        }

        var filtered = metrics.Where(item => mine != true || item.User == actor).GroupBy(item => item.User).ToArray();
        var users = filtered.Select(group => group.Key).ToArray();
        var names = await core.Users.Where(row => users.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        var items = filtered.Select(group =>
        {
            var decided = group.Where(row => !row.Pending).ToArray();
            var waiting = group.Where(row => row.Pending).ToArray();
            var average = decided.Length == 0 ? 0 : decided.Average(row => row.Hours);
            var lateWaiting = waiting.Count(row => row.Hours > 24);
            var score = Math.Max(average, lateWaiting > 0 ? 25 : 0);
            return new { id = group.Key, name = names.GetValueOrDefault(group.Key, "Tài khoản lịch sử"), completed = decided.Length,
                proposals = decided.Count(row => row.Workflow == "proposal"), quotations = decided.Count(row => row.Workflow == "evaluation"),
                average, longest = group.Max(row => row.Hours), late = decided.Count(row => row.Hours > 24),
                pending = waiting.Length, lateWaiting, rating = score >= 24 ? "Hay ký chậm" : score >= 12 ? "Cần nhanh hơn" : "Ký kịp thời" };
        }).OrderByDescending(row => row.average).ThenByDescending(row => row.lateWaiting).ThenBy(row => row.name);
        return Results.Ok(new { month, items });
    }

    private sealed record StepTime(Guid User, string Workflow, bool Pending, double Hours);
}
