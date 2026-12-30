using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Intech.Api.Procurement;

internal static class ProcurementWorkbook
{
    internal const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    internal const int UploadLimit = 4 * 1024 * 1024;
    private const int ExpandedLimit = 24 * 1024 * 1024;
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";

    internal sealed record Cell(string Value, bool Numeric, bool Invalid, bool Yellow = false);
    internal sealed record Sheet(string Name, SortedDictionary<int, Dictionary<string, Cell>> Rows)
    {
        internal Cell? At(int row, string? column) => column is not null && Rows.TryGetValue(row, out var cells)
            ? cells.GetValueOrDefault(column) : null;
    }

    internal sealed record ExportSheet(string Name, IEnumerable<object?[]> Rows, TemplateColumn[]? Columns = null, int HeaderRows = 0,
        bool OnePage = false, string[]? Merges = null);
    /// <summary>A value with its own look, for sheets that are printed.</summary>
    internal sealed record Styled(object? Value, CellLook Look);
    internal enum CellLook { Title = 3, Text = 4, Number = 5, Head = 6, Chosen = 7, Total = 8, ChosenHead = 9, ChosenText = 10 }
    internal sealed record TemplateColumn(int Width, bool Text = false);

    internal static IReadOnlyList<Sheet> Read(byte[] bytes, bool readHighlights = false)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.Entries.Count is < 3 or > 256 || zip.Entries.Sum(entry => (decimal)entry.Length) > ExpandedLimit
            || zip.Entries.Select(entry => entry.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != zip.Entries.Count)
            throw new InvalidDataException();
        var types = ReadXml(zip, "[Content_Types].xml");
        if (!types.Root!.Elements(Types + "Override").Any(entry => (string?)entry.Attribute("PartName") == "/xl/workbook.xml"
                && (string?)entry.Attribute("ContentType") == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")
            || zip.Entries.Any(entry => entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                || entry.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException();
        foreach (var entry in zip.Entries.Where(entry => entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
            if (ReadXml(zip, entry.FullName).Root!.Elements(Package + "Relationship")
                .Any(relation => string.Equals((string?)relation.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException();

        var workbook = ReadXml(zip, "xl/workbook.xml");
        if ((string?)workbook.Root!.Element(Main + "workbookPr")?.Attribute("date1904") is "1" or "true")
            throw new InvalidDataException();
        var relations = ReadXml(zip, "xl/_rels/workbook.xml.rels").Root!.Elements(Package + "Relationship")
            .Where(relation => (string?)relation.Attribute("Type") == Office.NamespaceName + "/worksheet")
            .ToLookup(relation => (string?)relation.Attribute("Id"), relation => (string?)relation.Attribute("Target"));
        var definitions = workbook.Root.Element(Main + "sheets")?.Elements(Main + "sheet").ToArray();
        if (definitions is not { Length: > 0 and <= 24 }) throw new InvalidDataException();
        var strings = zip.GetEntry("xl/sharedStrings.xml") is null ? [] : ReadXml(zip, "xl/sharedStrings.xml")
            .Root!.Elements(Main + "si").Select(RichText).ToArray();

        var yellowStyles = readHighlights && zip.GetEntry("xl/styles.xml") is not null
            ? Highlights(ReadXml(zip, "xl/styles.xml")) : new HashSet<int>();
        var sheets = new List<Sheet>();
        foreach (var definition in definitions)
        {
            var targets = relations[(string?)definition.Attribute(Office + "id")].ToArray();
            if (targets.Length != 1 || string.IsNullOrEmpty(targets[0])) throw new InvalidDataException();
            var path = targets[0]!.StartsWith('/') ? targets[0]![1..] : "xl/" + targets[0];
            if (!path.StartsWith("xl/worksheets/", StringComparison.Ordinal) || path[14..].Contains('/')
                || !path.EndsWith(".xml", StringComparison.Ordinal) || path.Contains('\\'))
                throw new InvalidDataException();
            var name = (string?)definition.Attribute("name") ?? throw new InvalidDataException();
            sheets.Add(ReadSheet(name, ReadXml(zip, path), strings, yellowStyles));
        }
        return sheets;
    }

    private static HashSet<int> Highlights(XDocument styles)
    {
        var fills = styles.Root!.Element(Main + "fills")?.Elements(Main + "fill")
            .Select(fill => (string?)fill.Element(Main + "patternFill")?.Element(Main + "fgColor")?.Attribute("rgb"))
            .Select((rgb, index) => (rgb, index)).Where(item => item.rgb?.EndsWith("FFFF00", StringComparison.OrdinalIgnoreCase) == true)
            .Select(item => item.index).ToHashSet() ?? [];
        return styles.Root.Element(Main + "cellXfs")?.Elements(Main + "xf").Select((xf, index) => (xf, index))
            .Where(row => int.TryParse((string?)row.xf.Attribute("fillId"), out var fill) && fills.Contains(fill))
            .Select(row => row.index).ToHashSet() ?? [];
    }

    private static Sheet ReadSheet(string name, XDocument document, string[] strings, HashSet<int> yellowStyles)
    {
        var rows = new SortedDictionary<int, Dictionary<string, Cell>>();
        var data = document.Root!.Element(Main + "sheetData") ?? throw new InvalidDataException();
        var cellCount = 0;
        var blankCount = 0;
        foreach (var row in data.Elements(Main + "row"))
        {
            if (!int.TryParse((string?)row.Attribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number is < 1 or > 10000 || !rows.TryAdd(number, new Dictionary<string, Cell>()))
                throw new InvalidDataException();
            foreach (var element in row.Elements(Main + "c"))
            {
                var address = (string?)element.Attribute("r") ?? throw new InvalidDataException();
                var length = 0;
                while (length < address.Length && address[length] is >= 'A' and <= 'Z') length++;
                // Company forms style thousands of empty cells. Only filled cells count toward the data limit.
                if ((element.HasElements ? ++cellCount > 80000 : ++blankCount > 200000) || length is < 1 or > 3
                    || !int.TryParse(address.AsSpan(length), NumberStyles.None, CultureInfo.InvariantCulture, out var cellRow) || cellRow != number)
                    throw new InvalidDataException();
                var type = (string?)element.Attribute("t");
                var cached = (string?)element.Element(Main + "v");
                var value = type switch
                {
                    "inlineStr" => RichText(element.Element(Main + "is")),
                    "s" when int.TryParse(cached, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                        && index >= 0 && index < strings.Length => strings[index],
                    "s" => throw new InvalidDataException(),
                    _ => cached ?? string.Empty
                };
                var yellow = int.TryParse((string?)element.Attribute("s"), out var style) && yellowStyles.Contains(style);
                if (value.Length > 32767 || !rows[number].TryAdd(address[..length], new Cell(value, type is null or "n",
                    type == "e" || element.Element(Main + "f") is not null && cached is null, yellow)))
                    throw new InvalidDataException();
            }
        }
        return new Sheet(name.Normalize(), rows);
    }

    private static string RichText(XElement? element) => element is null ? string.Empty : string.Concat(
        element.Elements().Where(child => child.Name == Main + "t" || child.Name == Main + "r")
            .Select(child => child.Name == Main + "t" ? child.Value : (string?)child.Element(Main + "t")));

    private static XDocument ReadXml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? throw new InvalidDataException();
        using var input = entry.Open();
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Math.Clamp(entry.Length, 1, ExpandedLimit),
            MaxCharactersFromEntities = 0
        });
        return XDocument.Load(reader);
    }

    internal static byte[] Write(IReadOnlyList<ExportSheet> sheets)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var styled = sheets.Any(sheet => sheet.Columns != null || sheet.HeaderRows > 0 || sheet.OnePage);
            Add(zip, "[Content_Types].xml", new XElement(Types + "Types",
                new XElement(Types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                Override("/xl/workbook.xml", "sheet.main"),
                styled ? Override("/xl/styles.xml", "styles") : null,
                sheets.Select((_, i) => Override($"/xl/worksheets/sheet{i + 1}.xml", "worksheet"))));
            Add(zip, "_rels/.rels", new XElement(Package + "Relationships", Relationship("rId1", "officeDocument", "xl/workbook.xml")));
            var definitions = sheets.Select((sheet, i) => new XElement(Main + "sheet", new XAttribute("name", sheet.Name),
                new XAttribute("sheetId", i + 1), new XAttribute(Office + "id", $"rId{i + 1}")));
            Add(zip, "xl/workbook.xml", new XElement(Main + "workbook", new XElement(Main + "sheets", definitions)));
            Add(zip, "xl/_rels/workbook.xml.rels", new XElement(Package + "Relationships", sheets.Select((_, i) =>
                Relationship($"rId{i + 1}", "worksheet", $"worksheets/sheet{i + 1}.xml")),
                styled ? Relationship($"rId{sheets.Count + 1}", "styles", "styles.xml") : null));
            if (styled) Add(zip, "xl/styles.xml", TemplateStyles());
            for (var i = 0; i < sheets.Count; i++)
            {
                var sheet = sheets[i];
                var columns = sheet.Columns;
                Add(zip, $"xl/worksheets/sheet{i + 1}.xml", new XElement(Main + "worksheet",
                    sheet.OnePage ? new XElement(Main + "sheetPr", new XElement(Main + "pageSetUpPr", new XAttribute("fitToPage", 1))) : null,
                    columns is null ? null : new XElement(Main + "cols", columns.Select((column, index) =>
                        new XElement(Main + "col", new XAttribute("min", index + 1), new XAttribute("max", index + 1),
                            new XAttribute("width", column.Width), new XAttribute("customWidth", 1),
                            column.Text ? new XAttribute("style", 1) : null))),
                    new XElement(Main + "sheetData", sheet.Rows.Select((row, index) =>
                        new XElement(Main + "row", new XAttribute("r", index + 1), row.Select((value, column) =>
                            ExportCell(value, column, index + 1, index < sheet.HeaderRows ? 2
                                : columns is not null && column < columns.Length && columns[column].Text ? 1 : 0))))),
                    sheet.Merges is { Length: > 0 } merges ? new XElement(Main + "mergeCells", new XAttribute("count", merges.Length),
                        merges.Select(range => new XElement(Main + "mergeCell", new XAttribute("ref", range)))) : null,
                    // Paper size 9 is A4. Fitting to one page keeps every column and row on it.
                    sheet.OnePage ? new object[] { new XElement(Main + "printOptions", new XAttribute("horizontalCentered", 1)),
                        new XElement(Main + "pageMargins", new XAttribute("left", "0.3"), new XAttribute("right", "0.3"), new XAttribute("top", "0.35"),
                            new XAttribute("bottom", "0.35"), new XAttribute("header", "0.2"), new XAttribute("footer", "0.2")),
                        new XElement(Main + "pageSetup", new XAttribute("paperSize", 9), new XAttribute("orientation", "landscape"),
                            new XAttribute("fitToWidth", 1), new XAttribute("fitToHeight", 1)) } : null));
            }
        }
        return stream.ToArray();
    }

    internal static string Letter(int column) => column < 26 ? ((char)('A' + column)).ToString() : $"{(char)('A' + column / 26 - 1)}{(char)('A' + column % 26)}";

    private static XElement ExportCell(object? value, int column, int row, int style)
    {
        if (value is Styled own) (value, style) = (own.Value, (int)own.Look);
        var letter = Letter(column);
        var address = new XAttribute("r", letter + row.ToString(CultureInfo.InvariantCulture));
        var formatting = style == 0 ? null : new XAttribute("s", style);
        if (value is int or long or decimal)
            return new XElement(Main + "c", address, formatting, new XElement(Main + "v", Convert.ToString(value, CultureInfo.InvariantCulture)));
        var text = value is DateOnly date ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : value?.ToString() ?? "";
        // Inline strings never become formulas, including values starting with =, +, - or @.
        return new XElement(Main + "c", address, formatting, new XAttribute("t", "inlineStr"), new XElement(Main + "is",
            new XElement(Main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), CleanXml(text))));
    }

    private static XElement TemplateStyles() => XElement.Parse("""
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="1"><numFmt numFmtId="164" formatCode="#,##0.####"/></numFmts>
          <fonts count="4"><font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="16"/><name val="Calibri"/></font></fonts>
          <fills count="5"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF0F6B5C"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFE9EEF5"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFFFF3BF"/><bgColor indexed="64"/></patternFill></fill></fills>
          <borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border>
            <border><left style="thin"/><right style="thin"/><top style="thin"/><bottom style="thin"/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="11"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="49" fontId="1" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
            <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="0" fontId="2" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
            <xf numFmtId="164" fontId="0" fillId="4" borderId="1" xfId="0" applyNumberFormat="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="164" fontId="2" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="0" fontId="2" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
            <xf numFmtId="0" fontId="0" fillId="4" borderId="1" xfId="0" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf></cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """);

    private static string CleanXml(string text)
    {
        var result = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (result.Length + rune.Utf16SequenceLength > 32767) break;
            if (rune.Value > char.MaxValue || XmlConvert.IsXmlChar((char)rune.Value)) result.Append(rune.ToString());
        }
        return result.ToString();
    }

    private static XElement Override(string path, string name) => new(Types + "Override", new XAttribute("PartName", path),
        new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.spreadsheetml.{name}+xml"));

    private static XElement Relationship(string id, string type, string target) => new(Package + "Relationship",
        new XAttribute("Id", id), new XAttribute("Type", Office.NamespaceName + "/" + type), new XAttribute("Target", target));

    private static void Add(ZipArchive zip, string path, XElement element)
    {
        using var output = zip.CreateEntry(path).Open();
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        element.Save(writer);
    }
}
