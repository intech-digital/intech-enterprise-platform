# Hệ thống giao diện INTECH ERP

Phong cách: Enterprise Compact. Dữ liệu trước, trang trí sau. Mọi màn hình dùng chung màu, chữ, khoảng cách và thành phần trong `src/frontend/enterprise-web/src/ui/`. Giao diện dựng trên React và MUI, không thêm thư viện UI khác.

## Nền tảng

| Phần | Nơi khai báo | Quy ước |
| --- | --- | --- |
| Màu | `ui/tokens.ts` | Màu thương hiệu `brand`, năm sắc thái `success`, `warning`, `danger`, `info`, `neutral`. Không viết mã màu trong trang. |
| Màu biểu đồ | `series` trong `ui/tokens.ts` | Thứ tự cố định, đã kiểm tra với người khó phân biệt màu. |
| Chữ | `theme.ts` | Inter, có đủ dấu tiếng Việt, tải từ chính máy chủ ERP. Tiêu đề trang 22 px, tiêu đề khối 15 px. |
| Kích thước | `layout` trong `ui/tokens.ts` | Thanh trên 56 px, menu 248 px hoặc 64 px khi thu gọn, bo góc 8 px. |
| Trạng thái | `theme.ts` | Hover, focus, active, disabled đặt trong theme. Vùng chạm tối thiểu 44 px trên thiết bị cảm ứng. |

## Thành phần

| Việc cần làm | Dùng |
| --- | --- |
| Đầu trang: tiêu đề, phạm vi, thao tác | `PageHeader`. Thanh phạm vi của phân hệ tự nằm cùng dòng tiêu đề nhờ `ScopedPage`. |
| Khối nội dung | `Section` (Mua hàng, Quản trị), `Panel` (Kinh doanh) |
| Danh sách có tìm, lọc, chọn nhiều, phân trang | `DataTable` |
| Bảng Mua hàng | `Register` |
| Mật độ và cột của bảng | `TableTools`, tự có trong `DataTable` và trong `Register` từ 7 cột |
| Bộ lọc | `FilterBar`; bộ lọc phụ nằm trong nút "Bộ lọc" hoặc "Bộ lọc khác" |
| Nhóm nút tải mẫu, nhập, xuất Excel | `ToolbarGroup` |
| Số liệu tổng | `TileGrid`, `StatTile` |
| Thông tin hồ sơ | `Facts`, `RecordFacts` |
| Các bước của quy trình | `Stepper` |
| Lịch sử thao tác | `ActivityTimeline` |
| Trạng thái | `Status`, `StatusIndicator`. Luôn có chữ đi cùng màu. |
| Ảnh và PDF đính kèm | `ImagePreview`, `PdfPreview` |
| Dung lượng tệp | `bytes()` trong `ui/format.ts` |
| Không có dữ liệu, đang tải, lỗi | `EmptyState`, `Pending`, `QueryState` |

## Quy tắc

- **Bảng.** Đầu bảng dính khi cuộn. Tiền và số lượng căn phải. Mã không xuống dòng. Bảng quá rộng thì cuộn trong khung của nó, trang không tràn ngang.
- **Sắp xếp.** `sortable` của `Register` chỉ dùng cho bảng đã tải đủ dòng. Bảng phân trang do máy chủ sắp xếp.
- **Mật độ.** Một lựa chọn Tiêu chuẩn hoặc Gọn cho mọi bảng, lưu trên trình duyệt. Cột đã ẩn lưu riêng theo từng bảng.
- **Vùng bấm.** Cả hàng mở hồ sơ. Ô chọn, nút và menu trong hàng không mở hồ sơ.
- **Bộ lọc.** Dùng `useKept(khóa, mặc định)` để giữ bộ lọc khi chuyển trang. Chỉ nằm trong bộ nhớ: tải lại trang, đăng nhập hoặc đăng xuất sẽ xóa. Không dùng cho số trang và nội dung đang nhập.
- **Vị trí cuộn** được khôi phục khi bấm Quay lại.
- **Một hàng tiêu đề.** Không lặp tên trang trong thẻ bên dưới, không lồng thẻ trong thẻ.
- **Ký duyệt.** Tên hồ sơ và thanh Từ chối, Ký duyệt luôn hiển thị. Khung chi tiết từ 920 px đặt quy trình và lịch sử ở cột phải; hẹp hơn thì xếp sau chứng từ.

## Đợt nâng cấp 29/12/2026

Phạm vi: toàn bộ 57 màn hình của trang chủ, tài khoản, thông báo, Kinh doanh, Mua hàng và Quản trị ERP, cùng trang đăng nhập. API, cơ sở dữ liệu, phân quyền và quy trình ký duyệt giữ nguyên.

| Kiểm tra | Kết quả |
| --- | --- |
| Typecheck, lint, Vitest 58/58, build | **PASS** |
| Trình duyệt: smoke, lõi, Kinh doanh, Mua hàng trên máy tính và điện thoại | **PASS** |
| Khả năng tiếp cận (axe), 57 trang ở 390 px và 1366 px | **PASS** |
| Tràn ngang và lỗi console, 57 trang ở 390, 820, 1366 và 1920 px | **PASS** |
| Các trang Mua hàng bằng tài khoản quản lý, kiểm soát viên và nhân viên mua hàng của Demo | **PASS** |

Chưa có ẩn, hiện cột cho bảng của Kinh doanh (`DataTable` trong `sales/shared.tsx`); mật độ áp dụng cho mọi bảng.
