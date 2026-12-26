using Intech.Procurement.Domain;
using static Intech.Api.Procurement.ProcurementWorkbook;
using static Intech.Api.Procurement.ProcurementQuotationCommands;

namespace Intech.Api.Procurement;

internal static partial class ProcurementWorkbookMapping
{
    internal sealed record QuoteMaterial(Guid Line, string? Code, string? Unit, decimal? Quantity, int Position, string Description);
    internal sealed record QuoteSupplier(Guid Id, string Name);
    internal sealed record QuotePreviewRow(int Row, string Code, string Unit, decimal? Quantity, decimal?[] Prices,
        string Description, bool Fee, string? SuggestedCode);
    internal sealed record QuoteSheet(string Sheet, string[] Suppliers, int? Selected, QuotePreviewRow[] Items, Issue[] Errors, QuoteInput? Draft);

    internal static QuoteSheet[] ReadQuotes(IReadOnlyList<Sheet> sheets, string fileName, string projectCode, string? number, Guid revision,
        QuoteMaterial[] materials, QuoteSupplier[] suppliers)
    {
        var results = new List<QuoteSheet>();
        foreach (var sheet in sheets.Where(s => !s.Name.Equals("ĐMVT", StringComparison.OrdinalIgnoreCase)))
        {
            var header = Header(sheet, 10000);
            if (header == 0 || !sheet.Rows.TryGetValue(header + 1, out var sub)) continue;
            var columns = sub.Where(cell => Starts(Value(cell.Value), PriceHeading))
                .OrderBy(cell => cell.Key.Length).ThenBy(cell => cell.Key, StringComparer.Ordinal)
                .Where(cell => Value(sheet.At(header, cell.Key)).ToUpperInvariant() is not ("ĐM" or "ĐMVT" or "ĐỊNH MỨC"))
                .Select(cell => cell.Key).ToArray();
            if (columns.Length == 0) continue;
            if (columns.Length > 3) throw new InvalidDataException();
            var (project, proposal, _) = FileContext(sheet, fileName, false);
            var issues = new List<Issue>();
            if (project is not null && !project.Equals(projectCode, StringComparison.OrdinalIgnoreCase))
                issues.Add(new(null, "workbook_project_mismatch"));
            if (proposal is not null && !proposal.Equals(number, StringComparison.OrdinalIgnoreCase))
                issues.Add(new(null, "workbook_proposal_mismatch"));
            var names = columns.Select(column => Value(sheet.At(header, column))).ToArray();
            var ids = names.Select(name => suppliers.Where(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Id).Distinct().Take(2).ToArray()).ToArray();
            if (ids.Any(match => match.Length != 1) || ids.SelectMany(item => item).Distinct().Count() != columns.Length)
                issues.Add(new(header, "supplier_unresolved"));
            var codeColumn = Column(sheet, header, MaterialHeading, exact: true);
            var descriptionColumn = Column(sheet, header, DescriptionHeading);
            var vatColumn = Column(sheet, header + 1, "VAT") ?? Column(sheet, header, "VAT");
            var unitColumn = Column(sheet, header, UnitHeading) ?? Column(sheet, header, "đvt", exact: true);
            var quantityColumn = Column(sheet, header + 1, CurrentQuantityHeading) ?? Column(sheet, header, CurrentQuantityHeading);
            if (unitColumn is null || quantityColumn is null) throw new InvalidDataException();

            var marked = Enumerable.Range(0, columns.Length).Where(i => sheet.At(header, columns[i])?.Yellow == true
                || sheet.At(header + 1, columns[i])?.Yellow == true).ToHashSet();
            var rows = new List<QuotePreviewRow>();
            var lines = columns.Select(_ => new List<QuoteLineInput>()).ToArray();
            var fees = columns.Select(_ => new List<QuoteFeeInput>()).ToArray();
            var terms = columns.Select(_ => new string?[3]).ToArray();
            var seen = new HashSet<Guid>();
            foreach (var row in sheet.Rows.Keys.Where(row => row > header + 1))
            {
                var code = Value(sheet.At(row, codeColumn));
                var desc = Value(sheet.At(row, descriptionColumn));
                if (Starts(code, "tổng lỗi") || Starts(Value(sheet.At(row, "A")), "tổng lỗi")) break;
                var term = TermSlot(code.Length > 0 ? code : desc);
                if (term >= 0)
                {
                    for (var i = 0; i < columns.Length; i++)
                    {
                        var value = Value(sheet.At(row, columns[i]));
                        if (value.Length == 0) value = Value(sheet.At(row, NextColumn(columns[i])));
                        if (value.Length > 400 || terms[i][term] is string existing && existing != value)
                            issues.Add(new(row, "invalid_quotation_terms"));
                        else if (value.Length > 0) terms[i][term] = value;
                    }
                    continue;
                }
                if (code.Length == 0 && desc.Length == 0 || new[] { code, desc }.Any(v => Starts(v, "tổng cộng") ||
                    Starts(v, "thuế") || Starts(v, "tổng tiền sau thuế"))) continue;
                if (code.Length != 0 && desc.Length != 0 && code.All(char.IsAsciiDigit) && desc.All(char.IsAsciiDigit)) continue;
                if (rows.Count >= 500) throw new InvalidDataException();
                var quantity = Numeric(sheet.At(row, quantityColumn));
                var unit = Value(sheet.At(row, unitColumn));
                var vatCell = sheet.At(row, vatColumn);
                var vat = Numeric(vatCell);
                if ((vatCell?.Invalid == true || Value(vatCell).Length != 0) && (vat is not (>= 0 and <= 100) || decimal.Round(vat.Value, 6) != vat))
                    issues.Add(new(row, "invalid_vat_rate", vatColumn));
                var prices = columns.Select(column => Numeric(sheet.At(row, column))).ToArray();
                var fee = code.Length == 0 && IsFee(desc);
                var ordinal = int.TryParse(Value(sheet.At(row, "A")), out var index) && index > 0 ? index - 1 : (int?)null;
                var suggestion = code.Length == 0 && !fee ? Suggest(materials, desc, ordinal) : null;
                rows.Add(new(row, code, unit, quantity, prices, desc, fee, suggestion));
                for (var i = 0; i < columns.Length; i++)
                {
                    var cell = sheet.At(row, columns[i]);
                    if (cell?.Yellow == true) marked.Add(i);
                    if ((cell?.Invalid == true || Value(cell).Length != 0) && !ValidNumber(prices[i], false))
                        issues.Add(new(row, "invalid_price", columns[i]));
                }
                if (code.Length == 0)
                {
                    if (!fee) issues.Add(new(row, "missing_quotation_code", codeColumn));
                    else if (!ValidNumber(quantity, true) || desc.Length > 400 || unit.Length > 160 || fees[0].Count >= 100)
                        issues.Add(new(row, "invalid_quotation_fee"));
                    else for (var i = 0; i < columns.Length; i++)
                        fees[i].Add(new(desc, unit, quantity!.Value, prices[i], vat, row));
                    continue;
                }
                var match = materials.Where(item => code.Equals(item.Code, StringComparison.OrdinalIgnoreCase)
                    && unit.Equals(item.Unit, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (match.Length > 1)
                {
                    var withQuantity = match.Where(item => item.Quantity == quantity).ToArray();
                    match = withQuantity.Length == 1 ? withQuantity :
                        withQuantity.Where(item => ordinal == item.Position).Take(2).ToArray();
                }
                if (match.Length != 1 || !seen.Add(match[0].Line))
                {
                    issues.Add(new(row, "quotation_line_unresolved"));
                    continue;
                }
                if (!ValidNumber(quantity, true) || quantity != match[0].Quantity)
                {
                    issues.Add(new(row, "quotation_quantity_mismatch", quantityColumn));
                    continue;
                }
                for (var i = 0; i < columns.Length; i++)
                    lines[i].Add(new(match[0].Line, quantity!.Value, prices[i], vat, null));
            }
            if (seen.Count == 0) issues.Add(new(null, "invalid_row_count"));
            if (marked.Count > 1) issues.Add(new(header, "ambiguous_supplier_selection"));
            int? selected = marked.Count == 1 ? marked.Single() : columns.Length == 1 ? 0 : null;
            var draft = issues.Count > 0 ? null : new QuoteInput(revision, selected.HasValue ? ids[selected.Value][0] : null,
                ids.Select((supplier, i) => new QuoteOptionInput(supplier[0], null, null, terms[i][0], terms[i][1], terms[i][2],
                    lines[i].ToArray(), fees[i].ToArray())).ToArray());
            results.Add(new(sheet.Name, names, selected, rows.ToArray(), issues.ToArray(), draft));
        }
        if (results.Count == 0) throw new InvalidDataException();
        return results.ToArray();
    }

    private static int TermSlot(string label) => Fold(label).Trim().TrimEnd(':') switch
    {
        "thoi gian giao hang" or "dieu kien giao hang" => 0,
        "thanh toan" or "dieu kien thanh toan" => 1,
        "thoi gian bao hanh" or "bao hanh" => 2,
        _ => -1
    };

    private static bool IsFee(string description)
    {
        var text = " " + Fold(description) + " ";
        return new[] { " van chuyen ", " phi ", " cuoc ", " boc xep ", " lap dat " }.Any(text.Contains);
    }

    private static string? Suggest(QuoteMaterial[] materials, string description, int? ordinal)
    {
        if (ordinal is int row && materials.SingleOrDefault(item => item.Position == row)?.Code is string code) return code;
        var words = description.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length > 2).Distinct().ToArray();
        var candidates = materials.Where(item => item.Code is not null).Select(item => new { item.Code,
                Score = words.Count(word => item.Description.Contains(word, StringComparison.OrdinalIgnoreCase)) })
            .Where(item => item.Score >= 2).GroupBy(item => item.Code).Select(items => new { Code = items.Key, Score = items.Max(item => item.Score) })
            .OrderByDescending(item => item.Score).Take(2).ToArray();
        return candidates.Length == 1 || candidates.Length == 2 && candidates[0].Score > candidates[1].Score ? candidates[0].Code : null;
    }
}
