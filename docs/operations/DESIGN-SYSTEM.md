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
| Trang tổng quan của phân hệ | `DashboardLayout` và các thành phần trong `ui/dashboard.tsx`, xem mục Dashboard |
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

## Dashboard

Dashboard là màn hình điều hành, không phải trang chứa toàn bộ báo cáo. Mọi phân hệ dùng cùng thứ tự: tiêu đề, bộ lọc, chỉ số chính, biểu đồ và việc cần xử lý, báo cáo thu gọn. Tình trạng quan trọng phải thấy được ở 1366×768 mà không cuộn.

| Thành phần (`ui/dashboard.tsx`) | Dùng để |
| --- | --- |
| `DashboardLayout` | Sắp xếp các vùng. `busy` làm mờ số liệu của bộ lọc cũ trong lúc tải số liệu mới. |
| `DashboardHeader` | Tên trang, mốc thời gian, Làm mới, Xuất |
| `DashboardFilterBar`, `AdvancedFilterPanel` | Một thanh lọc duy nhất: 3 đến 4 bộ lọc hay dùng, phần còn lại trong "Bộ lọc nâng cao". Có danh sách điều kiện đang áp dụng và nút "Đặt lại bộ lọc". |
| `KpiGrid`, `KpiCard` | Tối đa 6 chỉ số. Cả ô bấm được. `unit` ghi rõ đơn vị đếm: hồ sơ, đề xuất, lệnh, dòng vật tư, khoản. `exact` là số tiền đầy đủ khi rê chuột. |
| `ChartCard`, `BarList` | Biểu đồ thanh ngang, một thang đo, mỗi thanh mở danh sách của nó |
| `AlertSummary` | Các loại cảnh báo kèm số lượng, loại bằng 0 tự ẩn |
| `WorkQueue` | Tối đa 5 việc cần xử lý |
| `ExpandableReportSection` | Báo cáo chi tiết. Mặc định thu gọn, chỉ tải khi mở, nhớ trạng thái trong phiên trình duyệt, xóa khi đăng xuất. |
| `CompactDataTable` | Bảng 8 dòng mỗi trang, cột đầu cố định khi bảng rộng |
| `ClipText`, `DrillDownLink` | Tên dài trên một dòng có chú thích; liên kết làm cả hàng bấm được |

- **Số và danh sách phải khớp.** Chỉ số mở danh sách có cùng bản ghi và cùng phạm vi. Khi trang đích không lọc được theo điều kiện đang chọn thì không dẫn sang trang đó, mà mở báo cáo ngay trên dashboard hoặc ghi rõ phần chênh.
- **Liên kết từ dashboard** mang `from=dashboard` để trang đích bỏ bộ lọc cũ đã giữ.
- **Vai trò** chỉ đổi thứ tự nội dung. Số liệu nào xuất hiện do quyền từ API quyết định.
- **Kỳ.** Chỉ số có mốc thời gian riêng phải ghi rõ, ví dụ "Trúng năm 2026" hoặc "Tính đến hôm nay".
- **Phân hệ mới** dùng lại các thành phần này, không tự dựng dashboard riêng.

## Dashboard điều hành gọn (29/12/2026)

Trạng thái: commit cục bộ trên nhánh `feature/compact-executive-dashboard`, chờ nghiệm thu. **Chưa** gộp vào `develop`, chưa đẩy lên remote, chưa triển khai Staging. API, cơ sở dữ liệu, phân quyền và quy trình ký duyệt giữ nguyên.

| Đo ở 1366 px, dữ liệu Demo, tài khoản Giám đốc | Trước | Sau |
| --- | --- | --- |
| Chiều cao trang Kinh doanh | 3488 px | 907 px |
| Chiều cao trang Mua hàng | 4487 px | 999 px |
| Chiều cao trang Quản trị | 998 px | 768 px |
| Lượt gọi API khi mở trang (bản phát triển): Kinh doanh / Mua hàng / Quản trị | 12 / 6 / 6 | 9 / 6 / 5 |

| Kiểm tra | Kết quả |
| --- | --- |
| Số liệu API nghiệp vụ trước và sau | **PASS**, giống hệt |
| Typecheck, lint, Vitest 64/64, build | **PASS** |
| Trình duyệt: smoke, lõi, Kinh doanh 32, Mua hàng (máy tính và điện thoại) | **PASS** |
| Bấm từng chỉ số, thanh biểu đồ, việc cần xử lý của ba dashboard | **PASS** với các giới hạn bên dưới |
| Axe các trang tổng quan và báo cáo ở 390 và 1366 px | **PASS** |
| Tràn ngang và lỗi console: 57 trang ở 390 và 1366 px, ba dashboard ở 390, 820, 1366, 1920 px | **PASS** |
| Sáu vai trò Mua hàng của Demo: quản lý, mua hàng, chỉ huy trưởng, kế toán, kho, người xem | **PASS** |
| Tài khoản quản lý, nhân viên kinh doanh và quản trị viên của Demo | **BLOCKED**, tài khoản đang buộc đổi mật khẩu. Không tự đổi. |
| Staging | **NOT RUN**, ngoài phạm vi đợt này |

Giới hạn do API hiện có:

- Kinh doanh không lọc tổng quan theo khoảng ngày hoặc giai đoạn. Kỳ là tháng và năm; giai đoạn chọn bằng cách bấm biểu đồ.
- Mua hàng: tiến độ chỉ lọc bảng lệnh vật tư nên nằm trong báo cáo đó. Cần ký và công nợ không lọc theo ngày hoặc người mua, trên ô có ghi chú.
- Danh sách "Đang thực hiện" gồm thêm đề xuất bị trả lại, trên ô có ghi số lượng.
- Cảnh báo chứng từ, vượt giá, vượt khối lượng, ngoài định mức mở bảng theo dự án; chậm cam kết mở bảng lệnh. Chưa có danh sách riêng từng dòng vật tư.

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
