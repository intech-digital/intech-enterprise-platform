# Mô hình Sales

Customer và Opportunity là hai aggregate độc lập, có company, BU tùy chọn, OwnerId UUID, archived, Version, UTC created/updated, actor và LegacyId. Không dùng display name để cấp quyền hoặc kết nối nghiệp vụ.

| Thành phần | Trách nhiệm |
|---|---|
| Customer | tên/tax/phone/address/industry/region/source/sourceDetail/website/contact/position/contactPhone/email/note; owner/history |
| Opportunity | customer/scope/owner/name/team/service; stage/stage date; expected value/close; contact/request/note/source; next action/date; intake reception/evaluation/survey; negotiation/results; quote summary |
| Intake | snapshot khách hàng, đầu mối, nguồn, dịch vụ, tiền, yêu cầu và ghi chú lúc tạo; immutable |
| QuoteRound | UUID, ordinal, number/date/amount/notes/external link, soft-delete; thứ tự tạo được giữ |
| CareActivity | UUID/ordinal/date/type/responsible UUID/content/next/date/completed; completed không sửa lại |
| SalesHistory | đúng một parent customer hoặc opportunity, actor UUID và label lịch sử, UTC/date VN/action/text/stage before/after |
| SalesTarget | owner/company/BU/year/month/decimal amount/version |
| QuoteFile | FileId của Core, quote/opportunity UUID; không chứa bytes |
| ImportRun | source version + checksum để phát hiện rerun/changed source |

Nguồn đối chiếu: `public/index.html` legacy, `saveCust` (~955), `saveDeal` (~868), `normQ` (~824), `cdone` (~1107), `negoForm/negoHas/negoSum`, và fixture thuần `scripts/seed/business-data.js`.

Money dùng C# decimal/PostgreSQL numeric(20,2), giới hạn 18 chữ số nguyên, không âm và không quá hai chữ số thập phân. Dữ liệu qua DTO được từ chối thay vì làm tròn. Không dùng double cho doanh thu/chỉ tiêu. Giá trị JSON là number theo OpenAPI; client tương lai phải dùng decimal parser/chuỗi biểu diễn ở lớp nhập liệu trước khi gửi raw JSON chính xác, tránh làm tròn qua JavaScript Number. Test chứng minh `9007199254740993.01` giữ nguyên qua PostgreSQL.

UTC cho timestamps; `DateOnly` cho ngày nghiệp vụ Việt Nam UTC+07. Server sở hữu reception actor/date, evaluation actor/date, stage actor/date và history. Fallback doanh thu legacy `updatedAt.slice(0,10)` vẫn là ngày ISO UTC, được giữ riêng với quy tắc ngày VN mới.

LastActivityAt là projection được server cập nhật khi có business command. Import tính từ các log không bắt đầu bằng “Chuyển từ CRM”, stageAt 00:00+07 và createdAt khi không có crmId, theo `MailTpl.lastAct`. Đây là dữ liệu dẫn xuất, không nhận từ client. REQ-02 phân loại mới không có trong mô hình; `theo/bo` chỉ là đánh giá hiện hữu.
