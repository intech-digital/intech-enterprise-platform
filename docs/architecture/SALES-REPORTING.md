# Report Engine và cấu hình — Phase 05

## Hợp đồng tính toán

`ReportEngine.Generate` trả StructuredReport schemaVersion=1/calculationVersion=`sales-report-v1`; độc lập email transport. Contract gồm year/month, GeneratedAt UTC, scope yêu cầu (giao với quyền Core hiện tại), watermark SHA256, Dashboard metrics, AlertFinding[], CustomBlockResult[], People keyed by UUID và contentTypes. Snapshot JSONB lưu immutable cho từng run/recipient; EF chặn sửa/xóa và PostgreSQL trigger từ chối UPDATE/DELETE. Watermark hash UUID/version của opportunity/customer/targets trong scope, không phải backup hoặc mã xác thực toàn hệ thống; quyền được đóng dấu riêng qua authorizationStamp.

Generation và preview dùng transaction RepeatableRead trên SalesDbContext. Core authorization được đọc hiện tại và recheck trước dispatch; không hứa atomic với thay đổi quyền ở transaction khác. PostgreSQL numeric(20,2)/C# decimal giữ precision. Web đọc money dưới dạng chuỗi bằng decoder hiện hữu, không dùng Number để cộng tiền.

| Legacy / hành vi | Nguồn mới và kiểm chứng |
|---|---|
| MailTpl.salesStats | Reuse SalesReports month/YTD/targets; wonDate ưu tiên explicit rồi stageDate rồi UTC updatedAt slice; contractValue khác 0 ưu tiên value |
| MailTpl.teamStats | Open/pipeline/near stage thương thảo+kết thúc, slow từ detector chung, idle từ lastActivity đã materialize, risk/load/average giữ công thức; golden cũ và structured golden mới |
| MailTpl.blockStats | Group theo UUID thành viên, mỗi người tối đa một khối, còn lại Chưa xếp khối, tổng không cộng trùng; exact decimal |
| MailTpl.issues/lastAct | AlertEngine chung; LastActivityAt đã được importer/service hiện hữu tính từ nguồn nghiệp vụ. CRM transfer log không coi là hoạt động mới |
| Company/BU/service/source | SalesReports scoped SQL; source dùng CUSTOMER source như legacy, không tự đổi sang opportunity source |
| Tháng/YTD và pipeline | Kết quả thuộc kỳ; pipeline là snapshot hiện tại. Alert chi tiết là điều kiện hiện tại; slow KPI dùng asOf cuối tháng cho kỳ lịch sử, giữ đặc tính golden legacy |

Không gọi won opportunity value là doanh thu kế toán hoặc tiền đã thu. Năm 2000–2200, tháng 1–12. Alert/calendar dùng Việt Nam; UTC ISO fallback của dữ liệu legacy được giữ và nêu rõ, không tự chuyển ngày lịch sử. Preview kỳ trước không phải phục dựng toàn bộ trạng thái pipeline tại ngày đó. Thay đổi công thức sau này cần tăng calculationVersion và golden mới.

## Cấu hình typed

ReportDefinition có name, company/BU, enabled, giờ 0–23 (nhiều giờ không trùng), ngày ISO 1–7, Asia/Ho_Chi_Minh, contentTypes, recipientRoles/IDs/CC, subject/intro/outro, showTeam/teamIds và blocks. Content hỗ trợ over/due/stale/none/sales/team/blocks/service/source/company/bu. Vai trò động sale/manager/director; thêm người nhận/CC bằng UUID. Không dùng display name làm khóa hoặc tự map tên legacy mơ hồ.

Tên ≤150, subject 1–250 không CRLF, intro/outro ≤4.000 ký tự, tối đa20 khối/200 thành viên mỗi khối; trùng thành viên giữa khối trả400. Placeholder chỉ `{ten}`, `{ngay}`, `{so_du_an}`, `{so_cham}`, `{pham_vi}`. Hai số đếm là số opportunity cần xử lý độc lập, không phải số issue. HTML escape template/plain text và dữ liệu nghiệp vụ; iframe preview sandbox; không nhận arbitrary HTML hoặc secret. UUID người nhận được server xét scope/active, options server có cả director không có membership cụ thể.

Scope của cấu hình immutable khi sửa; đổi scope cần tạo cấu hình mới. If-Match/audit cho mutation. Thay cấu hình làm cancel run frozen version cũ ở bước generation/dispatch để không gửi nội dung cũ theo quyền mới. Giới hạn Local: 100 cấu hình, 500 người nhận đã resolve, 5.000 opportunity/customer/target trên một scope; vượt ngưỡng trả lỗi, không cắt dữ liệu âm thầm. Chưa phải benchmark/SLA Production.

## Ma trận quyền

| Vai trò | Cấu hình/preview/manual/history/retry | Nội dung được tạo cho người nhận |
|---|---|---|
| director | Company/BU active; quyền Core director hiện tại | Scope cấu hình giao quyền hiện tại |
| admin/manager | Trong company-wide hoặc BU grant tương ứng | Scope cấu hình giao company/BU grant hiện tại |
| sale | Không quản lý automation; Dashboard báo cáo đọc vẫn có | Riêng OwnerId của sale, trong org scope |
| viewer/inactive | Không quản lý, không được làm người nhận | Không tạo/gửi snapshot |

CC là **bản báo cáo riêng trong scope của chính người CC**, không phải CC header kèm nguyên báo cáo của người khác. Khác cách copy legacy, đây là đề xuất bảo thủ Local cần owner duyệt. Snapshot read cho recipient hoặc manager được quyền quản lý cấu hình; luôn kiểm current recipient authorizationStamp, không mở lại snapshot sau mất quyền. SessionVersion/grants/role đổi sẽ bảo thủ từ chối snapshot cũ.

Preview chỉ read/render, không tạo slot/run/outbox/delivery. Manual UUID requestId dedup theo configurationId + manual slot; UI giữ requestId khi lỗi mạng để retry cùng yêu cầu. Chỉ Worker đổi trạng thái delivery; bấm nút UI chỉ xác nhận đã enqueue. Email HTML, future PWA/ERP phải tiêu thụ cùng StructuredReport, không viết lại công thức.

SMTP credential provisioning nằm ngoài cấu hình nghiệp vụ và ngoài phase này. API không trả username/password SMTP. Production email chưa kiểm chứng. Xem [scheduler/outbox](SALES-AUTOMATION.md), [alerts](SALES-ALERTS.md), [API/UI](../operations/PHASE-05-API.md).
