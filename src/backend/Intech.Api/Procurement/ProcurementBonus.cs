using System.Globalization;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementBonus
{
    private const string Key = "purchase.bonus";
    private const decimal LegacyRate = 200000m;

    internal static void MapBonus(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/reports/order-bonus", Read);
        group.MapPut("/projects/{id:guid}/configuration/order-bonus", (Guid id, BonusPolicy input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "policy.order_bonus", id, input, async c =>
            {
                Require(c.Actor.IsInRole("director") || c.Actor.IsInRole("admin"), "bonus_access_denied", 403);
                await c.ProjectPermission(id, ProcurementAction.BusinessConfigWrite);
            }, async c =>
            {
                var current = await Policy(c.Db, id, c.Ct);
                Require(current.Revision == input.ExpectedRevision, "stale_version", 412);
                var row = new BusinessPolicy { Id = Guid.NewGuid(), Key = Key, ProjectId = id, RecordedAt = c.Now,
                    Revision = current.Revision + 1, Settings = JsonSerializer.Serialize(Amount(input.Rate)) };
                c.Db.Add(row);
                return new(row.Id, Version: row.Revision);
            }));
    }

    private static async Task<IResult> Read(Guid id, string month, bool? mine, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            || start.Year is < 2000 or > 2200) return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct)).Contains(id)
            || !(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id)) return Results.NotFound();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var readable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        var evaluable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var rate = await Policy(db, id, ct);
        var rounds = db.Set<ApprovalRound>();
        var steps = db.Set<ApprovalStep>();
        var decisions = db.Set<ApprovalDecision>();
        var revisions = db.Set<EvaluationRevision>();
        var approved = rounds.Where(round => round.Workflow == "evaluation" && round.EvaluationRevisionId.HasValue
            && round.SubmittedBy.HasValue && round.SubmittedAt.HasValue && round.ClosedAt.HasValue
            && !rounds.Any(next => next.PreviousRoundId == round.Id)
            && steps.Any(step => step.RoundId == round.Id)
            && !steps.Any(step => step.RoundId == round.Id && (!step.AssigneeId.HasValue || !decisions.Any(decision =>
                decision.StepId == step.Id && decision.ActorId == step.AssigneeId && decision.Outcome == "approved"))));
        var quotes = await (from quote in db.Set<SupplierQuote>() join revision in revisions on quote.EvaluationRevisionId equals revision.Id
                            join proposal in readable on revision.ProposalId equals proposal.Id
                            where proposal.ProjectId == id && proposal.RevokedAt == null && proposal.ArchivedAt == null
                                && evaluable.Any(row => row.Id == proposal.Id) && quote.Selected && quote.Currency == "VND"
                                && !revisions.Any(row => row.EvaluationId == revision.EvaluationId && row.Revision > revision.Revision)
                                && !db.Set<ProposalRevision>().Any(row => row.ProposalId == proposal.Id && row.Id != revision.ProposalRevisionId
                                    && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Revision > row.Revision))
                                && approved.Count(round => round.EvaluationRevisionId == revision.Id) == 1
                            select new { quote.Id, Evaluation = revision.Id, Proposal = proposal.Id, proposal.BusinessNumber, quote.SupplierSnapshot })
            .Take(2001).ToArrayAsync(ct);
        if (quotes.Length > 2000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var quoteIds = quotes.Select(row => row.Id).ToArray();
        var lines = await (from line in db.Set<QuoteLine>()
                           join received in db.Set<ReceiptLine>().Where(row => row.Completes) on line.ProposalLineId equals received.ProposalLineId into matches
                           from received in matches.DefaultIfEmpty()
                           join receipt in db.Set<Receipt>() on received.ReceiptId equals receipt.Id into documents
                           from receipt in documents.DefaultIfEmpty()
                           where quoteIds.Contains(line.QuoteId)
                           select new { line.QuoteId, line.ProposalLineId, Confirmed = receipt == null ? null : receipt.ConfirmedAt })
            .Take(50001).ToArrayAsync(ct);
        if (lines.Length > 50000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var byQuote = lines.ToLookup(row => row.QuoteId);
        var overlapping = lines.GroupBy(row => row.ProposalLineId).Where(items => items.Select(x => x.QuoteId).Distinct().Count() > 1)
            .SelectMany(items => items.Select(item => item.QuoteId)).ToHashSet();
        var proposalIds = quotes.Select(row => row.Proposal).Distinct().ToArray();
        var assignments = (await db.Set<ProposalBuyer>().Where(row => proposalIds.Contains(row.ProposalId)).ToArrayAsync(ct)).ToLookup(row => row.ProposalId);
        var people = assignments.SelectMany(rows => rows.Select(row => row.BuyerId)).Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        var end = start.AddMonths(1);
        var items = new List<OrderBonus>();
        foreach (var quote in quotes)
        {
            var details = byQuote[quote.Id].ToArray();
            if (details.Length == 0 || overlapping.Contains(quote.Id)) continue;
            var buyers = assignments[quote.Proposal].Select(row => row.BuyerId).Distinct().ToArray();
            if (mine == true && !buyers.Contains(actor)) continue;
            DateOnly? doneOn = details.All(line => line.Confirmed.HasValue)
                ? DateOnly.FromDateTime(details.Max(line => line.Confirmed)!.Value.ToOffset(TimeSpan.FromHours(7)).DateTime) : null;
            if (doneOn.HasValue && (doneOn < start || doneOn >= end)) continue;
            items.Add(new(quote.Evaluation, quote.Proposal, quote.BusinessNumber, quote.SupplierSnapshot, buyers, doneOn, details.Length,
                details.Count(line => line.Confirmed.HasValue)));
        }
        var totals = items.Count(row => row.CompletedOn.HasValue);
        var groups = items.SelectMany(row => (row.Buyers.Length == 0 ? new[] { Guid.Empty } : row.Buyers)
            .Where(buyer => mine != true || buyer == actor).Select(buyer => new { buyer, row.CompletedOn })).GroupBy(row => row.buyer)
            .Select(rows => new { id = rows.Key, name = names.GetValueOrDefault(rows.Key, "Chưa phân công"),
                completed = rows.Count(row => row.CompletedOn.HasValue), pending = rows.Count(row => !row.CompletedOn.HasValue),
                amount = rows.Count(row => row.CompletedOn.HasValue) * rate.Rate }).OrderByDescending(row => row.completed).ThenBy(row => row.name).ToArray();
        return Results.Ok(new { month, rate.Rate, rate.Revision, completed = totals, pending = items.Count - totals, total = totals * rate.Rate,
            unresolved = overlapping.Count, groups, items = items.OrderByDescending(row => row.CompletedOn).ThenBy(row => row.Evaluation).Take(250) });
    }

    private static async Task<BonusPolicy> Policy(ProcurementDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == Key)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        return row is null ? new(0, LegacyRate) : new(row.Revision, JsonSerializer.Deserialize<decimal>(row.Settings));
    }

    private sealed record BonusPolicy(int ExpectedRevision, decimal Rate)
    {
        internal int Revision => ExpectedRevision;
    }
    private sealed record OrderBonus(Guid Evaluation, Guid Proposal, string? BusinessNumber, string Supplier, Guid[] Buyers,
        DateOnly? CompletedOn, int Lines, int Received);
}
