using System.Globalization;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Intech.Api.Procurement;

internal static class ProcurementQuotationRegisters
{
    internal static void MapQuotationRegisters(this RouteGroupBuilder group)
    {
        group.MapGet("/evaluation-revisions/{id:guid}/comparison", Comparison);
        group.MapGet("/evaluation-revisions/{id:guid}/comparison/export", ExportComparison);
        group.MapGet("/proposals/{proposalId:guid}/revisions/{revisionId:guid}/quotation-reference-prices", ReferencePrices);
        group.MapGet("/reports/price-history", History);
        group.MapGet("/reports/price-history/materials", HistoryMaterials);
        group.MapGet("/reports/price-history/materials/export", ExportHistoryMaterials);
        group.MapGet("/projects/{projectId:guid}/suppliers/{supplierId:guid}/profile", SupplierProfile);
    }

    private static async Task<IResult> ReferencePrices(Guid proposalId, Guid revisionId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, CancellationToken ct)
    {
        var subject = ProcurementAccess.Subject(http.User)!.Value;
        var proposals = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.ProposalRead, ct));
        var priced = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
        if (!await db.Set<ProposalRevision>().AnyAsync(row => row.Id == revisionId && row.ProposalId == proposalId
            && proposals.Any(p => p.Id == row.ProposalId), ct)) return Results.NotFound();
        if (!await priced.AnyAsync(row => row.Id == proposalId, ct)) return Results.Ok(Array.Empty<object>());
        var history = HistoryRows(db, await Visible(db, http, access, ct), null, null, null, null)
            .Where(row => row.ProposalRevisionId != revisionId);
        var lines = await (from line in db.Set<ProposalLine>()
                           join material in db.Set<Material>() on line.MaterialId equals material.Id
                           where line.RevisionId == revisionId
                           select new { line.Id, Lowest = history.Where(row => row.Code == material.Code
                               && row.Unit == line.UnitSnapshot).Min(row => (decimal?)row.UnitPrice) }).ToArrayAsync(ct);
        return Results.Ok(lines.Where(row => row.Lowest.HasValue));
    }

    private static async Task<IResult> Comparison(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var scope = await ProcurementControl.QuoteScope(db, access, http.User, ct);
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var data = await ReadComparison(id, scope.Readable, db, ct);
        if (data is null) return Results.NotFound();
        var legacy = await db.Set<LegacyEvaluationEvidence>().SingleOrDefaultAsync(row => row.EvaluationRevisionId == id, ct);
        var rounds = await db.Set<ApprovalRound>().Where(row => row.Workflow == ProcurementRounds.Evaluation && row.EvaluationRevisionId == id)
            .OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id).Take(101).ToArrayAsync(ct);
        if (rounds.Length > 100) return Results.BadRequest();
        var ids = rounds.Select(round => round.Id).ToArray();
        var steps = await (from step in db.Set<ApprovalStep>()
                           join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                           from decision in matches.DefaultIfEmpty()
                           where ids.Contains(step.RoundId)
                           orderby step.Position
                           select new { step.RoundId, step.Position, step.AssigneeId, step.RoleSnapshot,
                               Actor = decision == null ? null : decision.ActorId, Outcome = decision == null ? null : decision.Outcome,
                               Reason = decision == null ? null : decision.Reason, RecordedAt = decision == null ? null : decision.RecordedAt }).ToArrayAsync(ct);
        var current = rounds.Where(row => !rounds.Any(next => next.PreviousRoundId == row.Id)).Take(2).ToArray();
        var state = current.Length switch
        {
            0 => legacy?.State ?? "draft",
            1 => ProcurementRounds.State(current[0], steps.Where(step => step.RoundId == current[0].Id)
                .Select(step => new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot, step.Outcome, step.Actor)).ToArray(),
                ProcurementRounds.Evaluation),
            _ => "unresolved"
        };
        var rating = await db.Set<SupplierRating>().Where(row => row.EvaluationRevisionId == id)
            .Select(row => new { row.Quality, row.Schedule, row.Note, row.RatedAt }).SingleOrDefaultAsync(ct);
        var proposal = await (from rev in db.Set<ProposalRevision>()
                              join item in db.Set<Proposal>() on rev.ProposalId equals item.Id
                              where rev.Id == data.Revision.ProposalRevisionId
                              select new { item.BusinessNumber, rev.EngineerName, rev.EngineerPhone, rev.DeliveryAddress, rev.Note })
            .SingleOrDefaultAsync(ct);
        var legacyApproval = legacy is null ? null : new { legacy.SubmittedByName, legacy.SubmittedAt, legacy.ApprovedAt,
            Steps = JsonSerializer.Deserialize<JsonElement>(legacy.Steps) };
        var writable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationWrite, ct));
        var currentEvaluation = await (from row in db.Set<EvaluationRevision>()
                                       join root in writable on row.ProposalId equals root.Id
                                       where row.Id == id && root.ArchivedAt == null && root.RevokedAt == null
                                           && ProcurementControl.LatestEvaluations(db, data.Revision.ProposalRevisionId).Any(next => next.Id == id)
                                       select row).SingleOrDefaultAsync(ct);
        var mayContinue = legacy != null && currentEvaluation != null
            && await ProcurementQuotationCommands.CanContinueLegacy(db, currentEvaluation, actor, ct);
        var withdrawal = currentEvaluation != null && state == "pending" && current.Length == 1 && current[0].SubmittedBy == actor
            && !steps.Any(step => step.RoundId == current[0].Id && step.Outcome != null)
            ? new { roundId = current[0].Id, expectedVersion = current[0].Version } : null;
        var lineIds = data.Lines.Select(row => row.ProposalLineId).Distinct().ToArray();
        var completedLines = await ProcurementControl.ClosedQuoteLines(db).AnyAsync(row => lineIds.Contains(row), ct);
        var mayEditOwnDraft = await scope.OwnDrafts.AnyAsync(row => row.Id == id, ct);
        return Results.Ok(new { data.Revision, businessNumber = data.BusinessNumber, proposal, data.Quotes, data.Lines, data.Fees, state, rating,
            legacyApproval, mayContinue, withdrawal, mayEditOwnDraft, completedLines,
            rounds = rounds.Select(round => new { round.Id, round.SubmittedAt, steps = steps.Where(step => step.RoundId == round.Id)
                .Select(step => new { step.Position, step.RoleSnapshot, step.Outcome, step.Reason, step.RecordedAt }) }) });
    }

    private static async Task<IResult> ExportComparison(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var visible = await Visible(db, http, access, ct);
        var subject = ProcurementAccess.Subject(http.User)!.Value;
        var permitted = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.ReportExport, ct));
        var data = await ReadComparison(id, visible.Where(row => permitted.Any(proposal => proposal.Id == row.ProposalId)), db, ct);
        if (data is null) return Results.NotFound();

        var names = data.Quotes.ToDictionary(quote => quote.Id, quote => quote.SupplierSnapshot);
        var suppliers = new List<object?[]> { new object?[] { "Nhà cung cấp", "Đã chọn", "Tiền tệ", "Vận chuyển", "VAT vận chuyển (%)",
            "Trước thuế", "Thuế", "Sau thuế", "Điều khoản", "Phiên bản" } };
        suppliers.AddRange(data.Quotes.Select(quote => new object?[] { quote.SupplierSnapshot, quote.Selected ? "Có" : "", quote.Currency,
            quote.Shipping, quote.ShippingTaxRate, quote.Subtotal, quote.Tax, quote.Total, quote.TermsSnapshot, data.Revision.Revision }));
        var lines = new List<object?[]> { new object?[] { "Nhà cung cấp", "Nội dung", "Đơn vị", "Số lượng", "Đơn giá", "VAT (%)", "Lý do đổi lượng", "Ghi chú" } };
        lines.AddRange(data.Lines.Select(line => new object?[] { names[line.QuoteId], line.Description, line.UnitSnapshot,
            line.Quantity, line.UnitPrice, line.TaxRate, line.QuantityChangeReason, line.Note }));
        var sheets = new List<ProcurementWorkbook.ExportSheet> { Matrix(data), new("Nhà cung cấp", suppliers), new("Chi tiết vật tư", lines) };
        if (data.Revision.Title != null || data.Revision.Note != null)
            sheets.Add(new("Ghi chú", [new object?[] { "Tên bảng", data.Revision.Title }, new object?[] { "Ghi chú trình ký", data.Revision.Note }]));
        if (data.Fees.Length > 0)
        {
            var fees = new List<object?[]> { new object?[] { "Nhà cung cấp", "Chi phí đi kèm", "Đơn vị", "Số lượng", "Đơn giá", "VAT (%)", "Dòng nguồn" } };
            fees.AddRange(data.Fees.Select(row => new object?[] { names[row.QuoteId], row.Description, row.Unit, row.Quantity, row.UnitPrice,
                row.TaxRate, row.SourceRow }));
            sheets.Add(new("Chi phí đi kèm", fees));
        }
        return Results.File(ProcurementWorkbook.Write(sheets),
            ProcurementWorkbook.ContentType, "Bang so sanh gia.xlsx");
    }

    /// <summary>Every supplier beside each other, one row for each material. The sheet prints on one A4 page.</summary>
    private static ProcurementWorkbook.ExportSheet Matrix(QuoteComparison data)
    {
        const int before = 6;
        var quotes = data.Quotes;
        var last = before + quotes.Length * 3;
        var rows = new List<object?[]>();
        var merges = new List<string>();
        static ProcurementWorkbook.Styled Cell(object? value, ProcurementWorkbook.CellLook look) => new(value, look);
        string Range(int from, int to, int row) => ProcurementWorkbook.Letter(from) + row + ":" + ProcurementWorkbook.Letter(to) + row;
        rows.Add([Cell("BẢNG SO SÁNH GIÁ NHÀ CUNG CẤP", ProcurementWorkbook.CellLook.Title)]);
        merges.Add(Range(0, last, 1));
        rows.Add([string.Join(" · ", new[] { data.BusinessNumber, data.Revision.Title, "Phiên bản " + data.Revision.Revision }.Where(text => !string.IsNullOrWhiteSpace(text)))]);
        var head = new object?[] { "TT", "Mã vật tư", "Nội dung", "ĐVT", "SL đề xuất", "SL mua" }.Select(text => (object?)Cell(text, ProcurementWorkbook.CellLook.Head)).ToList();
        var under = Enumerable.Range(0, before).Select(_ => (object?)Cell("", ProcurementWorkbook.CellLook.Head)).ToList();
        for (var i = 0; i < quotes.Length; i++)
        {
            var look = quotes[i].Selected ? ProcurementWorkbook.CellLook.ChosenHead : ProcurementWorkbook.CellLook.Head;
            head.AddRange([Cell(quotes[i].SupplierSnapshot + (quotes[i].Selected ? " (NCC được chọn)" : ""), look), Cell("", look), Cell("", look)]);
            under.AddRange([Cell("Đơn giá", look), Cell("VAT %", look), Cell("Thành tiền", look)]);
            merges.Add(Range(before + i * 3, before + i * 3 + 2, 3));
        }
        head.Add(Cell("Ghi chú", ProcurementWorkbook.CellLook.Head));
        under.Add(Cell("", ProcurementWorkbook.CellLook.Head));
        rows.Add([.. head]);
        rows.Add([.. under]);
        foreach (var column in Enumerable.Range(0, before).Append(last)) merges.Add(ProcurementWorkbook.Letter(column) + "3:" + ProcurementWorkbook.Letter(column) + "4");
        var index = 0;
        foreach (var offers in data.Lines.GroupBy(row => row.ProposalLineId))
        {
            var first = offers.First();
            var byQuote = offers.ToDictionary(row => row.QuoteId);
            var varied = offers.Any(row => row.Quantity != first.Quantity);
            var row = new List<object?> { Cell(++index, ProcurementWorkbook.CellLook.Text), Cell(first.MaterialCode, ProcurementWorkbook.CellLook.Text), Cell(first.Description, ProcurementWorkbook.CellLook.Text),
                Cell(first.UnitSnapshot, ProcurementWorkbook.CellLook.Text), Cell(first.RequestedQuantity, ProcurementWorkbook.CellLook.Number), Cell(varied ? "Theo NCC" : first.Quantity, ProcurementWorkbook.CellLook.Number) };
            var notes = offers.SelectMany(offer => new[] { offer.Note, offer.QuantityChangeReason }).ToList();
            foreach (var quote in quotes)
            {
                var offer = byQuote.GetValueOrDefault(quote.Id);
                var look = quote.Selected ? ProcurementWorkbook.CellLook.Chosen : ProcurementWorkbook.CellLook.Number;
                row.AddRange([Cell(offer?.UnitPrice, look), Cell(offer?.TaxRate, look), Cell(offer?.UnitPrice * offer?.Quantity, look)]);
                if (varied && offer is not null) notes.Add(quote.SupplierSnapshot + ": SL " + offer.Quantity?.ToString("0.########", CultureInfo.GetCultureInfo("vi-VN")));
            }
            row.Add(Cell(string.Join(" · ", notes.Where(text => !string.IsNullOrWhiteSpace(text)).Distinct()), ProcurementWorkbook.CellLook.Text));
            rows.Add([.. row]);
        }
        void Total(string label, Func<ComparisonQuote, object?> value, bool sum = false)
        {
            var row = Enumerable.Range(0, before).Select(column => (object?)Cell(column == 0 ? label : "", ProcurementWorkbook.CellLook.Head)).ToList();
            var number = rows.Count + 1;
            merges.Add(Range(0, before - 1, number));
            for (var i = 0; i < quotes.Length; i++)
            {
                var content = value(quotes[i]);
                var look = content is string ? quotes[i].Selected ? ProcurementWorkbook.CellLook.ChosenText : ProcurementWorkbook.CellLook.Text
                    : quotes[i].Selected ? ProcurementWorkbook.CellLook.Chosen : sum ? ProcurementWorkbook.CellLook.Total : ProcurementWorkbook.CellLook.Number;
                row.AddRange([Cell(content, look), Cell("", look), Cell("", look)]);
                merges.Add(Range(before + i * 3, before + i * 3 + 2, number));
            }
            row.Add(Cell("", ProcurementWorkbook.CellLook.Text));
            rows.Add([.. row]);
        }
        static string Term(ComparisonQuote quote, int position)
        {
            var terms = quote.TermsSnapshot?.Split(" | ") ?? [];
            return terms.Length <= position ? "" : position == 2 ? string.Join(" | ", terms[2..]) : terms[position];
        }
        Total("Vận chuyển", quote => quote.Shipping);
        Total("Cộng trước thuế", quote => quote.Subtotal);
        Total("Thuế GTGT", quote => quote.Tax);
        Total("TỔNG SAU THUẾ", quote => quote.Total, sum: true);
        Total("Giao hàng", quote => Term(quote, 0));
        Total("Thanh toán", quote => Term(quote, 1));
        Total("Bảo hành", quote => Term(quote, 2));
        return new("So sánh giá", rows, [new(5), new(22), new(38), new(8), new(11), new(11), .. quotes.SelectMany(_ => new ProcurementWorkbook.TemplateColumn[] { new(15), new(7), new(17) }), new(26)],
            OnePage: true, Merges: [.. merges]);
    }

    private static async Task<QuoteComparison?> ReadComparison(Guid id, IQueryable<EvaluationRevision> visible, ProcurementDbContext db, CancellationToken ct)
    {
        var target = await visible.Where(row => row.Id == id)
            .Select(row => new ComparisonRevision(row.Id, row.ProposalRevisionId, row.Revision, row.RecordedAt, row.Title, row.Note))
            .SingleOrDefaultAsync(ct);
        if (target is null) return null;
        var evalNumber = await (from rev in db.Set<EvaluationRevision>()
                                join eval in db.Set<Evaluation>() on rev.EvaluationId equals eval.Id
                                where rev.Id == id
                                select eval.BusinessNumber).SingleOrDefaultAsync(ct);
        var quotes = await db.Set<SupplierQuote>().Where(row => row.EvaluationRevisionId == id).OrderBy(row => row.Position)
            .Select(row => new ComparisonQuote(row.Id, row.Position, row.SupplierId, row.SupplierSnapshot, row.Selected, row.TermsSnapshot,
                row.Currency, row.Shipping, row.ShippingTaxRate, row.Subtotal, row.Tax, row.Total)).ToArrayAsync(ct);
        var ids = quotes.Select(row => row.Id).ToArray();
        var linePrices = await (from price in db.Set<QuoteLine>()
                                join line in db.Set<ProposalLine>() on price.ProposalLineId equals line.Id
                                where ids.Contains(price.QuoteId) && line.RevisionId == target.ProposalRevisionId
                                orderby line.Position, price.QuoteId
                                select new ComparisonLine(price.QuoteId, price.ProposalLineId, line.Description,
                                    (from material in db.Set<Material>()
                                     join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                                     where material.Id == line.MaterialId && unit.Code == line.UnitSnapshot
                                     select unit.Name).FirstOrDefault() ?? line.UnitSnapshot, price.Quantity,
                                    price.UnitPrice, price.TaxRate, price.QuantityChangeReason, price.Note, line.RequestedQuantity,
                                    db.Set<Material>().Where(material => material.Id == line.MaterialId).Select(material => material.Code).FirstOrDefault())).ToArrayAsync(ct);
        var fees = await db.Set<QuoteFee>().Where(row => ids.Contains(row.QuoteId)).OrderBy(row => row.Position).ThenBy(row => row.QuoteId).ToArrayAsync(ct);
        return new(target, evalNumber, quotes, linePrices, fees);
    }

    private static async Task<IResult> History(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string materialCode, bool? selectedOnly,
        string? unit, bool? matchUnit, DateOnly? from, DateOnly? through, bool? chronological, int? offset, int? limit,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(materialCode) || materialCode.Length > 160 || unit?.Length > 160 || InvalidPeriod(from, through)
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var visible = await Visible(db, http, access, ct);
        var code = materialCode.Trim().ToUpperInvariant();
        var query = InPeriod(HistoryRows(db, visible, projectId, companyId, unitId, projectType), from, through).Where(row => row.Code.ToUpper() == code);
        if (matchUnit == true) query = query.Where(row => row.Unit == unit);
        var summaries = await query.GroupBy(row => row.Unit).Select(rows => new
        {
            unit = rows.Key, quotes = rows.Count(), minimum = rows.Min(row => row.UnitPrice),
            selected = rows.Count(row => row.Selected), selectedAverage = rows.Where(row => row.Selected).Average(row => (decimal?)row.UnitPrice),
            latestSelected = rows.Where(row => row.Selected).OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id).ThenBy(row => row.ProposalLineId)
                .Select(row => (decimal?)row.UnitPrice).FirstOrDefault()
        }).ToArrayAsync(ct);
        if (selectedOnly == true) query = query.Where(row => row.Selected);
        var count = await query.CountAsync(ct);
        var sorted = chronological == true ? query.OrderByDescending(row => row.RecordedAt) : query.OrderBy(row => row.UnitPrice).ThenByDescending(row => row.RecordedAt);
        var items = await sorted.ThenBy(row => row.Id).ThenBy(row => row.ProposalLineId)
            .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
        return Results.Ok(new { count, items, summaries });
    }

    private static async Task<IResult> HistoryMaterials(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? search, string? view, DateOnly? from, DateOnly? through, int? offset, int? limit,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
        => await ReadHistoryMaterials(projectId, companyId, unitId, projectType, search, view, from, through, offset, limit, false, http, access, db, ct);

    private static async Task<IResult> ExportHistoryMaterials(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? search, string? view, DateOnly? from, DateOnly? through, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
        => await ReadHistoryMaterials(projectId, companyId, unitId, projectType, search, view, from, through, null, null, true, http, access, db, ct);

    private static async Task<IResult> ReadHistoryMaterials(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? search, string? view, DateOnly? from, DateOnly? through, int? offset, int? limit, bool export,
        HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (search?.Length > 160 || view is not (null or "selected" or "above-minimum") || InvalidPeriod(from, through)
            || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")) return Results.BadRequest();
        var visible = await Visible(db, http, access, ct);
        if (export)
        {
            var subject = ProcurementAccess.Subject(http.User)!.Value;
            var allowed = access.Proposals(subject, await access.Scope(http.User, ProcurementAction.ReportExport, ct));
            visible = visible.Where(row => allowed.Any(proposal => proposal.Id == row.ProposalId));
        }
        var rows = InPeriod(HistoryRows(db, visible, projectId, companyId, unitId, projectType), from, through);
        var term = search?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(term))
        {
            var matches = rows.Where(row => row.Code.ToUpper().Contains(term) || row.Description.ToUpper().Contains(term));
            rows = rows.Where(row => matches.Any(match => match.Code == row.Code && match.Unit == row.Unit));
        }
        var summary = rows
            .GroupBy(row => new { row.Code, row.Unit }).Select(group => new
            {
                group.Key.Code, group.Key.Unit, Description = group.Max(row => row.Description),
                Quotes = group.Count(), Minimum = group.Min(row => row.UnitPrice),
                MinimumSupplier = group.OrderBy(row => row.UnitPrice).ThenByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                    .ThenBy(row => row.ProposalLineId).Select(row => row.SupplierSnapshot).FirstOrDefault(),
                MinimumDate = group.OrderBy(row => row.UnitPrice).ThenByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                    .ThenBy(row => row.ProposalLineId).Select(row => row.RecordedAt).FirstOrDefault(),
                LatestSelected = group.Where(row => row.Selected).OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                    .ThenBy(row => row.ProposalLineId).Select(row => (decimal?)row.UnitPrice).FirstOrDefault(),
                LatestSupplier = group.Where(row => row.Selected).OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                    .ThenBy(row => row.ProposalLineId).Select(row => row.SupplierSnapshot).FirstOrDefault(),
                LatestDate = group.Where(row => row.Selected).OrderByDescending(row => row.RecordedAt).ThenBy(row => row.Id)
                    .ThenBy(row => row.ProposalLineId).Select(row => row.RecordedAt).FirstOrDefault(),
                SelectedAverage = group.Where(row => row.Selected).Average(row => (decimal?)row.UnitPrice)
            });
        var filtered = view switch
        {
            "selected" => summary.Where(row => row.LatestSelected.HasValue),
            "above-minimum" => summary.Where(row => row.LatestSelected > row.Minimum),
            _ => summary
        };
        var ordered = filtered.OrderBy(row => row.Code).ThenBy(row => row.Unit);
        if (export)
        {
            var exported = await ordered.Take(2001).ToArrayAsync(ct);
            if (exported.Length > 2000) return Results.BadRequest(new { code = "export_limit_exceeded" });
            List<object?[]> cells = [["Mã vật tư", "Nội dung", "ĐVT", "Lần báo giá", "Giá thấp nhất", "NCC giá thấp nhất", "Ngày giá thấp nhất",
                "Giá chọn gần nhất", "NCC được chọn", "Ngày chọn", "Giá chọn trung bình"]];
            cells.AddRange(exported.Select(row => new object?[] { row.Code, row.Description, row.Unit, row.Quotes, row.Minimum, row.MinimumSupplier,
                row.MinimumDate?.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy"), row.LatestSelected, row.LatestSupplier,
                row.LatestDate?.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy"), row.SelectedAverage }));
            return Results.File(ProcurementWorkbook.Write([new("Lịch sử giá", cells)]), ProcurementWorkbook.ContentType, "Lich su gia.xlsx");
        }
        var all = await summary.CountAsync(ct);
        var selected = await summary.CountAsync(row => row.LatestSelected.HasValue, ct);
        var aboveMinimum = await summary.CountAsync(row => row.LatestSelected > row.Minimum, ct);
        var evaluations = await rows.Select(row => row.EvaluationId).Distinct().CountAsync(ct);
        var count = view == "selected" ? selected : view == "above-minimum" ? aboveMinimum : all;
        var items = await ordered
            .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100)).ToArrayAsync(ct);
        return Results.Ok(new { count, items, summary = new { all, selected, aboveMinimum, evaluations } });
    }

    private static bool InvalidPeriod(DateOnly? from, DateOnly? through) =>
        from > through || from == DateOnly.MinValue || through == DateOnly.MaxValue;

    private static IQueryable<HistoryRow> InPeriod(IQueryable<HistoryRow> rows, DateOnly? from, DateOnly? through)
    {
        if (from.HasValue)
        {
            var start = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            rows = rows.Where(row => row.RecordedAt >= start);
        }
        if (through.HasValue)
        {
            var end = new DateTimeOffset(through.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            rows = rows.Where(row => row.RecordedAt < end);
        }
        return rows;
    }

    private static IQueryable<HistoryRow> HistoryRows(ProcurementDbContext db, IQueryable<EvaluationRevision> visible,
        Guid? projectId, Guid? companyId, Guid? unitId, string? projectType)
    {
        var revisions = db.Set<EvaluationRevision>();
        return from revision in visible
                    join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                    join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                    join quote in db.Set<SupplierQuote>() on revision.Id equals quote.EvaluationRevisionId
                    join price in db.Set<QuoteLine>() on quote.Id equals price.QuoteId
                    join proposalLine in db.Set<ProposalLine>() on price.ProposalLineId equals proposalLine.Id
                    join material in db.Set<Material>() on proposalLine.MaterialId equals material.Id
                    where proposal.RevokedAt == null && proposal.ArchivedAt == null && (!projectId.HasValue || projectId == proposal.ProjectId)
                        && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                        && (projectType == null || project.ProjectType == projectType)
                        && proposalLine.RevisionId == revision.ProposalRevisionId
                        && price.UnitPrice > 0 && quote.Currency == "VND"
                        && !revisions.Any(other => other.EvaluationId == revision.EvaluationId && other.Revision > revision.Revision)
                    select new HistoryRow
                    {
                        Id = quote.Id, ProposalLineId = proposalLine.Id, RecordedAt = revision.RecordedAt, EvaluationId = revision.EvaluationId,
                        ProjectId = proposal.ProjectId, ProposalId = proposal.Id, ProposalRevisionId = proposalLine.RevisionId,
                        ProposalNumber = proposal.BusinessNumber, SupplierSnapshot = quote.SupplierSnapshot,
                        Selected = quote.Selected, Unit = proposalLine.UnitSnapshot, UnitPrice = price.UnitPrice!.Value,
                        Currency = quote.Currency, Code = material.Code, Description = proposalLine.Description
                    };
    }

    private sealed class HistoryRow
    {
        public Guid Id { get; init; }
        public Guid ProposalLineId { get; init; }
        public DateTimeOffset? RecordedAt { get; init; }
        public Guid EvaluationId { get; init; }
        public Guid ProjectId { get; init; }
        public Guid ProposalId { get; init; }
        public Guid ProposalRevisionId { get; init; }
        public string? ProposalNumber { get; init; }
        public required string SupplierSnapshot { get; init; }
        public bool Selected { get; init; }
        public string? Unit { get; init; }
        public decimal UnitPrice { get; init; }
        public string? Currency { get; init; }
        public required string Code { get; init; }
        public required string Description { get; init; }
    }

    private static async Task<IResult> SupplierProfile(Guid projectId, Guid supplierId, HttpContext http,
        ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.SupplierRead, ct)).Contains(projectId)) return Results.NotFound();
        var banking = (await access.ProjectIds(http.User, ProcurementAction.SupplierBankingRead, ct)).Contains(projectId);
        var supplier = await (from link in db.Set<ProjectSupplier>()
                              join row in db.Set<Supplier>() on link.SupplierId equals row.Id
                              where link.ProjectId == projectId && link.SupplierId == supplierId
                              select new { row.Id, row.Name, row.FullName, row.TaxCode, row.Address, row.Version,
                                  BankAccount = banking ? row.BankAccount : null, Bank = banking ? row.Bank : null }).SingleOrDefaultAsync(ct);
        if (supplier is null) return Results.NotFound();
        var aliases = await db.Set<SupplierAlias>().Where(row => row.SupplierId == supplierId).OrderBy(row => row.Name)
            .Select(row => row.Name).ToArrayAsync(ct);
        var visible = await Visible(db, http, access, ct);
        var ratings = await (from revision in visible
                             join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                             join quote in db.Set<SupplierQuote>() on revision.Id equals quote.EvaluationRevisionId
                             join rating in db.Set<SupplierRating>() on revision.Id equals rating.EvaluationRevisionId
                             where proposal.ProjectId == projectId && quote.SupplierId == supplierId && quote.Selected
                             orderby rating.RatedAt descending, rating.EvaluationRevisionId
                             select new { rating.EvaluationRevisionId, proposal.BusinessNumber, rating.Quality, rating.Schedule, rating.RatedAt, rating.Note })
            .Take(25).ToArrayAsync(ct);
        return Results.Ok(new { supplier, aliases, ratings });
    }

    private sealed record ComparisonRevision(Guid Id, Guid ProposalRevisionId, int Revision, DateTimeOffset? RecordedAt, string? Title, string? Note);
    private sealed record ComparisonQuote(Guid Id, int Position, Guid? SupplierId, string SupplierSnapshot, bool Selected,
        string? TermsSnapshot, string? Currency, decimal? Shipping, decimal? ShippingTaxRate, decimal? Subtotal, decimal? Tax, decimal? Total);
    private sealed record ComparisonLine(Guid QuoteId, Guid ProposalLineId, string Description, string? UnitSnapshot,
        decimal? Quantity, decimal? UnitPrice, decimal? TaxRate, string? QuantityChangeReason, string? Note, decimal? RequestedQuantity, string? MaterialCode);
    private sealed record QuoteComparison(ComparisonRevision Revision, string? BusinessNumber, ComparisonQuote[] Quotes, ComparisonLine[] Lines, QuoteFee[] Fees);

    private static async Task<IQueryable<EvaluationRevision>> Visible(ProcurementDbContext db, HttpContext http, ProcurementAccess access,
        CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var evaluable = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.EvaluationRead, ct));
        var priced = access.Proposals(actor, await access.Scope(http.User, ProcurementAction.PriceRead, ct));
        return db.Set<EvaluationRevision>().Where(row => evaluable.Any(proposal => proposal.Id == row.ProposalId)
            && priced.Any(proposal => proposal.Id == row.ProposalId));
    }
}
