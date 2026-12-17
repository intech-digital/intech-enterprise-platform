using System.Text.RegularExpressions;

namespace Intech.Sales.Domain;

public sealed class SalesFault(int status, string code, string message) : Exception(message)
{ public int Status { get; } = status; public string Code { get; } = code; }
public static class SalesRules
{
    public static string? Classification(string? value) => value is null or "urgent" or "potential" or "not_urgent" ? value : throw new SalesFault(400, "invalid_classification", "Phân loại phải là Gấp, Tiềm năng hoặc Chưa gấp");
    public static readonly string[] Stages = ["moi", "khao_sat", "bao_gia", "cham_soc", "thuong_thao", "ket_thuc", "trung", "mat", "khong_cs"];
    public static readonly string[] Open = Stages[..6];
    public static readonly string[] Services = ["Phòng sạch", "HVAC / Điều hòa", "Cơ điện (M&E)", "Bảo trì vận hành", "Kiểm định / Đo kiểm", "Phần mềm", "Đào tạo / Tư vấn", "Khác"];
    public static readonly string[] Teams = ["IFS", "HCM", "ITK", "INSTI"];
    public static readonly string[] Industries = ["Dược phẩm", "Thực phẩm", "Điện tử", "Bệnh viện", "Thiết bị y tế", "Mỹ phẩm", "Hóa chất", "Hóa dầu / Năng lượng", "Cơ khí / Chế tạo", "Dệt may", "Logistics / Kho", "Nhà xưởng / KCN", "Giáo dục / Nghiên cứu", "Cơ quan nhà nước", "Khác"];
    public static readonly string[] Regions = ["Hà Nội", "TP Hồ Chí Minh", "TP Hải Phòng", "TP Đà Nẵng", "TP Cần Thơ", "TP Huế", "Bắc Ninh", "Hưng Yên", "Quảng Ninh", "Phú Thọ", "Thái Nguyên", "Tuyên Quang", "Lào Cai", "Lạng Sơn", "Cao Bằng", "Điện Biên", "Lai Châu", "Sơn La", "Ninh Bình", "Thanh Hóa", "Nghệ An", "Hà Tĩnh", "Quảng Trị", "Quảng Ngãi", "Gia Lai", "Đắk Lắk", "Khánh Hòa", "Lâm Đồng", "Đồng Nai", "Tây Ninh", "Vĩnh Long", "Đồng Tháp", "An Giang", "Cà Mau", "Nước ngoài"];
    public static readonly string[] Sources = ["website", "marketing", "gioi-thieu", "trien-lam", "khach-cu", "sale-tu-tim", "doi-tac", "khac"];
    public static readonly string[] Activities = ["Gọi điện", "Gặp mặt", "Khảo sát hiện trường", "Gửi báo giá", "Email / Zalo", "Đàm phán", "Ghi chú", "Nhắn tin", "Gặp trực tiếp"];
    public static readonly string[] LossReasons = ["Giá cao", "Chọn đối thủ", "Khách dừng dự án", "Không đáp ứng kỹ thuật", "Không liên lạc được", "Khác"];
    public static readonly Dictionary<string, string[]> Transitions = new()
    {
        ["moi"] = ["khao_sat", "khong_cs"], ["khao_sat"] = ["moi", "bao_gia"], ["bao_gia"] = ["khao_sat", "cham_soc"],
        ["cham_soc"] = ["bao_gia", "thuong_thao"], ["thuong_thao"] = ["cham_soc", "ket_thuc", "trung", "mat"],
        ["ket_thuc"] = ["thuong_thao", "trung", "mat"], ["trung"] = ["ket_thuc"], ["mat"] = ["ket_thuc"], ["khong_cs"] = ["moi"]
    };
    public static DateOnly VietnamDate(DateTimeOffset utc) => DateOnly.FromDateTime(utc.ToOffset(TimeSpan.FromHours(7)).DateTime);
    public static string Required(string? s, string code, int max = 200) { if (string.IsNullOrWhiteSpace(s) || s.Trim().Length > max) throw new SalesFault(400, code, "Thiếu hoặc sai thông tin bắt buộc"); return s.Trim(); }
    public static string Text(string? s, int max = 4000) { if ((s?.Length ?? 0) > max) throw new SalesFault(400, "text_too_long", "Nội dung vượt giới hạn"); return s?.Trim() ?? ""; }
    public static decimal Money(decimal amount, bool positive = false)
    { if (amount < 0 || (positive && amount == 0) || amount > 999999999999999999.99m || decimal.Round(amount, 2) != amount) throw new SalesFault(400, "invalid_money", "Số tiền phải hợp lệ, tối đa hai chữ số thập phân"); return amount; }
    public static string Tax(string value) { var digits = Regex.Replace(value ?? "", "[^0-9]", ""); if (!Regex.IsMatch(digits, "^\\d{10}(\\d{3})?$")) throw new SalesFault(400, "invalid_tax", "Mã số thuế phải có 10 hoặc 13 chữ số"); return digits; }
    public static string Phone(string value) { var p = Required(value, "invalid_phone", 40); if (Regex.Replace(p, "[^0-9]", "").Length < 9) throw new SalesFault(400, "invalid_phone", "Số điện thoại cần ít nhất 9 chữ số"); return p; }
    public static string Email(string? value, bool required = false) { var s = Text(value, 320); if ((required || s.Length > 0) && !Regex.IsMatch(s, "^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$")) throw new SalesFault(400, "invalid_email", "Email không hợp lệ"); return s; }
    public static string Website(string? value) { var s = Text(value, 500).ToLowerInvariant(); s = Regex.Replace(s, "^https?://", ""); if (s.StartsWith("www.", StringComparison.Ordinal)) s = s[4..]; return s.TrimEnd('/'); }
    public static void Transition(Opportunity d, string next, IReadOnlyList<QuoteRound> rounds)
    {
        if (!Transitions.TryGetValue(d.Stage, out var allowed) || !allowed.Contains(next)) throw new SalesFault(409, "invalid_transition", "Không hỗ trợ chuyển giai đoạn này");
        if (d.Stage == "moi" && next == "khao_sat" && d.Evaluation != "theo") throw new SalesFault(400, "evaluation_required", "Cần đánh giá theo dự án trước khi khảo sát");
        if (d.Stage == "khao_sat" && next == "bao_gia" && d.SurveyDate is null) throw new SalesFault(400, "survey_required", "Cần ghi ngày khảo sát trước khi báo giá");
        if (d.Stage == "bao_gia" && next == "cham_soc" && (rounds.Count == 0 || rounds.OrderBy(q => q.Ordinal).Last().Amount <= 0)) throw new SalesFault(400, "latest_quote_required", "Cần giá cho lần báo giá cuối");
        if (next == "khong_cs" && d.EvaluationReason.Trim().Length < 10) throw new SalesFault(400, "no_follow_reason", "Lý do không chăm sóc cần ít nhất 10 ký tự");
        if (next == "khong_cs" && d.Evaluation != "bo") throw new SalesFault(400, "no_follow_evaluation", "Cần đánh giá bo trước khi không chăm sóc");
        if (next == "mat" && !LossReasons.Contains(d.LostReason)) throw new SalesFault(400, "loss_reason_required", "Cần lý do mất hợp lệ");
        if (next == "trung" && (d.ContractValue <= 0 || d.WonDate is null || string.IsNullOrWhiteSpace(d.ContractNo))) throw new SalesFault(400, "won_result_required", "Cần số, giá trị hợp đồng và ngày trúng");
    }
    public static void Recalculate(Opportunity d, IEnumerable<QuoteRound> rounds, string previousStage)
    {
        var q = rounds.Where(q => !q.Deleted && q.Amount > 0).OrderBy(q => q.Ordinal).LastOrDefault();
        d.QuoteValue = q?.Amount ?? 0; d.QuoteNo = q?.Number ?? ""; d.QuoteDate = q?.Date;
        if (d.PriceOffered > 0) d.Value = d.PriceOffered;
        if (d.QuoteValue > 0 && (d.Stage == "bao_gia" || previousStage == "bao_gia")) d.Value = d.QuoteValue;
    }
    public static decimal WonValue(Opportunity d) => d.ContractValue != 0 ? d.ContractValue : d.Value;
    public static DateOnly WonDate(Opportunity d) => d.WonDate ?? d.StageDate ?? DateOnly.FromDateTime(d.UpdatedAt.UtcDateTime);
    public static decimal? WinRate(int won, int lost) => won + lost == 0 ? null : Math.Round(won * 100m / (won + lost), 0, MidpointRounding.AwayFromZero);
}
