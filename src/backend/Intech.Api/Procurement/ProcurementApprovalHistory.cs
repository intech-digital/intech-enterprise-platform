using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementApprovalHistory
{
    private enum RevisionKind { Proposal, Evaluation, Norm, Catalog, Payment }

    internal sealed record Record(Guid RevisionId, Guid[] ProjectIds, string Title, Guid? ProposalId = null,
        Guid? EvaluationId = null, string? ProposalNumber = null, decimal? TotalAmount = null,
        string? SupplierSummary = null, string? Subject = null);

    // Only materialize references from the already-authorized page of rounds.
    internal static async Task<Dictionary<Guid, Record>> ReadRecords(HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, ApprovalRound[] rounds, CancellationToken ct)
    {
        var records = new Dictionary<(RevisionKind, Guid), Record>();
        var proposalIds = RevisionIds(rounds, row => row.ProposalRevisionId);
        var evaluationIds = RevisionIds(rounds, row => row.EvaluationRevisionId);
        var normIds = RevisionIds(rounds, row => row.NormRevisionId);
        var catalogIds = RevisionIds(rounds, row => row.CodeRequestRevisionId);
        var paymentIds = RevisionIds(rounds, row => row.PaymentRequestRevisionId);

        if (proposalIds.Length != 0)
        {
            var proposals = await (from revision in db.Set<ProposalRevision>()
                                   join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                   where proposalIds.Contains(revision.Id)
                                   select new { revision.Id, revision.Revision, ProposalId = proposal.Id, proposal.ProjectId, proposal.BusinessNumber })
                .ToArrayAsync(ct);
            foreach (var row in proposals)
                records.Add((RevisionKind.Proposal, row.Id), new(row.Id, [row.ProjectId], row.BusinessNumber ?? $"Đề xuất v{row.Revision}", row.ProposalId,
                    ProposalNumber: row.BusinessNumber));
        }
        if (evaluationIds.Length != 0)
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var prices = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
            var evaluations = await (from revision in db.Set<EvaluationRevision>()
                                     join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                                     join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                                     where evaluationIds.Contains(revision.Id)
                                     select new
                                     {
                                         revision.Id, revision.Revision, revision.EvaluationId, revision.ProposalId, proposal.ProjectId,
                                         evaluation.BusinessNumber, ProposalNumber = proposal.BusinessNumber, revision.Title,
                                         Supplier = db.Set<SupplierQuote>().Where(quote => quote.EvaluationRevisionId == revision.Id && quote.Selected)
                                         .OrderBy(quote => quote.Position).Select(quote => quote.SupplierSnapshot).FirstOrDefault(),
                                         Total = prices.Any(root => root.Id == proposal.Id)
                                             ? db.Set<SupplierQuote>().Where(quote => quote.EvaluationRevisionId == revision.Id && quote.Selected)
                                                 .OrderBy(quote => quote.Position).Select(quote => quote.Total).FirstOrDefault()
                                             : null
                                     }).ToArrayAsync(ct);
            foreach (var row in evaluations)
                records.Add((RevisionKind.Evaluation, row.Id), new(row.Id, [row.ProjectId],
                    row.BusinessNumber ?? (row.ProposalNumber is not null ? $"PDG-{row.ProposalNumber}" : $"Bảng giá v{row.Revision}"),
                    row.ProposalId, row.EvaluationId, row.ProposalNumber, row.Total,
                    row.Supplier, row.Title));
        }
        if (normIds.Length != 0)
        {
            var norms = await db.Set<NormRevision>().Where(row => normIds.Contains(row.Id))
                .Select(row => new { row.Id, row.ProjectId, row.SourceNumber, row.Revision }).ToArrayAsync(ct);
            foreach (var row in norms)
                records.Add((RevisionKind.Norm, row.Id), new(row.Id, [row.ProjectId], row.SourceNumber ?? $"ĐM v{row.Revision}"));
        }
        if (catalogIds.Length != 0)
        {
            var requests = await db.Set<CodeRequestRevision>().Where(row => catalogIds.Contains(row.Id) && row.ProjectId.HasValue)
                .Select(row => new { row.Id, ProjectId = row.ProjectId!.Value, row.ProposedCode }).ToArrayAsync(ct);
            foreach (var row in requests)
                records.Add((RevisionKind.Catalog, row.Id), new(row.Id, [row.ProjectId], row.ProposedCode));
        }
        if (paymentIds.Length != 0)
        {
            var prices = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).ToHashSet();
            var lines = await (from line in db.Set<PaymentRequestLine>()
                               join revision in db.Set<PaymentRequestRevision>() on line.RevisionId equals revision.Id
                               join request in db.Set<PaymentRequest>() on revision.RequestId equals request.Id
                               join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                               join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                               where paymentIds.Contains(revision.Id)
                               select new { revision.Id, revision.Revision, request.BusinessNumber, proposal.ProjectId, line.Amount,
                                   Supplier = db.Set<SupplierQuote>().Where(quote => quote.EvaluationRevisionId == evaluation.Id && quote.Selected)
                                         .OrderBy(quote => quote.Position).Select(quote => quote.SupplierSnapshot).FirstOrDefault() }).ToArrayAsync(ct);
            foreach (var group in lines.GroupBy(row => row.Id))
            {
                var first = group.First();
                var projects = group.Select(row => row.ProjectId).Distinct().Order().ToArray();
                records.Add((RevisionKind.Payment, group.Key), new(group.Key, projects, first.BusinessNumber ?? $"ĐNTT v{first.Revision}",
                    TotalAmount: projects.All(prices.Contains) ? group.Sum(row => row.Amount) : null, SupplierSummary: Suppliers(group.Select(row => row.Supplier))));
            }
        }

        return rounds.ToDictionary(row => row.Id, row => records[RevisionKey(row)]);
    }

    internal static string? Suppliers(IEnumerable<string?> names)
    {
        var distinct = names.OfType<string>().Distinct().ToArray();
        return distinct.Length == 0 ? null : string.Join(", ", distinct);
    }

    private static Guid[] RevisionIds(ApprovalRound[] rounds, Func<ApprovalRound, Guid?> select) =>
        rounds.Select(select).OfType<Guid>().Distinct().ToArray();

    // Approval rounds have exactly one revision reference, enforced by the persistence model.
    private static (RevisionKind, Guid) RevisionKey(ApprovalRound round) =>
        round.ProposalRevisionId is Guid proposal ? (RevisionKind.Proposal, proposal)
        : round.EvaluationRevisionId is Guid evaluation ? (RevisionKind.Evaluation, evaluation)
        : round.NormRevisionId is Guid norm ? (RevisionKind.Norm, norm)
        : round.CodeRequestRevisionId is Guid catalog ? (RevisionKind.Catalog, catalog)
        : (RevisionKind.Payment, round.PaymentRequestRevisionId!.Value);
}
