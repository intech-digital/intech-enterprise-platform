using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementWorkflowQueries
{
    internal static void MapWorkflowQueries(this RouteGroupBuilder group)
    {
        group.MapGet("/proposals", async (string? search, Guid? projectId, Guid? companyId, Guid? unitId, DateOnly? fromDate, DateOnly? toDate, int? offset, int? limit,
            string? view, string? projectType, bool? export, Guid? selectedId,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (search?.Length > 120 || fromDate > toDate || view is not (null or "mine" or "control" or "quotes" or "revoked")
                || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
            var query = from proposal in scoped
                        join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                        join rev in db.Set<ProposalRevision>() on proposal.Id equals rev.ProposalId
                        where proposal.ArchivedAt == null && (!projectId.HasValue || proposal.ProjectId == projectId)
                           && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                           && (projectType == null || project.ProjectType == projectType)
                           && (view != "mine" || db.Set<ProposalRevision>().Any(own => own.ProposalId == proposal.Id && own.Revision == 1 && own.RecordedBy == actor))
                           && (view != "revoked" || proposal.RevokedAt != null || rev.LegacyState == "revoked")
                           && (view != "control" && view != "quotes" || proposal.RevokedAt == null
                                && !db.Set<Proposal>().Any(next => next.ReplacesProposalId == proposal.Id))
                           && (!fromDate.HasValue || rev.BusinessDate >= fromDate) && (!toDate.HasValue || rev.BusinessDate <= toDate)
                           && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Revision > rev.Revision)
                           && (string.IsNullOrEmpty(search) || proposal.BusinessNumber != null && proposal.BusinessNumber.Contains(search))
                        select new { proposal.Id, proposal.ProjectId, proposal.BusinessNumber, proposal.Version, proposal.RevokedAt,
                            RevisionId = rev.Id, rev.Revision, rev.BusinessDate, rev.LegacyState,
                            RequestedByName = db.Set<LegacyProposalAttribution>().Where(row => row.ProposalRevisionId == rev.Id)
                                .Select(row => row.RequestedByName).FirstOrDefault(),
                            rev.EngineerName, rev.EngineerPhone, rev.DeliveryAddress };
            if (export == true)
            {
                if (view is not ("control" or "revoked")) return Results.BadRequest();
                var allowed = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ReportExport, ct));
                query = query.Where(row => allowed.Any(p => p.Id == row.Id) && (!selectedId.HasValue || row.Id == selectedId));
            }
            if (view is "control" or "quotes" || export == true)
            {
                var candidates = await query.Take(5001).ToArrayAsync(ct);
                if (candidates.Length > 5000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
                var states = await ProcurementOperationalReports.States(db, candidates.Select(row => new ProcurementOperationalReports.ProposalRow
                {
                    Id = row.Id, ProjectId = row.ProjectId, ProjectName = "", RevisionId = row.RevisionId, LegacyState = row.LegacyState
                }).ToArray(), ct);
                var live = candidates.Where(row => view == "revoked" || states[row.RevisionId].Status == "approved")
                    .OrderByDescending(row => row.BusinessDate).ThenBy(row => row.Id).ToArray();
                if (export == true)
                {
                    if (live.Length == 0) return Results.NotFound();
                    var ids = live.Select(row => row.RevisionId).ToArray();
                    var projects = live.Select(row => row.ProjectId).ToArray();
                    var names = await db.Set<Project>().Where(row => projects.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
                    var lines = await db.Set<ProposalLine>().Where(line => ids.Contains(line.RevisionId))
                        .OrderBy(line => line.Position).Select(line => new
                        {
                            line.RevisionId, line.Position, line.Description, line.UnitSnapshot, line.RequestedQuantity,
                            line.NormQuantity, line.PriorQuantity, line.RequiredOn, line.VarianceReason,
                            Code = db.Set<Material>().Where(m => m.Id == line.MaterialId).Select(m => m.Code).FirstOrDefault()
                        }).Take(20001).ToArrayAsync(ct);
                    if (lines.Length > 20000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
                    var byRevision = lines.ToLookup(line => line.RevisionId);
                    List<object?[]> cells = [["Dự án", "Số đề xuất", "Phiên bản", "Ngày đề xuất", "Người đề xuất", "Trạng thái",
                        "STT", "Mã vật tư", "Nội dung", "ĐVT", "Số lượng", "Định mức", "Lũy kế trước", "Ngày cần", "Lý do"]];
                    foreach (var row in live)
                        foreach (var line in byRevision[row.RevisionId])
                            cells.Add([names[row.ProjectId], row.BusinessNumber, row.Revision, row.BusinessDate, row.RequestedByName,
                                view == "revoked" ? "Đã thu hồi" : "Đã duyệt", line.Position, line.Code, line.Description, line.UnitSnapshot,
                                line.RequestedQuantity, line.NormQuantity, line.PriorQuantity, line.RequiredOn, line.VarianceReason]);
                    ProcurementWorkbook.TemplateColumn[] widths = [new(32), new(18, true), new(12), new(16), new(28), new(16),
                        new(8), new(25, true), new(52), new(12), new(15), new(15), new(18), new(16), new(36)];
                    return Results.File(ProcurementWorkbook.Write([new("Kiểm soát đề xuất", cells, widths, 1)]),
                        ProcurementWorkbook.ContentType, "Kiem soat de xuat.xlsx");
                }
                return Results.Ok(new { count = live.Length,
                    items = live.Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)) });
            }
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.BusinessDate).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });

        group.MapGet("/proposals/{id:guid}/revisions", async (Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
            int? offset, int? limit, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
            if (!await scoped.AnyAsync(row => row.Id == id, ct)) return Results.NotFound();
            var query = db.Set<ProposalRevision>().Where(row => row.ProposalId == id);
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.Revision).Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.Revision, row.BusinessDate, row.RecordedAt, row.RecordedBy }).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });

        group.MapGet("/proposals/{id:guid}/revisions/{revisionId:guid}/export", async (Guid id, Guid revisionId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var readable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
            var exportable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ReportExport, ct));
            var header = await (from revision in db.Set<ProposalRevision>()
                                join proposal in readable on revision.ProposalId equals proposal.Id
                                join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                                where proposal.Id == id && revision.Id == revisionId && exportable.Any(row => row.Id == id)
                                select new { project.Name, proposal.BusinessNumber, revision.BusinessDate, revision.Revision, revision.Note,
                                    revision.EngineerName, revision.EngineerPhone, revision.DeliveryAddress })
                .SingleOrDefaultAsync(ct);
            if (header is null) return Results.NotFound();
            var lines = await (from line in db.Set<ProposalLine>()
                               where line.RevisionId == revisionId
                               orderby line.Position
                               select new { line.Description, UnitSnapshot = (from material in db.Set<Material>()
                                   join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                                   where material.Id == line.MaterialId && unit.Code == line.UnitSnapshot
                                   select unit.Name).FirstOrDefault() ?? line.UnitSnapshot,
                                   line.RequestedQuantity, line.NormQuantity, line.PriorQuantity, line.RequiredOn, line.VarianceReason })
                .Take(501).ToArrayAsync(ct);
            if (lines.Length > 500) return Results.BadRequest();
            List<object?[]> cells = [["ĐỀ XUẤT MUA HÀNG"], ["Công trình", header.Name], ["Số đề xuất", header.BusinessNumber],
                ["Ngày đề xuất", header.BusinessDate], ["Phiên bản", header.Revision],
                ["Kỹ sư liên hệ", header.EngineerName], ["Số ĐT kỹ sư", header.EngineerPhone], ["Địa chỉ giao hàng", header.DeliveryAddress],
                ["Ghi chú", header.Note],
                ["Nội dung", "Đơn vị", "Số lượng", "Định mức", "Lũy kế", "Ngày cần", "Lý do"]];
            cells.AddRange(lines.Select(line => new object?[] { line.Description, line.UnitSnapshot, line.RequestedQuantity,
                line.NormQuantity, line.PriorQuantity, line.RequiredOn, line.VarianceReason }));
            return Results.File(ProcurementWorkbook.Write([new("Đề xuất", cells)]), ProcurementWorkbook.ContentType, "Chi tiet de xuat.xlsx");
        });
        group.MapGet("/proposals/{id:guid}/revisions/{revisionId:guid}", async (Guid id, Guid revisionId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
            var revision = await (from row in db.Set<ProposalRevision>()
                                  join proposal in scoped on row.ProposalId equals proposal.Id
                                  where proposal.Id == id && row.Id == revisionId
                                  select new { row.Id, row.Revision, row.BusinessDate, row.RecordedAt, row.Note, row.LegacyState, row.Urgent,
                                      row.EngineerName, row.EngineerPhone, row.DeliveryAddress, proposal.Version,
                                      proposal.ProjectId, proposal.BusinessNumber, proposal.OrderNumber, proposal.RevokedAt, proposal.ArchivedAt })
                .SingleOrDefaultAsync(ct);
            if (revision is null) return Results.NotFound();
            var attachments = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.AttachmentRead, ct));
            var canReadDocuments = await attachments.AnyAsync(row => row.Id == id, ct);
            var lines = await (from row in db.Set<ProposalLine>()
                               join tracking in db.Set<PurchaseTracking>() on row.Id equals tracking.ProposalLineId into matches
                               from tracking in matches.DefaultIfEmpty()
                               where row.RevisionId == revisionId
                               orderby row.Position
                               select new { row.Id, row.MaterialId, row.Description, row.RequestedQuantity,
                                   UnitSnapshot = (from material in db.Set<Material>()
                                       join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                                       where material.Id == row.MaterialId && unit.Code == row.UnitSnapshot
                                       select unit.Name).FirstOrDefault() ?? row.UnitSnapshot,
                                   Code = db.Set<Material>().Where(material => material.Id == row.MaterialId).Select(material => material.Code).FirstOrDefault(),
                                   row.NormQuantity, row.PriorQuantity, row.RequiredOn, row.VarianceReason,
                                   Allocations = (from share in db.Set<ProposalLineAllocation>()
                                       join item in db.Set<NormLine>() on share.NormLineId equals item.Id
                                       where share.ProposalLineId == row.Id
                                       orderby item.Position
                                       select new { share.LineKey, share.Quantity, share.NormQuantity, share.PriorQuantity, item.Number,
                                           GroupNumber = db.Set<NormGroup>().Where(step => step.RevisionId == item.RevisionId && step.GroupKey == item.GroupKey)
                                               .Select(step => step.Number).FirstOrDefault(),
                                           GroupName = db.Set<NormGroup>().Where(step => step.RevisionId == item.RevisionId && step.GroupKey == item.GroupKey)
                                               .Select(step => step.Name).FirstOrDefault() }).ToArray(),
                                   RequestedOn = tracking == null ? null : tracking.RequestedOn,
                                   TrackingVersion = tracking == null ? (long?)null : tracking.Version,
                                   OrderedOn = tracking == null ? null : tracking.OrderedOn,
                                   PromisedOn = tracking == null ? null : tracking.PromisedOn,
                                   CommittedOn = tracking == null ? null : tracking.CommittedOn,
                                   DeliveredOn = tracking == null ? null : tracking.DeliveredOn,
                                   QuoteStamped = canReadDocuments && tracking != null ? tracking.QuoteStamped : null,
                                   InvoiceReceived = canReadDocuments && tracking != null ? tracking.InvoiceReceived : null,
                                   Handover = canReadDocuments && tracking != null ? (bool?)tracking.HandedOverAt.HasValue : null,
                                   Cancelled = tracking != null && tracking.LegacyCancelled,
                                   Received = db.Set<ReceiptLine>().Any(receipt => receipt.ProposalLineId == row.Id && receipt.Completes),
                                   ReceivedQuantity = db.Set<ReceiptLine>().Where(receipt => receipt.ProposalLineId == row.Id).Sum(receipt => receipt.Quantity) }).ToArrayAsync(ct);
            var rounds = await db.Set<ApprovalRound>().Where(row => row.ProposalRevisionId == revisionId
                    && (row.Workflow == ProcurementApprovalAccess.ProposalWorkflow || row.Workflow == "legacy_proposal"))
                .OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id).Take(101).ToArrayAsync(ct);
            if (rounds.Length > 100) return Results.BadRequest();
            var roundIds = rounds.Select(row => row.Id).ToArray();
            var steps = await (from step in db.Set<ApprovalStep>()
                               join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                               from decision in matches.DefaultIfEmpty()
                                   where roundIds.Contains(step.RoundId)
                               orderby step.Position
                                   select new { step.RoundId, step.Position, step.RoleSnapshot, step.AssigneeId,
                                   Outcome = decision == null ? null : decision.Outcome, Actor = decision == null ? null : decision.ActorId,
                                   Reason = decision == null ? null : decision.Reason, RecordedAt = decision == null ? null : decision.RecordedAt }).ToArrayAsync(ct);
            var superseded = rounds.Select(row => row.PreviousRoundId).OfType<Guid>().ToHashSet();
            var current = rounds.Where(row => !superseded.Contains(row.Id)).Take(2).ToArray();
            var state = revision.ArchivedAt.HasValue ? "archived" : revision.RevokedAt.HasValue ? "revoked" : revision.LegacyState ?? (current.Length switch
            {
                0 => "draft",
                1 => ProcurementRounds.State(current[0], steps.Where(step => step.RoundId == current[0].Id).Select(step =>
                    new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot, step.Outcome, step.Actor)).ToArray(), ProcurementApprovalAccess.ProposalWorkflow),
                _ => "unresolved"
            });
            var attribution = await db.Set<LegacyProposalAttribution>().SingleOrDefaultAsync(row => row.ProposalRevisionId == revisionId, ct);
            var authorId = attribution?.RequestedById ?? (attribution == null
                ? await db.Set<ProposalRevision>().Where(row => row.ProposalId == id && row.Revision == 1).Select(row => row.RecordedBy).SingleOrDefaultAsync(ct)
                : null);
            var buyerIds = await db.Set<ProposalBuyer>().Where(row => row.ProposalId == id).OrderBy(row => row.Position)
                .Select(row => row.BuyerId).ToArrayAsync(ct);
            var names = await core.Users.Where(row => row.Id == authorId || buyerIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
            var latest = !await db.Set<ProposalRevision>().AnyAsync(row => row.ProposalId == id && row.Revision > revision.Revision, ct)
                && !await db.Set<Proposal>().AnyAsync(row => row.ReplacesProposalId == id, ct);
            async Task<bool> Can(ProcurementAction action) => await access.Proposals(actor, await access.Scope(http.User, action, ct))
                .AnyAsync(row => row.Id == id, ct);
            var mayRevise = latest && state is ("draft" or "rejected" or "closed") && revision.LegacyState is null
                && await Can(ProcurementAction.ProposalWrite);
            var active = latest && state == "approved";
            var mayAssign = active && revision.LegacyState is null && await Can(ProcurementAction.ProposalAssign);
            var mayEvaluate = active && await Can(ProcurementAction.EvaluationWrite);
            var mayDraftEvaluation = mayEvaluate || active && await (await ProcurementControl.DraftQuoteProposals(access, http.User, ct))
                .AnyAsync(row => row.Id == id, ct);
            var mayReadEvaluation = await Can(ProcurementAction.EvaluationRead);
            var mayReadPrice = await Can(ProcurementAction.PriceRead);
            var mayTrack = active && await Can(ProcurementAction.TrackingWrite);
            var mayDeliver = active && await Can(ProcurementAction.DeliveryConfirm);
            var mayWriteDocuments = canReadDocuments && await Can(ProcurementAction.AttachmentWrite);
            var mayUpdateDocuments = mayTrack && mayWriteDocuments;
            var mayHandover = active && mayWriteDocuments && await Can(ProcurementAction.HandoverWrite);
            var mayReceive = active && mayWriteDocuments && revision.LegacyState is null && await access.CanConfirmReceipt(http.User, id, ct);
            var mayLifecycle = latest && revision.LegacyState is null && await Can(ProcurementAction.ProposalArchive);
            var control = await ProcurementControl.Read(db, actor, revisionId, revision.ProjectId,
                mayDraftEvaluation, mayTrack || mayDeliver || mayHandover, mayReadEvaluation, mayReadPrice, ct);
            var mayWithdraw = latest && state == "pending" && revision.LegacyState is null && current.Length == 1
                && current[0].SubmittedBy == actor && !steps.Any(step => step.RoundId == current[0].Id && step.Outcome != null)
                && await Can(ProcurementAction.ProposalWrite);
            var hasNorm = await db.Set<Project>().Where(row => row.Id == revision.ProjectId).Select(row => row.HasNorm).SingleAsync(ct);
            return Results.Ok(new { revision, lines, state,
                mayRevise, mayAssign, mayEvaluate, mayDraftEvaluation, mayReadEvaluation, mayReadPrice, mayTrack, mayDeliver,
                mayUpdateDocuments, mayHandover, mayReceive, mayLifecycle, mayWithdraw, control,
                hasNorm, mayReadDocuments = canReadDocuments,
                orderPapers = canReadDocuments ? await ProcurementSupplierOrders.Evidence(db, [id], ct, withOrders: true) : null,
                businessDate = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime),
                requester = attribution?.RequestedByName ?? (authorId.HasValue ? names.GetValueOrDefault(authorId.Value) : null),
                buyers = buyerIds.Select(buyer => names.GetValueOrDefault(buyer)).OfType<string>(),
                buyerAssignments = mayAssign ? buyerIds.Where(names.ContainsKey).Select(buyer => new { id = buyer, name = names[buyer] }).ToArray() : null,
                rounds = rounds.Select(row => new { row.Id, row.SubmittedAt, row.ClosedAt, row.Version,
                    Steps = steps.Where(step => step.RoundId == row.Id).Select(step => new { step.Position, step.RoleSnapshot, step.Outcome, step.Reason, step.RecordedAt }) }) });
        });

        group.MapGet("/approvals/mine", async (HttpContext http, ProcurementAccess access, ProcurementDbContext db, int? offset, int? limit, CancellationToken ct) =>
        {
            var subject = ProcurementAccess.Subject(http.User)!.Value;
            var scopes = ProcurementApprovalAccess.ProposalSteps.Select(step => step.Action).ToArray();
            var controller = await access.ProjectIds(http.User, scopes[0], ct);
            var site = await access.ProjectIds(http.User, scopes[1], ct);
            var director = await access.ProjectIds(http.User, scopes[2], ct);

            var query = from round in db.Set<ApprovalRound>()
                        join rev in db.Set<ProposalRevision>() on round.ProposalRevisionId equals rev.Id
                        join proposal in db.Set<Proposal>() on rev.ProposalId equals proposal.Id
                        join step in db.Set<ApprovalStep>() on round.Id equals step.RoundId
                        where round.Workflow == ProcurementApprovalAccess.ProposalWorkflow && round.ClosedAt == null
                            && round.SubmittedAt != null && round.SubmittedBy != subject
                            && proposal.ArchivedAt == null && proposal.RevokedAt == null && step.AssigneeId == subject
                            && (step.Position == 0 && controller.Contains(proposal.ProjectId) || step.Position == 1 && site.Contains(proposal.ProjectId)
                                || step.Position == 2 && director.Contains(proposal.ProjectId))
                            && !db.Set<Proposal>().Any(next => next.ReplacesProposalId == proposal.Id)
                            && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Revision > rev.Revision)
                            && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id)
                            && !db.Set<ApprovalDecision>().Any(d => d.StepId == step.Id)
                            && !db.Set<ApprovalStep>().Any(prior => prior.RoundId == round.Id && prior.Position < step.Position
                                && !db.Set<ApprovalDecision>().Any(d => d.StepId == prior.Id && d.Outcome == "approved" && d.ActorId == prior.AssigneeId))
                        select new { ProposalId = proposal.Id, RevisionId = rev.Id, RoundId = round.Id, StepId = step.Id,
                            step.RoleSnapshot, round.Version, round.SubmittedAt };
            var count = await query.CountAsync(ct);
            var items = await query.OrderBy(row => row.SubmittedAt).ThenBy(row => row.StepId)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });

        group.MapGet("/proposals/{id:guid}/revisions/{revisionId:guid}/tracking", async (Guid id, Guid revisionId, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, int? offset, int? limit, CancellationToken ct) =>
        {
            var actor = ProcurementAccess.Subject(http.User)!.Value;
            var scoped = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
            var allowed = await (from revision in db.Set<ProposalRevision>() join proposal in scoped on revision.ProposalId equals proposal.Id
                                 where revision.Id == revisionId && proposal.Id == id select revision.Id).AnyAsync(ct);
            if (!allowed) return Results.NotFound();
            var query = from tracking in db.Set<TrackingEvent>()
                        join line in db.Set<ProposalLine>() on tracking.ProposalLineId equals line.Id
                        where line.RevisionId == revisionId
                        select tracking;
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });

        group.MapGet("/projects/{id:guid}/inventory/{materialId:guid}/movements", async (Guid id, Guid materialId, int? offset,
            int? limit, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Contains(id)) return Results.NotFound();
            var query = db.Set<StockMovement>().Where(row => row.ProjectId == id && row.MaterialId == materialId);
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
    }
}
