using System.Security.Cryptography;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementDocuments
{
    private const int MaxBytes = 3 * 1024 * 1024;
    private static readonly string[] ImageTypes = ["image/png", "image/jpeg"];

    internal static void MapProcurementDocuments(this RouteGroupBuilder group)
    {
        group.MapGet("/documents/order-register", OrderEvidence);
        MapAccountSignatures(group);
        var files = group.MapGroup("/projects/{projectId:guid}/documents/{kind}/{targetId:guid}");
        files.MapGet("", List);
        files.MapPost("", Reserve);
        files.MapPut("/{id:guid}/content", Upload);
        files.MapGet("/{id:guid}/content", Read);
        files.MapPut("/{id:guid}/archive", Archive);
        files.MapPost("/{id:guid}/abandon", Abandon);
        group.MapGet("/projects/{projectId:guid}/approval-rounds/{roundId:guid}/signatures", ListSignatures);
        group.MapGet("/projects/{projectId:guid}/approval-rounds/{roundId:guid}/signatures/{fileId:guid}", ReadSignature);
    }

    private static async Task<IResult> OrderEvidence(Guid? projectId, Guid? companyId, Guid? unitId, string? kind,
        string? search, string? projectType, int? offset, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        if (kind is not (null or "proposal" or "receipt" or "quotation" or "order") || search?.Length > 120
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var attachmentScope = await access.Scope(http.User, ProcurementAction.AttachmentRead, ct);
        if (attachmentScope.Length == 0) return Results.Forbid();
        if (projectId.HasValue && !attachmentScope.Any(row => row.ProjectId == projectId.Value)) return Results.NotFound();
        var allowedProjects = db.Set<Project>().Where(row => row.ArchivedAt == null && (!projectId.HasValue || row.Id == projectId)
            && (!companyId.HasValue || row.CompanyId == companyId) && (!unitId.HasValue || row.BusinessUnitId == unitId)
            && (projectType == null || row.ProjectType == projectType));
        var files = db.Set<ProcurementDocument>().Where(row => row.ArchivedAt == null && (kind == null || row.Kind == kind));
        var withFiles = access.Proposals(actor, attachmentScope);
        var proposalAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        var quotationAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        var priceAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
        var proposals = from proposal in withFiles
                        join project in allowedProjects on proposal.ProjectId equals project.Id
                        select new { proposal.Id, proposal.ProjectId, proposal.BusinessNumber, project.Name };
        var evidence = from file in files
                       join revision in db.Set<ProposalRevision>() on file.TargetId equals revision.Id
                       join proposal in proposals on revision.ProposalId equals proposal.Id
                       where file.ProjectId == proposal.ProjectId && (file.Kind == "proposal" || file.Kind == "receipt")
                           && proposalAccess.Any(row => row.Id == proposal.Id)
                       select new { file.Id, file.TargetId, file.ProjectId, file.Kind, file.CreatedAt,
                           ProposalId = proposal.Id, ProposalRevision = revision.Id, proposal.BusinessNumber, ProjectName = proposal.Name };
        var quotations = from file in files
                         join revision in db.Set<EvaluationRevision>() on file.TargetId equals revision.Id
                         join proposal in proposals on revision.ProposalId equals proposal.Id
                         where file.ProjectId == proposal.ProjectId && file.Kind == "quotation"
                             && quotationAccess.Any(row => row.Id == proposal.Id) && priceAccess.Any(row => row.Id == proposal.Id)
                         select new { file.Id, file.TargetId, file.ProjectId, file.Kind, file.CreatedAt,
                             ProposalId = proposal.Id, ProposalRevision = revision.ProposalRevisionId, proposal.BusinessNumber, ProjectName = proposal.Name };
        var papers = from file in files
                     join document in db.Set<OrderDocument>() on file.TargetId equals document.Id
                     join order in db.Set<SupplierOrder>() on document.OrderId equals order.Id
                     join proposal in proposals on order.ProposalId equals proposal.Id
                     where file.ProjectId == proposal.ProjectId && file.Kind == "order" && document.RemovedAt == null
                         && proposalAccess.Any(row => row.Id == proposal.Id)
                         && (document.Kind == OrderDocumentKinds.Quality || priceAccess.Any(row => row.Id == proposal.Id))
                     select new { file.Id, file.TargetId, file.ProjectId, file.Kind, file.CreatedAt, ProposalId = proposal.Id,
                         ProposalRevision = db.Set<ProposalRevision>().Where(row => row.ProposalId == proposal.Id)
                             .OrderByDescending(row => row.Revision).Select(row => row.Id).First(), proposal.BusinessNumber, ProjectName = proposal.Name };
        var candidates = await evidence.Concat(quotations).Concat(papers).OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Take(2001).ToArrayAsync(ct);
        if (candidates.Length > 2000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var ids = candidates.Select(row => row.Id).ToArray();
        var ready = await core.Files.Where(row => ids.Contains(row.Id) && row.State == "Ready").ToDictionaryAsync(row => row.Id, ct);
        var term = search?.Trim() ?? "";
        var result = candidates.Where(row => ready.TryGetValue(row.Id, out var asset) && asset.ResourceType == "procurement-" + row.Kind
            && (term.Length == 0 || asset.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || row.BusinessNumber?.Contains(term, StringComparison.OrdinalIgnoreCase) == true
                || row.ProjectName.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        var page = result.Skip(Math.Max(offset ?? 0, 0)).Take(25).ToArray();
        var targets = page.Where(row => row.Kind == "order").Select(row => row.TargetId).ToArray();
        var supplierAccess = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.SupplierRead, ct));
        var orderPapers = await (from document in db.Set<OrderDocument>() join order in db.Set<SupplierOrder>() on document.OrderId equals order.Id
                                 where targets.Contains(document.Id)
                                 select new { document.Id, document.Kind, document.Number,
                                     SupplierId = supplierAccess.Any(row => row.Id == order.ProposalId) ? (Guid?)order.SupplierId : null }).ToDictionaryAsync(row => row.Id, ct);
        return Results.Ok(new { count = result.Length, items = page.Select(row =>
            new { row.Id, Paper = orderPapers.TryGetValue(row.TargetId, out var paper) ? OrderDocumentKinds.Find(paper.Kind)?.Name : null, PaperNumber = paper?.Number, paper?.SupplierId, row.TargetId, row.ProjectId, row.ProposalId, row.ProposalRevision, row.BusinessNumber,
                row.ProjectName, row.Kind, row.CreatedAt, ready[row.Id].Name, ready[row.Id].Bytes, ready[row.Id].ContentType }) });
    }

    private static async Task<IResult> List(Guid projectId, string kind, Guid targetId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!await Allowed(db, access, http, projectId, kind, targetId, false, ct)) return Results.NotFound();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var links = await db.Set<ProcurementDocument>().Where(row => row.ProjectId == projectId && row.Kind == kind && row.TargetId == targetId)
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Take(100).ToArrayAsync(ct);
        var ids = links.Select(row => row.Id).ToArray();
        var assets = await core.Files.Where(row => ids.Contains(row.Id) && (row.State == "Ready" || row.OwnerId == actor))
            .ToDictionaryAsync(row => row.Id, ct);
        return Results.Ok(links.Where(link => assets.ContainsKey(link.Id)).Select(link =>
        {
            var asset = assets[link.Id];
            return new { link.Id, asset.Name, asset.ContentType, asset.Bytes, asset.State, link.Version, link.CreatedAt, link.ArchivedAt,
                Own = asset.OwnerId == actor };
        }));
    }

    private static Task<IResult> Reserve(Guid projectId, string kind, Guid targetId, CreateDocument input, HttpContext http,
        ProcurementCommands commands) => commands.Run(http, "document.reserve", targetId, new { projectId, kind, input },
        c => Authorize(c, http, projectId, kind, targetId, true), async c =>
        {
            await EnsureStocktakeEditable(c, projectId, kind);
            var name = Text(input.Name, 128);
            Require(name.IndexOfAny(['/', '\\', ':']) < 0 && !name.Any(char.IsControl), "invalid_document_name");
            Require(input.ContentType is not null && CoreStorageEndpoints.Types.Contains(input.ContentType)
                && (kind is not ("signature" or "stocktake") || ImageTypes.Contains(input.ContentType)), "invalid_document_type", 415);
            Require(input.Bytes is > 0 and <= MaxBytes, "invalid_document_size", 413);
            var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == projectId, c.Ct);
            await CheckPolicy(c, project.CompanyId, input.ContentType!, input.Bytes);
            Require(await c.Db.Set<ProcurementDocument>().CountAsync(row => row.ProjectId == projectId && row.Kind == kind
                && row.TargetId == targetId && row.ArchivedAt == null, c.Ct) < (kind == "stocktake" ? 4 : 100), "document_limit", 409);
            var id = Guid.NewGuid();
            c.Db.Add(new ProcurementDocument { Id = id, ProjectId = projectId, TargetId = targetId, Kind = kind, CreatedAt = c.Now });
            c.Core.Files.Add(new StoredFile { Id = id, OwnerId = c.UserId, CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId,
                ResourceType = "procurement-" + kind, ObjectKey = "procurement/" + id.ToString("N"), Name = name, Bytes = input.Bytes,
                ContentType = input.ContentType! });
            return new(id, Version: 0, State: "Pending");
        });

    private static async Task<IResult> Upload(Guid projectId, string kind, Guid targetId, Guid id, HttpContext http,
        ProcurementCommands commands, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!await Allowed(db, access, http, projectId, kind, targetId, true, ct)) return Results.NotFound();
        if (http.Request.ContentLength > MaxBytes) return Results.StatusCode(413);
        byte[] bytes;
        using (var upload = new BoundedMemoryStream(MaxBytes))
        {
            try { await http.Request.Body.CopyToAsync(upload, ct); }
            catch (IOException) { return Results.StatusCode(413); }
            bytes = upload.ToArray();
        }
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return await commands.Run(http, "document.upload", id, new { digest, projectId, kind, targetId },
            async c =>
            {
                await Authorize(c, http, projectId, kind, targetId, true);
                await Own(c, projectId, kind, targetId, id);
            }, async c =>
            {
                await EnsureStocktakeEditable(c, projectId, kind);
                var asset = await Own(c, projectId, kind, targetId, id);
                var document = await LockPending(c, id);
                Require(asset.State == "Pending" && document.ArchivedAt == null, "document_not_pending", 409);
                await StoreContent(c, http, asset, bytes, digest);
                var version = c.Advance(document, 0);
                return new(id, Version: version, State: "Ready");
            });
    }

    private static async Task<IResult> Read(Guid projectId, string kind, Guid targetId, Guid id, bool? inline, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!await Allowed(db, access, http, projectId, kind, targetId, false, ct)
            || !await InTarget(db, projectId, kind, targetId, id).AnyAsync(ct)) return Results.NotFound();
        var asset = await core.Files.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.ResourceType == "procurement-" + kind, ct);
        return await Download(http, asset, inline == true, ct);
    }

    private static Task<IResult> Archive(Guid projectId, string kind, Guid targetId, Guid id, ArchiveDocument input, HttpContext http,
        ProcurementCommands commands) => commands.Run(http, "document.archive", id, new { projectId, kind, targetId, input },
        async c =>
        {
            await Authorize(c, http, projectId, kind, targetId, true);
            await Own(c, projectId, kind, targetId, id);
        }, async c =>
        {
            await EnsureStocktakeEditable(c, projectId, kind);
            var asset = await Own(c, projectId, kind, targetId, id);
            var document = await c.Db.Set<ProcurementDocument>().SingleAsync(row => row.Id == id, c.Ct);
            Require(kind is "proposal" or "quotation" or "payment" or "stocktake" or "order" && asset.State == "Ready"
                && document.ArchivedAt == null && input.Confirm, "document_retained", 409);
            var version = c.Advance(document, input.ExpectedVersion);
            document.ArchivedAt = c.Now;
            return new(id, Version: version, State: "Archived");
        });

    private static Task<IResult> Abandon(Guid projectId, string kind, Guid targetId, Guid id, ArchiveDocument input, HttpContext http,
        ProcurementCommands commands) => commands.Run(http, "document.abandon", id, new { projectId, kind, targetId, input },
        async c =>
        {
            await Authorize(c, http, projectId, kind, targetId, true);
            await Own(c, projectId, kind, targetId, id);
        }, async c =>
        {
            await EnsureStocktakeEditable(c, projectId, kind);
            var asset = await Own(c, projectId, kind, targetId, id);
            var document = await LockPending(c, id);
            Require(input.Confirm && asset.State == "Pending" && document.ArchivedAt == null, "document_not_pending", 409);
            var version = c.Advance(document, input.ExpectedVersion);
            try { await Storage(http).DeleteAsync(asset.ObjectKey, c.Ct); }
            catch (Exception error) when (error is not OperationCanceledException)
            { throw new ProcurementCommandFault(503, "document_cleanup_incomplete"); }
            document.ArchivedAt = c.Now;
            asset.State = "Archived";
            return new(id, Version: version, State: "Archived");
        });

    private static async Task<IResult> ReadSignature(Guid projectId, Guid roundId, Guid fileId, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct)).Contains(projectId)) return Results.NotFound();
        var round = await db.Set<ApprovalRound>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == roundId, ct);
        if (round is null || !await CanReadRound(db, access, http, projectId, round, ct)) return Results.NotFound();
        var actors = await (from step in db.Set<ApprovalStep>() join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                            where step.RoundId == roundId && decision.SignatureAssetId == fileId && decision.Outcome == "approved"
                                && step.AssigneeId == decision.ActorId
                            select decision.ActorId).ToArrayAsync(ct);
        if (round.SubmitterSignatureAssetId == fileId) actors = [.. actors, round.SubmittedBy];
        var project = await db.Set<Project>().SingleAsync(row => row.Id == projectId, ct);
        var asset = await ProcurementApprovalAccess.SignatureFiles(core, project.CompanyId, project.BusinessUnitId)
            .AsNoTracking().SingleOrDefaultAsync(row => row.Id == fileId && actors.Contains(row.OwnerId), ct);
        return await Download(http, asset, true, ct);
    }

    private static async Task<IResult> ListSignatures(Guid projectId, Guid roundId, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct)).Contains(projectId)) return Results.NotFound();
        var round = await db.Set<ApprovalRound>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == roundId, ct);
        if (round is null || !await CanReadRound(db, access, http, projectId, round, ct)) return Results.NotFound();
        var references = await (from step in db.Set<ApprovalStep>() join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                                where step.RoundId == roundId && decision.SignatureAssetId.HasValue && decision.Outcome == "approved"
                                    && step.AssigneeId == decision.ActorId
                                orderby step.Position select new SignatureReference(decision.SignatureAssetId!.Value, decision.ActorId,
                                    step.RoleSnapshot, decision.RecordedAt)).ToListAsync(ct);
        if (round.SubmitterSignatureAssetId is Guid submitter) references.Insert(0, new(submitter, round.SubmittedBy, "Người trình", round.SubmittedAt));
        var ids = references.Select(row => row.Id).ToArray();
        var project = await db.Set<Project>().SingleAsync(row => row.Id == projectId, ct);
        var assets = await ProcurementApprovalAccess.SignatureFiles(core, project.CompanyId, project.BusinessUnitId).Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, ct);
        return Results.Ok(references.Where(row => assets.TryGetValue(row.Id, out var asset) && asset.OwnerId == row.Actor)
            .Select(row => new { row.Id, row.Role, row.At, assets[row.Id].ContentType, assets[row.Id].Version }));
    }

    private static async Task<bool> CanReadRound(ProcurementDbContext db, ProcurementAccess access, HttpContext http, Guid project, ApprovalRound round, CancellationToken ct)
    {
        if (round.ProposalRevisionId is Guid proposal)
            return await Allowed(db, access, http, project, "proposal", proposal, false, ct, evidence: true);
        if (round.EvaluationRevisionId is Guid quote)
            return await Allowed(db, access, http, project, "quotation", quote, false, ct, evidence: true);
        if (round.PaymentRequestRevisionId is Guid payment)
            return await Allowed(db, access, http, project, "payment", payment, false, ct, evidence: true);
        if (round.NormRevisionId is Guid norm)
            return (await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(project)
                && await db.Set<NormRevision>().AnyAsync(row => row.Id == norm && row.ProjectId == project, ct);
        if (round.CodeRequestRevisionId is Guid code)
            return (await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct)).Contains(project)
                && await db.Set<CodeRequestRevision>().AnyAsync(row => row.Id == code && row.ProjectId == project, ct);
        return false;
    }

    private static async Task<bool> Allowed(ProcurementDbContext db, ProcurementAccess access, HttpContext http, Guid project,
        string kind, Guid target, bool write, CancellationToken ct, bool evidence = false)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var attachment = write ? ProcurementAction.AttachmentWrite : ProcurementAction.AttachmentRead;
        if (kind == "signature")
            return target == actor && (await access.ProjectIds(http.User, ProcurementAction.SignatureWrite, ct)).Contains(project);
        if (kind == "stocktake")
        {
            if (!(await access.ProjectIds(http.User, attachment, ct)).Contains(project)
                || !await db.Set<ProjectMaterial>().AnyAsync(row => row.ProjectId == project && row.MaterialId == target, ct)) return false;
            var canEdit = (await access.ProjectIds(http.User, ProcurementAction.InspectionWrite, ct)).Contains(project);
            if (write) return canEdit;
            return canEdit || (await access.ProjectIds(http.User, ProcurementAction.InspectionApprove, ct)).Contains(project)
                || (await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(project);
        }
        if (kind == "inspection")
            return target == project && (await access.ProjectIds(http.User, attachment, ct)).Contains(project)
                && ((await access.ProjectIds(http.User, ProcurementAction.InspectionWrite, ct)).Contains(project) ||
                    !write && (await access.ProjectIds(http.User, ProcurementAction.InspectionApprove, ct)).Contains(project));
        if (kind == "payment")
        {
            var ids = await (from line in db.Set<PaymentRequestLine>() join quote in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals quote.Id
                             join proposal in db.Set<Proposal>() on quote.ProposalId equals proposal.Id
                             where line.RevisionId == target select proposal.ProjectId).Distinct().ToArrayAsync(ct);
            if (!ids.Contains(project)) return false;
            var payment = await access.ProjectIds(http.User, write ? ProcurementAction.PaymentWrite : ProcurementAction.PaymentRead, ct);
            var allowed = await access.ProjectIds(http.User, evidence ? ProcurementAction.SignatureRead : attachment, ct);
            return ids.All(id => payment.Contains(id) && allowed.Contains(id));
        }
        if (kind == "order")
        {
            var paper = await (from document in db.Set<OrderDocument>() join order in db.Set<SupplierOrder>() on document.OrderId equals order.Id
                               where document.Id == target && document.RemovedAt == null select new { document.Kind, order.ProposalId }).SingleOrDefaultAsync(ct);
            if (paper is null) return false;
            async Task<bool> Can(ProcurementAction action) => await access.Proposals(actor, await access.Scope(http.User, action, ct))
                .AnyAsync(row => row.Id == paper.ProposalId && row.ProjectId == project, ct);
            return await Can(attachment) && await Can(write ? ProcurementAction.TrackingWrite : ProcurementAction.ProposalRead)
                && (write || paper.Kind == OrderDocumentKinds.Quality || await Can(ProcurementAction.PriceRead));
        }
        if (kind == "receipt" && write)
        {
            var delivery = await db.Set<ProposalRevision>().Where(row => row.Id == target).Select(row => (Guid?)row.ProposalId).SingleOrDefaultAsync(ct);
            return delivery is Guid id && await access.CanConfirmReceipt(http.User, id, ct)
                && await access.Proposals(actor, await access.Scope(http.User, attachment, ct)).AnyAsync(row => row.Id == id && row.ProjectId == project, ct);
        }
        var permission = kind switch
        {
            "proposal" => write ? ProcurementAction.ProposalWrite : ProcurementAction.ProposalRead,
            "quotation" => write ? ProcurementAction.EvaluationWrite : ProcurementAction.EvaluationRead,
            "receipt" => ProcurementAction.ProposalRead,
            _ => (ProcurementAction?)null
        };
        if (!permission.HasValue) return false;
        var proposals = access.Proposals(actor, await access.Scope(http.User, permission.Value, ct)).Where(row => row.ProjectId == project);
        if (!evidence)
        {
            var withFile = access.Proposals(actor, await access.Scope(http.User, attachment, ct));
            proposals = proposals.Where(row => withFile.Any(link => link.Id == row.Id));
        }
        if (kind == "quotation")
        {
            var withPrice = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
            return await (from row in db.Set<EvaluationRevision>() join root in proposals on row.ProposalId equals root.Id
                          where row.Id == target && withPrice.Any(link => link.Id == root.Id) select row.Id).AnyAsync(ct);
        }
        return await (from row in db.Set<ProposalRevision>() join root in proposals on row.ProposalId equals root.Id
                      where row.Id == target select row.Id).AnyAsync(ct);
    }

    private static async Task Authorize(ProcurementCommandContext c, HttpContext http, Guid project, string kind, Guid target, bool write)
    {
        Require(await Allowed(c.Db, c.Access, http, project, kind, target, write, c.Ct), "resource_not_found", 404);
        c.AuditCompany = await c.Db.Set<Project>().Where(row => row.Id == project).Select(row => (Guid?)row.CompanyId).SingleAsync(c.Ct);
    }

    private static async Task EnsureStocktakeEditable(ProcurementCommandContext c, Guid project, string kind)
    {
        if (kind == "stocktake")
            Require(!await c.Db.Set<Stocktake>().AnyAsync(row => row.ProjectId == project &&
                (row.State == "pending" || row.State == "approved"), c.Ct), "stocktake_locked", 409);
    }

    private static IQueryable<ProcurementDocument> InTarget(ProcurementDbContext db, Guid project, string kind, Guid target, Guid id) =>
        db.Set<ProcurementDocument>().Where(row => row.Id == id && row.ProjectId == project && row.Kind == kind && row.TargetId == target);

    private static async Task<StoredFile> Own(ProcurementCommandContext c, Guid project, string kind, Guid target, Guid id)
    {
        Require(await InTarget(c.Db, project, kind, target, id).AnyAsync(c.Ct), "resource_not_found", 404);
        return await c.Core.Files.SingleOrDefaultAsync(row => row.Id == id && row.OwnerId == c.UserId
            && row.ResourceType == "procurement-" + kind, c.Ct) ?? throw new ProcurementCommandFault(404, "resource_not_found");
    }

    private static async Task<ProcurementDocument> LockPending(ProcurementCommandContext c, Guid id)
    {
        var rows = await c.Db.Set<ProcurementDocument>().FromSqlInterpolated(
            $"SELECT * FROM procurement.documents WHERE \"Id\" = {id} FOR UPDATE").ToArrayAsync(c.Ct);
        return rows.Single();
    }

    private static async Task CheckPolicy(ProcurementCommandContext c, Guid? company, string type, long bytes)
    {
        var rules = await c.Core.FilePolicies.Where(row => row.CompanyId == null || row.CompanyId == company).ToArrayAsync(c.Ct);
        Require(rules.All(row => bytes <= row.MaxUploadBytes && row.AllowedTypes.Contains(type)), "document_policy_denied", 413);
    }

    private static async Task StoreContent(ProcurementCommandContext c, HttpContext http, StoredFile asset, byte[] bytes, string digest)
    {
        Require(bytes.Length == asset.Bytes && http.Request.ContentType == asset.ContentType
            && CoreStorageEndpoints.ValidMagic(bytes, asset.ContentType), "invalid_document_content");
        await CheckPolicy(c, asset.CompanyId, asset.ContentType, asset.Bytes);
        try
        {
            var storage = Storage(http);
            using var stream = new MemoryStream(bytes, writable: false);
            await storage.PutAsync(asset.ObjectKey, stream, asset.ContentType, c.Ct);
            await Verified(storage, asset.ObjectKey, asset.Bytes, digest, c.Ct);
        }
        catch (Exception error) when (error is not OperationCanceledException and not ProcurementCommandFault)
        {
            // The pending reservation owns the key until the transaction commits.
            throw new ProcurementCommandFault(503, "document_upload_incomplete");
        }
        asset.Sha256 = digest;
        asset.State = "Ready";
    }

    private static IObjectStorage Storage(HttpContext http)
    {
        try { return http.RequestServices.GetRequiredService<IObjectStorage>(); }
        catch (InvalidOperationException) { throw new ProcurementCommandFault(503, "document_storage_unavailable"); }
    }

    private static async Task<byte[]> Verified(IObjectStorage storage, string key, long size, string sha256, CancellationToken ct)
    {
        using var buffer = new BoundedMemoryStream(size);
        await storage.CopyToAsync(key, buffer, ct);
        var bytes = buffer.ToArray();
        if (bytes.LongLength != size || Convert.ToHexStringLower(SHA256.HashData(bytes)) != sha256) throw new IOException("Document verification failed");
        return bytes;
    }

    internal static async Task<IResult> Download(HttpContext http, StoredFile? asset, bool inline, CancellationToken ct)
    {
        if (asset is not { State: "Ready", Bytes: > 0 and <= MaxBytes } || !CoreStorageEndpoints.Types.Contains(asset.ContentType))
            return Results.NotFound();
        try
        {
            var bytes = await Verified(Storage(http), asset.ObjectKey, asset.Bytes, asset.Sha256, ct);
            return CoreStorageEndpoints.AttachmentContent(http, asset, bytes, inline);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return ProcurementCommands.Problem(http, 503, "document_read_unavailable");
        }
    }

    private sealed record CreateDocument(string Name, string ContentType, long Bytes);
    private sealed record ArchiveDocument(long ExpectedVersion, bool Confirm);
    private sealed record SignatureReference(Guid Id, Guid? Actor, string? Role, DateTimeOffset? At);
}
