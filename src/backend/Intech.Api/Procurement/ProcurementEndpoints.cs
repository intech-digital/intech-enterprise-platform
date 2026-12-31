using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementEndpoints
{
    internal static void MapProcurement(this WebApplication app)
    {
        var group = app.MapGroup("/api/procurement").RequireAuthorization().WithTags("Procurement")
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                return await http.RequestServices.GetRequiredService<ProcurementAccess>().HasModule(http.User, http.RequestAborted)
                    ? await next(context)
                    : Results.Forbid();
            });

        group.MapCatalogCommands();
        group.MapCatalogRequests();
        group.MapNormCommands();
        group.MapNormAdjustments();
        group.MapNormStructure();
        group.MapNormDrafts();
        ProcurementMaterialLibrary.Map(group);
        group.MapNormWorkbook();
        group.MapProposalCommands();
        group.MapQuotationCommands();
        group.MapFulfillmentCommands();
        group.MapSupplierOrders();
        group.MapStocktake();
        group.MapPaymentCommands();
        group.MapWorkflowQueries();
        group.MapRegisters();
        group.MapPaymentControlReport();
        group.MapWorkbooks();
        group.MapProcurementDocuments();
        group.MapBonus();
        group.MapPeriodReport();
        group.MapAdministration();
        group.MapEmployees();
        group.MapCatalogConventions();
        group.MapOperationalReports();
        group.MapSigningTimeline();
        group.MapMaterialExports();
        group.MapQuotationRegisters();
        group.MapWorkspace();

        group.MapGet("/projects", async (HttpContext http, ProcurementAccess access, ProcurementDbContext db, int? offset, int? limit, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var ids = (await access.ProjectIds(http.User, ProcurementAction.ProjectRead, ct))
                .Union(await access.CreatedProjectIds(actor, ct)).ToArray();
            var query = db.Set<Project>().Where(row => ids.Contains(row.Id));
            var count = await query.CountAsync(ct);
            var items = await query.OrderBy(row => row.Code).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });

        group.MapGet("/projects/{id:guid}", async (Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var canRead = (await access.ProjectIds(http.User, ProcurementAction.ProjectRead, ct)).Contains(id)
                || (await access.ProjectIds(http.User, ProcurementAction.ProjectConfigure, ct)).Contains(id)
                || (await access.CreatedProjectIds(actor, ct)).Contains(id);
            if (!canRead) return Results.NotFound();
            var canReadContract = (await access.ProjectIds(http.User, ProcurementAction.ContractValueRead, ct)).Contains(id);
            var item = await db.Set<Project>().Where(row => row.Id == id && row.ArchivedAt == null)
                .Select(row => new { row.Id, row.Code, row.Name, row.ShortName, row.HasNorm, row.ProjectType, row.Version, row.TaxCode, row.Address,
                    ContractAfterVat = canReadContract ? row.ContractAfterVat : null }).SingleOrDefaultAsync(ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        });

        group.MapGet("/proposals/{id:guid}", async (Guid id, HttpContext http, ProcurementAccess access, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scopes = await access.Scope(http.User, ProcurementAction.ProposalRead, ct);
            var item = await access.Proposals(actor, scopes).Where(row => row.Id == id)
                .Select(row => new { row.Id, row.ProjectId, row.BusinessNumber }).SingleOrDefaultAsync(ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        });

        group.MapGet("/payment-revisions/{id:guid}", async (Guid id, HttpContext http, ProcurementResources resources, ProcurementAccess access,
            ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!await resources.HasPaymentReadScope(http.User, id, ct)) return Results.NotFound();
            var item = await (from rev in db.Set<PaymentRequestRevision>() join request in db.Set<PaymentRequest>() on rev.RequestId equals request.Id
                              where rev.Id == id select new { rev.Id, rev.RequestId, rev.Revision, rev.RequestedOn, request.Version, request.BusinessNumber,
                                  rev.Kind, Latest = !db.Set<PaymentRequestRevision>().Any(next => next.RequestId == request.Id && next.Revision > rev.Revision) })
                .SingleOrDefaultAsync(ct);
            if (item is null) return Results.NotFound();
            var lines = await (from line in db.Set<PaymentRequestLine>() join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
                               join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
                               where line.RevisionId == id orderby proposal.ProjectId, line.Id
                               select new { line.Id, line.EvaluationRevisionId, proposal.ProjectId, line.Amount, line.TotalSnapshot, line.OutstandingSnapshot }).ToArrayAsync(ct);
            var price = await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct);
            var showPrice = lines.Length > 0 && lines.All(row => price.Contains(row.ProjectId));
            var rounds = await db.Set<ApprovalRound>().Where(row => row.Workflow == ProcurementRounds.Payment && row.PaymentRequestRevisionId == id)
                .OrderByDescending(row => row.SubmittedAt).Take(20).ToArrayAsync(ct);
            var roundIds = rounds.Select(row => row.Id).ToArray();
            var steps = await (from step in db.Set<ApprovalStep>() join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into results
                               from decision in results.DefaultIfEmpty() where roundIds.Contains(step.RoundId) orderby step.Position
                               select new { step.RoundId, step.Position, step.RoleSnapshot, step.AssigneeId,
                                   Actor = decision == null ? null : decision.ActorId, Outcome = decision == null ? null : decision.Outcome,
                                   Reason = decision == null ? null : decision.Reason }).ToArrayAsync(ct);
            var current = rounds.Where(row => !rounds.Any(next => next.PreviousRoundId == row.Id)).Take(2).ToArray();
            var posted = await db.Set<PaymentPosting>().AnyAsync(row => row.RequestRevisionId == id, ct);
            var state = posted ? "posted" : current.Length == 1 ? ProcurementRounds.State(current[0], steps.Where(step => step.RoundId == current[0].Id)
                .Select(step => new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot, step.Outcome, step.Actor)).ToArray(), ProcurementRounds.Payment) : "unresolved";
            return Results.Ok(new { item.Id, item.RequestId, item.Revision, item.RequestedOn, item.Version, item.BusinessNumber,
                item.Kind, item.Latest, state, Lines = lines.Select(row => new { row.Id, row.ProjectId, row.EvaluationRevisionId,
                    Amount = showPrice ? row.Amount : (decimal?)null, TotalSnapshot = showPrice ? row.TotalSnapshot : null,
                    OutstandingSnapshot = showPrice ? row.OutstandingSnapshot : null }),
                Steps = steps.Select(step => new { step.RoundId, step.Position, step.RoleSnapshot, step.Outcome, step.Reason }) });
        });
        group.MapGet("/evaluation-revisions/{id:guid}/prices", ReadPrices);
        group.MapGet("/receipts/{receiptId:guid}/attachments/{assetId:guid}", ReadReceiptEvidence);
        group.MapGet("/proposals/{proposalId:guid}/signatures/{assetId:guid}", ReadSignatureEvidence);
        group.MapGet("/reports/proposal-counts", async (HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var ids = await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct);
            if (ids.Length == 0) return Results.Forbid();
            return Results.Ok(await ReportCounts(http, access, db, ids, ct));
        });
        group.MapGet("/reports/proposal-counts/export", async (HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var ids = (await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct))
                .Intersect(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).ToArray();
            if (ids.Length == 0) return Results.Forbid();
            var rows = await ReportCounts(http, access, db, ids, ct);
            var csv = "project_id,proposal_count\r\n" + string.Concat(rows.Select(row =>
                FormattableString.Invariant($"{row.ProjectId:D},{row.Count}\r\n")));
            return Results.Text(csv, "text/csv; charset=utf-8");
        });
    }

    private static async Task<IResult> ReadPrices(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var evaluation = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        var prices = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
        var eligible = from revision in db.Set<EvaluationRevision>()
                       join proposal in evaluation on revision.ProposalId equals proposal.Id
                       where revision.Id == id && prices.Any(row => row.Id == proposal.Id)
                       select revision.Id;
        if (!await eligible.AnyAsync(ct)) return Results.NotFound();

        var quotes = await (from quote in db.Set<SupplierQuote>()
                            join revisionId in eligible on quote.EvaluationRevisionId equals revisionId
                            orderby quote.Position
                            select new { quote.Id, quote.SupplierSnapshot, quote.Currency, quote.Subtotal, quote.Tax, quote.Total }).ToArrayAsync(ct);
        return Results.Ok(quotes);
    }

    private static async Task<IResult> ReadReceiptEvidence(Guid receiptId, Guid assetId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var proposals = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        var ids = await access.ProjectIds(http.User, ProcurementAction.AttachmentRead, ct);
        var target = await (from evidence in db.Set<ReceiptEvidence>()
                            join receipt in db.Set<Receipt>() on evidence.ReceiptId equals receipt.Id
                            join revision in db.Set<ProposalRevision>() on receipt.ProposalRevisionId equals revision.Id
                            join proposal in proposals on revision.ProposalId equals proposal.Id
                            join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                            where evidence.ReceiptId == receiptId && evidence.AssetId == assetId && ids.Contains(project.Id)
                            select new { project.CompanyId, project.BusinessUnitId }).SingleOrDefaultAsync(ct);
        if (target is null) return Results.NotFound();
        var asset = await core.Files.Where(file => file.Id == assetId && file.ResourceType == "procurement-receipt"
                && file.CompanyId == target.CompanyId && file.BusinessUnitId == target.BusinessUnitId && file.State == "Ready")
            .Select(file => new { file.Id, file.Name, file.ContentType, file.Bytes }).SingleOrDefaultAsync(ct);
        return asset is null ? Results.NotFound() : Results.Ok(asset);
    }

    private static async Task<IResult> ReadSignatureEvidence(Guid proposalId, Guid assetId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var proposals = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        var ids = await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct);
        var visible = await (from decision in db.Set<ApprovalDecision>()
                             join step in db.Set<ApprovalStep>() on decision.StepId equals step.Id
                             join round in db.Set<ApprovalRound>() on step.RoundId equals round.Id
                             join revision in db.Set<ProposalRevision>() on round.ProposalRevisionId equals revision.Id
                             join proposal in proposals on revision.ProposalId equals proposal.Id
                             join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                             where proposal.Id == proposalId && decision.SignatureAssetId == assetId && decision.ActorId != null
                                 && ids.Contains(project.Id)
                             select new { decision.ActorId, project.CompanyId, project.BusinessUnitId })
            .Distinct().ToArrayAsync(ct);
        if (visible.Length != 1) return Results.NotFound();
        var permitted = visible[0];
        var asset = await ProcurementApprovalAccess.SignatureFiles(core, permitted.CompanyId, permitted.BusinessUnitId)
            .Where(file => file.Id == assetId && file.OwnerId == permitted.ActorId)
            .Select(file => new { file.Id, file.ContentType }).SingleOrDefaultAsync(ct);
        return asset is null ? Results.NotFound() : Results.Ok(asset);
    }

    private sealed record ProjectCount(Guid ProjectId, int Count);

    private static async Task<ProjectCount[]> ReportCounts(HttpContext http, ProcurementAccess access, ProcurementDbContext db, Guid[] ids, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var read = await access.Scope(http.User, ProcurementAction.ProposalRead, ct);
        var rows = await access.Proposals(actor, read).Where(row => ids.Contains(row.ProjectId) && row.RevokedAt == null && row.ArchivedAt == null)
            .GroupBy(row => row.ProjectId).Select(group => new { ProjectId = group.Key, Count = group.Count() })
            .OrderBy(row => row.ProjectId).ToArrayAsync(ct);
        return rows.Select(row => new ProjectCount(row.ProjectId, row.Count)).ToArray();
    }
}
