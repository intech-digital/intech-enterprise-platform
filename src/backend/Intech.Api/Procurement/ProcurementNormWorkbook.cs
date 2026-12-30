using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;
using static Intech.Api.Procurement.ProcurementNormStructure;
using Group = Intech.Api.Procurement.ProcurementNormStructure.Group;

namespace Intech.Api.Procurement;

/// <summary>Reads and writes the "DMVT" material approval list with its work items, groups and original row order.</summary>
internal static partial class ProcurementNormWorkbook
{
    private const string SheetName = "DMVT";
    private const string Generation = "norm-draft-v1";
    private static readonly string[] Headings = ["TT", "Mã Hàng", "Nội dung chi tiết vật tư", "Quy cách", "Hạng mục", "Hãng sản xuất", "Xuất xứ",
        "Đơn vị", "KL theo HĐ", "KL BVTC được duyệt", "Đơn giá", "Thành tiền", "Ghi chú"];

    internal sealed record Parsed(string Sheet, Content Content, ProcurementNormDrafts.Issue[] Issues, bool HasPrices, string? SourceNumber, string? ProjectCode = null);
    internal sealed record Matched(Content Content, int Kept, int Added, int Removed);

    internal static void MapNormWorkbook(this RouteGroupBuilder group)
    {
        group.MapPost("/projects/{id:guid}/norm-draft/workbook/preview", Preview);
        group.MapPost("/projects/{id:guid}/norm-draft/workbook/import", Import);
        group.MapGet("/projects/{id:guid}/norms/{revisionId:guid}/workbook", Export);
        group.MapGet("/projects/{id:guid}/norm-draft/workbook", ExportDraft);
    }

    private static async Task<IResult> Preview(Guid id, string fileName, string? mode, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var (parsed, digest, failure) = await Receive(http, fileName, mode, ct);
        if (parsed is null) return failure!;
        var draft = await db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
        var matched = Match(draft is null ? new([], []) : ProcurementNormDrafts.Read(draft), parsed.Content, mode == "append");
        var (lines, _) = await ProcurementNormDrafts.Link(db, id, parsed.Content.Lines, ct);
        var content = parsed.Content with { Lines = lines };
        var (found, library) = await ProcurementNormDrafts.Check(db, id, content, ct);
        var issues = parsed.Issues.Concat(found).OrderBy(row => row.Row).ToList();
        if (await Mismatch(db, id, parsed, ct)) issues.Insert(0, new(null, null, "workbook_project_mismatch", "error"));
        var repeated = await db.Set<SourceRecord>().Where(Seen(id, digest)).OrderByDescending(row => row.ObservedAt).Select(row => row.ObservedAt).FirstOrDefaultAsync(ct);
        return Results.Ok(new
        {
            parsed.Sheet, parsed.HasPrices, draftVersion = draft?.Version, repeated = repeated == default ? (DateTimeOffset?)null : repeated,
            canPrice = !parsed.HasPrices || (await access.ProjectIds(http.User, ProcurementAction.NormPrice, ct)).Contains(id),
            matched.Kept, matched.Added, matched.Removed, content.Groups, content.Lines, issues,
            summary = new { lines = lines.Length, sections = content.Groups.Count(row => row.Parent is null), groups = content.Groups.Length,
                codes = lines.Select(row => row.Code.ToUpperInvariant()).Distinct().Count(), linked = lines.Count(row => row.MaterialId.HasValue) + library.Length,
                repeatedCodes = lines.GroupBy(row => row.Code, StringComparer.OrdinalIgnoreCase).Count(rows => rows.Skip(1).Any()),
                different = lines.Count(row => row.ContractQuantity.HasValue && row.Quantity.HasValue && row.ContractQuantity != row.Quantity) }
        });
    }

    private static async Task<IResult> Import(Guid id, string fileName, string? mode, long? expectedVersion, bool? repeat, HttpContext http,
        ProcurementAccess access, ProcurementCommands commands, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var (parsed, digest, failure) = await Receive(http, fileName, mode, ct);
        if (parsed is null) return failure!;
        return await commands.Run(http, "norm.draft_import", id, new { fileName, digest, mode, expectedVersion, repeat }, async c =>
        {
            await c.ProjectPermission(id, ProcurementAction.NormWrite);
            if (parsed.HasPrices) Require((await c.Access.ProjectIds(c.Actor, ProcurementAction.NormPrice, c.Ct)).Contains(id), "norm_price_denied", 403);
        }, async c =>
        {
            Require(!await Mismatch(c.Db, id, parsed, c.Ct), "workbook_project_mismatch");
            var earlier = await c.Db.Set<SourceRecord>().Where(Seen(id, digest)).CountAsync(c.Ct);
            Require(earlier == 0 || repeat == true, "workbook_already_imported", 409);
            var draft = await c.Db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == id, c.Ct);
            Require(draft?.Version == expectedVersion, "stale_version", 412);
            var version = 0L;
            if (draft is null) draft = await ProcurementNormDrafts.Open(c, id);
            else version = c.Advance(draft, expectedVersion!.Value);
            var content = Match(ProcurementNormDrafts.Read(draft), parsed.Content, mode == "append").Content;
            Require(content.Lines.Length is > 0 and <= MaxLines && content.Groups.Length <= MaxGroups, "invalid_norm_lines");
            var prices = ProcurementNormDrafts.Read(draft).Lines.ToDictionary(row => row.Key, row => row.Price);
            content = content with { Lines = (await ProcurementNormDrafts.Attach(c, id, content.Lines))
                .Select(row => row.Price.HasValue && row.Price != prices.GetValueOrDefault(row.Key) ? row with { Pricer = c.UserId } : row).ToArray() };
            ProcurementNormDrafts.Write(c, draft, content);
            draft.SourceNumber = parsed.SourceNumber is { Length: <= 160 } number ? number : draft.SourceNumber;
            var record = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "norm-xlsx", SourceDataset = id.ToString("D"), Generation = Generation,
                Collection = "norm", ExternalId = digest, SourceVersion = (earlier + 1).ToString(CultureInfo.InvariantCulture), Disposition = "imported", ObservedAt = c.Now };
            c.Db.Add(record);
            c.Db.Add(new SourceLink { SourceRecordId = record.Id, TargetKind = "norm-draft", TargetId = draft.Id });
            return new(draft.Id, draft.BaseRevisionId, version, "draft");
        });
    }

    private static System.Linq.Expressions.Expression<Func<SourceRecord, bool>> Seen(Guid id, string digest)
    {
        var origin = id.ToString("D");
        return row => row.SourceSystem == "norm-xlsx" && row.SourceDataset == origin && row.Collection == "norm" && row.Generation == Generation && row.ExternalId == digest;
    }

    private static async Task<bool> Mismatch(ProcurementDbContext db, Guid id, Parsed parsed, CancellationToken ct) => parsed.ProjectCode is not null
        && !parsed.ProjectCode.Equals(await db.Set<Project>().Where(row => row.Id == id).Select(row => row.Code).SingleAsync(ct), StringComparison.OrdinalIgnoreCase);

    private static async Task<(Parsed? Parsed, string Digest, IResult? Failure)> Receive(HttpContext http, string fileName, string? mode, CancellationToken ct)
    {
        if (!ProcurementWorkbookEndpoints.ValidName(fileName)) return (null, "", Results.BadRequest(new { code = "invalid_workbook_name" }));
        if (mode is not (null or "replace" or "append")) return (null, "", Results.BadRequest(new { code = "invalid_import_mode" }));
        if (!string.Equals(http.Request.ContentType, ProcurementWorkbook.ContentType, StringComparison.OrdinalIgnoreCase))
            return (null, "", Results.StatusCode(415));
        var bytes = await ProcurementWorkbookEndpoints.ReadUpload(http.Request, ct);
        if (bytes is null) return (null, "", Results.StatusCode(413));
        try
        {
            return (Parse(ProcurementWorkbook.Read(bytes), fileName), Convert.ToHexString(SHA256.HashData(bytes)), null);
        }
        catch (Exception error) when (error is InvalidDataException or XmlException or OverflowException)
        {
            return (null, "", Results.BadRequest(new { code = "invalid_norm_workbook" }));
        }
    }

    internal static Parsed Parse(IReadOnlyList<ProcurementWorkbook.Sheet> workbook, string fileName)
    {
        var candidate = workbook.OrderByDescending(sheet => sheet.Name.Trim().Equals(SheetName, StringComparison.OrdinalIgnoreCase))
            .Select(sheet => (Sheet: sheet, Header: Header(sheet))).FirstOrDefault(row => row.Header is not null);
        if (candidate.Header is not null) return ReadList(candidate.Sheet, candidate.Header);

        // The earlier priced template has no groups. Its rows are kept, repeated codes included, and stay unclassified.
        var input = ProcurementWorkbookMapping.Read(workbook, "norm", fileName);
        if (input.Rows.Length == 0) throw new InvalidDataException();
        var lines = input.Rows.Select(row => new Line(Guid.NewGuid(), null, null, row.Code, row.Unit.Length == 0 ? null : row.Unit, row.Quantity)
            { Price = row.Price, SourceRow = row.Number, Description = row.Description, Category = row.Category }).ToArray();
        var keys = lines.ToDictionary(row => row.SourceRow!.Value, row => row.Key);
        // Missing codes, units and quantities are reported from the resulting lines, like for every other source.
        var issues = input.Issues.Where(row => row.Code is not ("invalid_material_code" or "invalid_unit"))
            .Select(row => new ProcurementNormDrafts.Issue(row.Row is int number && keys.TryGetValue(number, out var key) ? key : null, row.Row, row.Code, "error", row.Column)).ToArray();
        if (issues.Any(row => row.Code == "invalid_row_count")) throw new InvalidDataException();
        return new(input.Sheet, new([], lines), issues, input.Rows.Any(row => row.Price.HasValue), Short(input.SourceNumber, 160), input.ProjectCode);
    }

    private sealed record Columns(int Row, string? Number, string Code, string? Description, string? Specification, string? Category, string? Brand, string? Origin,
        string Unit, string Contract, string Quantity, string? Price, string? Amount, string? Note);

    private static Columns? Header(ProcurementWorkbook.Sheet sheet)
    {
        foreach (var (number, cells) in sheet.Rows.TakeWhile(row => row.Key <= 30))
        {
            var titles = cells.Select(cell => (cell.Key, Text: ProcurementWorkbookMapping.Fold(ProcurementWorkbookMapping.Value(cell.Value)))).ToArray();
            string? Find(params string[] names) => names.Select(name => titles.FirstOrDefault(cell => cell.Text.Contains(name, StringComparison.Ordinal)).Key).FirstOrDefault(key => key is not null);
            var code = titles.FirstOrDefault(cell => cell.Text is "ma hang" or "ma vat tu").Key;
            var contract = Find("theo hd", "theo hop dong");
            var quantity = Find("bvtc");
            var unit = titles.FirstOrDefault(cell => cell.Text is "don vi" or "dvt" or "don vi tinh").Key;
            if (code is null || contract is null || quantity is null || unit is null) continue;
            return new(number, titles.FirstOrDefault(cell => cell.Text is "tt" or "stt").Key, code, Find("noi dung", "ten vat tu"), Find("quy cach"), Find("hang muc"),
                Find("hang san xuat", "hang sx"), Find("xuat xu"), unit, contract, quantity, Find("don gia"), Find("thanh tien"), Find("ghi chu"));
        }
        return null;
    }

    private static Parsed ReadList(ProcurementWorkbook.Sheet sheet, Columns at)
    {
        var groups = new List<Group>();
        var lines = new List<Line>();
        var issues = new List<ProcurementNormDrafts.Issue>();
        Group? section = null, numbered = null, current = null;
        var sectionIndex = 0;
        var hasPrices = false;
        foreach (var number in sheet.Rows.Keys.Where(row => row > at.Row))
        {
            string Cell(string? column) => sheet.At(number, column) is { Invalid: false } cell ? ProcurementWorkbookMapping.Value(cell) : "";
            string? Limited(string? column, int limit)
            {
                var text = Cell(column);
                if (text.Length > limit) issues.Add(new(null, number, "text_truncated", "error", column));
                return text.Length == 0 ? null : text.Length > limit ? text[..limit] : text;
            }
            var (index, code, description) = (Cell(at.Number), Cell(at.Code), Cell(at.Description));
            var facts = new[] { at.Specification, at.Category, at.Brand, at.Origin, at.Unit, at.Contract, at.Quantity, at.Price }.Where(column => column is not null)
                .Any(column => Cell(column).Length > 0 || sheet.At(number, column)?.Invalid == true);
            if (index.Length == 0 && code.Length == 0 && description.Length == 0 && !facts)
            {
                if (Cell(at.Amount).Length > 0 || Cell(at.Note).Length > 0) issues.Add(new(null, number, "row_not_imported", "warning", Cell(at.Note).Length > 0 ? Cell(at.Note) : Cell(at.Amount)));
                continue;
            }
            var ordinal = index.Length > 0 && index.All(char.IsAsciiDigit);
            if (!facts && !ordinal)
            {
                var name = code.Length > 0 ? code : description;
                if (name.Length == 0) { issues.Add(new(null, number, "group_without_name", "warning", index)); name = index; }
                if (Total().IsMatch(name)) { issues.Add(new(null, number, "row_not_imported", "warning", name)); continue; }
                if (index.Length == 0 && lines.Count == 0 && groups.Count == 0) { issues.Add(new(null, number, "row_not_imported", "warning", name)); continue; }
                var note = code.Length > 0 && description.Length > 0 ? description : null;
                var ownNote = Cell(at.Note);
                if (ownNote.Length > 0) note = note is null ? ownNote : note + " - " + ownNote;
                Group? parent;
                if (index.Length == 0) parent = numbered;
                else if (index.LastIndexOf('.') is var dot and > 0)
                {
                    var prefix = index[..dot].Trim();
                    parent = groups.LastOrDefault(row => row.Number == prefix && Root(row) == section?.Key) ?? section;
                }
                // A single letter such as C or D is also a Roman numeral. It opens a work item only when it is the next one in sequence.
                else parent = Roman(index) == sectionIndex + 1 ? null : section;
                if (index.Length == 0) issues.Add(new(null, number, "group_without_number", "warning", name));
                if (name.Length > 400) issues.Add(new(null, number, "text_truncated", "error", at.Code));
                var group = new Group(Guid.NewGuid(), parent?.Key, Short(index, 40), Short(name, 400)!, Short(note, 1200));
                groups.Add(group);
                current = group;
                if (index.Length > 0) numbered = group;
                if (parent is null) { section = group; if (Roman(index) == sectionIndex + 1) sectionIndex++; }
                continue;
            }
            var key = Guid.NewGuid();
            void Add(string issue, string severity, string? value) => issues.Add(new(key, number, issue, severity, value));
            var unit = Limited(at.Unit, 160);
            var (contract, contractText) = Amount(sheet.At(number, at.Contract), unit, (issue, value) => Add("contract_" + issue, issue == "quantity_unit_mismatch" ? "warning" : "error", value));
            var (quantity, quantityText) = Amount(sheet.At(number, at.Quantity), unit, (issue, value) => Add(issue, issue == "quantity_unit_mismatch" ? "warning" : "error", value));
            var price = ProcurementWorkbookMapping.Numeric(sheet.At(number, at.Price));
            if (Cell(at.Price).Length > 0 && price is null or < 0) { Add("invalid_price", "error", Cell(at.Price)); price = null; }
            if (price.HasValue) { price = decimal.Round(price.Value, 8); hasPrices = true; }
            if (price is null && Cell(at.Amount) is { Length: > 0 } amount && amount != "0") Add("amount_without_price", "warning", amount);
            if (code.Length == 0 && description.Length == 0) Add("line_without_text", "error", null);
            lines.Add(new Line(key, current?.Key, null, Limited(at.Code, 160) ?? "", unit, quantity)
            {
                Number = Short(index, 40), Description = Limited(at.Description, 2000), Specification = Limited(at.Specification, 400), Brand = Limited(at.Brand, 160),
                Origin = Limited(at.Origin, 160), Category = Limited(at.Category, 160), ContractQuantity = contract, ContractText = contractText,
                QuantityText = quantityText, Price = price, Note = Limited(at.Note, 1200), SourceRow = number
            });
            if (lines.Count > MaxLines || groups.Count > MaxGroups) throw new InvalidDataException();
        }
        if (lines.Count == 0) throw new InvalidDataException();
        return new(sheet.Name, new(groups.ToArray(), lines.ToArray()), issues.ToArray(), hasPrices, null);

        Guid Root(Group row)
        {
            while (row.Parent is Guid parent) row = groups.Single(item => item.Key == parent);
            return row.Key;
        }
    }

    /// <summary>
    /// Splits a quantity cell into a number and its original text. Blank stays blank, "Lot" stays text, and "80m2" becomes 80
    /// only when the row is measured in the same unit.
    /// </summary>
    private static (decimal? Value, string? Text) Amount(ProcurementWorkbook.Cell? cell, string? unit, Action<string, string?> issue)
    {
        if (cell?.Invalid == true) { issue("invalid_quantity", cell.Value); return (null, Short(cell.Value, 160)); }
        var text = ProcurementWorkbookMapping.Value(cell);
        if (text.Length == 0) return (null, null);
        if (ProcurementWorkbookMapping.Numeric(cell) is { } number)
        {
            if (number < 0) { issue("invalid_quantity", text); return (null, Short(text, 160)); }
            return (decimal.Round(number, 8), null);
        }
        if (Measured().Match(text) is { Success: true } match)
        {
            var value = ProcurementWorkbookMapping.Numeric(new(match.Groups[1].Value, false, false));
            if (value is >= 0 && ProcurementNormDrafts.SameUnit(match.Groups[2].Value, unit)) return (decimal.Round(value.Value, 8), Short(text, 160));
            issue("quantity_unit_mismatch", text);
        }
        return (null, Short(text, 160));
    }

    private static int? Roman(string text)
    {
        var total = 0;
        var previous = 0;
        foreach (var letter in text.Reverse())
        {
            var value = letter switch { 'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, 'C' => 100, _ => 0 };
            if (value == 0) return null;
            total += value < previous ? -value : value;
            previous = Math.Max(previous, value);
        }
        return total == 0 ? null : total;
    }

    private static string? Short(string? text, int limit) => string.IsNullOrEmpty(text) ? null : text.Length > limit ? text[..limit] : text;

    /// <summary>Keeps line and group identities when the file describes a draft that already exists.</summary>
    internal static Matched Match(Content existing, Content incoming, bool append)
    {
        if (append)
        {
            var shared = MapGroups(existing, incoming);
            var extra = incoming.Groups.Where(row => shared[row.Key] == row.Key).Select(row => row with { Parent = row.Parent is Guid parent ? shared[parent] : null });
            var more = incoming.Lines.Select(row => row with { Group = row.Group is Guid key ? shared[key] : null }).ToArray();
            return new(new([.. existing.Groups, .. extra], [.. existing.Lines, .. more]), existing.Lines.Length, more.Length, 0);
        }
        var map = MapGroups(existing, incoming);
        var groups = incoming.Groups.Select(row => row with { Key = map[row.Key], Parent = row.Parent is Guid parent ? map[parent] : null }).ToArray();
        var used = new HashSet<Guid>();
        var exact = existing.Lines.GroupBy(row => (row.Group, Code(row), Unit(row))).ToDictionary(rows => rows.Key, rows => new Queue<Line>(rows));
        var lines = incoming.Lines.Select(row => row with { Group = row.Group is Guid key ? map[key] : null }).ToArray();
        var pairs = new Line?[lines.Length];
        for (var i = 0; i < lines.Length; i++)
            if (exact.TryGetValue((lines[i].Group, Code(lines[i]), Unit(lines[i])), out var queue) && queue.TryDequeue(out var found)) used.Add((pairs[i] = found).Key);
        // A line that moved to another group is recognized only while its code is unambiguous on both sides.
        var left = existing.Lines.Where(row => !used.Contains(row.Key)).ToLookup(row => (Code(row), Unit(row)));
        var open = lines.Where((_, i) => pairs[i] is null).ToLookup(row => (Code(row), Unit(row)));
        for (var i = 0; i < lines.Length; i++)
            if (pairs[i] is null && left[(Code(lines[i]), Unit(lines[i]))].Take(2).ToArray() is [var moved] && open[(Code(lines[i]), Unit(lines[i]))].Take(2).Count() == 1)
                used.Add((pairs[i] = moved).Key);
        // A blank price column states nothing, so a known price is kept.
        var result = lines.Select((row, i) => pairs[i] is { } prior
            ? row with { Key = prior.Key, MaterialId = prior.MaterialId, Price = row.Price ?? prior.Price, Pricer = prior.Pricer } : row).ToArray();
        return new(new(groups, result), used.Count, result.Length - used.Count, existing.Lines.Length - used.Count);

        static string Code(Line row) => row.Code.Trim().ToUpperInvariant();
        static string Unit(Line row) => ProcurementNormDrafts.UnitKey(row.Unit);
    }

    private static Dictionary<Guid, Guid> MapGroups(Content existing, Content incoming)
    {
        var known = Paths(existing.Groups).GroupBy(row => ProcurementNormDrafts.TextKey(row.Value)).ToDictionary(rows => rows.Key, rows => new Queue<Guid>(rows.Select(row => row.Key)));
        var paths = Paths(incoming.Groups);
        return incoming.Groups.ToDictionary(row => row.Key, row => known.TryGetValue(ProcurementNormDrafts.TextKey(paths[row.Key]), out var keys) && keys.TryDequeue(out var key) ? key : row.Key);
    }

    private static async Task<IResult> Export(Guid id, Guid revisionId, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)
            || !(await access.ProjectIds(http.User, ProcurementAction.ReportExport, ct)).Contains(id)) return Results.NotFound();
        var revision = await (from row in db.Set<NormRevision>() join project in db.Set<Project>() on row.ProjectId equals project.Id
                              where row.Id == revisionId && row.ProjectId == id select new { row.Revision, project.Code, project.Name }).SingleOrDefaultAsync(ct);
        if (revision is null) return Results.NotFound();
        var content = await Load(db, revisionId, ct);
        if (!(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id)) content = HidePrices(content);
        var names = await (from material in db.Set<Material>() join link in db.Set<ProjectMaterial>() on material.Id equals link.MaterialId
                           where link.ProjectId == id select new { material.Id, material.Name }).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        content = content with { Lines = content.Lines.Select(row => row.Description is null && row.MaterialId is Guid key ? row with { Description = names.GetValueOrDefault(key) } : row).ToArray() };
        UsageSummary? usage = (await access.ProjectIds(http.User, ProcurementAction.ProposalRead, ct)).Contains(id)
            ? Summarize(content.Lines, await Commitments(db, id, ct)) : null;
        var bytes = Build(content, usage, $"Dự án: {revision.Code} - {revision.Name}", $"Phiên bản định mức: {revision.Revision}");
        return Results.File(bytes, ProcurementWorkbook.ContentType, "Dinh muc vat tu.xlsx");
    }

    /// <summary>The saved draft in the import layout, or an empty form when a template is asked for.</summary>
    private static async Task<IResult> ExportDraft(Guid id, bool? template, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var project = await db.Set<Project>().Where(row => row.Id == id).Select(row => new { row.Code, row.Name }).SingleAsync(ct);
        var content = new Content([], []);
        if (template != true)
        {
            var draft = await db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
            if (draft is null) return Results.NotFound();
            content = ProcurementNormDrafts.Read(draft);
            if (!(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id)) content = HidePrices(content);
        }
        return Results.File(Build(content, null, $"Dự án: {project.Code} - {project.Name}", template == true ? "Mẫu nhập định mức" : "Bản nháp định mức"),
            ProcurementWorkbook.ContentType, template == true ? "Mau dinh muc.xlsx" : "Dinh muc nhap.xlsx");
    }

    internal static byte[] Build(Content content, UsageSummary? usage, string project, string version)
    {
        var extra = usage is null ? Array.Empty<object?>() : ["KL đã đề xuất", "KL đã duyệt mua", "KL đã đặt mua", "KL đã nhận", "Hạn mức còn lại"];
        List<object?[]> rows = [["DANH MỤC PHÊ DUYỆT HẠN MỨC VẬT TƯ"], [project], [version], [], [.. Headings, .. extra]];
        var children = content.Groups.ToLookup(row => row.Parent);
        var lines = content.Lines.ToLookup(row => row.Group);
        foreach (var row in lines[null]) rows.Add(Cells(row));
        foreach (var group in children[null]) AddGroup(group);

        void AddGroup(Group group)
        {
            rows.Add([group.Number, group.Name, group.Note]);
            foreach (var row in lines[group.Key]) rows.Add(Cells(row));
            foreach (var child in children[group.Key]) AddGroup(child);
        }
        object?[] Cells(Line row)
        {
            var used = usage?.Lines.GetValueOrDefault(row.Key) ?? new Usage();
            return [row.Number is { } number && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var index) ? index : row.Number, row.Code, row.Description,
                row.Specification, row.Category, row.Brand, row.Origin, row.Unit, row.ContractText is null ? row.ContractQuantity : row.ContractText,
                row.QuantityText is null ? row.Quantity : row.QuantityText, row.Price, Product(row), row.Note,
                .. usage is null ? Array.Empty<object?>() : [used.Requested, used.Approved, used.Ordered, used.Received, row.Quantity - used.Requested]];
        }

        // Quantities are added only within one material and unit. Text quantities are listed beside the sum, never counted as zero.
        List<object?[]> totals = [["TỔNG HỢP THEO MÃ VẬT TƯ"], [project], [version], [], ["STT", "Mã Hàng", "Nội dung", "Đơn vị", "Số dòng", "KL theo HĐ", "KL BVTC được duyệt",
            "KL không phải số", "Thành tiền", "Phân bổ theo hạng mục", .. usage is null ? Array.Empty<object?>() : ["KL đã đề xuất", "KL chưa phân bổ dòng", "Hạn mức còn lại"]]];
        var paths = Paths(content.Groups);
        var position = 0;
        foreach (var same in content.Lines.GroupBy(row => (Code: row.Code.ToUpperInvariant(), Unit: ProcurementNormDrafts.UnitKey(row.Unit))))
        {
            var first = same.First();
            var texts = same.SelectMany(row => new[] { row.ContractQuantity is null ? row.ContractText : null, row.Quantity is null ? row.QuantityText : null }).OfType<string>().Distinct();
            var quantity = Sum(same.Select(row => row.Quantity));
            var requested = same.Sum(row => usage?.Lines.GetValueOrDefault(row.Key)?.Requested ?? 0);
            var open = first.MaterialId is Guid material ? usage?.Unallocated.GetValueOrDefault(material)?.Requested ?? 0 : 0;
            totals.Add([++position, first.Code, first.Description, first.Unit, same.Count(), Sum(same.Select(row => row.ContractQuantity)), quantity, string.Join(", ", texts),
                same.All(row => Product(row).HasValue) ? Sum(same.Select(Product)) : null,
                string.Join("; ", same.Select(row => $"{(row.Group is Guid key ? paths[key] : "Chưa phân loại")}: {row.QuantityText ?? row.Quantity?.ToString("0.########", CultureInfo.InvariantCulture) ?? "trống"}")),
                .. usage is null ? Array.Empty<object?>() : [requested + open, open, quantity - requested - open]]);
        }
        ProcurementWorkbook.TemplateColumn[] widths = [new(8), new(30, true), new(56, true), new(18, true), new(12, true), new(18, true), new(14, true), new(12, true),
            new(16), new(20), new(16), new(18), new(28, true), new(16), new(16), new(16), new(16), new(18)];
        return ProcurementWorkbook.Write([new(SheetName, rows, widths), new("Tổng hợp theo mã", totals,
            [new(8), new(30, true), new(56, true), new(12, true), new(10), new(16), new(20), new(20, true), new(18), new(70, true), new(16), new(22), new(18)])]);
    }

    private static decimal? Product(Line row)
    {
        try { return row.Quantity * row.Price; } catch (OverflowException) { return null; }
    }

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        var known = values.OfType<decimal>().ToArray();
        return known.Length == 0 ? null : known.Sum();
    }

    [GeneratedRegex(@"^([0-9][0-9.,]*)\s*([^0-9\s].*)$", RegexOptions.CultureInvariant)] private static partial Regex Measured();
    [GeneratedRegex(@"^(tổng cộng|cộng)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Total();
}
