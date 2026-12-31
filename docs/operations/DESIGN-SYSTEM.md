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
| Vùng làm việc cả màn hình của Định mức: thanh công cụ, cây hạng mục, toàn màn hình | `NormWorkspace`, `NormTree`, `useNormTable` trong `src/procurement/` |
| Bảng dạng cây sửa trực tiếp, ghim và đổi độ rộng cột | `NormGrid` |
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

Dashboard là màn hình điều hành, không phải trang chứa toàn bộ báo cáo. Mọi phân hệ dùng cùng thứ tự: tiêu đề, bộ lọc, chỉ số chính, biểu đồ và việc cần xử lý, Trung tâm báo cáo. Chỉ số và hàng biểu đồ đầu tiên phải thấy được ở 1366×768 mà không cuộn.

| Thành phần (`ui/dashboard.tsx`) | Dùng để |
| --- | --- |
| `DashboardLayout` | Sắp xếp các vùng trên lưới 12 cột. Mỗi thẻ khai báo `span`; khi thiếu quyền làm ẩn một thẻ, các thẻ còn lại tự lấp hàng. `busy` làm mờ số liệu của bộ lọc cũ trong lúc tải số liệu mới. |
| `DashboardHeader` | Tên trang, mốc thời gian, Làm mới, Xuất |
| `DashboardFilterBar`, `AdvancedFilterPanel` | Một thanh lọc duy nhất: 3 đến 4 bộ lọc hay dùng, phần còn lại trong "Bộ lọc nâng cao". Có danh sách điều kiện đang áp dụng và nút "Đặt lại bộ lọc". |
| `KpiGrid`, `KpiCard` | Tối đa 6 chỉ số, mỗi ô có biểu tượng. Cả ô bấm được. `wide` cho chỉ số tiền quan trọng. `progress` là phần trăm của một tổng có thật, `trend` chỉ vẽ từ số đã ghi nhận. `unit` ghi rõ đơn vị đếm: hồ sơ, đề xuất, lệnh, dòng vật tư, khoản. `exact` là số tiền đầy đủ khi rê chuột. |
| `ChartCard` | Khung biểu đồ: tiêu đề, ghi chú, trạng thái tải, lỗi, chưa có dữ liệu và nút xem bảng số liệu (`table`) |
| `AlertSummary` | Các loại cảnh báo dạng thanh, loại bằng 0 tự ẩn. Một bản ghi có thể thuộc nhiều loại nên không dùng biểu đồ tròn. |
| `WorkQueue` | Tối đa 5 việc cần xử lý |
| `ReportCenter`, `ReportCard` | Báo cáo chi tiết trên dashboard: thẻ có biểu tượng, số tóm tắt và cảnh báo, mở ngăn bên cạnh. Chỉ tải khi mở. Địa chỉ giữ `report=<mã>` nên bấm Quay lại sẽ trở về đúng báo cáo. |
| `ExpandableReportSection` | Cùng báo cáo đó trên trang báo cáo riêng, mở ngay trong trang |
| `CompactDataTable` | Bảng 10 dòng mỗi trang, cột đầu cố định khi bảng rộng |
| `ClipText`, `DrillDownLink` | Tên dài trên một dòng có chú thích; liên kết làm cả hàng bấm được |

### Biểu đồ (`ui/charts.tsx`)

Vẽ bằng SVG trong React, không thêm thư viện biểu đồ.

| Thành phần | Dùng khi |
| --- | --- |
| `ColumnChart` | So sánh vài số tiền trong cùng một tháng, ví dụ doanh số và chỉ tiêu |
| `AreaChart` | Thay đổi theo thời gian. `stacked` khi các phần cộng lại thành tổng. |
| `HorizontalBarChart` | Xếp hạng, hoặc đo với một mức tham chiếu bằng `of`, ví dụ dự báo trên định mức |
| `StackedBarChart` | Các phần không trùng nhau của một tổng, ví dụ tiến độ đơn hàng |
| `DonutChart` | Hai đến năm nhóm không trùng nhau |
| `RadialProgress` | Tiến tới một chỉ tiêu |
| `GaugeChart` | Mức dùng của một giới hạn. Vượt 100% thì đổi màu và vẫn hiện vạch giới hạn. |
| `Sparkline` | Hình dáng xu hướng cạnh chỉ số |

- **Bằng 0 khác với chưa có.** Truyền `null` cho giá trị chưa tồn tại, ví dụ tháng chưa tới: không vẽ và đọc là "chưa có". Số 0 được vẽ và ghi là 0.
- **Màu.** Chuỗi dữ liệu dùng `series` theo thứ tự cố định. Màu trạng thái trong `tones` chỉ dùng cho trạng thái. Đỏ và cam khó phân biệt khi đứng cạnh nhau, nên đặt một màu khác ở giữa. Chỉ tiêu dùng `color.chartTarget`.
- **Trục và số.** Một trục cho mỗi biểu đồ, bắt đầu từ 0. Số tiền rút gọn trên hình, số đầy đủ trong chú giải hoặc bảng số liệu.
- **Bàn phím.** Tab vào biểu đồ, phím mũi tên đi qua từng mốc, chú giải hiện theo.

### Quy tắc dashboard

- **Số và danh sách phải khớp.** Chỉ số mở danh sách có cùng bản ghi và cùng phạm vi. Khi trang đích không lọc được theo điều kiện đang chọn thì không dẫn sang trang đó, mà mở báo cáo ngay trên dashboard hoặc ghi rõ phần chênh.
- **Liên kết từ dashboard** mang `from=dashboard` để trang đích bỏ bộ lọc cũ đã giữ.
- **Vai trò** chỉ đổi thứ tự nội dung. Số liệu nào xuất hiện do quyền từ API quyết định.
- **Kỳ.** Chỉ số có mốc thời gian riêng phải ghi rõ, ví dụ "Trúng năm 2026" hoặc "Tính đến hôm nay".
- **Phân hệ mới** dùng lại các thành phần này, không tự dựng dashboard riêng.

## Dashboard Enterprise Analytics (29/12/2026)

Trạng thái: commit cục bộ trên nhánh `feature/compact-executive-dashboard`, chờ nghiệm thu. **Chưa** gộp vào `develop`, chưa đẩy lên remote, chưa triển khai Staging. API, cơ sở dữ liệu, phân quyền, công thức nghiệp vụ và 11 quy tắc đã xác nhận giữ nguyên. Không thêm thư viện.

Nguồn số liệu mới trên giao diện, đều từ API sẵn có:

- **Doanh số và chỉ tiêu theo tháng** lấy từ bảng chỉ tiêu theo tháng. Người có cả dòng toàn công ty và dòng đơn vị chỉ được tính doanh số một lần. Khi tổng 12 tháng khác doanh số năm, thẻ ghi rõ phần chênh.
- **Mức dùng định mức** chỉ tính trên dự án đã có định mức. Dự báo của dự án chưa có định mức ghi riêng.
- **Trúng và mất** tính từ trước đến nay, không gồm cơ hội không chăm sóc.
- So sánh với tháng trước chỉ hiện số thật của hai tháng, không tính phần trăm tăng trưởng.

| Kiểm tra | Kết quả |
| --- | --- |
| Số liệu API nghiệp vụ trước và sau | **PASS**, giống hệt |
| Typecheck, lint, Vitest 70/70, build, quét bí mật | **PASS** |
| Trình duyệt: smoke 2, lõi 2, Kinh doanh 32, Mua hàng (máy tính và điện thoại) | **PASS** |
| Bấm từng chỉ số, thanh, phần biểu đồ, việc cần xử lý và thẻ báo cáo | **PASS** |
| Bộ lọc, đặt lại, nhớ khi chuyển trang; Quay lại đúng báo cáo; bàn phím trong biểu đồ | **PASS** |
| Số rất lớn, không có dữ liệu, API phụ bị lỗi (giả lập trong trình duyệt) | **PASS** |
| Axe: ba dashboard, hai trang báo cáo, 14 ngăn báo cáo ở 390 và 1366 px | **PASS** |
| Tràn ngang và lỗi console: 57 trang ở 390 và 1366 px, ba dashboard ở 390, 820, 1366, 1920 px | **PASS** |
| Sáu vai trò Mua hàng của Demo | **PASS**, thiếu quyền xem giá thì không có thẻ chi phí và công nợ |
| Tài khoản quản lý, nhân viên kinh doanh và quản trị viên của Demo | **BLOCKED**, tài khoản đang buộc đổi mật khẩu. Không tự đổi. |
| Staging | **NOT RUN**, ngoài phạm vi đợt này |

Lượt gọi API khi mở trang (bản phát triển): Kinh doanh 10, Mua hàng 6, Quản trị 5. Chiều cao ở 1366 px: 1078, 1219 và 768 px.

Giới hạn:

- Kiểm soát rủi ro và công nợ chưa có API theo ngày nên không có biểu đồ xu hướng.
- Trên 100 dòng chỉ tiêu trong phạm vi, thẻ doanh số theo tháng đề nghị chọn công ty hoặc người phụ trách thay vì vẽ số thiếu.

## Dashboard điều hành gọn (29/12/2026)

Commit cục bộ `a942fa4`. Bố cục và biểu đồ của đợt này đã được thay bằng đợt Enterprise Analytics ở trên. Các giới hạn của API bên dưới vẫn đúng.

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
- Cảnh báo chứng từ mở danh sách chứng từ còn thiếu khi không lọc theo thời gian hoặc người mua. Vượt giá, vượt khối lượng, ngoài định mức mở bảng theo dự án; chậm cam kết mở bảng lệnh. Chưa có danh sách riêng từng dòng vật tư.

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
