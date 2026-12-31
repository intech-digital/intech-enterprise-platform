# Bối cảnh ERP cho phiên làm việc sau

Cập nhật 30/12/2026. Không ghi credential, địa chỉ máy chủ hoặc dữ liệu thật vào đây. Quy tắc bắt buộc ở [AGENTS.md](../AGENTS.md).

**Mã nguồn.** Một API, một Worker, một PostgreSQL gồm nhiều schema, kho tệp S3, một frontend React + MUI tại `src/frontend/enterprise-web`.

**Danh tính và quyền.** Một tài khoản ERP cho mọi phân hệ. Vai trò ERP `director` có toàn quyền. Kinh doanh dùng một vai trò riêng kèm phạm vi, thay thế hoàn toàn quyền kế thừa từ vai trò ERP (`SalesIdentity`). Mua hàng dùng quyền theo dự án: quyền trực tiếp cộng vai trò theo dự án (`ProcurementAccess`). Nháp bảng so sánh NCC cần cả quyền xem đề xuất và quyền lập so sánh.

**Quản trị.** Mọi trang ở `/admin`, mã tại `src/accounts/`. Menu theo quyền từ `/api/auth/me`. Đường dẫn cũ chuyển hướng trong `routes.tsx`. Quy tắc quyền Legacy và quyết định đã duyệt nằm trong `accounts/legacy-rules.ts`. Quyền Mua hàng có thể cấp trên **Mọi dự án** (`ProcurementAccess.AllProjects`).

**Giao diện dùng chung.** `src/ui/` (tokens, DataTable, FilterBar, FileField, StatTile, layout, hộp thoại). Mua hàng dùng `Register`/`Section`, Kinh doanh dùng `Panel`/`DataTable` trong `shared.tsx`, đều lấy màu từ `ui/tokens.ts`. Không viết mã màu trong trang, không thêm thư viện UI. Quy ước và danh mục thành phần: [Hệ thống giao diện](operations/DESIGN-SYSTEM.md).

**Dashboard.** Mọi trang tổng quan dùng `src/ui/dashboard.tsx`: lưới 12 cột, một thanh lọc, tối đa 6 chỉ số, biểu đồ và Trung tâm báo cáo (thẻ mở ngăn bên, chỉ tải khi mở, địa chỉ giữ `report=`). Biểu đồ dùng chung ở `src/ui/charts.tsx`, vẽ bằng SVG, không thêm thư viện. Chỉ số phải khớp danh sách nó mở; `null` là chưa có, khác với 0. Quy tắc: [mục Dashboard](operations/DESIGN-SYSTEM.md#dashboard).

**Định mức vật tư.** Bản nháp, nhóm nhiều cấp, phiên bản và phân bổ đề xuất theo dòng: [quy tắc](operations/ERP-MATERIAL-NORMS.md). Mã giao diện là các tệp `Norm*.tsx` trong `src/procurement/`, bảng soạn dùng chung là `NormGrid`, vùng làm việc cả màn hình là `NormWorkspace`. Tìm mã trong thư viện công ty: `NormSuggest` và `ProcurementMaterialLibrary`.

**Ký duyệt.** Hồ sơ hiện theo NCC được chọn, phiếu duyệt tải về dạng PDF: [quy tắc](operations/ERP-APPROVAL-SHEETS.md).

**Đơn hàng theo nhà cung cấp.** Mã đơn, chứng từ, bàn giao cho kế toán và admin, nhận hàng một phần: [quy tắc](operations/ERP-SUPPLIER-ORDERS.md). Mã nguồn chính là `ProcurementSupplierOrder*.cs`, `SupplierOrders.tsx`, `OrderChecklist.tsx` và `orderModel.ts`.

**Sao lưu.** `Intech.BuildingBlocks/Backup`, trang `/admin/backups`, [hướng dẫn](operations/BACKUP-RESTORE.md).

**Legacy.** `kiem-soat-mua-hang` (prefix `kmh:`) và `Quan-ly-kinh-doanh` (prefix `qlkd:`) chỉ đọc, kể cả mã nguồn. Đọc dữ liệu chỉ bằng token Read Only qua CLI trích xuất có sẵn, kết quả để ở `.local`. Đối soát quyền: [quy trình](operations/LEGACY-ACCESS-RECONCILIATION.md).

**Chạy kiểm thử khi Demo Local đang mở.** Demo khóa thư mục `bin`. Dựng bản sao mã nguồn ở thư mục tạm rồi chạy cổng kiểm tra ở đó. Bộ trình duyệt Mua hàng chạy bằng `INTECH_PROCUREMENT_BROWSER=1` với `ProcurementBrowserTests`, cần cổng 5196 và 5197 trống.
