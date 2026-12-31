using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Intech.Api.Procurement;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Intech.IntegrationTests;

/// <summary>Variants of the material list that people really send, with synthetic content.</summary>
public sealed class ProcurementNormWorkbookTests
{
    private static readonly object?[] Heading = ["TT", "Mã Hàng", "Nội dung chi tiết vật tư", "Quy cách", "Đơn vị", "KL theo HĐ", "KL BVTC được duyệt", "Ghi chú"];
    private static readonly object?[] Row = [1, "VT-01", "Vật tư mẫu", "M8", "Cái", 2m, 3m, null];

    private static byte[] Book(params (string Name, object?[][] Rows)[] sheets) => ProcurementWorkbook.Write(sheets.Select(sheet => new ProcurementWorkbook.ExportSheet(sheet.Name, sheet.Rows)).ToArray());
    private static ProcurementNormWorkbook.Parsed Parse(byte[] bytes, string? sheet = null) => ProcurementNormWorkbook.Parse(ProcurementWorkbook.Read(bytes, tolerant: true), "Danh muc.xlsx", sheet);

    private static byte[] Change(byte[] bytes, string path, Func<string, string> edit)
    {
        using var stream = new MemoryStream();
        stream.Write(bytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var text = "";
            if (zip.GetEntry(path) is { } old)
            {
                using (var reader = new StreamReader(old.Open())) text = reader.ReadToEnd();
                old.Delete();
            }
            using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
            writer.Write(edit(text));
        }
        return stream.ToArray();
    }

    private static JsonElement Refused(byte[] bytes, string? sheet = null)
    {
        var fault = Assert.Throws<ProcurementWorkbookFault>(() => Parse(bytes, sheet));
        return JsonSerializer.SerializeToElement(((IValueHttpResult)ProcurementWorkbookFault.Refuse(fault, "other")).Value);
    }

    private static string? Code(JsonElement refused) => refused.GetProperty("code").GetString();

    [Fact]
    public void Formatting_far_past_the_list_does_not_refuse_the_file()
    {
        // Borders on 300,000 empty cells, and formulas that show nothing down to row 20,000.
        var blank = new StringBuilder();
        for (var row = 100; row < 1300; row++)
        {
            blank.Append("<row r=\"").Append(row).Append("\">");
            for (var column = 0; column < 250; column++) blank.Append("<c r=\"").Append(ProcurementWorkbook.Letter(column)).Append(row).Append("\" s=\"0\"/>");
            blank.Append("</row>");
        }
        blank.Append("<row r=\"20000\"><c r=\"A20000\" t=\"str\"><f>IF(1=1,\"\",1)</f><v></v></c></row>");
        var parsed = Parse(Change(Book(("DMVT", [Heading, ["I", "Hạng mục"], Row])), "xl/worksheets/sheet1.xml", text => text.Replace("</sheetData>", blank + "</sheetData>")));
        var line = Assert.Single(parsed.Content.Lines);
        Assert.Equal(("VT-01", 2m, 3m, 3), (line.Code, line.ContractQuantity, line.Quantity, line.SourceRow));

        var beyond = Refused(Change(Book(("DMVT", [Heading, Row])), "xl/worksheets/sheet1.xml",
            text => text.Replace("</sheetData>", "<row r=\"20000\"><c r=\"C20000\"><v>1</v></c></row></sheetData>")));
        Assert.Equal(("workbook_sheet_too_large", "DMVT", 20000), (Code(beyond), beyond.GetProperty("sheet").GetString(), beyond.GetProperty("row").GetInt32()));
    }

    [Fact]
    public void Links_charts_other_date_systems_and_missing_addresses_are_accepted()
    {
        var bytes = Book(("DMVT", [Heading, Row]));
        bytes = Change(bytes, "xl/worksheets/_rels/sheet1.xml.rels", _ => """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink" Target="https://example.invalid/" TargetMode="External"/></Relationships>""");
        bytes = Change(bytes, "xl/externalLinks/externalLink1.xml", _ => "<externalLink/>");
        bytes = Change(bytes, "xl/_rels/workbook.xml.rels", text => text.Replace("</Relationships>", """<Relationship Id="rId9" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/chartsheet" Target="chartsheets/sheet1.xml"/></Relationships>"""));
        bytes = Change(bytes, "xl/workbook.xml", text => text.Replace("<sheets>", "<workbookPr date1904=\"1\"/><sheets>").Replace("</sheets>",
            "<sheet name=\"Biểu đồ\" sheetId=\"9\" r:id=\"rId9\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"/></sheets>"));
        bytes = Change(bytes, "xl/worksheets/sheet1.xml", text => System.Text.RegularExpressions.Regex.Replace(text, " r=\"[A-Z]*[0-9]+\"", ""));
        var line = Assert.Single(Parse(bytes).Content.Lines);
        Assert.Equal(("VT-01", 3m, 2), (line.Code, line.Quantity, line.SourceRow));
        // Files with dates still refuse the other date system, because every date would be four years off.
        Assert.Equal("workbook_date_system", Assert.Throws<ProcurementWorkbookFault>(() => ProcurementWorkbook.Read(bytes)).Code);
    }

    [Fact]
    public void Other_heading_wordings_and_two_row_headings_are_understood()
    {
        var renamed = Parse(Book(("Danh mục", [["Tiêu đề"], ["STT", "Mã vật tư (*)", "Tên vật tư", "ĐVT:", "Khối lượng hợp đồng", "Khối lượng được duyệt"], [1, 2, 3, 4, 5, 6], [1, "VT-01", "Vật tư mẫu", "Cái", 2m, 3m]])));
        var line = Assert.Single(renamed.Content.Lines);
        Assert.Equal(("VT-01", "Vật tư mẫu", "Cái", 2m, 3m), (line.Code, line.Description, line.Unit, line.ContractQuantity, line.Quantity));

        var stacked = Parse(Book(("ĐMVT", [["TT", "Mã Hàng", "Nội dung", "Đơn vị", "Khối lượng", null, "Ghi chú"], [null, null, null, null, "Theo HĐ", "Được duyệt"], [1, "VT-01", "Vật tư mẫu", "Cái", 2m, 3m, "Ghi chú mẫu"]])));
        line = Assert.Single(stacked.Content.Lines);
        Assert.Equal((2m, 3m, "Ghi chú mẫu", 3), (line.ContractQuantity, line.Quantity, line.Note, line.SourceRow));
        Assert.Empty(stacked.Issues);

        var single = Parse(Book(("DMVT", [["TT", "Mã Hàng", "Nội dung", "Đơn vị", "KL BVTC"], [1, "VT-01", "Theo hợp đồng", "Cái", 3m]])));
        line = Assert.Single(single.Content.Lines);
        Assert.Equal((null, 3m), (line.ContractQuantity, line.Quantity));
        Assert.Contains(single.Issues, issue => issue is { Code: "contract_column_missing", Severity: "warning" });
    }

    [Fact]
    public void Sheet_can_be_chosen_when_several_hold_a_list()
    {
        object?[] other = [1, "VT-02", "Vật tư khác", "M10", "Cái", 5m, 5m, null];
        var bytes = Book(("Phần điện", [Heading, other]), ("DMVT", [Heading, Row]), ("Mẫu trống", [Heading]), ("Ghi chú", [["Không phải danh mục"]]));
        var parsed = Parse(bytes);
        Assert.Equal("DMVT", parsed.Sheet);
        Assert.Equal(["DMVT", "Phần điện"], parsed.Sheets);
        Assert.Equal("VT-02", Assert.Single(Parse(bytes, "Phần điện").Content.Lines).Code);
        Assert.Equal("norm_header_missing", Code(Refused(bytes, "Không có")));

        // The totals sheet of an exported norm is not a second list.
        Assert.Equal(["DMVT"], Parse(ProcurementNormWorkbook.Build(parsed.Content, null, "Dự án", "Phiên bản")).Sheets);
        // A broken sheet beside the list does not matter. A broken list is never replaced by another sheet.
        Assert.Equal("DMVT", Parse(Change(bytes, "xl/worksheets/sheet1.xml", _ => "<broken")).Sheet);
        var broken = Refused(Change(bytes, "xl/worksheets/sheet2.xml", _ => "<broken"));
        Assert.Equal(("workbook_damaged", "DMVT"), (Code(broken), broken.GetProperty("sheet").GetString()));
    }

    [Fact]
    public void Refusal_names_the_sheet_row_and_missing_columns()
    {
        var columns = Refused(Book(("DMVT", [["Tiêu đề"], ["TT", "Mã Hàng", "Nội dung", "Số lượng", "Ghi chú"], [1, "VT-01", "Vật tư mẫu", 3m]])));
        Assert.Equal(("norm_columns_missing", "DMVT", 2), (Code(columns), columns.GetProperty("sheet").GetString(), columns.GetProperty("row").GetInt32()));
        Assert.Equal(["Đơn vị", "KL BVTC được duyệt"], columns.GetProperty("missing").EnumerateArray().Select(item => item.GetString()));
        var header = Refused(Book(("Bìa", [["Trang bìa"]]), ("Phụ lục", [["Nội dung khác"]])));
        Assert.Equal("norm_header_missing", Code(header));
        Assert.Equal(["Bìa", "Phụ lục"], header.GetProperty("sheets").EnumerateArray().Select(item => item.GetString()));
        var empty = Refused(Book(("DMVT", [Heading, ["I", "Chỉ có hạng mục"]])));
        Assert.Equal(("norm_rows_missing", 1), (Code(empty), empty.GetProperty("row").GetInt32()));
        Assert.Equal("norm_too_many_rows", Code(Refused(Book(("DMVT", [Heading, .. Enumerable.Repeat(Row, 3001)])))));
    }

    [Fact]
    public void File_that_is_not_a_plain_workbook_says_which_kind_it_is()
    {
        byte[] container = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        Assert.Equal("workbook_old_format", Code(Refused(container)));
        Assert.Equal("workbook_protected", Code(Refused([.. container, .. Encoding.Unicode.GetBytes("EncryptedPackage")])));
        Assert.Equal("workbook_not_excel", Code(Refused(Encoding.UTF8.GetBytes("a,b,c"))));
        Assert.Equal("workbook_has_macros", Code(Refused(Change(Book(("DMVT", [Heading, Row])), "xl/vbaProject.bin", _ => "x"))));
    }
}
