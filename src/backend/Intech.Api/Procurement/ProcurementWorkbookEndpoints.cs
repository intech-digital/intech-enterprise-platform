using System.Security.Cryptography;
using System.Xml;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;
using static Intech.Api.Procurement.ProcurementWorkbookMapping;

namespace Intech.Api.Procurement;

internal static partial class ProcurementWorkbookEndpoints
{
    internal static void MapWorkbooks(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/workbooks/{kind}/template", async (Guid id, string kind, HttpContext http,
            ProcurementAccess access, CancellationToken ct) =>
        {
            if (WorkbookAction(kind) is not { } permission || !(await access.ProjectIds(http.User, permission, ct)).Contains(id))
                return Results.NotFound();
            return TemplateResult(kind);
        });
        group.MapGet("/proposals/{id:guid}/revisions/{revisionId:guid}/workbooks/quotation/template", async (Guid id, Guid revisionId,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!await CanUseQuoteWorkbook(id, http, access, ct) || await FindQuoteWorkbookOrigin(db, id, revisionId, ct) is null)
                return Results.NotFound();
            return TemplateResult("quotation");
        });
        group.MapPost("/proposals/{id:guid}/revisions/{revisionId:guid}/workbooks/quotation/preview", (Guid id, Guid revisionId,
            string fileName, HttpContext http, ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct) =>
            HandleQuotation(id, revisionId, fileName, false, http, access, db, commands, ct));
        group.MapPost("/proposals/{id:guid}/revisions/{revisionId:guid}/workbooks/quotation/import", (Guid id, Guid revisionId,
            string fileName, HttpContext http, ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct) =>
            HandleQuotation(id, revisionId, fileName, true, http, access, db, commands, ct));
        group.MapPost("/projects/{id:guid}/workbooks/{kind}/preview", (Guid id, string kind, string fileName, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct) =>
            Handle(id, kind, fileName, null, false, http, access, db, commands, ct));
        group.MapPost("/projects/{id:guid}/workbooks/{kind}/import", (Guid id, string kind, string fileName, Guid? previousRevisionId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct) =>
            Handle(id, kind, fileName, previousRevisionId, true, http, access, db, commands, ct));
    }

    private static ProcurementAction? WorkbookAction(string kind) => kind switch
    {
        "norm" => ProcurementAction.NormWrite,
        "catalog" => ProcurementAction.CatalogRequest,
        "proposal" => ProcurementAction.ProposalWrite,
        _ => null,
    };

    private static IResult TemplateResult(string kind)
    {
        var (bytes, name) = Template(kind);
        return Results.File(bytes, ProcurementWorkbook.ContentType, name);
    }

    private static async Task<IResult> Handle(Guid id, string kind, string fileName, Guid? previousRevisionId, bool persist, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct)
    {
        if (WorkbookAction(kind) is not { } permission) return Results.NotFound();
        if (!(await access.ProjectIds(http.User, permission, ct)).Contains(id)) return Results.NotFound();
        if (!ValidName(fileName))
            return Results.BadRequest(new { code = "invalid_workbook_name" });
        if (!string.Equals(http.Request.ContentType, ProcurementWorkbook.ContentType, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(415);
        if (kind != "norm" && previousRevisionId.HasValue) return Results.BadRequest(new { code = "unexpected_revision" });
        var bytes = await ReadUpload(http.Request, ct);
        if (bytes is null) return Results.StatusCode(413);
        Input input;
        try
        {
            var sheets = ProcurementWorkbook.Read(bytes);
            if (kind == "catalog")
                return await Catalog(id, persist, ProcurementWorkbookMapping.ReadCatalog(sheets), fileName, bytes, http, db, commands, ct);
            input = ProcurementWorkbookMapping.Read(sheets, kind, fileName);
        }
        catch (Exception error) when (error is InvalidDataException or XmlException or OverflowException)
        {
            return Results.BadRequest(new { code = "invalid_legacy_workbook" });
        }

        // A norm may repeat a material in several places. Only a controlled proposal must list each material once.
        var allowRepeatedMaterial = kind != "proposal" || http.Request.Query["control"] != "1";
        var hasPrice = input.Rows.Any(row => row.Price.HasValue) || input.Issues.Any(issue => issue.Code == "invalid_price");
        if (hasPrice && !(await access.ProjectIds(http.User, ProcurementAction.NormPrice, ct)).Contains(id)) return Results.NotFound();
        if (!persist)
        {
            var mapped = await Resolve(db, id, input, ct, allowRepeatedMaterial);
            var latest = kind == "norm" ? await db.Set<NormRevision>().Where(row => row.ProjectId == id).OrderByDescending(row => row.Revision)
                .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct) : null;
            return Results.Ok(new { input.Sheet, input.SourceNumber, input.Date, previousRevisionId = latest, items = mapped.Items, errors = mapped.Issues });
        }

        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        return await commands.Run(http, $"workbook.{kind}", id, new { fileName, digest, previousRevisionId }, async c =>
        {
            await c.ProjectPermission(id, permission);
            if (hasPrice) await c.ProjectPermission(id, ProcurementAction.NormPrice);
        }, async c =>
        {
            var origin = id.ToString("D");
            Require(!await c.Db.Set<SourceRecord>().AnyAsync(row => row.SourceSystem == "legacy-xlsx" && row.SourceDataset == origin
                && row.Collection == kind && row.Generation == "backend-import-v1" && row.ExternalId == digest && row.SourceVersion == "1", c.Ct),
                "workbook_already_imported", 409);
            var mapped = await Resolve(c.Db, id, input, c.Ct, allowRepeatedMaterial);
            Require(mapped.Issues.Length == 0, "workbook_validation_failed");
            var items = mapped.Items;
            var outcome = kind == "norm"
                ? await ProcurementNormCommands.Revise(c, id, new(previousRevisionId, input.SourceNumber,
                    items.Select(row => new ProcurementNormCommands.NormLineInput(row.MaterialId!.Value, row.Quantity!.Value, row.Price)).ToArray()))
                : await ProcurementProposalCommands.CreateDraft(c, id, new(input.Date, null, items.Select(row =>
                    new ProcurementProposalCommands.DraftLineInput(row.MaterialId!.Value, row.Quantity!.Value, row.RequiredOn, null)).ToArray()),
                    OptionalText(input.SourceNumber, 160), requireContact: false);
            var record = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "legacy-xlsx", SourceDataset = origin,
                Generation = "backend-import-v1", Collection = kind, ExternalId = digest, SourceVersion = "1", Disposition = "imported", ObservedAt = c.Now };
            c.Db.Add(record);
            c.Db.Add(new SourceLink { SourceRecordId = record.Id, TargetKind = kind == "norm" ? "norm-revision" : "proposal-revision",
                TargetId = kind == "norm" ? outcome.Id : outcome.RelatedId!.Value });
            return outcome;
        });
    }

    private static async Task<IResult> Catalog(Guid id, bool persist, CatalogInput input, string fileName, byte[] bytes, HttpContext http,
        ProcurementDbContext db, ProcurementCommands commands, CancellationToken ct)
    {
        if (!persist)
        {
            var policy = await ProcurementCatalogConventions.Current(db, id, ct);
            var settings = policy is null ? await ProcurementCatalogConventions.LegacyPolicy(db, ct) : ProcurementCatalogConventions.Deserialize(policy);
            if (settings is null) return Results.Conflict(new { code = "catalog_policy_not_configured" });
            var candidates = await ProcurementCatalogConventions.Resolve(db, id, settings, input.Parts, ct);
            return Results.Ok(new { input.Sheet, policyRevision = policy?.Revision ?? 0,
                items = candidates.Select((candidate, index) => new { row = input.Rows[index], candidate.Code, candidate.Name, candidate.UnitId, candidate.Error }) });
        }
        var values = http.Request.Query["signer"];
        if (!int.TryParse(http.Request.Query["policyRevision"], out var revision) || values.Count is < 1 or > 2)
            return Results.BadRequest(new { code = "invalid_batch_approval" });
        var signers = new Guid[values.Count];
        for (var i = 0; i < signers.Length; i++)
            if (!Guid.TryParse(values[i], out signers[i])) return Results.BadRequest(new { code = "invalid_batch_approval" });
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        return await commands.Run(http, "workbook.catalog", id, new { fileName, digest, revision, signers },
            c => c.ProjectPermission(id, ProcurementAction.CatalogRequest), async c =>
            {
                var origin = id.ToString("D");
                Require(!await c.Db.Set<SourceRecord>().AnyAsync(row => row.SourceSystem == "legacy-xlsx" && row.SourceDataset == origin
                    && row.Collection == "catalog" && row.Generation == "backend-import-v1" && row.ExternalId == digest && row.SourceVersion == "1", c.Ct),
                    "workbook_already_imported", 409);
                var result = await ProcurementCatalogConventions.Create(c, id, revision, input.Parts, signers);
                var source = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "legacy-xlsx", SourceDataset = origin,
                    Generation = "backend-import-v1", Collection = "catalog", ExternalId = digest, SourceVersion = "1", Disposition = "submitted", ObservedAt = c.Now };
                c.Db.Add(source);
                c.Db.Add(new SourceLink { SourceRecordId = source.Id, TargetKind = "code-request-batch", TargetId = result.RelatedId!.Value });
                return result;
            });
    }

    private static async Task<Mapping> Resolve(ProcurementDbContext db, Guid id, Input input, CancellationToken ct, bool allowRepeatedMaterial)
    {
        var issues = input.Issues.ToList();
        var projectCode = await db.Set<Project>().Where(row => row.Id == id).Select(row => row.Code).SingleAsync(ct);
        if (input.ProjectCode is not null && !input.ProjectCode.Equals(projectCode, StringComparison.OrdinalIgnoreCase))
            issues.Add(new(null, "workbook_project_mismatch"));
        var codes = input.Rows.Select(row => row.Code.ToUpperInvariant()).Distinct().ToArray();
        var materials = await (from link in db.Set<ProjectMaterial>()
                               join material in db.Set<Material>() on link.MaterialId equals material.Id
                               join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                               where link.ProjectId == id && (codes.Contains(material.Code.ToUpper())
                                   || db.Set<MaterialAlias>().Any(alias => alias.MaterialId == material.Id && codes.Contains(alias.Code.ToUpper())))
                               select new { material.Id, material.Code, UnitCode = unit.Code, UnitName = unit.Name }).ToArrayAsync(ct);
        var materialIds = materials.Select(item => item.Id).ToArray();
        var aliases = await db.Set<MaterialAlias>().Where(alias => materialIds.Contains(alias.MaterialId) && codes.Contains(alias.Code.ToUpper()))
            .Select(alias => new { alias.MaterialId, alias.Code }).ToArrayAsync(ct);
        var aliasByCode = aliases.ToLookup(row => row.Code, row => row.MaterialId, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<Guid>();
        var resolved = new List<PreviewRow>();
        foreach (var row in input.Rows)
        {
            var direct = materials.Where(item => Same(item.Code, row.Code)).ToArray();
            var candidates = direct.Length > 0 ? direct : materials.Where(item => aliasByCode[row.Code].Contains(item.Id)).ToArray();
            var matching = candidates.Where(item => Same(item.UnitCode, row.Unit) || Same(item.UnitName, row.Unit)).ToArray();
            var material = matching.Length == 1 ? matching[0] : null;
            if (material is null) issues.Add(new(row.Number, candidates.Length == 0 ? "unknown_material" : matching.Length == 0 ? "unit_mismatch" : "ambiguous_material"));
            else if (!allowRepeatedMaterial && !seen.Add(material.Id)) issues.Add(new(row.Number, "duplicate_material"));
            resolved.Add(new(row.Number, material?.Id, row.Code, row.Unit, row.Quantity, row.Price, row.RequiredOn));
        }
        return new(resolved.ToArray(), issues.ToArray());
    }

    private static bool Same(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    internal static bool ValidName(string fileName) => fileName.Length is >= 6 and <= 160 && fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
        && fileName.IndexOfAny(['/', '\\', ':']) < 0 && !fileName.Any(char.IsControl);

    internal static async Task<byte[]?> ReadUpload(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > ProcurementWorkbook.UploadLimit) return null;
        using var bytes = new MemoryStream();
        var buffer = new byte[8192];
        int length;
        while ((length = await request.Body.ReadAsync(buffer, ct)) != 0)
        {
            if (bytes.Length + length > ProcurementWorkbook.UploadLimit) return null;
            bytes.Write(buffer, 0, length);
        }
        return bytes.ToArray();
    }

    private sealed record PreviewRow(int Row, Guid? MaterialId, string Code, string Unit, decimal? Quantity, decimal? Price, DateOnly? RequiredOn);
    private sealed record Mapping(PreviewRow[] Items, Issue[] Issues);
}
