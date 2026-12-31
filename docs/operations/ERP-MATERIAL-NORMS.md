# Định mức vật tư dự án

Cập nhật 31/12/2026. Trạng thái: đã kiểm thử tại Local bằng dữ liệu synthetic và đã phát hành Staging (`8b17be1`). Chưa phát hành Production.

## Cấu trúc dữ liệu

Dự án → phiên bản định mức → hạng mục và nhóm (nhiều cấp) → dòng vật tư.

| Thành phần | Ý nghĩa |
|---|---|
| `norm_groups.GroupKey`, `norm_lines.LineKey` | Khóa ổn định của nhóm và dòng, giữ nguyên qua các phiên bản. Dùng để so sánh và để đề xuất mua trỏ về đúng dòng. |
| `norm_lines.MaterialId` | Vật tư trong danh mục. Một vật tư được nằm ở nhiều dòng, kể cả trong cùng nhóm. |
| `norm_drafts` | Một bản nháp cho mỗi dự án, có số phiên bản để phát hiện hai người cùng sửa. |
| `norm_line_changes` | Mã cũ, mã mới, người và thời gian của mỗi lần đổi mã. Có lý do khi đổi qua Thay mã. |
| `proposal_line_allocations` | Khối lượng một dòng đề xuất lấy từ từng dòng định mức. |

Khối lượng giữ cả số và nội dung gốc. Ô trống, `Lot`, `Lot phụ kiện` khác với số 0 và không cộng vào tổng. Ô có đơn vị khác ĐVT của dòng được giữ nguyên văn bản kèm cảnh báo.

Dòng của phiên bản cũ không có nhóm hiện là "Chưa phân loại". Hệ thống không suy đoán hạng mục.

## Trạng thái và phiên bản

Nháp → trình duyệt → đã duyệt (áp dụng) hoặc trả về. Sửa định mức đã duyệt là lập bản điều chỉnh mới. Phiên bản đã duyệt không bị sửa.

- Trong lúc bản điều chỉnh chờ duyệt, bản đã duyệt gần nhất vẫn là bản áp dụng cho mua hàng.
- Bản đang chờ duyệt vẫn xem và chỉnh sửa được. Người ký thấy nội dung đã trình cho đến khi người lập trình duyệt lại. Trình lại sẽ đóng lượt trình cũ, tạo phiên bản mới và người ký ký lại từ đầu.
- Riêng bản chờ bổ sung hoặc chờ áp giá phải có kết quả hoặc được thu hồi trước khi sửa.
- Người lập vẫn thu hồi được khi chưa ai ký.
- Không trình được khi còn dòng thiếu mã, thiếu ĐVT hoặc chưa liên kết danh mục.

## Kiểm tra và tạo mã

Màn hình Kiểm tra chia ba nhóm: mã mới cần tạo, dòng cần sửa, lưu ý. Hai nhóm đầu chặn trình duyệt. Mỗi dòng có nút xử lý ngay: Tạo mã, Đổi sang ĐVT của thư viện, Nhập ĐVT hoặc Chọn mã.

Người có quyền lập định mức của dự án tạo mã được ngay, không cần xin duyệt. Mã được dùng chung trong công ty. Phiếu tạo mã mới ở mục Mã vật tư vẫn qua duyệt như cũ.

| Tình trạng mã | Xử lý |
|---|---|
| Đã có trong danh mục, cùng ĐVT | Tự liên kết khi mở, lưu hoặc trình bản nháp. Không cần thao tác. |
| Chưa thuộc dự án nhưng có trong thư viện công ty, cùng ĐVT | Dùng được ngay. Mã được đưa vào danh mục dự án và liên kết khi lưu, nhập Excel hoặc trình bản nháp. |
| Có trong thư viện công ty nhưng khác ĐVT | Đổi ĐVT theo thư viện, chọn mã khác, hoặc tạo mã riêng cho ĐVT này. Mặc định không chọn sẵn để tránh tạo nhầm. |
| Chưa có ở đâu | Tạo mã, mỗi mã và ĐVT một mã dù nằm ở bao nhiêu dòng. ĐVT chưa có được tạo cùng mã. |
| Đang chờ duyệt cấp từ trước | Tạo luôn được. Khi phiếu cũ được duyệt, hệ thống dùng lại mã đã có. |
| Thiếu mã, thiếu ĐVT hoặc nhiều vật tư cùng mã | Bổ sung hoặc chọn mã. |

## Tìm, chọn, đổi và xóa mã

Thư viện công ty gồm danh mục nhập từ hệ thống cũ (chỉ đọc) và mã đã duyệt ở các dự án khác cùng công ty. Danh mục nhập từ hệ thống cũ không bị ghi.

- Tìm theo mã, tên, quy cách, hãng, xuất xứ; không cần dấu, các từ không cần đúng thứ tự. Không có mã khớp hết thì hiện mã gần giống và ghi rõ như vậy.
- Gõ ngay trong ô Mã hoặc Nội dung để có gợi ý. Chọn mã sẽ điền cả nội dung và ĐVT.
- Cửa sổ Thêm vật tư giữ mở sau mỗi lần bấm Thêm.
- Mã khai ở thẻ Mã mới được tạo khi lưu nháp.
- Mã và ĐVT sửa trực tiếp được, kể cả dòng đã duyệt. Chỉ dòng đã có đề xuất mua hàng phải đổi qua Thay mã, có lý do.

API: `GET /api/procurement/projects/{id}/material-options` và `POST /api/procurement/projects/{id}/norm-draft/codes`, cần quyền lập định mức của dự án.

## Quy tắc mua hàng

- Hạn mức mua là KL BVTC được duyệt.
- Mã nằm ở nhiều dòng định mức thì phải chọn dòng trước khi trình đề xuất.
- Một dòng đề xuất gộp được nhiều dòng định mức cùng mã, ĐVT, quy cách, hãng và xuất xứ. Giao diện không tự gộp khi nội dung khác nhau.
- Vượt hạn mức theo dòng hoặc theo mã đều cần lý do và xác nhận khi trình ký, giống quy tắc vượt định mức đang có.
- Đề xuất cũ chưa ghi dòng định mức được trừ theo mã và hiện là "chưa phân bổ" nếu mã có nhiều dòng.
- Dòng đã có đề xuất không xóa và không đổi mã trực tiếp. Thay mã sẽ tách phần chưa đề xuất sang dòng mới, chứng từ đã phát sinh giữ nguyên.

## Nhập và xuất Excel

Nhập đọc sheet `DMVT` theo bốn bước: chọn tệp, đối soát, xem trước, xác nhận. Đối soát phân loại mã; xem trước giữ cây hạng mục và số hàng Excel, ô lỗi được tô đỏ. Chưa ghi gì trước bước xác nhận. Thay nội dung nháp đang có dòng phải đánh dấu đồng ý. Cả tệp được nhập trong một giao dịch. Nhập lại đúng tệp cũ phải xác nhận.

### Tệp được nhận

| Phần | Quy tắc |
|---|---|
| Sheet | Ưu tiên `DMVT`. Không có thì lấy sheet có hàng tiêu đề phù hợp. Nhiều sheet cùng có danh mục thì chọn sheet ở bước Đối soát, mỗi lần nhập một sheet. |
| Hàng tiêu đề | Nằm trong 60 hàng đầu, một hoặc hai hàng. Bắt buộc có Mã Hàng, Đơn vị, KL BVTC được duyệt. |
| Tên cột khác được hiểu | Mã vật tư, Mã VT, Mã hàng hóa; ĐVT, Đơn vị tính; KL được duyệt, KL định mức; KL hợp đồng. |
| Thiếu KL theo HĐ | Vẫn nhập, cột để trống và có cảnh báo. |
| Ô chỉ có kẻ khung hoặc màu nền | Bỏ qua, không tính vào giới hạn. |
| Liên kết web, liên kết sang tệp khác | Không mở. Chỉ đọc giá trị Excel đã lưu lần cuối. |
| Giới hạn | Tệp 4 MB; mỗi sheet 10.000 hàng và 200.000 ô có dữ liệu; 3.000 dòng vật tư; 500 hạng mục và nhóm con. |

Tệp không đọc được thì hiện lý do, sheet, hàng, cột còn thiếu và các bước sửa trong Excel. Các trường hợp: đặt mật khẩu, tệp .xls đổi đuôi, có macro, hỏng nội dung, thiếu cột, không có tiêu đề, chưa có dòng vật tư, vượt giới hạn.

Lỗi ở từng dòng, như thiếu mã hoặc khối lượng, không chặn việc nhập. Các dòng này được liệt kê ở bước Đối soát và sửa tiếp trong bản nháp.

Bộ đọc này dùng chung với nhập đề xuất, danh mục và báo giá. Riêng các tệp đó vẫn từ chối hệ ngày 1904 vì có cột ngày.

Xuất có hai sheet: chi tiết theo cấu trúc hạng mục và tổng hợp theo mã. Cùng mã khác ĐVT nằm ở dòng riêng.

## Màn hình làm việc

Cây hạng mục bên trái lọc bảng bên phải và nhận dòng được kéo vào. Bảng có bốn chế độ xem cột; cột, độ rộng và chế độ được nhớ trên trình duyệt. Thao tác phụ nằm ở menu chuột phải hoặc nút ⋮ của dòng.

| Phím | Việc |
|---|---|
| Mũi tên, Tab | Sang ô khác |
| Enter, F2 hoặc gõ | Sửa ô |
| Shift + bấm, Shift + mũi tên | Chọn nhiều dòng |
| Alt + mũi tên | Đổi vị trí |
| Ctrl + C, Ctrl + V | Sao chép, dán với Excel |
| Ctrl + Z, Ctrl + S | Hoàn tác, lưu |
| F8, Shift + F8 | Dòng cần sửa kế tiếp, trước đó |
| Esc | Thoát toàn màn hình |

## Migration

`20261230013634_ProcurementNormStructure` chỉ thêm bảng, cột và khóa cho dữ liệu cũ. Startup không tự chạy migration.

## Cần nghiệp vụ xác nhận

1. Bản đã duyệt có tiếp tục hiệu lực khi bản điều chỉnh đang chờ duyệt không.
2. Giảm KL BVTC xuống dưới mức đã đề xuất hoặc đã mua: hiện chưa chặn, dòng hiện là vượt hạn mức.
3. Khối lượng đã nhận tính theo cả dòng đề xuất vì phiếu nhận chưa lưu số lượng.
