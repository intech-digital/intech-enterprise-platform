using System.Globalization;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementPaymentControlReport
{
    internal static void MapPaymentControlReport(this RouteGroupBuilder group)
    {
        group.MapGet("/reports/payment-control", (Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, Guid? supplierId, string? status, string? search, int? offset, int? limit,
            HttpContext http, ProcurementAccess access, ProcurementDbContext db, TimeProvider time, CancellationToken ct) =>
            Read(projectId, companyId, unitId, projectType, supplierId, status, search, offset, limit, false, http, access, db, time, ct));
        group.MapGet("/reports/payment-control/export", (Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, TimeProvider time, CancellationToken ct) =>
            Read(projectId, companyId, unitId, projectType, null, null, null, null, null, true, http, access, db, time, ct));
    }

    private static async Task<IResult> Read(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, Guid? supplierId,
        string? status, string? search, int? offset, int? limit, bool export,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (search?.Length > 120 || status is not (null or "all" or "open" or "overdue" or "soon" or "paid")
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh"))
            return Results.BadRequest();

        var projects = (await access.ProjectIds(http.User, ProcurementAction.PaymentRead, ct))
            .Intersect(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct))
            .Intersect(await access.ProjectIds(http.User, ProcurementAction.ReportRead, ct)).ToArray();
        if (export) projects = projects.Intersect(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).ToArray();
        if (projects.Length == 0) return Results.Forbid();
        if (projectId.HasValue && !projects.Contains(projectId.Value)) return Results.NotFound();
        await using var exportSnapshot = export ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct) : null;

        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        var nextWeek = today.AddDays(7);
        var steps = db.Set<ApprovalStep>();
        var decisions = db.Set<ApprovalDecision>();
        var rounds = db.Set<ApprovalRound>();
        var effective = rounds.Where(round => round.Workflow == ProcurementRounds.Evaluation && round.EvaluationRevisionId.HasValue
            && round.SubmittedBy.HasValue && round.SubmittedAt.HasValue && round.ClosedAt.HasValue
            && !rounds.Any(next => next.PreviousRoundId == round.Id && next.Workflow == round.Workflow)
            && steps.Any(step => step.RoundId == round.Id)
            && !steps.Any(step => step.RoundId == round.Id && (!step.AssigneeId.HasValue
                || !decisions.Any(decision => decision.StepId == step.Id && decision.Outcome == "approved" && decision.ActorId == step.AssigneeId))));

        var revisions = db.Set<EvaluationRevision>();
        var quotes = db.Set<SupplierQuote>();
        var lines = db.Set<PaymentEntry>();
        var query = from revision in revisions
                    join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                    join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                    join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                    join quote in quotes on revision.Id equals quote.EvaluationRevisionId
                    join approval in effective on revision.Id equals approval.EvaluationRevisionId
                    where projects.Contains(project.Id) && (!projectId.HasValue || projectId == project.Id)
                        && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                        && (projectType == null || project.ProjectType == projectType)
                        && proposal.RevokedAt == null && proposal.ArchivedAt == null
                        && revision.ProposalId == evaluation.ProposalId
                        && quote.Selected && quote.Currency == "VND" && quote.Total != null && quote.SupplierId.HasValue
                        && !quotes.Any(other => other.EvaluationRevisionId == revision.Id && other.Selected && other.Id != quote.Id)
                        && !revisions.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                        && !db.Set<ProposalRevision>().Any(current => current.ProposalId == proposal.Id && current.Id != revision.ProposalRevisionId
                            && !db.Set<ProposalRevision>().Any(next => next.ProposalId == proposal.Id && next.Revision > current.Revision))
                        && !rounds.Any(other => other.Workflow == approval.Workflow && other.EvaluationRevisionId == revision.Id
                            && other.Id != approval.Id && !rounds.Any(next => next.PreviousRoundId == other.Id && next.Workflow == other.Workflow))
                    let paid = lines.Where(line => line.EvaluationRevisionId == revision.Id).Sum(line => line.Amount)
                    let remaining = decimal.Floor(quote.Total!.Value - paid + 0.5m)
                    let due = db.Set<PaymentSchedule>().Where(row => row.EvaluationId == revision.EvaluationId).Select(row => row.DueOn).SingleOrDefault()
                    select new
                    {
                        RevisionId = revision.Id, ProjectId = project.Id, ProjectCode = project.Code, ProjectName = project.Name,
                        ProposalNumber = proposal.BusinessNumber, EvaluationNumber = evaluation.BusinessNumber,
                        SupplierId = quote.SupplierId!.Value, Supplier = quote.SupplierSnapshot, Total = quote.Total!.Value, Paid = paid,
                        Remaining = remaining, Due = due, ApprovedAt = approval.ClosedAt!.Value,
                        Terms = quote.TermsSnapshot,
                        EntryCount = lines.Count(line => line.EvaluationRevisionId == revision.Id),
                        Status = remaining <= 0 ? "paid" : due < today ? "overdue" : due <= nextWeek ? "soon" : "open",
                        Legacy = false
                    };

        var legacyBase = from evidence in db.Set<LegacyEvaluationEvidence>()
                         join revision in revisions on evidence.EvaluationRevisionId equals revision.Id
                         join evaluation in db.Set<Evaluation>() on revision.EvaluationId equals evaluation.Id
                         join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                         join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                         where evidence.State == "approved" && projects.Contains(project.Id)
                             && (!projectId.HasValue || projectId == project.Id)
                             && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                             && (projectType == null || project.ProjectType == projectType)
                             && proposal.RevokedAt == null && proposal.ArchivedAt == null
                             && !effective.Any(round => round.EvaluationRevisionId == revision.Id)
                             && !revisions.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                         select new { evidence, revision, evaluation, proposal, project };
        var legacyOrders = from row in legacyBase
                           join quote in quotes on row.evidence.SelectedQuoteId equals quote.Id
                           where quote.EvaluationRevisionId == row.revision.Id && quote.Selected && quote.Currency == "VND"
                               && quote.SupplierId.HasValue && row.evidence.ApprovedAt.HasValue && row.evidence.DocumentedTotal.HasValue
                               && row.evidence.DocumentedPaid.HasValue && row.evidence.LedgerEntryCount.HasValue
                           let remaining = decimal.Floor(row.evidence.DocumentedTotal!.Value - row.evidence.DocumentedPaid!.Value + 0.5m)
                           let due = row.evidence.DueOn
                           select new
                           {
                               RevisionId = row.revision.Id, ProjectId = row.project.Id, ProjectCode = row.project.Code, ProjectName = row.project.Name,
                               ProposalNumber = row.proposal.BusinessNumber, EvaluationNumber = row.evaluation.BusinessNumber,
                               SupplierId = quote.SupplierId!.Value, Supplier = quote.SupplierSnapshot, Total = row.evidence.DocumentedTotal!.Value,
                               Paid = row.evidence.DocumentedPaid!.Value, Remaining = remaining, Due = due,
                               ApprovedAt = row.evidence.ApprovedAt!.Value, Terms = quote.TermsSnapshot, EntryCount = row.evidence.LedgerEntryCount!.Value,
                               Status = remaining <= 0 ? "paid" : due < today ? "overdue" : due <= nextWeek ? "soon" : "open", Legacy = true
                           };
        var legacyUnderReview = await legacyBase.CountAsync(row => !legacyOrders.Any(order => order.RevisionId == row.revision.Id), ct);
        query = query.Concat(legacyOrders);

        if (export)
        {
            var orders = await query.OrderBy(row => row.Supplier).ThenByDescending(row => row.ApprovedAt).ThenBy(row => row.RevisionId)
                .Take(2001).Select(row => new ExportOrder(row.RevisionId, row.ProjectName, row.ProjectCode, row.ProposalNumber,
                    row.EvaluationNumber, row.SupplierId, row.Supplier, row.ApprovedAt, row.Total, row.Paid, row.Remaining, row.Due, row.Status, row.Terms, row.Legacy)).ToArrayAsync(ct);
            return await Export(orders, db, today, ct);
        }

        var totals = await query.GroupBy(row => 1).Select(rows => new PaymentControlTotals(rows.Count(),
            rows.Select(row => row.SupplierId).Distinct().Count(), rows.Sum(row => row.Total), rows.Sum(row => row.Paid),
            rows.Where(row => row.Remaining > 0).Sum(row => row.Remaining), rows.Sum(row => row.EntryCount),
            rows.Count(row => row.Status == "overdue"), rows.Where(row => row.Status == "overdue").Sum(row => row.Remaining)))
            .SingleOrDefaultAsync(ct) ?? new PaymentControlTotals(0, 0, 0, 0, 0, 0, 0, 0);

        if (supplierId.HasValue) query = query.Where(row => row.SupplierId == supplierId.Value);
        if (status == "open") query = query.Where(row => row.Remaining > 0);
        else if (status != null && status != "all") query = query.Where(row => row.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var token = search.Trim().ToLowerInvariant();
            query = query.Where(row => row.Supplier.ToLower().Contains(token) || row.ProjectName.ToLower().Contains(token)
                || row.ProjectCode.ToLower().Contains(token) || row.ProposalNumber != null && row.ProposalNumber.ToLower().Contains(token)
                || row.EvaluationNumber != null && row.EvaluationNumber.ToLower().Contains(token));
        }
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(row => row.Supplier).ThenByDescending(row => row.ApprovedAt).ThenBy(row => row.RevisionId)
            .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
            .Select(row => new PaymentControlRow(row.RevisionId, row.ProjectId, row.ProjectCode, row.ProjectName, row.ProposalNumber,
                row.EvaluationNumber, row.SupplierId, row.Supplier, row.Total, row.Paid, row.Remaining, row.Due, row.ApprovedAt,
                row.EntryCount, row.Status, row.Legacy)).ToArrayAsync(ct);
        return Results.Ok(new PaymentControlResponse("VND", totals, count, items, legacyUnderReview));
    }

    private sealed record PaymentControlRow(Guid RevisionId, Guid ProjectId, string ProjectCode, string ProjectName,
        string? ProposalNumber, string? EvaluationNumber, Guid SupplierId, string Supplier, decimal Total,
        decimal Paid, decimal Remaining, DateOnly? Due, DateTimeOffset ApprovedAt, int EntryCount, string Status, bool Legacy);
    private sealed record PaymentControlTotals(int Orders, int Suppliers, decimal Total, decimal Paid, decimal Remaining,
        int Entries, int OverdueOrders, decimal OverdueAmount);
    private sealed record PaymentControlResponse(string Currency, PaymentControlTotals Totals, int Count, PaymentControlRow[] Items, int LegacyUnderReview);

    private static async Task<IResult> Export(ExportOrder[] orders, ProcurementDbContext db, DateOnly today, CancellationToken ct)
    {
        if (orders.Length > 2000) return Results.BadRequest(new { code = "export_limit_exceeded" });
        var ids = orders.Where(order => !order.Legacy).Select(order => order.Id).ToArray();
        var entries = await db.Set<PaymentEntry>().Where(entry => ids.Contains(entry.EvaluationRevisionId))
            .OrderBy(entry => entry.PaidOn).ThenBy(entry => entry.RecordedAt).ThenBy(entry => entry.Id).Take(10001)
            .Select(entry => new { entry.EvaluationRevisionId, entry.PaidOn, entry.Amount, entry.Kind }).ToArrayAsync(ct);
        if (entries.Length > 10000) return Results.BadRequest(new { code = "export_limit_exceeded" });
        var byOrder = entries.ToLookup(entry => entry.EvaluationRevisionId);
        var bySupplier = orders.ToLookup(order => order.SupplierId);
        List<object?[]> summary =
        [
            [$"KIỂM SOÁT THANH TOÁN NHÀ CUNG CẤP — xuất ngày {today:dd/MM/yyyy}"], [],
            ["NCC", "Số đơn hàng của NCC", "Dự án", "Mã dự án", "Đề xuất", "Phiếu duyệt giá", "Bảng", "Ngày duyệt", "Giá trị sau thuế",
                "Đã tạm ứng", "Đã thanh toán", "Tổng đã chi", "Còn lại", "Hạn TT phần còn lại", "Trạng thái", "Các lần chi", "Điều kiện thanh toán", "Nguồn"]
        ];
        List<object?[]> detail =
        [
            ["CHI TIẾT CÁC LẦN TẠM ỨNG / THANH TOÁN"], [],
            ["Ngày chi", "Loại", "Số tiền", "NCC", "Dự án", "Đề xuất", "Phiếu duyệt giá", "Ghi chú", "Người ghi"]
        ];
        List<object?[]> suppliers =
        [
            ["TỔNG HỢP THEO NHÀ CUNG CẤP"], [],
            ["NCC", "Số đơn hàng", "Giá trị sau thuế", "Đã chi", "Còn lại", "Hạn gần nhất", "Số đơn quá hạn"]
        ];
        foreach (var order in orders)
        {
            var payments = byOrder[order.Id];
            var advanced = payments.Where(row => row.Kind == "tam-ung").Sum(row => row.Amount);
            var paid = order.Paid;
            var approved = DateOnly.FromDateTime(order.ApprovedAt.ToOffset(TimeSpan.FromHours(7)).DateTime);
            var notes = string.Join("; ", payments.Select(row => $"{row.PaidOn:dd/MM/yyyy} {KindLabel(row.Kind)} {row.Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))}"));
            summary.Add([order.Supplier, bySupplier[order.SupplierId].Count(), order.ProjectName, order.ProjectCode, order.ProposalNumber,
                order.EvaluationNumber, null, approved, order.Total, order.Legacy ? null : advanced, order.Legacy ? null : paid - advanced, paid, Math.Max(0, order.Remaining),
                order.Due, StatusLabel(order.Status), notes, order.Terms, order.Legacy ? "Legacy" : "ERP"]);
            foreach (var row in payments)
                detail.Add([row.PaidOn, KindLabel(row.Kind), row.Amount, order.Supplier, order.ProjectName, order.ProposalNumber, order.EvaluationNumber, null, null]);
        }
        foreach (var group in bySupplier)
            suppliers.Add([group.First().Supplier, group.Count(), group.Sum(row => row.Total), group.Sum(row => row.Paid),
                group.Sum(row => Math.Max(0, row.Remaining)), group.Where(row => row.Remaining > 0 && row.Due.HasValue).Select(row => row.Due).Min(),
                group.Count(row => row.Status == "overdue")]);

        return Results.File(ProcurementWorkbook.Write([new("Thanh toán NCC", summary), new("Chi tiết chi", detail), new("Theo NCC", suppliers)]),
            ProcurementWorkbook.ContentType, $"Kiem soat thanh toan NCC {today:yyyy-MM-dd}.xlsx");
    }

    private static string KindLabel(string? kind) => kind switch { "tam-ung" => "Tạm ứng", "thanh-toan" => "Thanh toán", _ => "" };
    private static string StatusLabel(string status) => status switch
    {
        "paid" => "Đã trả đủ", "overdue" => "Quá hạn", "soon" => "Sắp đến hạn", _ => "Còn phải trả"
    };

    private sealed record ExportOrder(Guid Id, string ProjectName, string ProjectCode, string? ProposalNumber, string? EvaluationNumber,
        Guid SupplierId, string Supplier, DateTimeOffset ApprovedAt, decimal Total, decimal Paid, decimal Remaining, DateOnly? Due, string Status, string? Terms, bool Legacy);
}
