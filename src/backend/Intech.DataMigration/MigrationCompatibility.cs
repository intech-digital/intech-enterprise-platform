using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Intech.DataMigration;

public static class MigrationCompatibility
{
    public static DataProfile PreviewCrm(byte[] bytes)
    {
        if(bytes.Length>20*1024*1024)throw new MigrationFault("crm_size_budget");using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=48});var root=json.RootElement;
        // Both existing legacy flat CRM JSON and docs-only UI backup; neither is a full Redis backup.
        if(root.TryGetProperty("docs",out var docs))root=docs;
        if(root.ValueKind!=JsonValueKind.Object)throw new MigrationFault("crm_shape_invalid");var records=new SortedDictionary<string,string>();
        foreach(var p in root.EnumerateObject())
        {
            if(p.Value.ValueKind!=JsonValueKind.Object||!records.TryAdd(p.Name,p.Value.GetRawText()))throw new MigrationFault("crm_shape_invalid");
        }
        return LegacyProfile.Analyze(records,"crm-preview:");
    }
    private static readonly string[] Columns=["ScopeReference","Stage","Period","Count","Value","WonValue","QuoteValue","QuoteRounds","Cares","History"];
    public static byte[] ReconciliationExcel(IReadOnlyList<AggregateRow> rows)
    {
        if(rows.Count>10000)throw new MigrationFault("excel_row_budget");using var stream=new MemoryStream();
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
        {
            void Entry(string name,string content){using var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));writer.Write(content);}
            Entry("[Content_Types].xml","<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            Entry("_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Entry("xl/workbook.xml","<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Reconciliation\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Entry("xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            using var writer=XmlWriter.Create(zip.CreateEntry("xl/worksheets/sheet1.xml").Open(),new XmlWriterSettings{Encoding=new UTF8Encoding(false),CloseOutput=true});
            const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";writer.WriteStartElement("worksheet",ns);writer.WriteStartElement("sheetData",ns);
            void Row(IEnumerable<string> values){writer.WriteStartElement("row",ns);foreach(var value in values){writer.WriteStartElement("c",ns);writer.WriteAttributeString("t","inlineStr");writer.WriteStartElement("is",ns);writer.WriteElementString("t",ns,value);writer.WriteEndElement();writer.WriteEndElement();}writer.WriteEndElement();}
            Row(Columns);foreach(var r in rows)Row([r.ScopeReference.ToString(),r.Stage,r.Period,r.Count.ToString(CultureInfo.InvariantCulture),r.Value.ToString(CultureInfo.InvariantCulture),r.WonValue.ToString(CultureInfo.InvariantCulture),r.QuoteValue.ToString(CultureInfo.InvariantCulture),r.QuoteRounds.ToString(CultureInfo.InvariantCulture),r.Cares.ToString(CultureInfo.InvariantCulture),r.History.ToString(CultureInfo.InvariantCulture)]);
            writer.WriteEndElement();writer.WriteEndElement();writer.Flush();
        }
        return stream.ToArray();
    }
    public static List<AggregateRow> ReadReconciliationExcel(byte[] bytes)
    {
        if(bytes.Length>10*1024*1024)throw new MigrationFault("excel_size_budget");using var stream=new MemoryStream(bytes);using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        var allowed=new[]{"[Content_Types].xml","_rels/.rels","xl/workbook.xml","xl/_rels/workbook.xml.rels","xl/worksheets/sheet1.xml"};
        if(zip.Entries.Count!=5||zip.Entries.Select(e=>e.FullName).Distinct().Count()!=5||zip.Entries.Any(e=>!allowed.Contains(e.FullName)||e.Length>10*1024*1024))throw new MigrationFault("excel_format_not_supported");
        XDocument Parse(ZipArchiveEntry entry){using var s=entry.Open();using var xml=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=10*1024*1024});return XDocument.Load(xml);}
        foreach(var entry in zip.Entries.Where(e=>e.FullName.EndsWith(".rels",StringComparison.Ordinal)))if(Parse(entry).Descendants().Any(e=>e.Attributes().Any(a=>a.Name.LocalName=="TargetMode"&&a.Value=="External")))throw new MigrationFault("excel_external_link_denied");
        var doc=Parse(zip.GetEntry("xl/worksheets/sheet1.xml")!);XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        if(doc.Descendants(ns+"f").Any())throw new MigrationFault("excel_formula_denied");var data=doc.Descendants(ns+"row").Select(r=>r.Elements(ns+"c").Select(c=>c.Attribute("t")?.Value=="inlineStr"?c.Element(ns+"is")?.Element(ns+"t")?.Value??"":throw new MigrationFault("excel_cell_type_not_supported")).ToArray()).ToArray();
        if(data.Length<1||data.Length>10001||!data[0].SequenceEqual(Columns)||data.Skip(1).Any(r=>r.Length!=10))throw new MigrationFault("excel_columns_invalid");
        return data.Skip(1).Select(r=>new AggregateRow(Guid.Parse(r[0]),LegacyProfile.Stages.Contains(r[1])?r[1]:"UNKNOWN",r[2],int.Parse(r[3],CultureInfo.InvariantCulture),decimal.Parse(r[4],CultureInfo.InvariantCulture),decimal.Parse(r[5],CultureInfo.InvariantCulture),decimal.Parse(r[6],CultureInfo.InvariantCulture),int.Parse(r[7],CultureInfo.InvariantCulture),int.Parse(r[8],CultureInfo.InvariantCulture),int.Parse(r[9],CultureInfo.InvariantCulture))).ToList();
    }
}
