using Intech.BuildingBlocks;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static partial class ProcurementOperationalReports
{
    /// <summary>Papers per project, counted once per supplier order with the same checklist as the order screen.</summary>
    private static async Task<IResult> DocumentCoverage(HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, Project[] projects,
        ProposalRow[] proposals, TrackingLine[] lines, IQueryable<Proposal> readableQuotes, CancellationToken ct)
    {
        ProcurementSupplierOrders.CoverageOrder[] orders;
        HashSet<Guid> covered;
        try { (orders, covered) = await ProcurementSupplierOrders.Checklists(proposals.Select(row => row.Id).ToArray(), http, access, db, core, ct); }
        catch (ProcurementCommandFault fault) { return Results.BadRequest(new { code = fault.Code }); }

        var roots = proposals.ToDictionary(row => row.RevisionId);
        var revisionIds = roots.Keys.ToArray();
        var selected = (await (from line in db.Set<QuoteLine>()
                               join option in db.Set<SupplierQuote>() on line.QuoteId equals option.Id
                               join revision in db.Set<EvaluationRevision>() on option.EvaluationRevisionId equals revision.Id
                               where revisionIds.Contains(line.ProposalRevisionId) && option.Selected
                                 && readableQuotes.Any(row => row.Id == revision.ProposalId)
                                 && !db.Set<EvaluationRevision>().Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                               select line.ProposalLineId).Distinct().ToArrayAsync(ct)).ToHashSet();
        // Lines bought without an approved comparison have no supplier order yet. They stay in the list, one entry per proposal.
        var loose = lines.Where(line => roots.ContainsKey(line.RevisionId) && !covered.Contains(line.Id)
                && (line.DeliveredOn.HasValue || line.OrderedOn.HasValue || selected.Contains(line.Id)))
            .GroupBy(line => roots[line.RevisionId]).Select(rows =>
            {
                var delivered = rows.Where(line => line.DeliveredOn.HasValue).ToArray();
                var checklist = ProcurementSupplierOrders.LineChecklist(rows.All(line => line.QuoteStamped),
                    delivered.Length == 0 ? null : delivered.All(line => line.InvoiceReceived), delivered.Length == 0 ? null : delivered.All(line => line.HandedOver));
                return new ProcurementSupplierOrders.CoverageOrder(rows.Key.ProjectId, rows.Key.Id, rows.Key.RevisionId, null, null, null, rows.Key.Number, null, checklist,
                    checklist.Where(row => row.Status == "missing").Select(row => row.Kind).ToArray());
            });
        var byProject = orders.Concat(loose).ToLookup(row => row.ProjectId);
        return Results.Ok(projects.OrderBy(row => row.Code).Select(project =>
        {
            var rows = byProject[project.Id].OrderBy(row => row.ProposalNumber, StringComparer.Ordinal).ThenBy(row => row.Supplier, StringComparer.Ordinal).ToArray();
            var kinds = OrderDocumentKinds.All.Select(kind =>
            {
                var checks = rows.SelectMany(row => row.Checklist).Where(row => row.Kind == kind.Key && (row.Status == "missing" || row.Status == "have" && row.Needed != false)).ToArray();
                return new { kind.Key, kind.Name, needed = checks.Length, completed = checks.Count(row => row.Status == "have") };
            }).ToArray();
            return new { project.Id, project.Code, project.Name, kinds, needed = kinds.Sum(row => row.needed), completed = kinds.Sum(row => row.completed), orders = rows };
        }).ToArray());
    }
}
