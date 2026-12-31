using System.Text.Json;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementCatalogCommands
{
    internal const string ReasonClassificationKey = "proposal.reason-classification";
    internal static void MapCatalogCommands(this RouteGroupBuilder group)
    {
        group.MapGet("/legacy-material-catalog", async (Guid? projectId, string? search, int? offset,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (search?.Length > 200) return Results.BadRequest();
            var readable = await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct);
            if (readable.Length == 0) return Results.Forbid();
            if (projectId.HasValue && !readable.Contains(projectId.Value)) return Results.NotFound();
            var catalog = db.Set<LegacyMaterialCatalogRow>();
            var revision = await catalog.MaxAsync(row => (long?)row.SourceRevision, ct);
            var rows = catalog.Where(row => row.SourceRevision == revision);
            var allCodes = await rows.Select(row => row.NormalizedCode).Distinct().CountAsync(ct);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToUpperInvariant();
                rows = rows.Where(row => row.NormalizedCode.Contains(term) || row.Name != null && row.Name.ToUpper().Contains(term));
            }
            var count = await rows.CountAsync(ct);
            var items = await rows.OrderBy(row => row.NormalizedCode).ThenBy(row => row.Ordinal)
                .Skip(Math.Max(0, offset ?? 0)).Take(25).Select(row => new { row.Ordinal, row.Code, row.Name, row.Unit }).ToArrayAsync(ct);
            return Results.Ok(new { revision, allCodes, count, items });
        });
        group.MapPut("/projects/{id:guid}/configuration", (Guid id, ProjectConfigurationInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "project.configure", id, input, c => c.ProjectPermission(id, ProcurementAction.ProjectConfigure), async c =>
            {
                var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == id, c.Ct);
                var version = c.Advance(project, input.ExpectedVersion);
                project.Name = Text(input.Name, 400);
                project.HasNorm = input.HasNorm;
                if (input.ProjectType is not null)
                    project.ProjectType = ProcurementCatalogRequests.ProjectType(input.ProjectType);
                if (input.TaxCode is not null)
                    project.TaxCode = ProcurementCatalogRequests.ProjectTaxCode(input.TaxCode);
                if (input.ShortName is not null)
                    project.ShortName = OptionalText(input.ShortName, 40);
                if (input.Address is not null)
                    project.Address = OptionalText(input.Address, 400);
                if (input.ContractAfterVat.HasValue || input.ClearContract)
                {
                    await c.ProjectPermission(id, ProcurementAction.ContractValueRead);
                    Require(!input.ClearContract || !input.ContractAfterVat.HasValue, "invalid_contract_amount");
                    project.ContractAfterVat = input.ContractAfterVat.HasValue ? Amount(input.ContractAfterVat.Value) : null;
                }
                return new(id, Version: version);
            }));
        group.MapPost("/projects/{id:guid}/warehouses", (Guid id, WarehouseInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "warehouse.create", id, input, c => c.ProjectPermission(id, ProcurementAction.ProjectConfigure), c =>
            {
                var warehouse = new Warehouse { Id = Guid.NewGuid(), ProjectId = id, Code = Text(input.Code, 120), Name = Text(input.Name, 400) };
                c.Db.Add(warehouse);
                return Task.FromResult(new CommandOutcome(warehouse.Id));
            }));
        group.MapPost("/projects/{id:guid}/material-units", (Guid id, UnitInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "unit.register", id, input, c => c.ProjectPermission(id, ProcurementAction.CatalogMaintain), async c =>
            {
                var code = Text(input.Code, 80);
                var name = Text(input.Name, 160);
                var unit = await c.Db.Set<MaterialUnit>().SingleOrDefaultAsync(row => row.Code == code, c.Ct);
                if (unit is not null)
                {
                    Require(unit.Name == name, "unit_code_conflict", 409);
                    return new(unit.Id);
                }
                unit = new MaterialUnit { Id = Guid.NewGuid(), Code = code, Name = name };
                c.Db.Add(unit);
                return new(unit.Id);
            }));
        group.MapPost("/projects/{id:guid}/materials", (Guid id, MaterialInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "material.create", id, input, c => c.ProjectPermission(id, ProcurementAction.CatalogMaintain), async c =>
            {
                var code = Text(input.Code, 160);
                var name = Text(input.Name, 400);
                Require(await c.Db.Set<MaterialUnit>().AnyAsync(row => row.Id == input.UnitId, c.Ct), "invalid_material_unit");
                Require(!await (from link in c.Db.Set<ProjectMaterial>()
                               join item in c.Db.Set<Material>() on link.MaterialId equals item.Id
                               where link.ProjectId == id && item.Code == code && item.UnitId == input.UnitId
                               select item.Id).AnyAsync(c.Ct), "material_already_exists", 409);
                var material = new Material { Id = Guid.NewGuid(), UnitId = input.UnitId, Code = code, Name = name };
                c.Db.Add(material);
                c.Db.Add(new ProjectMaterial { ProjectId = id, MaterialId = material.Id });
                return new(material.Id, Version: material.Version);
            }));
        group.MapPost("/projects/{id:guid}/materials/{materialId:guid}/aliases", (Guid id, Guid materialId, AliasInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "material.alias", materialId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.CatalogMaintain), async c =>
            {
                Require(await c.Db.Set<ProjectMaterial>().AnyAsync(row => row.ProjectId == id && row.MaterialId == materialId, c.Ct)
                    && !await c.Db.Set<ProjectMaterial>().AnyAsync(row => row.ProjectId != id && row.MaterialId == materialId, c.Ct), "resource_not_found", 404);
                var alias = Text(input.Value, 160);
                if (!await c.Db.Set<MaterialAlias>().AnyAsync(row => row.MaterialId == materialId && row.Code == alias, c.Ct))
                    c.Db.Add(new MaterialAlias { MaterialId = materialId, Code = alias });
                return new(materialId);
            }));
        group.MapPut("/projects/{id:guid}/inventory-policy/{materialId:guid}", (Guid id, Guid materialId, InventoryPolicyInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "inventory.policy", materialId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.InventoryWrite), async c =>
            {
                var item = await c.Db.Set<ProjectMaterial>().SingleOrDefaultAsync(row => row.ProjectId == id && row.MaterialId == materialId, c.Ct)
                    ?? throw new ProcurementCommandFault(404, "resource_not_found");
                var version = c.Advance(item, input.ExpectedVersion);
                item.IsAvailableFromStock = input.Available;
                item.LowStockThreshold = input.LowThreshold.HasValue ? Amount(input.LowThreshold.Value) : null;
                item.OrderBy = input.OrderBy;
                return new(materialId, Version: version);
            }));
        group.MapGet("/projects/{id:guid}/configuration/reasons", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.BusinessConfigWrite, ct)).Contains(id)) return Results.NotFound();
            var latest = await db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == "proposal.reasons")
                .OrderByDescending(row => row.Revision).Select(row => new { row.Revision, row.Settings }).FirstOrDefaultAsync(ct);
            var reasons = latest is null ? [] : JsonSerializer.Deserialize<string[]>(latest.Settings) ?? [];
            var classification = latest == null ? null : await db.Set<BusinessPolicy>().Where(row => row.ProjectId == id
                && row.Key == ReasonClassificationKey && row.Revision == latest.Revision).Select(row => row.Settings).SingleOrDefaultAsync(ct);
            var usage = await ReasonUsage(db, id).Where(row => reasons.Contains(row.VarianceReason))
                .GroupBy(row => row.VarianceReason).Select(group => new { reason = group.Key, count = group.Count() }).ToArrayAsync(ct);
            return Results.Ok(new { revision = latest?.Revision ?? 0, reasons, usage,
                classification = classification is null ? null : JsonSerializer.Deserialize<Dictionary<string, bool>>(classification) });
        });
        group.MapGet("/projects/{id:guid}/proposal-reasons", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProposalDraftProjects(http.User, ct)).Contains(id)) return Results.NotFound();
            var settings = await db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == "proposal.reasons")
                .OrderByDescending(row => row.Revision).Select(row => row.Settings).FirstOrDefaultAsync(ct);
            return Results.Ok(settings is null ? [] : JsonSerializer.Deserialize<string[]>(settings) ?? []);
        });
        group.MapPost("/projects/{id:guid}/configuration/reasons", (Guid id, ReasonPolicyInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "policy.reasons", id, input, c => c.ProjectPermission(id, ProcurementAction.BusinessConfigWrite), async c =>
            {
                Require(input.Reasons is { Length: <= 100 }, "invalid_reasons");
                var reasons = input.Reasons!.Select(reason => Text(reason, 120)).ToArray();
                Require(reasons.Distinct(StringComparer.OrdinalIgnoreCase).Count() == reasons.Length, "duplicate_reasons");
                Require(input.Classification == null || input.Classification.Keys.All(key => reasons.Contains(key, StringComparer.Ordinal)), "invalid_reasons");
                var current = await c.Db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == "proposal.reasons")
                    .MaxAsync(row => (int?)row.Revision, c.Ct) ?? 0;
                Require(current == input.ExpectedRevision, "stale_version", 412);
                if (current > 0)
                {
                    var previous = await c.Db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == "proposal.reasons" && row.Revision == current)
                        .Select(row => row.Settings).SingleAsync(c.Ct);
                    var removed = (JsonSerializer.Deserialize<string[]>(previous) ?? []).Except(reasons, StringComparer.Ordinal).ToArray();
                    Require(removed.Length == 0 || !await ReasonUsage(c.Db, id).AnyAsync(row => removed.Contains(row.VarianceReason), c.Ct),
                        "reason_in_use", 409);
                }
                var policy = new BusinessPolicy { Id = Guid.NewGuid(), ProjectId = id, Key = "proposal.reasons", Revision = current + 1,
                    Settings = JsonSerializer.Serialize(reasons), RecordedAt = c.Now };
                c.Db.Add(policy);
                var classification = input.Classification;
                if (classification is null && current > 0)
                {
                    var prior = await c.Db.Set<BusinessPolicy>().Where(row => row.ProjectId == id
                        && row.Key == ReasonClassificationKey && row.Revision == current).Select(row => row.Settings).SingleOrDefaultAsync(c.Ct);
                    if (prior != null) classification = JsonSerializer.Deserialize<Dictionary<string, bool>>(prior)?
                        .Where(row => reasons.Contains(row.Key, StringComparer.Ordinal)).ToDictionary();
                }
                if (classification is not null)
                    c.Db.Add(new BusinessPolicy { Id = Guid.NewGuid(), ProjectId = id, Key = ReasonClassificationKey, Revision = current + 1,
                        Settings = JsonSerializer.Serialize(classification), RecordedAt = c.Now });
                return new(policy.Id, Version: policy.Revision);
            }));
        group.MapGet("/projects/{id:guid}/materials/{materialId:guid}", async (Guid id, Guid materialId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct)).Contains(id)
                && !(await access.ProjectIds(http.User, ProcurementAction.CatalogMaintain, ct)).Contains(id)) return Results.NotFound();
            var material = await (from link in db.Set<ProjectMaterial>()
                                  join item in db.Set<Material>() on link.MaterialId equals item.Id
                                  where link.ProjectId == id && item.Id == materialId
                                  select new { item.Id, item.Name, item.Code, item.Version }).SingleOrDefaultAsync(ct);
            if (material is null) return Results.NotFound();
            var aliases = await db.Set<MaterialAlias>().Where(row => row.MaterialId == materialId).OrderBy(row => row.Code).Select(row => row.Code).ToArrayAsync(ct);
            var shared = await db.Set<ProjectMaterial>().AnyAsync(row => row.MaterialId == materialId && row.ProjectId != id, ct);
            return Results.Ok(new { material, aliases, shared });
        });
        group.MapPut("/projects/{id:guid}/materials/{materialId:guid}", (Guid id, Guid materialId, MaterialNameInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "material.rename", materialId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.CatalogMaintain), async c =>
            {
                var links = await c.Db.Set<ProjectMaterial>().Where(row => row.MaterialId == materialId).Select(row => row.ProjectId).ToArrayAsync(c.Ct);
                Require(links.Length == 1 && links[0] == id, "resource_not_found", 404);
                var material = await c.Db.Set<Material>().SingleAsync(row => row.Id == materialId, c.Ct);
                var version = c.Advance(material, input.ExpectedVersion);
                material.Name = Text(input.Name, 400);
                return new(materialId, Version: version);
            }));
        group.MapGet("/projects/{id:guid}/materials", async (Guid id, string? search, string? category, string? type, Guid? unitId, int? offset, int? limit, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            if (!(await access.WorkspaceActions(actor, ct)).Any(row => row.ProjectId == id && row.Reach == ProcurementReach.Project
                && row.Action is ProcurementAction.CatalogRead or ProcurementAction.CatalogMaintain or ProcurementAction.NormWrite
                    or ProcurementAction.ProposalWrite or ProcurementAction.InventoryWrite)) return Results.NotFound();
            if (category?.Length > 32 || type?.Length > 32 || type != null && category == null) return Results.BadRequest();
            var query = from location in db.Set<ProjectMaterial>()
                        join material in db.Set<Material>() on location.MaterialId equals material.Id
                        join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                        where location.ProjectId == id
                        select new { material.Id, material.Code, material.Name, material.UnitId, Unit = unit.Name, UnitCode = unit.Code };
            if (unitId.HasValue) query = query.Where(row => row.UnitId == unitId);
            if (category != null)
            {
                var prefix = category.Trim().ToUpperInvariant() + "_" + (type == null ? "" : type.Trim().ToUpperInvariant() + "_");
                query = query.Where(row => row.Code.ToUpper().StartsWith(prefix));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                if (search.Length > 120) return Results.BadRequest();
                // The catalog has no columns for specification, brand and origin, so those are looked up on the norm lines of the project.
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(row => row.Name.ToLower().Contains(term) || row.Code.ToLower().Contains(term)
                    || db.Set<MaterialAlias>().Any(alias => alias.MaterialId == row.Id && alias.Code.ToLower().Contains(term))
                    || db.Set<NormLine>().Any(line => line.MaterialId == row.Id && db.Set<NormRevision>().Any(norm => norm.Id == line.RevisionId && norm.ProjectId == id)
                        && (line.Specification!.ToLower().Contains(term) || line.Brand!.ToLower().Contains(term) || line.Origin!.ToLower().Contains(term))));
            }
            var count = await query.CountAsync(ct);
            var items = await query.OrderBy(row => row.Code).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
    }

    private static IQueryable<ProposalLine> ReasonUsage(ProcurementDbContext db, Guid projectId) =>
        from line in db.Set<ProposalLine>()
        join revision in db.Set<ProposalRevision>() on line.RevisionId equals revision.Id
        join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
        where proposal.ProjectId == projectId && line.VarianceReason != null
        select line;

    private sealed record ProjectConfigurationInput(long ExpectedVersion, string Name, bool HasNorm,
        string? ProjectType = null, decimal? ContractAfterVat = null, bool ClearContract = false,
        string? TaxCode = null, string? Address = null, string? ShortName = null);
    private sealed record WarehouseInput(string Code, string Name);
    private sealed record UnitInput(string Code, string Name);
    private sealed record MaterialInput(string Code, string Name, Guid UnitId);
    private sealed record MaterialNameInput(long ExpectedVersion, string Name);
    private sealed record AliasInput(string Value);
    private sealed record InventoryPolicyInput(long ExpectedVersion, bool? Available, decimal? LowThreshold, DateOnly? OrderBy);
    private sealed record ReasonPolicyInput(int ExpectedRevision, string[] Reasons, Dictionary<string, bool>? Classification);
}
