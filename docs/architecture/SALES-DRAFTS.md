# Nháp cơ hội và phân loại — Phase 05

## Phạm vi đã triển khai

`OpportunityDrafts` lưu authoritative tại PostgreSQL `sales.opportunity_drafts`, tách khỏi `sales.opportunities`. Redis không tham gia durability. UI tạo cơ hội hiện hữu dùng cùng bộ field, thêm tự lưu sau 1 giây, danh sách nháp và tiếp nhận chính thức. Không persist payload CRM vào localStorage, IndexedDB hoặc service worker.

Nháp có UUID, chủ sở hữu Core UUID, company/BU nullable, fields JSONB, created/updated UTC, version, discarded và promotedOpportunityId. Payload cho phép thiếu trường nghiệp vụ nhưng chỉ nhận allowlist field của OpportunityInput, tối đa 4.000 ký tự/trường và 32.000 ký tự tổng; company/BU trong payload phải khớp scope ngoài. Không hỗ trợ autosave khách hàng mới chưa submit hoặc tệp đính kèm chưa upload. Chọn khách hiện có không tạo khách khác. File thật vẫn bị khóa bởi S3 blocker.

## Quyền và vòng đời

| Thao tác | Chính sách Local |
|---|---|
| Tạo/đọc/sửa/bỏ nháp | Người dùng active, không viewer; chỉ chủ nháp, kể cả admin/director cũng không đọc nháp người khác |
| Company/BU chưa chọn | Được lưu partial; BU cần company; scope đã chọn phải active và thuộc quyền hiện tại |
| Sửa | If-Match; stale version trả 412, không ghi đè |
| Bỏ | Xác nhận UI, đánh dấu discarded và audit; không hard-delete hoặc tự purge |
| Tiếp nhận | Kiểm tra lại owner/scope/quyền; chạy đầy đủ SalesService.CreateOpportunity hiện hữu |
| Tiếp nhận lặp | Cùng nháp trả cùng opportunity UUID nếu còn quyền đọc hồ sơ; không tạo lần hai |

Promotion giữ transaction PostgreSQL và advisory lock theo UUID. Tạo opportunity/intake/history/audit và gắn promotedOpportunityId cùng transaction; validation/DB lỗi rollback, nội dung nháp còn nguyên. Unique promotedOpportunityId bảo vệ liên kết. Nháp đã đóng không được sửa tiếp. POST `/opportunities` có draftId dùng cùng service promotion; endpoint `/drafts/{id}/promote` vẫn có sẵn. Nếu có draftId, nội dung persisted là nguồn để tiếp nhận, không tin payload thay thế gửi kèm.

Các query KPI/pipeline/customer/report/alerts đọc bảng nghiệp vụ chính thức; không union nháp. Kiểm thử PostgreSQL chứng minh autosave không đổi pipeline và chỉ promotion tạo một opportunity. Bộ Alert Engine chỉ nhận Opportunity, không nhận OpportunityDraft.

## Tự lưu, xung đột và khôi phục

Hook `useDraftSession` giữ một request đang chạy, If-Match và hash nội dung được server xác nhận. Edits phát sinh trong request được flush tiếp trước khi explicit save/promotion kết thúc. Lỗi API giữ nội dung, có thử lại; 412 dừng autosave, chỉ nạp bản máy chủ sau xác nhận đối chiếu. Không tự merge. Offline ghi rõ nội dung mới chỉ còn trong trang; đóng trang trước server ACK có thể mất nội dung. Trạng thái có đang lưu/chưa lưu/đã lưu/thời điểm/error/offline.

URL `?draft=UUID` và danh sách `/sales/drafts` khôi phục từ server sau refresh, API restart hoặc trình duyệt mới. Draft UUID không phải quyền truy cập. Beforeunload và router blocker cảnh báo phần chưa lưu khi rời trang. Logout/đổi identity unmount form và clear TanStack Query cache theo cơ chế Core hiện hữu; API vẫn kiểm ownership độc lập. Không hứa offline durability hay cross-device policy đã được owner duyệt.

## Phân loại dự án

| Giá trị lưu | Nhãn |
|---|---|
| null | Chưa phân loại |
| urgent | Gấp |
| potential | Tiềm năng |
| not_urgent | Chưa gấp |

Nullable single-selection là chính sách Local tạm thời. Không thay `Evaluation=theo/bo`, không tự gán cho 45 opportunity synthetic đã migrate và không thêm deadline theo classification. Cùng field dùng ở tạo/sửa/nháp, list/detail/pipeline, filter `classification` (giá trị `unclassified` cho null). Sửa theo quyền/If-Match hiện hữu, có business history và audit. Không thêm sorting riêng theo phân loại: thứ tự ưu tiên chưa được duyệt.

Owner-only, retention, quyền quản trị, cross-device recovery và single-selection cần business owner xác nhận trước Production. Xem [test](../operations/PHASE-05-TESTS.md), [migration](../operations/SALES-MIGRATION.md) và [risk register](../operations/SALES-RISKS.md).
