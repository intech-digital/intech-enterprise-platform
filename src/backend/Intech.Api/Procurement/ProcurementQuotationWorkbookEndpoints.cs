using System.Security.Cryptography;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;
using static Intech.Api.Procurement.ProcurementWorkbookMapping;

namespace Intech.Api.Procurement;

internal static partial class ProcurementWorkbookEndpoints
{
    private static async Task<IResult> HandleQuotation(Guid id, Guid revisionId, string fileName, bool persist, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct)
    {
        if (!await CanUseQuoteWorkbook(id, http, access, ct)) return Results.NotFound();
        if (fileName.Length is < 6 or > 160 || !fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            || fileName.IndexOfAny(['/', '\\', ':']) >= 0 || fileName.Any(char.IsControl))
            return Results.BadRequest(new { code = "invalid_workbook_name" });
        if (!string.Equals(http.Request.ContentType, ProcurementWorkbook.ContentType, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(415);
        var bytes = await ReadUpload(http.Request, ct);
        if (bytes is null) return Results.StatusCode(413);
        var origin = await FindQuoteWorkbookOrigin(db, id, revisionId, ct);
        if (origin is null) return Results.NotFound();
        IReadOnlyList<ProcurementWorkbook.Sheet> sheets;
        try
        {
            sheets = ProcurementWorkbook.Read(bytes, readHighlights: true);
            if (!persist)
            {
                var preview = await MapQuotes(db, sheets, fileName, origin.Id, origin.Code, origin.SourceNumber ?? origin.BusinessNumber, revisionId, ct);
                return Results.Ok(new { sheets = preview.Select(item => new { item.Sheet, item.Suppliers, item.Selected, item.Items, item.Errors }) });
            }
        }
        catch (Exception error) when (ProcurementWorkbookFault.Handles(error))
        {
            return ProcurementWorkbookFault.Refuse(error, "invalid_legacy_workbook");
        }

        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        return await commands.Run(http, "workbook.quotation", id, new { fileName, digest, revisionId }, async c =>
        {
            await c.ProposalPermission(id, ProcurementAction.EvaluationWrite);
            await c.ProposalPermission(id, ProcurementAction.PriceRead);
        }, async c =>
        {
            var dataset = id.ToString("D");
            Require(!await c.Db.Set<SourceRecord>().AnyAsync(row => row.SourceSystem == "legacy-xlsx" && row.SourceDataset == dataset
                && row.Collection == "quotation" && row.Generation == "backend-import-v1" && row.ExternalId == digest && row.SourceVersion == "1", c.Ct),
                "workbook_already_imported", 409);
            QuoteSheet[] mapped;
            try { mapped = await MapQuotes(c.Db, sheets, fileName, origin.Id, origin.Code, origin.SourceNumber ?? origin.BusinessNumber, revisionId, c.Ct); }
            catch (Exception error) when (ProcurementWorkbookFault.Handles(error)) { throw new ProcurementCommandFault(400, "invalid_legacy_workbook"); }
            Require(mapped.All(sheet => sheet.Draft is not null), "workbook_validation_failed");
            var source = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "legacy-xlsx", SourceDataset = dataset,
                Collection = "quotation", Generation = "backend-import-v1", ExternalId = digest, SourceVersion = "1", Disposition = "imported", ObservedAt = c.Now };
            c.Db.Add(source);
            CommandOutcome? first = null;
            foreach (var sheet in mapped)
            {
                var saved = await ProcurementQuotationCommands.ImportQuote(c, id, sheet.Draft!);
                first ??= saved;
                c.Db.Add(new SourceLink { SourceRecordId = source.Id, TargetKind = "evaluation-revision", TargetId = saved.RelatedId!.Value });
            }
            return first!;
        });
    }

    private sealed record QuoteWorkbookOrigin(Guid Id, string Code, string? BusinessNumber, string? SourceNumber);

    private static Task<QuoteWorkbookOrigin?> FindQuoteWorkbookOrigin(ProcurementDbContext db, Guid id, Guid revisionId, CancellationToken ct) =>
        (from proposal in db.Set<Proposal>()
         join project in db.Set<Project>() on proposal.ProjectId equals project.Id
         join revision in db.Set<ProposalRevision>() on proposal.Id equals revision.ProposalId
         where proposal.Id == id && revision.Id == revisionId && proposal.RevokedAt == null && proposal.ArchivedAt == null
             && !db.Set<ProposalRevision>().Any(row => row.ProposalId == id && row.Revision > revision.Revision)
         select new QuoteWorkbookOrigin(project.Id, project.Code, proposal.BusinessNumber, revision.SourceNumber)).SingleOrDefaultAsync(ct);

    private static async Task<bool> CanUseQuoteWorkbook(Guid id, HttpContext http, ProcurementAccess access, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        foreach (var action in new[] { ProcurementAction.EvaluationWrite, ProcurementAction.PriceRead })
            if (!await access.Proposals(actor, await access.Scope(http.User, action, ct)).AnyAsync(row => row.Id == id, ct))
                return false;
        return true;
    }

    private static async Task<QuoteSheet[]> MapQuotes(ProcurementDbContext db, IReadOnlyList<ProcurementWorkbook.Sheet> sheets,
        string fileName, Guid project, string code, string? number, Guid revision, CancellationToken ct)
    {
        var materials = await (from line in db.Set<ProposalLine>()
                               join material in db.Set<Material>() on line.MaterialId equals material.Id
                               where line.RevisionId == revision
                               select new QuoteMaterial(line.Id, material.Code, line.UnitSnapshot, line.RequestedQuantity, line.Position, line.Description)).ToArrayAsync(ct);
        var suppliers = from link in db.Set<ProjectSupplier>()
                        join supplier in db.Set<Supplier>() on link.SupplierId equals supplier.Id
                        where link.ProjectId == project
                        select new { supplier.Id, supplier.Name };
        var aliases = from supplier in suppliers
                      join alias in db.Set<SupplierAlias>() on supplier.Id equals alias.SupplierId
                      select new { supplier.Id, alias.Name };
        var names = await suppliers.Concat(aliases).Select(row => new QuoteSupplier(row.Id, row.Name)).ToArrayAsync(ct);
        return ReadQuotes(sheets, fileName, code, number, revision, materials, names);
    }
}
