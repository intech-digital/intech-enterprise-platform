using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementCatalogRequests
{
    internal static void MapCatalogRequests(this RouteGroupBuilder group)
    {
        group.MapPost("/projects", (CreateProjectInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, ProjectCreationGrant.CreateAction, input.CompanyId, input, c => VerifyCreationScope(c, input), async c =>
            {
                var code = Text(input.Code, 120);
                var name = Text(input.Name, 400);
                Require(!code.EndsWith('.') && !code.Contains('_') && !name.Contains('_'), "invalid_project_workbook_name");
                Require(input.HasNorm.HasValue, "project_norm_required");
                Require(input.ContractAfterVat is > 0m and var amount && amount == decimal.Truncate(amount), "invalid_project_contract");
                var contract = Amount(input.ContractAfterVat!.Value);
                var taxCode = ProjectTaxCode(input.TaxCode, required: true);
                var projectType = ProjectType(input.ProjectType, required: true);
                var normalizedCode = code.ToUpperInvariant();
                Require(!await c.Db.Set<Project>().AnyAsync(row => row.CompanyId == input.CompanyId && row.BusinessUnitId == input.BusinessUnitId
                    && row.Code.ToUpper() == normalizedCode, c.Ct), "project_code_conflict", 409);
                var project = new Project { Id = Guid.NewGuid(), CompanyId = input.CompanyId, BusinessUnitId = input.BusinessUnitId,
                    Code = code, Name = name, HasNorm = input.HasNorm, ProjectType = projectType,
                    TaxCode = taxCode, Address = OptionalText(input.Address, 400), ContractAfterVat = contract };
                c.AuditCompany = input.CompanyId;
                c.Db.Add(project);
                var authorization = await c.Db.Set<ProjectCreationGrant>().SingleOrDefaultAsync(row => row.UserId == c.UserId
                    && row.CompanyId == input.CompanyId && row.BusinessUnitId == input.BusinessUnitId
                    && row.RevokedAt == null && row.GrantedAt <= c.Now, c.Ct);
                var grants = authorization?.InitializeProjectAccess(project, c.Now) ?? [];
                c.Db.AddRange(grants);
                if (authorization is not null && grants.Length > 0)
                    c.Core.AuditEvents.Add(new AuditEvent
                    {
                        ActorId = c.UserId, Action = "project.initialize_access", ResourceType = "procurement",
                        ResourceId = project.Id, CompanyId = project.CompanyId, At = c.Now, CorrelationId = http.TraceIdentifier,
                        Details = JsonSerializer.Serialize(new { grantedBy = authorization.GrantedBy, creationGrantId = authorization.Id, count = grants.Length }),
                    });
                return new(project.Id, Version: 0);
            }));

        group.MapPost("/projects/{id:guid}/code-requests", (Guid id, CodeRequestInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "catalog.request", id, input, c => c.ProjectPermission(id, ProcurementAction.CatalogRequest), async c =>
            {
                var code = Text(input.Code, 160);
                var description = Text(input.Description, 400);
                Require(await c.Db.Set<MaterialUnit>().AnyAsync(row => row.Id == input.UnitId, c.Ct), "invalid_material_unit");
                await CheckCode(c, id, code, input.UnitId, includePending: true);
                Require(input.Signers is { Length: 1 or 2 }, "invalid_signers");
                await ProcurementRounds.RequireSigners(c, id, input.Signers,
                    Enumerable.Repeat(ProcurementAction.CatalogApprove, input.Signers!.Length).ToArray(), false);
                var request = new CodeRequestRevision { Id = Guid.NewGuid(), RequestId = Guid.NewGuid(), ProjectId = id,
                    Revision = 1, UnitId = input.UnitId, ProposedCode = code, Description = description, RecordedAt = c.Now, RecordedBy = c.UserId };
                c.Db.Add(request);
                var round = ProcurementRounds.Start(c, ProcurementRounds.Catalog, request.Id, input.Signers, [id]);
                return new(round.Id, request.Id, 0, "pending");
            }));
        group.MapPost("/projects/{id:guid}/code-requests/{revisionId:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid revisionId, Guid roundId, Guid stepId, DecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "catalog.decide", roundId, new { id, revisionId, stepId, input }, c => c.ProjectPermission(id, ProcurementAction.CatalogApprove), async c =>
            {
                var request = await c.Db.Set<CodeRequestRevision>().SingleOrDefaultAsync(row => row.Id == revisionId && row.ProjectId == id, c.Ct)
                    ?? throw new ProcurementCommandFault(404, "resource_not_found");
                var state = await ProcurementRounds.Current(c, revisionId, ProcurementRounds.Catalog);
                Require(state.State == "pending" && state.Round?.Id == roundId, "invalid_catalog_round", 409);
                var result = await ProcurementRounds.Decide(c, state.Round!, stepId, input, id);
                if (result.State != "approved") return result;
                var batch = await c.Db.Set<CodeRequestRevision>().Where(row => row.BatchAnchorRevisionId == request.Id && row.ProjectId == id)
                    .OrderBy(row => row.Id).ToArrayAsync(c.Ct);
                Guid? firstMaterial = null;
                foreach (var item in batch.Prepend(request))
                {
                    await CheckCode(c, id, item.ProposedCode, item.UnitId, includePending: false);
                    var material = new Material { Id = Guid.NewGuid(), Code = item.ProposedCode, Name = item.Description, UnitId = item.UnitId };
                    c.Db.Add(material);
                    c.Db.Add(new ProjectMaterial { ProjectId = id, MaterialId = material.Id });
                    firstMaterial ??= material.Id;
                }
                return result with { RelatedId = firstMaterial };
            }));
        group.MapGet("/projects/{id:guid}/code-requests", async (Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
            int? offset, int? limit, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct)).Contains(id)) return Results.NotFound();
            var query = db.Set<CodeRequestRevision>().Where(row => row.ProjectId == id);
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.ProposedCode, row.Description, row.UnitId, row.BatchAnchorRevisionId }).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
        group.MapGet("/projects/{id:guid}/code-requests/{revisionId:guid}", async (Guid id, Guid revisionId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct)).Contains(id)) return Results.NotFound();
            var anchor = await db.Set<CodeRequestRevision>().Where(row => row.ProjectId == id && row.Id == revisionId)
                .Select(row => (Guid?)(row.BatchAnchorRevisionId ?? row.Id)).SingleOrDefaultAsync(ct);
            if (!anchor.HasValue) return Results.NotFound();
            var items = await (from row in db.Set<CodeRequestRevision>()
                               join unit in db.Set<MaterialUnit>() on row.UnitId equals unit.Id into units
                               from unit in units.DefaultIfEmpty()
                               where row.ProjectId == id && (row.Id == anchor.Value || row.BatchAnchorRevisionId == anchor.Value)
                               orderby row.ProposedCode, row.Id
                               select new { row.Id, row.ProposedCode, row.Description, row.UnitId, UnitName = unit == null ? null : unit.Name })
                .ToArrayAsync(ct);
            return Results.Ok(new { anchorId = anchor.Value, items });
        });
    }

    private static async Task VerifyCreationScope(ProcurementCommandContext c, CreateProjectInput input)
    {
        var scopes = await c.Access.CreationScopes(c.UserId, c.Ct);
        Require(scopes.Any(row => row.CompanyId == input.CompanyId && row.BusinessUnitId == input.BusinessUnitId),
            "project_creation_denied", 403);
    }

    internal static async Task CheckCode(ProcurementCommandContext c, Guid projectId, string code, Guid? unitId, bool includePending)
    {
        var sameCode = code.ToUpperInvariant();
        Require(!await (from link in c.Db.Set<ProjectMaterial>()
                        join material in c.Db.Set<Material>() on link.MaterialId equals material.Id
                        where link.ProjectId == projectId && material.UnitId == unitId
                           && (material.Code.ToUpper() == sameCode || c.Db.Set<MaterialAlias>().Any(alias =>
                               alias.MaterialId == material.Id && alias.Code.ToUpper() == sameCode))
                        select material.Id).AnyAsync(c.Ct), "material_code_conflict", 409);
        if (!includePending) return;
        var candidates = await c.Db.Set<CodeRequestRevision>().Where(row => row.ProjectId == projectId
            && row.UnitId == unitId && row.ProposedCode.ToUpper() == sameCode).Select(row => row.BatchAnchorRevisionId ?? row.Id).Distinct().ToArrayAsync(c.Ct);
        foreach (var revisionId in candidates)
            Require((await ProcurementRounds.Current(c, revisionId, ProcurementRounds.Catalog)).State != "pending",
                "code_request_pending", 409);
    }

    internal static string? ProjectType(string? value, bool required = false)
    {
        if (!required && string.IsNullOrWhiteSpace(value)) return null;
        Require(value is "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh", "invalid_project_type");
        return value;
    }

    internal static string? ProjectTaxCode(string? value, bool required = false)
    {
        var code = value?.Trim();
        if (!required && string.IsNullOrEmpty(code)) return null;
        Require(code is { Length: 10 or 14 } && TaxCodePattern().IsMatch(code), "invalid_project_tax_code");
        return code;
    }

    [GeneratedRegex(@"\A[0-9]{10}(?:-[0-9]{3})?\z")]
    private static partial Regex TaxCodePattern();

    private sealed record CreateProjectInput(Guid CompanyId, Guid? BusinessUnitId, string Code, string Name, bool? HasNorm,
        string? ProjectType, string? TaxCode, string? Address,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal? ContractAfterVat);
    private sealed record CodeRequestInput(string Code, string Description, Guid UnitId, Guid[] Signers);
}
