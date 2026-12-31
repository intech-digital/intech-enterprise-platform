using System.Data;
using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static partial class ProcurementOperationalReports
{
    internal static void MapOperationalReports(this RouteGroupBuilder group)
    {
        group.MapGet("/overview", ReadOverview);
        group.MapGet("/reports/dashboard", Read);
        group.MapGet("/reports/dashboard/proposals/export", Export);
        group.MapGet("/reports/construction/export", ExportConstruction);
        group.MapGet("/proposals/worklist", ReadWorklist);
    }

    private static Task<IResult> ReadOverview(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        DateOnly? month, DateOnly? fromDate, DateOnly? toDate, Guid? buyerId, string? progress, int? offset,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, TimeProvider time,
        CancellationToken ct) =>
        ReadDashboard(projectId, companyId, unitId, projectType, month, fromDate, toDate, buyerId, progress,
            offset, null, null, null, null, null, null, null, false, null, http, access, db, core, time, ct,
            operationalOverview: true);

    private static Task<IResult> ReadWorklist(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? state, bool? related, string? search, int? offset, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct) =>
        ReadDashboard(projectId, companyId, unitId, projectType, null, null, null, null, null,
            offset, null, true, null, related == true ? "open-mine" : "open", null, null, search,
            false, null, http, access, db, core, time, ct, proposalWorklist: true, worklistState: state);

    private static Task<IResult> Read(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, DateOnly? month, DateOnly? fromDate, DateOnly? toDate, Guid? buyerId, string? progress,
        int? offset, int? limit, bool? timelineOnly, string? timelineStatus, string? timelineView, bool? construction, bool? documentControl,
        string? search, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct) =>
        ReadDashboard(projectId, companyId, unitId, projectType, month, fromDate, toDate, buyerId, progress,
            offset, limit, timelineOnly, timelineStatus, timelineView, construction, documentControl, search,
            exportConstruction: false, urgentAuthorId: null, http, access, db, core, time, ct);

    private static Task<IResult> ExportConstruction(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        DateOnly? fromDate, DateOnly? toDate, Guid? urgentAuthorId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct) =>
        ReadDashboard(projectId, companyId, unitId, projectType, month: null, fromDate, toDate, buyerId: null, progress: null,
            offset: null, limit: null, timelineOnly: null, timelineStatus: null, timelineView: null, construction: true, documentControl: null, search: null,
            exportConstruction: true, urgentAuthorId, http, access, db, core, time, ct);

    private static async Task<IResult> ReadDashboard(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        DateOnly? month, DateOnly? fromDate, DateOnly? toDate, Guid? buyerId, string? progress,
        int? offset, int? limit, bool? timelineOnly, string? timelineStatus, string? timelineView, bool? construction, bool? documentControl,
        string? search, bool exportConstruction, Guid? urgentAuthorId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, TimeProvider time, CancellationToken ct,
        bool proposalWorklist = false, string? worklistState = null, bool operationalOverview = false)
    {
        if (fromDate > toDate || progress is not (null or "empty" or "done" or "late" or "risk" or "open")) return Results.BadRequest();
        if (timelineStatus is not (null or "OnTime" or "Risk" or "Late") || timelineView is not (null or "mine" or "open" or "open-mine" or "receive" or "done" or "all")
            || search?.Length > 120) return Results.BadRequest();
        if (worklistState is not (null or "late" or "rejected" or "pending" or "risk" or "active")) return Results.BadRequest();
        var proposalScope = await access.Scope(http.User, ProcurementAction.ProposalRead, ct);
        var reportIds = proposalWorklist || operationalOverview ? proposalScope.Select(scope => scope.ProjectId).Distinct().ToArray()
            : await access.ProjectIds(http.User, documentControl == true ? ProcurementAction.AttachmentRead : ProcurementAction.ReportRead, ct);
        if (exportConstruction)
            reportIds = reportIds.Intersect(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).ToArray();
        if (reportIds.Length == 0) return Results.Forbid();
        if (projectId.HasValue && !reportIds.Contains(projectId.Value)) return Results.NotFound();
        if (projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var projects = await db.Set<Project>().Where(row => reportIds.Contains(row.Id) && row.ArchivedAt == null
            && (!projectId.HasValue || row.Id == projectId.Value) && (!companyId.HasValue || row.CompanyId == companyId.Value)
            && (!unitId.HasValue || row.BusinessUnitId == unitId.Value) && (projectType == null || row.ProjectType == projectType)).ToArrayAsync(ct);
        reportIds = projects.Select(row => row.Id).ToArray();
        if (projectId.HasValue && reportIds.Length == 0) return Results.NotFound();
        var priceIds = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Intersect(reportIds).ToHashSet();
        var contractIds = (await access.ProjectIds(http.User, ProcurementAction.ContractValueRead, ct)).Intersect(reportIds).ToHashSet();
        var documentIds = (await access.ProjectIds(http.User, ProcurementAction.AttachmentRead, ct)).Intersect(reportIds).ToHashSet();
        var inventoryIds = (await access.ProjectIds(http.User, ProcurementAction.InventoryRead, ct)).Intersect(reportIds)
            .Where(id => !projectId.HasValue || id == projectId.Value).ToArray();
        var quoteScope = await access.Scope(http.User, ProcurementAction.EvaluationRead, ct);
        var alertProjects = (await access.ProjectIds(http.User, ProcurementAction.NotificationRead, ct)).ToHashSet();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var now = time.GetUtcNow();
        var today = LocalDay(now)!.Value;

        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var scoped = VisibleProposals(db, access.Proposals(actor, proposalScope), reportIds, projectId, fromDate, toDate, buyerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            var people = proposalWorklist ? await core.Users.Where(user => user.DisplayName.ToLower().Contains(term))
                .Select(user => user.Id).ToArrayAsync(ct) : [];
            scoped = scoped.Where(row => row.ProjectName.ToLower().Contains(term) || row.ProjectCode.ToLower().Contains(term)
                || row.Number != null && row.Number.ToLower().Contains(term)
                || proposalWorklist && (row.AuthorName != null && row.AuthorName.ToLower().Contains(term)
                    || row.Author.HasValue && people.Contains(row.Author.Value)
                    || db.Set<ProposalBuyer>().Any(buyer => buyer.ProposalId == row.Id && people.Contains(buyer.BuyerId))));
        }
        var proposals = await scoped.Take(5001).ToArrayAsync(ct);
        if (proposals.Length > 5000) return Limit();
        var states = await States(db, proposals, ct);
        var workflow = proposals.GroupBy(row => states[row.RevisionId].Status).Select(rows => new { status = rows.Key, count = rows.Count() })
            .OrderBy(row => row.status).ToArray();

        var approved = proposals.Where(row => states[row.RevisionId].Status == "approved").ToArray();
        var timeline = proposals.Where(row => states[row.RevisionId].Status is "approved" or "pending" or "rejected").ToArray();
        var approvedRevisions = approved.Select(row => row.RevisionId).ToArray();
        var timelineRevisions = timeline.Select(row => row.RevisionId).ToArray();
        var approvedIds = approved.Select(row => row.Id).ToArray();
        var relevantForAssignment = proposalWorklist ? proposals.Select(row => row.Id).ToArray() : approvedIds;
        var assigned = (await db.Set<ProposalBuyer>().Where(row => row.BuyerId == actor && relevantForAssignment.Contains(row.ProposalId))
            .Select(row => row.ProposalId).ToArrayAsync(ct)).ToHashSet();
        var alertsVisible = approved.Where(row => alertProjects.Contains(row.ProjectId) || assigned.Contains(row.Id)).Select(row => row.Id).ToHashSet();
        var assignmentDates = await db.Set<CommandReceipt>().Where(row => row.Action == ProcurementProposalCommands.AssignAction
                && alertsVisible.Contains(row.TargetId) && row.ResultId == row.TargetId)
            .GroupBy(row => row.TargetId).Select(rows => new { Id = rows.Key, At = (DateTimeOffset?)rows.Max(row => row.RecordedAt) })
            .ToDictionaryAsync(row => row.Id, row => row.At, ct);
        var lines = await (from line in db.Set<ProposalLine>()
                           join tracking in db.Set<PurchaseTracking>() on line.Id equals tracking.ProposalLineId into matches
                           from tracking in matches.DefaultIfEmpty()
                           where timelineRevisions.Contains(line.RevisionId) && (tracking == null || !tracking.LegacyCancelled)
                           select new TrackingLine(line.Id, line.RevisionId, line.MaterialId, line.RequestedQuantity, line.NormQuantity,
                               line.PriorQuantity, line.VarianceReason, line.RequiredOn, (tracking == null ? null : tracking.RequestedOn) ?? line.RequiredOn,
                               tracking == null ? null : tracking.OrderedOn, tracking == null ? null : tracking.PromisedOn,
                               tracking == null ? null : tracking.CommittedOn, tracking == null ? null : tracking.DeliveredOn,
                               tracking != null && tracking.QuoteStamped == true, tracking != null && tracking.InvoiceReceived == true,
                               tracking != null && tracking.HandedOverAt.HasValue,
                               db.Set<ReceiptLine>().Any(receipt => receipt.ProposalLineId == line.Id && receipt.Completes), false)).Take(50001).ToArrayAsync(ct);
        if (lines.Length > 50000) return Limit();
        if (documentControl == true)
            return await DocumentCoverage(http, access, db, core, projects, approved, lines, access.Proposals(actor, quoteScope), ct);
        // The checklist of the supplier order decides for every line of that order.
        var papers = await ProcurementSupplierOrders.Evidence(db, timeline.Select(row => row.Id).ToArray(), ct);
        if (papers.Quotation.Count + papers.Invoice.Count + papers.Handover.Count + papers.Others.Count > 0)
            lines = lines.Select(line => line with { QuoteStamped = line.QuoteStamped || papers.Quotation.Contains(line.Id),
                InvoiceReceived = line.InvoiceReceived || papers.Invoice.Contains(line.Id), HandedOver = line.HandedOver || papers.Handover.Contains(line.Id),
                OtherPapers = papers.Others.Contains(line.Id) }).ToArray();
        var approvedIdsByRevision = approvedRevisions.ToHashSet();
        var activeLines = lines.Where(line => approvedIdsByRevision.Contains(line.RevisionId)).ToArray();
        var byOrder = lines.ToLookup(line => line.RevisionId);
        var timelineOrders = timeline.Where(row => byOrder[row.RevisionId].Any()).ToArray();
        var readableQuotes = access.Proposals(actor, quoteScope);
        var timelineRows = await TimelineStatuses(db, timelineOrders, byOrder, states, readableQuotes, actor, today, now, ct);
        if (timelineOnly == true)
        {
            string WorklistState(ProposalRow row) => states[row.RevisionId].Status switch
            {
                "rejected" => "rejected", "pending" => "pending",
                _ => timelineRows[row.Id].Status switch { TimelineStatus.Late => "late", TimelineStatus.Risk => "risk", _ => "active" }
            };
            var relevant = timelineOrders.Where(row => timelineStatus == null || timelineRows[row.Id].Status.ToString() == timelineStatus)
                .Where(row => timelineView switch
                {
                    "mine" => timelineRows[row.Id].Mine,
                    "open" => timelineRows[row.Id].Stage != TimelineStage.Complete,
                    "open-mine" => (timelineRows[row.Id].Mine || proposalWorklist && (row.Author == actor || row.Creator == actor || assigned.Contains(row.Id)))
                        && timelineRows[row.Id].Stage != TimelineStage.Complete,
                    "receive" => byOrder[row.RevisionId].Any(line => line.DeliveredOn.HasValue && !line.Received),
                    "done" => timelineRows[row.Id].Stage == TimelineStage.Complete,
                    _ => true
                })
                .OrderByDescending(row => timelineRows[row.Id].Status)
                .ThenBy(row => timelineRows[row.Id].Stage)
                .ThenByDescending(row => row.BusinessDate).ThenBy(row => row.Id).ToArray();
            var counts = proposalWorklist ? relevant.GroupBy(WorklistState).Select(group => new { state = group.Key, count = group.Count() }).ToArray() : [];
            if (worklistState is not null) relevant = relevant.Where(row => WorklistState(row) == worklistState).ToArray();
            var page = relevant.Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArray();
            var orderIds = page.Select(row => row.Id).ToArray();
            var buyers = await db.Set<ProposalBuyer>().Where(row => orderIds.Contains(row.ProposalId)).OrderBy(row => row.Position).ToArrayAsync(ct);
            var users = page.Select(row => row.Author).OfType<Guid>().Concat(buyers.Select(row => row.BuyerId)).Distinct().ToArray();
            var names = await core.Users.Where(row => users.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
            return Results.Ok(new { asOf = today, count = relevant.Length, worklistCounts = counts,
                statusCounts = relevant.GroupBy(row => timelineRows[row.Id].Status).Select(group => new { status = group.Key.ToString(), count = group.Count() }),
                items = page.Select(row => new
                {
                    row.Id, row.ProjectId, row.ProjectName, row.ProjectCode, row.RevisionId, row.Number, row.BusinessDate,
                    row.EngineerName, row.EngineerPhone, row.DeliveryAddress,
                    author = row.AuthorName ?? (row.Author.HasValue ? names.GetValueOrDefault(row.Author.Value) : null),
                    buyers = buyers.Where(buyer => buyer.ProposalId == row.Id).Select(buyer => names.GetValueOrDefault(buyer.BuyerId)),
                    workflow = states[row.RevisionId].Status,
                    Status = timelineRows[row.Id].Status.ToString(), Stage = timelineRows[row.Id].Stage.ToString(),
                    LineCount = byOrder[row.RevisionId].Count(),
                    DeliveredCount = byOrder[row.RevisionId].Count(line => line.DeliveredOn.HasValue),
                    OverdueCount = byOrder[row.RevisionId].Count(line => !line.DeliveredOn.HasValue && line.NeededOn < today),
                    NeededOn = byOrder[row.RevisionId].Where(line => !line.DeliveredOn.HasValue).Min(line => line.NeededOn)
                }) });
        }
        var orders = approved.Select(proposal => Progress(proposal, byOrder[proposal.RevisionId], today,
            alertsVisible.Contains(proposal.Id), assignmentDates.GetValueOrDefault(proposal.Id), states[proposal.RevisionId].ClosedAt)).ToArray();
        var fulfillment = orders.GroupBy(row => row.Status).Select(rows => new { status = rows.Key, count = rows.Count(),
            lines = rows.Sum(row => row.Lines), delivered = rows.Sum(row => row.Delivered), overdue = rows.Sum(row => row.Overdue),
            risk = rows.Sum(row => row.Risk), unconfirmed = rows.Sum(row => row.Unconfirmed),
            stale = rows.Any(row => row.Stale.HasValue) ? rows.Sum(row => row.Stale) : null }).OrderBy(row => row.status).ToArray();
        var filtered = orders.Where(row => progress == null || row.Status == progress).ToArray();
        var items = filtered.OrderBy(row => Severity(row.Status)).ThenByDescending(row => row.BusinessDate).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArray();
        var available = inventoryIds.Length == 0 ? (int?)null : await (
            from item in db.Set<ProjectMaterial>() join project in db.Set<Project>() on item.ProjectId equals project.Id
            where inventoryIds.Contains(item.ProjectId) && project.HasNorm == true && item.IsAvailableFromStock == true select item.ProjectId).CountAsync(ct);
        var summary = await Summarize(db, core, projects, approved, activeLines,
            timelineOrders, byOrder, orders, priceIds, contractIds, documentIds, readableQuotes, timelineRows, construction == true, today, month ?? today, ct);
        if (summary is null) return Limit();
        if (exportConstruction && summary.Construction is { } report)
            return ConstructionWorkbook(report, today, fromDate, toDate, urgentAuthorId);
        var work = operationalOverview ? new
        {
            active = timelineOrders.Count(row => states[row.RevisionId].Status != "rejected"
                && timelineRows[row.Id].Stage != TimelineStage.Complete),
            assigned = orders.Count(row => assigned.Contains(row.Id) && row.Status != "done"),
            rejected = proposals.Count(row => states[row.RevisionId].Status == "rejected"),
            late = orders.Count(row => row.Overdue > 0)
        } : null;
        return Results.Ok(new { asOf = today, workflow, fulfillment, available, count = filtered.Length, items, summary = summary.Dashboard, work });
    }

    private static ReportOrder Progress(ProposalRow order, IEnumerable<TrackingLine> source, DateOnly today,
        bool canReadAlert, DateTimeOffset? assignedAt, DateTimeOffset? approvedAt)
    {
        var lines = source.ToArray();
        var delivered = lines.Count(line => line.DeliveredOn.HasValue);
        var late = lines.Count(line => !line.DeliveredOn.HasValue && line.NeededOn < today);
        var risk = lines.Count(line => !line.DeliveredOn.HasValue &&
            (line.NeededOn >= today && (line.PromisedOn > line.NeededOn || !line.OrderedOn.HasValue && line.NeededOn <= today.AddDays(3))
                || (line.PromisedOn ?? today) > line.CommittedOn));
        var unconfirmed = lines.Count(line => line.DeliveredOn.HasValue && !line.Received);
        var start = new[] { order.BusinessDate, LocalDay(assignedAt), LocalDay(approvedAt) }.Max() ?? LocalDay(order.RecordedAt);
        int? stale = canReadAlert && start.HasValue
            ? lines.Count(line => start <= today.AddDays(-2) && !line.DeliveredOn.HasValue && (!line.CommittedOn.HasValue || !line.PromisedOn.HasValue))
            : null;
        var status = lines.Length == 0 ? "empty" : delivered == lines.Length ? "done" : late > 0 ? "late" : risk > 0 ? "risk" : "open";
        return new ReportOrder(order.Id, order.ProjectId, order.RevisionId, order.Number, order.BusinessDate, lines.Length, delivered, late, risk, unconfirmed, stale, status);
    }

    private static IResult ConstructionWorkbook(ConstructionSummary report, DateOnly today, DateOnly? fromDate, DateOnly? toDate, Guid? urgentAuthorId)
    {
        var urgent = report.Orders.Where(row => !urgentAuthorId.HasValue || row.AuthorId == urgentAuthorId).ToArray();
        if (report.Groups.Length > 2000 || urgent.Length > 2000) return Limit();
        List<object?[]> summary = [["BÁO CÁO THI CÔNG", today], ["Từ ngày", fromDate, "Đến ngày", toDate], [],
            ["Đơn đề xuất", "Đơn gấp / sát ngày", "Đặt trước TB (ngày)", "Chi phí thất thoát (đ)", "Chưa xác nhận nhận hàng"],
            [report.Count, report.Urgent, report.AverageLead, report.Loss, report.AwaitingReceipt]];
        List<object?[]> people = [["Người đề xuất", "Dự án", "Số đơn", "Đơn gấp", "Tỷ lệ gấp (%)", "Sát ngày (0–3 ngày)",
            "Đề xuất sau ngày cần", "Đặt trước TB (ngày)", "Vượt / ngoài ĐM", "Chi phí thất thoát (đ)", "Chưa xác nhận", "Đánh giá"]];
        people.AddRange(report.Groups.Select(row => new object?[] { row.Author, string.Join(", ", row.Projects), row.Count,
            row.Urgent, row.Rate * 100, row.Near, row.Late, row.AverageLead, row.Outside, row.Loss, row.AwaitingReceipt, row.Grade }));
        List<object?[]> orders = [["Đề xuất", "Dự án", "Người đề xuất", "Ngày đề xuất", "Ngày cần", "Đặt trước (ngày)", "Ưu tiên", "Đang ở khâu"]];
        orders.AddRange(urgent.Select(row => new object?[] { row.Number, row.Project, row.Author, row.Date, row.NeededOn, row.Lead,
            row.ExplicitlyUrgent ? "Cao" : "Thường", ConstructionStage(row.Stage) }));
        List<object?[]> months = [["Tháng", "Đơn đề xuất", "Đơn gấp / sát ngày"]];
        months.AddRange(report.Months.Select(row => new object?[] { row.Month, row.Count, row.Urgent }));
        return Results.File(ProcurementWorkbook.Write([new("Tổng hợp", summary), new("Người đề xuất", people), new("Đơn gấp", orders), new("Theo tháng", months)]),
            ProcurementWorkbook.ContentType, "Bao cao thi cong.xlsx");
    }

    private static string ConstructionStage(string value) => value switch
    {
        nameof(TimelineStage.SignProposal) => "Trình ký đề xuất",
        nameof(TimelineStage.Resubmit) => "Sửa và trình lại",
        nameof(TimelineStage.AssignBuyer) => "Phân công mua hàng",
        nameof(TimelineStage.CompareSuppliers) => "Hỏi giá, so sánh NCC",
        nameof(TimelineStage.ApprovePrices) => "Ký duyệt giá",
        nameof(TimelineStage.PlaceOrder) => "Đặt hàng",
        nameof(TimelineStage.AwaitDelivery) => "Chờ giao hàng",
        nameof(TimelineStage.ConfirmReceipt) => "Xác nhận nhận hàng",
        nameof(TimelineStage.Complete) => "Hoàn thành",
        _ => value
    };

    private static async Task<IResult> Export(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, DateOnly? fromDate, DateOnly? toDate, Guid? buyerId,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (fromDate > toDate) return Results.BadRequest();
        var reports = (await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct))
            .Intersect(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).ToArray();
        if (reports.Length == 0) return Results.Forbid();
        if (projectId.HasValue && !reports.Contains(projectId.Value)) return Results.NotFound();
        if (projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        reports = await db.Set<Project>().Where(row => reports.Contains(row.Id) && row.ArchivedAt == null
            && (!companyId.HasValue || row.CompanyId == companyId.Value) && (!unitId.HasValue || row.BusinessUnitId == unitId.Value)
            && (projectType == null || row.ProjectType == projectType)).Select(row => row.Id).ToArrayAsync(ct);
        if (projectId.HasValue && !reports.Contains(projectId.Value)) return Results.NotFound();
        var scope = await access.Scope(http.User, ProcurementAction.ProposalRead, ct);
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await VisibleProposals(db, access.Proposals(actor, scope), reports, projectId, fromDate, toDate, buyerId)
            .OrderByDescending(row => row.BusinessDate).ThenBy(row => row.Id).Take(2001).ToArrayAsync(ct);
        if (rows.Length > 2000) return Limit();
        var states = await States(db, rows, ct);
        List<object?[]> cells = [["DANH SÁCH ĐỀ XUẤT"], [], ["Dự án", "Số ĐX", "Ngày ĐX", "Trạng thái"]];
        cells.AddRange(rows.Select(row => new object?[] { row.ProjectName, row.Number, row.BusinessDate, states[row.RevisionId].Status }));
        return Results.File(ProcurementWorkbook.Write([new("Đề xuất", cells)]), ProcurementWorkbook.ContentType, "Danh sach de xuat.xlsx");
    }

    internal static IQueryable<ProposalRow> VisibleProposals(ProcurementDbContext db, IQueryable<Proposal> scoped, Guid[] reportIds,
        Guid? projectId, DateOnly? fromDate, DateOnly? toDate, Guid? buyerId)
    {
        var revisions = db.Set<ProposalRevision>();
        return from proposal in scoped
               join project in db.Set<Project>() on proposal.ProjectId equals project.Id
               join revision in revisions on proposal.Id equals revision.ProposalId
               join legacy in db.Set<LegacyProposalAttribution>() on revision.Id equals legacy.ProposalRevisionId into attributions
               from legacy in attributions.DefaultIfEmpty()
               where reportIds.Contains(project.Id) && (!projectId.HasValue || projectId == project.Id)
                   && (!fromDate.HasValue || revision.BusinessDate >= fromDate) && (!toDate.HasValue || revision.BusinessDate <= toDate)
                   && (!buyerId.HasValue || db.Set<ProposalBuyer>().Any(row => row.ProposalId == proposal.Id && row.BuyerId == buyerId))
                   && proposal.ArchivedAt == null && !db.Set<Proposal>().Any(next => next.ReplacesProposalId == proposal.Id)
                   && !revisions.Any(next => next.ProposalId == proposal.Id && next.Revision > revision.Revision)
               select new ProposalRow
               {
                   Id = proposal.Id, ProjectId = project.Id, ProjectName = project.Name, ProjectCode = project.Code, Number = proposal.BusinessNumber,
                   RevisionId = revision.Id, BusinessDate = revision.BusinessDate, RecordedAt = revision.RecordedAt, Revoked = proposal.RevokedAt.HasValue,
                   Urgent = revision.Urgent, LegacyState = revision.LegacyState,
                   EngineerName = revision.EngineerName, EngineerPhone = revision.EngineerPhone, DeliveryAddress = revision.DeliveryAddress,
                   AuthorName = legacy == null ? null : legacy.RequestedByName,
                   Author = legacy == null ? revisions.Where(first => first.ProposalId == proposal.Id && first.Revision == 1)
                       .Select(first => first.RecordedBy).FirstOrDefault() : legacy.RequestedById,
                   Creator = legacy == null ? null : legacy.CreatedById
               };
    }

    internal static async Task<Dictionary<Guid, WorkflowState>> States(ProcurementDbContext db, ProposalRow[] proposals, CancellationToken ct)
    {
        var revisions = proposals.Where(row => !row.Revoked).Select(row => row.RevisionId).ToArray();
        var rounds = db.Set<ApprovalRound>();
        var workflow = ProcurementApprovalAccess.ProposalWorkflow;
        var current = await rounds.Where(round => round.ProposalRevisionId.HasValue && revisions.Contains(round.ProposalRevisionId.Value)
                && (round.Workflow == workflow || round.Workflow == "legacy_proposal")
                && !rounds.Any(next => next.PreviousRoundId == round.Id && next.Workflow == round.Workflow))
            .ToArrayAsync(ct);
        var ids = current.Select(round => round.Id).ToArray();
        var steps = await (from step in db.Set<ApprovalStep>()
                           join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                           from decision in matches.DefaultIfEmpty()
                           where ids.Contains(step.RoundId)
                           orderby step.Position
                           select new { step.RoundId, At = decision == null ? null : decision.RecordedAt, Value = new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot,
                               decision == null ? null : decision.Outcome, decision == null ? null : decision.ActorId) }).ToArrayAsync(ct);
        var byRevision = current.ToLookup(round => round.ProposalRevisionId);
        var byRound = steps.ToLookup(step => step.RoundId);
        return proposals.ToDictionary(row => row.RevisionId, row =>
        {
            if (row.Revoked) return new WorkflowState("revoked", null, null);
            var candidates = byRevision[row.RevisionId].Take(2).ToArray();
            return candidates.Length switch
            {
                0 => new WorkflowState(row.LegacyState ?? "draft", null, null),
                1 => Resolve(candidates[0], row),
                _ => new WorkflowState("unresolved", null, null)
            };
        });

        WorkflowState Resolve(ApprovalRound round, ProposalRow row)
        {
            var history = byRound[round.Id].ToArray();
            var status = round.Workflow == "legacy_proposal" ? row.LegacyState ?? "unresolved"
                : ProcurementRounds.State(round, history.Select(step => step.Value).ToArray(), workflow);
            return new(status, round.ClosedAt, history.Select(step => step.At).Append(round.SubmittedAt).Append(round.ClosedAt).Max(),
                status == "pending" ? history.FirstOrDefault(step => step.Value.Outcome == null)?.Value.AssigneeId : null);
        }
    }

    private static int Severity(string status) => status switch { "late" => 0, "risk" => 1, "open" => 2, "done" => 3, _ => 4 };
    private static DateOnly? LocalDay(DateTimeOffset? time) => time.HasValue ? DateOnly.FromDateTime(time.Value.ToOffset(TimeSpan.FromHours(7)).DateTime) : null;
    private static IResult Limit() => Results.BadRequest(new { code = "report_period_or_scope_too_large" });

    internal sealed class ProposalRow
    {
        public Guid Id { get; init; }
        public Guid ProjectId { get; init; }
        public required string ProjectName { get; init; }
        public string ProjectCode { get; init; } = "";
        public Guid RevisionId { get; init; }
        public string? Number { get; init; }
        public DateOnly? BusinessDate { get; init; }
        public DateTimeOffset? RecordedAt { get; init; }
        public bool Revoked { get; init; }
        public bool? Urgent { get; init; }
        public string? LegacyState { get; init; }
        public string? EngineerName { get; init; }
        public string? EngineerPhone { get; init; }
        public string? DeliveryAddress { get; init; }
        public Guid? Author { get; init; }
        public string? AuthorName { get; init; }
        public Guid? Creator { get; init; }
    }

    private sealed record TrackingLine(Guid Id, Guid RevisionId, Guid? MaterialId, decimal? Quantity, decimal? NormQuantity, decimal? PriorQuantity, string? VarianceReason,
        DateOnly? OriginalNeed, DateOnly? NeededOn, DateOnly? OrderedOn, DateOnly? PromisedOn,
        DateOnly? CommittedOn, DateOnly? DeliveredOn, bool QuoteStamped, bool InvoiceReceived, bool HandedOver, bool Received, bool OtherPapers);
    private sealed record ReportOrder(Guid Id, Guid ProjectId, Guid RevisionId, string? Number, DateOnly? BusinessDate,
        int Lines, int Delivered, int Overdue, int Risk, int Unconfirmed, int? Stale, string Status);
    internal sealed record WorkflowState(string Status, DateTimeOffset? ClosedAt, DateTimeOffset? LastActivity, Guid? NextAssignee = null);
}
