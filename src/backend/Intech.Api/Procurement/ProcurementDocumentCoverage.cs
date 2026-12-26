using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static partial class ProcurementOperationalReports
{
    private static async Task<object> DocumentCoverage(ProcurementDbContext db, Project[] projects, ProposalRow[] proposals,
        TrackingLine[] lines, IQueryable<Proposal> readableQuotes, CancellationToken ct)
    {
        var revisionIds = proposals.Select(row => row.RevisionId).ToArray();
        var quoteIds = await (from line in db.Set<QuoteLine>()
                              join option in db.Set<SupplierQuote>() on line.QuoteId equals option.Id
                              join revision in db.Set<EvaluationRevision>() on option.EvaluationRevisionId equals revision.Id
                              where revisionIds.Contains(line.ProposalRevisionId) && option.Selected
                                && readableQuotes.Any(row => row.Id == revision.ProposalId)
                                && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                              select line.ProposalLineId).Distinct().ToArrayAsync(ct);
        var selected = quoteIds.ToHashSet();
        var materials = await (from row in db.Set<ProposalLine>()
                               join material in db.Set<Material>() on row.MaterialId equals material.Id into matches
                               from material in matches.DefaultIfEmpty()
                               where revisionIds.Contains(row.RevisionId)
                               select new { row.Id, row.Description, Code = material == null ? null : material.Code })
            .ToDictionaryAsync(row => row.Id, ct);
        var roots = proposals.ToDictionary(row => row.RevisionId);
        var evidence = lines.Select(line =>
        {
            var delivered = line.DeliveredOn.HasValue;
            var needsQuote = delivered || line.OrderedOn.HasValue || selected.Contains(line.Id);
            return new { Line = line, Proposal = roots[line.RevisionId], Delivered = delivered, NeedsQuote = needsQuote };
        }).Where(row => row.NeedsQuote).ToLookup(row => row.Proposal.ProjectId);

        return projects.OrderBy(row => row.Code).Select(project =>
        {
            var records = evidence[project.Id].ToArray();
            var quotation = new Coverage(records.Length, records.Count(row => row.Line.QuoteStamped));
            var invoice = new Coverage(records.Count(row => row.Delivered), records.Count(row => row.Delivered && row.Line.InvoiceReceived));
            var handover = new Coverage(invoice.Needed, records.Count(row => row.Delivered && row.Line.HandedOver));
            var missing = records.Where(row => !row.Line.QuoteStamped || row.Delivered && (!row.Line.InvoiceReceived || !row.Line.HandedOver)).ToArray();
            return new
            {
                project.Id, project.Code, project.Name, quotation, invoice, handover,
                needed = quotation.Needed + invoice.Needed + handover.Needed,
                completed = quotation.Completed + invoice.Completed + handover.Completed,
                affected = missing.Length,
                orders = records.GroupBy(row => row.Proposal.Id).Select(group => new
                {
                    id = group.Key, revisionId = group.First().Proposal.RevisionId, number = group.First().Proposal.Number,
                    missingLines = group.Count(row => !row.Line.QuoteStamped || row.Delivered && (!row.Line.InvoiceReceived || !row.Line.HandedOver)),
                    lines = group.Select(row => new { row.Line.Id, materials[row.Line.Id].Description, materials[row.Line.Id].Code,
                        quotation = row.Line.QuoteStamped, invoice = row.Delivered ? (bool?)row.Line.InvoiceReceived : null,
                        handover = row.Delivered ? (bool?)row.Line.HandedOver : null })
                }).OrderBy(row => row.number).ThenBy(row => row.id).ToArray()
            };
        }).ToArray();
    }

    private sealed record Coverage(int Needed, int Completed);
}
