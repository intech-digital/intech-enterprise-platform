using System.Globalization;
using System.Text.RegularExpressions;
using static Intech.Api.Procurement.ProcurementWorkbook;

namespace Intech.Api.Procurement;

internal static partial class ProcurementWorkbookMapping
{
    internal sealed record Issue(int? Row, string Code, string? Column = null);
    internal sealed record Row(int Number, string Code, string Unit, decimal? Quantity, decimal? Price, DateOnly? RequiredOn,
        string? Description = null, string? Category = null);
    internal sealed record Input(string Sheet, string? ProjectCode, string? SourceNumber, DateOnly? Date, Row[] Rows, Issue[] Issues);
    internal sealed record CatalogInput(string Sheet, int[] Rows, ProcurementCatalogConventions.CodeParts[] Parts);

    internal static CatalogInput ReadCatalog(IReadOnlyList<Sheet> workbook)
    {
        var sheet = workbook.FirstOrDefault(item => Contains(item.Name, "thư viện")) ?? workbook[0];
        var titles = sheet.Rows.Where(row => row.Key <= 15).Select(row => (row.Key, Cells: row.Value
            .Where(cell => cell.Key.Length == 1 && cell.Key[0] <= 'T').ToDictionary(cell => cell.Key, cell => Fold(Value(cell.Value)))))
            .FirstOrDefault(row => row.Cells.Values.Any(title => Contains(title, Fold(SpecificationHeading))));
        var header = titles.Key;
        string? Find(string title) => titles.Cells?.FirstOrDefault(cell => Contains(cell.Value, title)).Key;
        var p = titles.Cells?.Where(cell => Contains(cell.Value, Fold(CatalogCategoryHeading))).OrderBy(cell => cell.Key).LastOrDefault().Key;
        var r = Find(Fold(SpecificationHeading));
        var columns = header == 0 || p is null || r is null
            ? new string?[] { "B", "C", "D", "E", "F", "G", "H" }
            : [p, Find("ma vat tu") ?? Find("loai vat tu"), r, Find("hang san xuat") ?? Find("ma hang"),
                Find("xuat xu") ?? Find("nuoc"), Find("don vi"), Find("ten")];
        var rows = new List<int>();
        var parts = new List<ProcurementCatalogConventions.CodeParts>();
        foreach (var number in sheet.Rows.Keys.Where(number => number > Math.Max(1, header)))
        {
            var values = columns.Select(column => sheet.At(number, column)).Select(cell => cell?.Invalid == true ? "" : Value(cell)).ToArray();
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            if (parts.Count >= 500) throw new InvalidDataException();
            rows.Add(number);
            parts.Add(new(values[0], values[1], values[2], values[3], values[4], values[5], values[6]));
        }
        if (parts.Count == 0) throw new InvalidDataException();
        return new CatalogInput(sheet.Name, rows.ToArray(), parts.ToArray());
    }

    internal static string Fold(string text) => new string(text.ToLowerInvariant().Replace('đ', 'd')
        .Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    internal static Input Read(IReadOnlyList<Sheet> workbook, string kind, string fileName)
    {
        var norm = kind == "norm";
        Sheet? sheet;
        var header = 0;
        if (norm)
        {
            if (!workbook.Any(IsPricedSummary))
                throw new InvalidDataException();
            sheet = workbook.FirstOrDefault(x => !x.Name.StartsWith("TH", StringComparison.OrdinalIgnoreCase)
                && x.Name.EndsWith("BM01_ÁP GIÁ", StringComparison.OrdinalIgnoreCase))
                ?? workbook.FirstOrDefault(x => !x.Name.StartsWith("TH", StringComparison.OrdinalIgnoreCase)
                    && Contains(x.Name, "áp giá") && !Contains(x.Name, "thầu"));
            if (sheet is not null) header = Header(sheet, 10000);
        }
        else
        {
            var candidates = workbook.Where(x => !x.Name.Equals("ĐMVT", StringComparison.OrdinalIgnoreCase))
                .Select(x => (Sheet: x, Header: Header(x, 20)))
                .Where(x => x.Header > 0 && Column(x.Sheet, x.Header + 1, CurrentQuantityHeading) is not null
                    || x.Header > 0 && Column(x.Sheet, x.Header, CurrentQuantityHeading) is not null)
                .OrderByDescending(x => Contains(x.Sheet.Name, "lệnh đề xuất") || Contains(Value(x.Sheet.At(1, "A")), "lệnh đề xuất"));
            (sheet, header) = candidates.FirstOrDefault();
        }
        if (sheet is null || header == 0) throw new InvalidDataException();

        var codeColumn = Column(sheet, header, MaterialHeading, exact: true)!;
        var descriptionColumn = Column(sheet, header, DescriptionHeading);
        var categoryColumn = Column(sheet, header, CategoryHeading);
        var unitColumn = Column(sheet, header, UnitHeading) ?? Column(sheet, header, "đvt", exact: true);
        var quantityColumn = norm ? Column(sheet, header, ApprovedQuantityHeading) : Column(sheet, header + 1, CurrentQuantityHeading) ?? Column(sheet, header, CurrentQuantityHeading);
        var alternativeQuantity = norm ? Column(sheet, header, "bvtc") : null;
        var priceColumn = norm ? Column(sheet, header, PriceHeading) : null;
        var dateColumn = norm ? null : Column(sheet, header, DeliveryHeading);
        if (unitColumn is null || quantityColumn is null && alternativeQuantity is null || norm && categoryColumn is null)
            throw new InvalidDataException();

        var (project, sourceNumber, businessDate) = FileContext(sheet, fileName, norm);
        var rows = new List<Row>();
        var issues = new List<Issue>();
        var maximum = norm ? 1000 : 500;
        DateOnly? required = null;
        string? lastCode = null;
        foreach (var (number, _) in sheet.Rows.Where(entry => entry.Key >= header + (norm ? 1 : 2)))
        {
            var code = Value(sheet.At(number, codeColumn));
            var description = Value(sheet.At(number, descriptionColumn));
            var first = Value(sheet.At(number, "A"));
            if (Starts(code, norm ? "tổng cộng" : "tổng lỗi") || Starts(norm ? description : first, norm ? "tổng cộng" : "tổng lỗi")) break;
            if (norm && Value(sheet.At(number, categoryColumn)).Length == 0) continue;
            if (!norm && code.Length > 0 && description.Length > 0 && code.All(char.IsAsciiDigit) && description.All(char.IsAsciiDigit)) continue;

            var quantityCell = sheet.At(number, quantityColumn);
            var quantity = Numeric(quantityCell);
            if (norm && Value(quantityCell).Length == 0 && quantityCell?.Invalid != true)
            {
                quantityCell = sheet.At(number, alternativeQuantity);
                quantity = Numeric(quantityCell);
            }
            if (!norm && first.Length > 0 && !first.All(char.IsAsciiDigit) && Value(quantityCell).Length == 0 && quantityCell?.Invalid != true)
            {
                required = null;
                continue;
            }
            if (norm && code.Length == 0 && first.Length == 0 && quantity.HasValue && lastCode is not null)
                code = lastCode;
            if (code.Length == 0 && description.Length == 0) continue;
            if (code.Length > 0) lastCode = code;
            if (rows.Count == maximum)
            {
                issues.Add(new(number, "invalid_row_count"));
                break;
            }

            var unitCell = sheet.At(number, unitColumn);
            var unit = Value(unitCell);
            // The normative workbook sometimes places an origin code under the unit header.
            if (norm && unit.Length is >= 1 and <= 3 && unit.All(char.IsAsciiLetterUpper))
            {
                var next = sheet.At(number, NextColumn(unitColumn));
                if (Value(next).Length > 0 && Numeric(next) is null && next?.Invalid != true) unit = Value(next);
            }
            var priceCell = sheet.At(number, priceColumn);
            var price = Numeric(priceCell);
            var dateCell = sheet.At(number, dateColumn);
            var date = Date(dateCell);
            if (date.HasValue) required = date;
            if (code.Length is 0 or > 160 || sheet.At(number, codeColumn)?.Invalid == true) issues.Add(new(number, "invalid_material_code", codeColumn));
            if (unit.Length is 0 or > 160 || unitCell?.Invalid == true) issues.Add(new(number, "invalid_unit", unitColumn));
            if (!ValidNumber(quantity, positive: true)) issues.Add(new(number, "invalid_quantity", quantityColumn ?? alternativeQuantity));
            if ((Value(priceCell).Length != 0 || priceCell?.Invalid == true) && !ValidNumber(price, positive: false)) issues.Add(new(number, "invalid_price", priceColumn));
            if ((Value(dateCell).Length != 0 || dateCell?.Invalid == true) && !date.HasValue) issues.Add(new(number, "invalid_delivery_date", dateColumn));
            rows.Add(new Row(number, code, unit, quantity, price, required, norm && description.Length is > 0 and <= 2000 ? description : null,
                norm && Value(sheet.At(number, categoryColumn)) is { Length: <= 160 } category ? category : null));
        }
        if (rows.Count == 0) issues.Add(new(null, "invalid_row_count"));
        return new Input(sheet.Name, project, sourceNumber, businessDate, rows.ToArray(), issues.ToArray());
    }

    internal static bool IsPricedSummary(Sheet sheet) => sheet.Name.StartsWith("TH_", StringComparison.OrdinalIgnoreCase) && Contains(sheet.Name, "áp giá");

    private static (string? Code, string? Number, DateOnly? Date) FileContext(Sheet sheet, string fileName, bool norm)
    {
        var labels = sheet.Rows.TakeWhile(x => x.Key <= 9).SelectMany(x => x.Value.Values).Select(Value).ToArray();
        var fromName = fileName.IndexOf('_') is var underscore && underscore > 0 ? fileName[..underscore].Trim() : null;
        var fromHeader = labels.Select(line => ProjectLabel().Match(line)).FirstOrDefault(match => match.Success)?.Groups[1].Value;
        if (fromName is not null && fromHeader is not null && !fromName.Equals(fromHeader, StringComparison.OrdinalIgnoreCase))
            throw new ProcurementWorkbookFault("workbook_name_mismatch", sheet.Name, value: fromHeader);
        if (norm) return (fromName ?? fromHeader, fileName, null);
        var fromFile = ProposalNumber().Match(fileName);
        var label = labels.Select(line => ProposalLabel().Match(line)).FirstOrDefault(match => match.Success);
        var date = labels.Select(line => DateLabel().Match(line)).FirstOrDefault(match => match.Success);
        return (fromName ?? fromHeader, fromFile.Success ? "ĐX-" + fromFile.Groups[1].Value : label?.Groups[1].Value,
            date is null ? null : Date(new Cell(date.Groups[1].Value, false, false)));
    }

    private static int Header(Sheet sheet, int limit) => sheet.Rows.TakeWhile(row => row.Key <= limit)
        .FirstOrDefault(row => row.Value.Values.Any(cell => Value(cell).Equals(MaterialHeading, StringComparison.OrdinalIgnoreCase))).Key;

    private static string? Column(Sheet sheet, int row, string title, bool exact = false) => sheet.Rows.TryGetValue(row, out var cells)
        ? cells.FirstOrDefault(column => exact ? Value(column.Value).Equals(title, StringComparison.OrdinalIgnoreCase) : Contains(Value(column.Value), title)).Key
        : null;

    private static string NextColumn(string column)
    {
        var letters = column.ToCharArray();
        for (var i = letters.Length - 1; i >= 0; i--)
        {
            if (letters[i] != 'Z') { letters[i]++; return new string(letters); }
            letters[i] = 'A';
        }
        return "A" + new string(letters);
    }

    internal static string Value(Cell? cell) => cell is null ? "" : Spaces().Replace(cell.Value.Trim().Normalize(), " ");
    private static bool Contains(string text, string fragment) => text.Contains(fragment, StringComparison.OrdinalIgnoreCase);
    private static bool Starts(string text, string fragment) => text.StartsWith(fragment, StringComparison.OrdinalIgnoreCase);
    private static bool ValidNumber(decimal? value, bool positive) => value is >= 0 and <= 99999999999999999999m
        && (!positive || value > 0) && value == decimal.Round(value.Value, 8);

    internal static decimal? Numeric(Cell? cell)
    {
        if (cell is null || cell.Invalid) return null;
        var text = Spaces().Replace(cell.Value, "");
        if (!cell.Numeric && !NumericText().IsMatch(text)) return null;
        if (!cell.Numeric) text = VietnameseNumber().IsMatch(text) ? text.Replace(".", "").Replace(',', '.') : text.Replace(",", "");
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static DateOnly? Date(Cell? cell)
    {
        if (cell is null || cell.Invalid) return null;
        if (cell.Numeric && Numeric(cell) is > 20000 and < 80000 and var serial)
            return new DateOnly(1899, 12, 30).AddDays((int)serial);
        return DateOnly.TryParseExact(Value(cell), ["d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) ? date : null;
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Spaces();
    [GeneratedRegex(@"^-?[0-9.,]+$", RegexOptions.CultureInvariant)] private static partial Regex NumericText();
    [GeneratedRegex(@"^-?\d{1,3}(\.\d{3})+(,\d+)?$", RegexOptions.CultureInvariant)] private static partial Regex VietnameseNumber();
    [GeneratedRegex(@"^mã dự án\s*:\s*([^\s(]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ProjectLabel();
    [GeneratedRegex(@"(?:^|[_\s-])[ĐD]X[-_\s]*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ProposalNumber();
    [GeneratedRegex(@"^(?:số đề xuất|lần đề xuất)\s*:\s*(.+?)(?:\s+ngày đề xuất|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ProposalLabel();
    [GeneratedRegex(@"ngày đề xuất\s*:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex DateLabel();
}
