using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementStocktake
{
    internal static void MapStocktake(this RouteGroupBuilder group)
    {
        group.MapGet("/stocktake-register", Register);
        var route = group.MapGroup("/projects/{id:guid}/stocktake");
        route.MapGet("", Read);
        route.MapGet("/signature", ReadApprovedSignature);
        route.MapPut("/lines/{materialId:guid}", (Guid id, Guid materialId, Observation input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stocktake.observe", id, new { materialId, input }, c => c.ProjectPermission(id, ProcurementAction.InspectionWrite),
                async c =>
                {
                    Require((input.Condition is "tot" or "cu" or "hong") && (input.Treatment is "thu-hoi" or "thanh-ly" or "de-lai" or "tra-ncc"),
                        "invalid_stocktake_classification");
                    Require(await c.Db.Set<ProjectMaterial>().AnyAsync(row => row.ProjectId == id && row.MaterialId == materialId, c.Ct),
                        "material_not_in_project", 404);
                    var sheet = await c.Db.Set<Stocktake>().FindAsync([id], c.Ct);
                    long version;
                    if (sheet is null)
                    {
                        Require(input.ExpectedVersion == 0, "stale_version", 412);
                        sheet = new Stocktake { ProjectId = id, Version = 1 };
                        c.Db.Add(sheet);
                        version = 1;
                    }
                    else
                    {
                        Require(sheet.State is "draft" or "rejected", "stocktake_locked", 409);
                        version = c.Advance(sheet, input.ExpectedVersion);
                    }
                    var physical = Amount(input.Physical);
                    var balance = (await ProcurementFulfillmentCommands.StockBalance(c.Db, id, materialId, null, c.Ct)).OnHand;
                    var line = await c.Db.Set<StocktakeLine>().FindAsync([id, materialId], c.Ct);
                    if (line is null)
                    {
                        line = new StocktakeLine { ProjectId = id, MaterialId = materialId, Condition = input.Condition, Treatment = input.Treatment };
                        c.Db.Add(line);
                    }
                    line.Balance = balance;
                    line.Physical = physical;
                    line.Condition = input.Condition;
                    line.Treatment = input.Treatment;
                    line.Note = OptionalText(input.Note, 1200);
                    line.RecordedBy = c.UserId;
                    line.RecordedAt = c.Now;
                    return new(id, materialId, version, sheet.State);
                }));
        route.MapPost("/submit", (Guid id, Step input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stocktake.submit", id, input, c => c.ProjectPermission(id, ProcurementAction.InspectionWrite), async c =>
            {
                var sheet = await Existing(c, id);
                Require(sheet.State is "draft" or "rejected", "stocktake_locked", 409);
                var counted = await c.Db.Set<StocktakeLine>().Where(row => row.ProjectId == id).ToDictionaryAsync(row => row.MaterialId, c.Ct);
                Require(counted.Count > 0, "stocktake_requires_lines", 409);
                var ids = counted.Keys.ToArray();
                var stock = await ProcurementMaterialExports.InventoryRows(c.Db, id).Where(row => row.Status != "none" || ids.Contains(row.Id))
                    .Select(row => new { row.Id, row.OnHand }).ToArrayAsync(c.Ct);
                Require(stock.All(row => counted.ContainsKey(row.Id)), "stocktake_requires_stock_lines", 409);
                var photos = await ReadyPhotos(c.Db, c.Core, id, c.Ct);
                Require(counted.Values.All(row => row.Physical <= 0 || photos.ContainsKey(row.MaterialId)), "stocktake_photo_required", 409);
                var version = c.Advance(sheet, input.ExpectedVersion);
                foreach (var row in stock) counted[row.Id].Balance = row.OnHand;
                sheet.State = "pending";
                sheet.SubmittedBy = c.UserId;
                sheet.SubmittedAt = c.Now;
                sheet.DecidedBy = null;
                sheet.DecidedAt = null;
                sheet.SignatureAssetId = null;
                sheet.ReviewNote = null;
                return new(id, Version: version, State: sheet.State);
            }));
        route.MapPost("/decision", (Guid id, Decision input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stocktake.decide", id, input, c => c.ProjectPermission(id, ProcurementAction.InspectionApprove), async c =>
            {
                var sheet = await Existing(c, id);
                Require(sheet.State == "pending", "stocktake_not_pending", 409);
                Require(sheet.SubmittedBy != c.UserId, "stocktake_separate_reviewer", 403);
                if (input.Approve) await ProcurementRounds.VerifySignature(c, id, input.SignatureId);
                var note = input.Approve ? OptionalText(input.Reason, 1200) : Text(input.Reason, 1200);
                var version = c.Advance(sheet, input.ExpectedVersion);
                sheet.State = input.Approve ? "approved" : "rejected";
                sheet.DecidedBy = c.UserId;
                sheet.DecidedAt = c.Now;
                sheet.SignatureAssetId = input.Approve ? input.SignatureId : null;
                sheet.ReviewNote = note;
                return new(id, Version: version, State: sheet.State, Reason: note);
            }));
        route.MapPost("/return", (Guid id, Step input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "stocktake.return", id, input, async c =>
            {
                var editors = await c.Access.ProjectIds(c.Actor, ProcurementAction.InspectionWrite, c.Ct);
                await c.ProjectPermission(id, editors.Contains(id) ? ProcurementAction.InspectionWrite : ProcurementAction.InspectionApprove);
            }, async c =>
            {
                var sheet = await Existing(c, id);
                Require(sheet.State == "approved" || sheet.State == "pending" && sheet.SubmittedBy == c.UserId, "stocktake_cannot_return", 409);
                await c.ProjectPermission(id, sheet.State == "approved" ? ProcurementAction.InspectionApprove : ProcurementAction.InspectionWrite);
                Require(input.Confirm, "confirm_required");
                var version = c.Advance(sheet, input.ExpectedVersion);
                sheet.State = "draft";
                sheet.DecidedBy = null;
                sheet.DecidedAt = null;
                sheet.SignatureAssetId = null;
                return new(id, Version: version, State: sheet.State);
            }));
    }

    private static async Task<IResult> Register(Guid? companyId, Guid? unitId, string? projectType, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var ids = await VisibleProjects(http, access, ct);
        var rows = from project in db.Set<Project>()
                   where ids.Contains(project.Id) && (!companyId.HasValue || project.CompanyId == companyId)
                       && (!unitId.HasValue || project.BusinessUnitId == unitId) && (projectType == null || project.ProjectType == projectType)
                   join sheet in db.Set<Stocktake>() on project.Id equals sheet.ProjectId into sheets
                   from sheet in sheets.DefaultIfEmpty()
                   orderby project.Code, project.Id
                   select new { project.Id, project.Code, project.Name, State = sheet == null ? null : sheet.State,
                       Counted = db.Set<StocktakeLine>().Count(row => row.ProjectId == project.Id),
                       Recovery = db.Set<StocktakeLine>().Count(row => row.ProjectId == project.Id && row.Treatment == "thu-hoi"),
                       Disposal = db.Set<StocktakeLine>().Count(row => row.ProjectId == project.Id && row.Treatment == "thanh-ly") };
        return Results.Ok(await rows.ToArrayAsync(ct));
    }

    private static async Task<Guid[]> VisibleProjects(HttpContext http, ProcurementAccess access, CancellationToken ct)
    {
        var read = await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct);
        var write = await access.ProjectIds(http.User, ProcurementAction.InspectionWrite, ct);
        var approve = await access.ProjectIds(http.User, ProcurementAction.InspectionApprove, ct);
        return read.Concat(write).Concat(approve).Distinct().ToArray();
    }

    private static async Task<IResult> Read(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        if (!(await VisibleProjects(http, access, ct)).Contains(id)) return Results.NotFound();
        var sheet = await db.Set<Stocktake>().AsNoTracking().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
        var lines = await db.Set<StocktakeLine>().Where(row => row.ProjectId == id).ToDictionaryAsync(row => row.MaterialId, ct);
        var keys = lines.Keys.ToArray();
        var frozen = sheet?.State is "pending" or "approved";
        var materials = await ProcurementMaterialExports.InventoryRows(db, id).Where(row => (!frozen && row.Status != "none") || keys.Contains(row.Id))
            .OrderBy(row => row.Code).ThenBy(row => row.Id).ToArrayAsync(ct);
        var photos = await ReadyPhotos(db, core, id, ct);
        var actor = ProcurementAccess.Subject(http.User);
        var signature = await ApprovedSignature(http, access, db, core, id, sheet, ct);
        return Results.Ok(new { state = sheet?.State ?? "draft", version = sheet?.Version ?? 0L, sheet?.SubmittedAt,
            sheet?.DecidedAt, sheet?.ReviewNote, SignatureContentType = signature?.ContentType,
            submittedByMe = sheet?.SubmittedBy == actor, lines = materials.Select(row =>
            {
                var line = lines.GetValueOrDefault(row.Id);
                var balance = frozen ? line?.Balance ?? row.OnHand : row.OnHand;
                return new { materialId = row.Id, row.Code, row.Name, row.Unit, Balance = balance, line?.Physical,
                    line?.Condition, line?.Treatment, line?.Note, photos = photos.GetValueOrDefault(row.Id) };
            }) });
    }

    private static async Task<IResult> ReadApprovedSignature(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        if (!(await VisibleProjects(http, access, ct)).Contains(id)) return Results.NotFound();
        var sheet = await db.Set<Stocktake>().AsNoTracking().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
        var signature = await ApprovedSignature(http, access, db, core, id, sheet, ct);
        return await ProcurementDocuments.Download(http, signature, true, ct);
    }

    private static async Task<StoredFile?> ApprovedSignature(HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, Guid id, Stocktake? sheet, CancellationToken ct)
    {
        if (sheet is not { State: "approved", SignatureAssetId: Guid assetId, DecidedBy: Guid signer }
            || !(await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct)).Contains(id)) return null;
        var project = await db.Set<Project>().SingleAsync(row => row.Id == id, ct);
        return await ProcurementApprovalAccess.SignatureFiles(core, project.CompanyId, project.BusinessUnitId)
            .AsNoTracking().SingleOrDefaultAsync(row => row.Id == assetId && row.OwnerId == signer, ct);
    }

    private static async Task<Dictionary<Guid, int>> ReadyPhotos(ProcurementDbContext db, FoundationDbContext core, Guid project, CancellationToken ct)
    {
        var links = await db.Set<ProcurementDocument>().Where(row => row.ProjectId == project && row.Kind == "stocktake" && row.ArchivedAt == null)
            .Select(row => new { row.Id, row.TargetId }).ToArrayAsync(ct);
        var ids = links.Select(row => row.Id).ToArray();
        var ready = (await core.Files.Where(row => ids.Contains(row.Id) && row.ResourceType == "procurement-stocktake" && row.State == "Ready")
            .Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        return links.Where(row => ready.Contains(row.Id)).GroupBy(row => row.TargetId).ToDictionary(group => group.Key, group => group.Count());
    }

    private static async Task<Stocktake> Existing(ProcurementCommandContext c, Guid id) =>
        await c.Db.Set<Stocktake>().FindAsync([id], c.Ct) ?? throw new ProcurementCommandFault(404, "stocktake_missing");

    private sealed record Observation(long ExpectedVersion, decimal Physical, string Condition, string Treatment, string? Note);
    private sealed record Step(long ExpectedVersion, bool Confirm = false);
    private sealed record Decision(long ExpectedVersion, bool Approve, string? Reason, Guid? SignatureId);
}
