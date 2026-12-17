# Hướng dẫn UAT và gate Phase11

Staging chỉ dùng dữ liệu giả lập. Truy cập HTTPS localhost qua SSH tunnel và CA riêng theo runbook. Người vận hành cung cấp tài khoản ở kênh riêng; lần đầu bắt buộc đổi mật khẩu. Không đưa mật khẩu, screenshot form đang điền, CRM thật hoặc dữ liệu nhân viên vào feedback.

| Vai trò | Kịch bản nghiệm thu |
|---|---|
| Giám đốc | Dashboard/KPI theo phạm vi đã cấp; quản trị tổ chức; đối chiếu tổng tiền mẫu; audit |
| Quản trị | Tài khoản, quyền, công ty/đơn vị trong scope; chặn sửa quyền vượt scope |
| Quản lý | Khách hàng/cơ hội của công ty; báo giá/chăm sóc/thương thảo/kết quả; mục tiêu và báo cáo |
| Nhân viên | Dữ liệu được sở hữu/cấp quyền; draft/autosave/classification/promotion; không đọc công ty khác |
| Chỉ xem | Xem dữ liệu đúng phạm vi; mọi thao tác ghi bị API từ chối |

Sáu nhóm kiểm tra nghiệp vụ: quản lý khách hàng; quy trình cơ hội; báo giá/chăm sóc/thương thảo; KPI/mục tiêu/dashboard; báo cáo/tự động hóa; thông báo và file. Automated smoke không xác nhận các chính sách chưa được business owner chốt, Native Excel/CRM tổng thể hoặc AI governance. ERP vẫn DEFERRED.

Kiểm thêm: refresh/deep link/API restart giữ URL, hiển thị lỗi chung khi chưa xác minh phiên, thử lại sau phục hồi; logout phải từ chối phiên cũ. Notification inbox/read-state/scope/idempotency và fake delivery không phải email/Web Push thật. PWA localhost secure context không chứng minh cài Android/iOS từ mạng bên ngoài; device/permission thật để NOT RUN khi thiếu điều kiện.

Mẫu feedback: ngày/phiên bản/role/kịch bản/kỳ vọng/thực tế/mức độ/bước tái hiện/mã correlation an toàn. Chỉ dữ liệu giả; không gửi raw header/body, token, private operational inventory. Business owner ghi PASS/FAIL/PENDING và ký riêng, agent không ký thay.

Trước Phase11 cần: dispositions cho10 business mapping checks/quarantine; actual attachment migration được duyệt; full reconciliation/backup/restore; quyết định QA05 scale và P3 reviews; domain/DNS/network/publicTLS; storage provider/license/support và hard quota acceptance; off-server backup/escrow/retention/RPO/RTO; UAT và performance sizing; quy trình nhân viên thật/credential/permission; phê duyệt SMTP/Web Push/AI/ERP riêng; production rollback/write freeze/cutover approval. Production config phải tách DB/Redis/S3/network/keyring/secrets/budget khỏi Staging.

Phase11 NOT STARTED. Không chuyển dữ liệu/tài khoản thật vào hoạt động hoặc đổi traffic Legacy dựa vào kết quả automated Staging.
