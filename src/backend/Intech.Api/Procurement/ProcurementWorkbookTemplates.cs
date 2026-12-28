using static Intech.Api.Procurement.ProcurementWorkbook;

namespace Intech.Api.Procurement;

internal static partial class ProcurementWorkbookMapping
{
    private const string MaterialHeading = "Mã hàng";
    private const string DescriptionHeading = "Nội dung";
    private const string UnitHeading = "Đơn vị";
    private const string CurrentQuantityHeading = "Lần này";
    private const string ApprovedQuantityHeading = "Duyệt mua";
    private const string CategoryHeading = "Hạng mục";
    private const string PriceHeading = "Đơn giá";
    private const string DeliveryHeading = "Ngày giao";
    private const string SpecificationHeading = "Quy cách";
    private const string CatalogCategoryHeading = "Mã hạng mục";

    internal static (byte[] Bytes, string Name) Template(string kind)
    {
        var codes = new TemplateColumn(24, Text: true);
        var description = new TemplateColumn(38, Text: true);
        var values = new TemplateColumn(20);
        var orderHeaders = new object?[] { "STT", MaterialHeading, DescriptionHeading, UnitHeading, "Khối lượng", DeliveryHeading };
        var (name, input, notes) = kind switch
        {
            "norm" => ("Mau dinh muc.xlsx",
                new ExportSheet("BM01_ÁP GIÁ",
                    [[ "STT", CategoryHeading, MaterialHeading, DescriptionHeading, UnitHeading, ApprovedQuantityHeading, PriceHeading ]],
                    [values, codes, codes, description, codes, values, values], 1),
                new[] { "Các cột bắt buộc gồm Hạng mục, Mã hàng, Đơn vị và Duyệt mua.",
                    "Chép mã và đơn vị đúng theo danh mục công trình. Duyệt mua phải lớn hơn 0.",
                    "Đơn giá không âm và chỉ nhập khi có quyền áp giá.",
                    "Giữ hai sheet có tên ÁP GIÁ. Điền dữ liệu trong BM01_ÁP GIÁ." }),
            "proposal" => ("Mau de xuat.xlsx",
                new ExportSheet("Lệnh đề xuất", [orderHeaders, [null, null, null, null, CurrentQuantityHeading]],
                    [values, codes, description, codes, values, codes], 2),
                new[] { "Phải điền Mã hàng, Đơn vị và số lượng Lần này lớn hơn 0.",
                    "Dòng 3 trở đi là dữ liệu. Ghi ngày giao theo ngày/tháng/năm nếu có.",
                    "Ví dụ dòng 3: 1 | VT-001 | Cáp điện | m | 25 | 15/01/2027. Thay mã bằng mã thực tế của dự án.",
                    "Đề xuất được lưu nháp. Bổ sung thông tin giao hàng và trình ký trên ERP." }),
            "catalog" => ("Mau thu vien ma.xlsx",
                new ExportSheet("Thư viện mã", [[CatalogCategoryHeading, "Mã vật tư", SpecificationHeading, "Hãng sản xuất", "Xuất xứ", UnitHeading, "Tên"]],
                    [codes, codes, codes, codes, codes, codes, description], 1),
                new[] { "Điền thành phần mã và tên theo quy ước đang hiệu lực của công trình.",
                    "Dùng mã danh mục hợp lệ cho hạng mục, loại vật tư, hãng, xuất xứ và đơn vị.",
                    "ERP sẽ xem trước cấu trúc mã và yêu cầu chọn người duyệt trước khi trình ký." }),
            "quotation" => ("Mau bang bao gia.xlsx",
                new ExportSheet("Bảng duyệt giá", [["STT", MaterialHeading, DescriptionHeading, UnitHeading, "Khối lượng", "VAT", null],
                    [null, null, null, null, CurrentQuantityHeading, null, PriceHeading]],
                    [values, codes, description, codes, values, values, description], 2),
                new[] { "Phải điền tên nhà cung cấp đúng danh mục công trình vào ô G1.",
                    "Từ dòng 3, chép Mã hàng, Đơn vị và số lượng Lần này đúng theo đề xuất.",
                    "Nhập Đơn giá không âm và VAT từ 0 đến 100 nếu có.",
                    "Có thể lặp cột nhà cung cấp và Đơn giá cho tối đa ba nhà cung cấp." }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var guide = new ExportSheet("Hướng dẫn",
            new[] { "Cách điền mẫu", "Giữ nguyên tên cột. Các cột mã đã đặt kiểu văn bản để giữ số 0 đầu.",
                "Chỉ nhập dữ liệu vào sheet nghiệp vụ. Xem trước và sửa lỗi trước khi xác nhận nhập." }
                .Concat(notes).Select(note => new object?[] { note }), [new(105)], 1);
        var sheets = new List<ExportSheet> { input };
        if (kind == "norm") sheets.Add(new("TH_ÁP GIÁ", []));
        sheets.Add(guide);
        return (Write(sheets), name);
    }
}
