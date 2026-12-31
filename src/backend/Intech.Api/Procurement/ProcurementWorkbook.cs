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
    private const int SheetsLimit = 128 * 1024 * 1024;
    private const int RowLimit = 10000;
    private const int CellLimit = 200000;
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";

    internal sealed record Cell(string Value, bool Numeric, bool Invalid, bool Yellow = false);
    internal sealed record Sheet(string Name, SortedDictionary<int, Dictionary<string, Cell>> Rows)
    {
        /// <summary>Why this sheet could not be read. Set only by a tolerant read, which leaves the other sheets usable.</summary>
        internal ProcurementWorkbookFault? Fault { get; init; }
        internal Cell? At(int row, string? column) => column is not null && Rows.TryGetValue(row, out var cells)
            ? cells.GetValueOrDefault(column) : null;
    }

    internal sealed record ExportSheet(string Name, IEnumerable<object?[]> Rows, TemplateColumn[]? Columns = null, int HeaderRows = 0,
        bool OnePage = false, string[]? Merges = null);
    /// <summary>A value with its own look, for sheets that are printed.</summary>
    internal sealed record Styled(object? Value, CellLook Look);
    internal enum CellLook { Title = 3, Text = 4, Number = 5, Head = 6, Chosen = 7, Total = 8, ChosenHead = 9, ChosenText = 10 }
    internal sealed record TemplateColumn(int Width, bool Text = false);

    /// <summary>
    /// Reads the values Excel last saved. Links to other files and web addresses are never opened. A tolerant read is for lists without
    /// dates: a sheet that cannot be read is marked instead of refusing the whole file.
    /// </summary>
    internal static IReadOnlyList<Sheet> Read(byte[] bytes, bool readHighlights = false, bool tolerant = false)
    {
        // Excel stores a password-protected workbook, like the old XLS format, in this container instead of a ZIP.
        if (bytes.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }))
            throw new ProcurementWorkbookFault(bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes("EncryptedPackage")) >= 0 ? "workbook_protected" : "workbook_old_format");
        if (!bytes.AsSpan().StartsWith("PK"u8)) throw new ProcurementWorkbookFault("workbook_not_excel");
        using var stream = new MemoryStream(bytes, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.GetEntry("[Content_Types].xml") is null || zip.GetEntry("xl/workbook.xml") is null) throw new ProcurementWorkbookFault("workbook_not_excel");
        if (zip.Entries.Count > 2000 || zip.Entries.Where(entry => entry.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal)).Sum(entry => (decimal)entry.Length) > SheetsLimit)
            throw new ProcurementWorkbookFault("workbook_too_large");
        if (zip.Entries.Select(entry => entry.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != zip.Entries.Count) throw new InvalidDataException();
        var main = ReadXml(zip, "[Content_Types].xml").Root!.Elements(Types + "Override").Where(entry => (string?)entry.Attribute("PartName") == "/xl/workbook.xml")
            .Select(entry => (string?)entry.Attribute("ContentType")).FirstOrDefault();
        if (main?.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) == true || zip.Entries.Any(entry => entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)))
            throw new ProcurementWorkbookFault("workbook_has_macros");
        if (main != "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml") throw new ProcurementWorkbookFault("workbook_not_excel");

        var workbook = ReadXml(zip, "xl/workbook.xml");
        // The strict variant of the format uses other names for every element.
        if (workbook.Root!.Name.Namespace != Main) throw new ProcurementWorkbookFault("workbook_not_excel");
        if (!tolerant && (string?)workbook.Root.Element(Main + "workbookPr")?.Attribute("date1904") is "1" or "true")
            throw new ProcurementWorkbookFault("workbook_date_system");
        var relations = ReadXml(zip, "xl/_rels/workbook.xml.rels").Root!.Elements(Package + "Relationship")
            .ToLookup(relation => (string?)relation.Attribute("Id"), relation => (Type: (string?)relation.Attribute("Type"), Target: (string?)relation.Attribute("Target")));
        var definitions = workbook.Root.Element(Main + "sheets")?.Elements(Main + "sheet").ToArray();
        if (definitions is not { Length: > 0 }) throw new InvalidDataException();
        if (definitions.Length > 100) throw new ProcurementWorkbookFault("workbook_too_large");
        var strings = zip.GetEntry("xl/sharedStrings.xml") is null ? [] : ReadXml(zip, "xl/sharedStrings.xml")
            .Root!.Elements(Main + "si").Select(RichText).ToArray();

        var yellowStyles = readHighlights && zip.GetEntry("xl/styles.xml") is not null
            ? Highlights(ReadXml(zip, "xl/styles.xml")) : new HashSet<int>();
        var sheets = new List<Sheet>();
        var total = 0;
        foreach (var definition in definitions)
        {
            var targets = relations[(string?)definition.Attribute(Office + "id")].ToArray();
            if (targets.Length != 1 || string.IsNullOrEmpty(targets[0].Target)) throw new InvalidDataException();
            // A chart on a sheet of its own has no cells.
            if (targets[0].Type != Office.NamespaceName + "/worksheet") continue;
            var target = targets[0].Target!;
            var path = target.StartsWith('/') ? target[1..] : "xl/" + target;
            if (!path.StartsWith("xl/worksheets/", StringComparison.Ordinal) || path[14..].Contains('/')
                || !path.EndsWith(".xml", StringComparison.Ordinal) || path.Contains('\\'))
                throw new InvalidDataException();
            var name = ((string?)definition.Attribute("name") ?? throw new InvalidDataException()).Normalize();
            try
            {
                var sheet = ReadSheet(name, zip, path, strings, yellowStyles);
                if ((total += sheet.Rows.Values.Sum(row => row.Count)) > 3 * CellLimit) throw new ProcurementWorkbookFault("workbook_too_large");
                sheets.Add(sheet);
            }
            catch (Exception error) when (error is InvalidDataException or XmlException or ProcurementWorkbookFault { Sheet: not null })
            {
                var fault = error as ProcurementWorkbookFault ?? new ProcurementWorkbookFault("workbook_damaged", name);
                if (!tolerant) throw fault;
                sheets.Add(new Sheet(name, []) { Fault = fault });
            }
        }
        if (sheets.Count == 0) throw new InvalidDataException();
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

    private static Sheet ReadSheet(string name, ZipArchive zip, string path, string[] strings, HashSet<int> yellowStyles)
    {
        var rows = new SortedDictionary<int, Dictionary<string, Cell>>();
        var cells = new Dictionary<string, Cell>();
        var (number, column, count) = (0, 0, 0);
        var entry = zip.GetEntry(path) ?? throw new InvalidDataException();
        using var input = entry.Open();
        using var reader = XmlReader.Create(input, Settings(entry.Length, SheetsLimit));
        if (!reader.ReadToFollowing("sheetData", Main.NamespaceName)) throw new InvalidDataException();
        if (reader.IsEmptyElement) return new Sheet(name, rows);
        reader.Read();
        while (!(reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "sheetData"))
        {
            if (reader.EOF) throw new InvalidDataException();
            if (reader.NodeType != XmlNodeType.Element) { reader.Read(); continue; }
            if (reader.LocalName == "row")
            {
                // The position is optional in the format. Without one, a row or cell follows the previous one.
                if (reader.GetAttribute("r") is not { } position) number++;
                else if (!int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1) throw new InvalidDataException();
                (cells, column) = (new Dictionary<string, Cell>(), 0);
                reader.Read();
                continue;
            }
            if (reader.LocalName != "c") { reader.Skip(); continue; }
            var letters = Place(reader.GetAttribute("r"), number, ref column);
            var type = reader.GetAttribute("t");
            var yellow = yellowStyles.Count > 0 && int.TryParse(reader.GetAttribute("s"), out var style) && yellowStyles.Contains(style);
            var element = reader.IsEmptyElement ? null : (XElement)XNode.ReadFrom(reader);
            if (element is null) reader.Read();
            var cached = (string?)element?.Element(Main + "v");
            var value = type switch
            {
                "inlineStr" => RichText(element?.Element(Main + "is")),
                "s" when cached is null => string.Empty,
                "s" when int.TryParse(cached, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                    && index >= 0 && index < strings.Length => strings[index],
                "s" => throw new InvalidDataException(),
                _ => cached ?? string.Empty
            };
            var invalid = type == "e" || element?.Element(Main + "f") is not null && cached is null;
            // Company forms carry borders and formulas far past the last row and column. Cells that show nothing are not data and never count toward a limit.
            if (value.Length == 0 && !invalid && !(yellow && number <= RowLimit)) continue;
            if (number > RowLimit || ++count > CellLimit) throw new ProcurementWorkbookFault("workbook_sheet_too_large", name, number);
            if (value.Length > 32767 || cells.Count == 0 && !rows.TryAdd(number, cells) || !cells.TryAdd(letters, new Cell(value, type is null or "n", invalid, yellow)))
                throw new InvalidDataException();
        }
        return new Sheet(name, rows);
    }

    private static string Place(string? address, int row, ref int column)
    {
        if (address is null) return ++column <= 702 ? Letter(column - 1) : throw new InvalidDataException();
        var length = 0;
        while (length < address.Length && address[length] is >= 'A' and <= 'Z') length++;
        if (length is < 1 or > 3 || !int.TryParse(address.AsSpan(length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number != row)
            throw new InvalidDataException();
        column = 0;
        foreach (var letter in address.AsSpan(0, length)) column = column * 26 + letter - 'A' + 1;
        return address[..length];
    }

    private static string RichText(XElement? element) => element is null ? string.Empty : string.Concat(
        element.Elements().Where(child => child.Name == Main + "t" || child.Name == Main + "r")
            .Select(child => child.Name == Main + "t" ? child.Value : (string?)child.Element(Main + "t")));

    private static XDocument ReadXml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? throw new InvalidDataException();
        using var input = entry.Open();
        using var reader = XmlReader.Create(input, Settings(entry.Length, ExpandedLimit));
        return XDocument.Load(reader);
    }

    private static XmlReaderSettings Settings(long length, int limit) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Math.Clamp(length, 1, limit), MaxCharactersFromEntities = 0
    };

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
