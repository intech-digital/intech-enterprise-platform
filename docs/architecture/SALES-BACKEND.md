# Kiến trúc Sales Backend — Phase 03

Phạm vi Local ASP.NET Core .NET 10; không có Sales frontend hoàn chỉnh. `Intech.Sales` là module có domain, application và infrastructure thật, được API và công cụ nhập offline dùng chung. Không thêm framework hoặc NuGet package trực tiếp. Các version/lockfile tiếp tục theo DEPENDENCIES.md.

Domain chứa thực thể, danh mục, tiền, ngày nghiệp vụ và đồ thị chuyển giai đoạn. Application chứa DTO lệnh, `ISalesService`, dịch vụ ghi aggregate và read model báo cáo. Infrastructure dùng `SalesDbContext`, schema `sales`, history migration riêng. API chỉ ghép HTTP/CSRF/If-Match với application; không lưu JSON document tùy ý.

Core tiếp tục sở hữu identity, organization, sessions, audit và storage. Sales chỉ tham chiếu các bảng đó bằng UUID, đánh dấu `ExcludeFromMigrations`; không tạo bản sao tổ chức hoặc cơ chế đăng nhập khác. Hai context dùng chung PostgreSQL; audit nghiệp vụ được ghi trong cùng transaction SaveChanges với aggregate và history. Import offline chia sẻ cùng connection/transaction cho prerequisites Core và Sales.

Các lệnh con quote/care/evaluation/survey/result/attachment đều cạnh tranh trên `Opportunity.Version`. Một UPDATE parent có concurrency token xảy ra ngay cả khi chỉ sửa con; lỗi rollback toàn bộ thay đổi cùng SaveChanges. Không gọi object storage trước khi lưu metadata Pending và kiểm tra phiên bản. Việc lưu object và DB không thể atomic: Failed/Orphaned/DeletePending cùng reconcile được bảo vệ bằng đúng resource là phương án phục hồi.

Các danh sách phân trang tại SQL, tối đa 100, có projection và thứ tự phụ theo UUID. Detail chỉ đọc aggregate đã xác thực; history có endpoint phân trang. Dashboard chỉ materialize các dòng tổng hợp SQL; không tải bảng opportunity rồi tính bằng LINQ trong bộ nhớ và không chạy một truy vấn cho từng salesperson. Dashboard hiện có nhiều truy vấn tổng hợp cố định, chưa đo tải dữ liệu Production hoặc cam kết latency. Một lần đọc dashboard không phải snapshot transaction nhất quán xuyên mọi truy vấn.

Local bootstrap/test host vẫn chỉ có CLI đã kiểm tra environment và database, không HTTP activation. Normal startup không migrate, không import và không tạo người dùng. Middleware buộc đổi mật khẩu đã mở rộng từ `/api/core` sang `/api/sales`; cookie/session/CSRF và sanitized ProblemDetails tiếp tục thuộc Core.

Định hướng module trước đây ở `src/backend/MODULES.md`; các phase tiếp theo giữ nguyên ranh giới. Scheduling/delivery, AI, ERP, drafts, notifications, Web Push, production migration và cutover chưa triển khai.

Đọc cùng [mô hình](SALES-DOMAIN.md), [quy tắc](SALES-RULES.md), [phân quyền](SALES-AUTHORIZATION.md), [API](../operations/SALES-API.md) và [gate](../operations/PHASE-03.md).
