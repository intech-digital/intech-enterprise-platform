# Định mức vật tư dự án

Cập nhật 30/12/2026. Trạng thái: đã kiểm thử tại Local bằng dữ liệu synthetic và đã phát hành Staging (`696c723`). Chưa phát hành Production.

## Cấu trúc dữ liệu

Dự án → phiên bản định mức → hạng mục và nhóm (nhiều cấp) → dòng vật tư.

| Thành phần | Ý nghĩa |
|---|---|
| `norm_groups.GroupKey`, `norm_lines.LineKey` | Khóa ổn định của nhóm và dòng, giữ nguyên qua các phiên bản. Dùng để so sánh và để đề xuất mua trỏ về đúng dòng. |
| `norm_lines.MaterialId` | Vật tư trong danh mục. Một vật tư được nằm ở nhiều dòng, kể cả trong cùng nhóm. |
| `norm_drafts` | Một bản nháp cho mỗi dự án, có số phiên bản để phát hiện hai người cùng sửa. |
| `norm_line_changes` | Mã cũ, mã mới, lý do, người và thời gian của mỗi lần thay mã. |
| `proposal_line_allocations` | Khối lượng một dòng đề xuất lấy từ từng dòng định mức. |

Khối lượng giữ cả số và nội dung gốc. Ô trống, `Lot`, `Lot phụ kiện` khác với số 0 và không cộng vào tổng. Ô có đơn vị khác ĐVT của dòng được giữ nguyên văn bản kèm cảnh báo.

Dòng của phiên bản cũ không có nhóm hiện là "Chưa phân loại". Hệ thống không suy đoán hạng mục.

## Trạng thái và phiên bản

Nháp → trình duyệt → đã duyệt (áp dụng) hoặc trả về. Sửa định mức đã duyệt là lập bản điều chỉnh mới. Phiên bản đã duyệt không bị sửa.

- Trong lúc bản điều chỉnh chờ duyệt, bản đã duyệt gần nhất vẫn là bản áp dụng cho mua hàng.
- Người lập thu hồi được bản đang chờ duyệt để sửa tiếp.
- Không trình được khi còn dòng thiếu mã, thiếu ĐVT hoặc chưa liên kết danh mục.

## Kiểm tra và cấp mã

Lỗi chặn trình duyệt, lưu ý thì không. Màn hình Kiểm tra gộp theo loại vấn đề và theo mã, nêu riêng số dòng và số mã.

| Tình trạng mã | Xử lý |
|---|---|
| Đã có trong danh mục, cùng ĐVT | Tự liên kết khi mở, lưu hoặc trình bản nháp. Không cần thao tác. |
| Chưa thuộc dự án nhưng có trong thư viện công ty, cùng ĐVT | Dùng được ngay. Mã được đưa vào danh mục dự án và liên kết khi lưu, nhập Excel hoặc trình bản nháp. |
| Có trong thư viện công ty nhưng khác ĐVT | Đổi ĐVT theo thư viện, chọn mã khác, hoặc đề nghị cấp mã cho ĐVT mới. |
| Chưa có ở đâu | Đề nghị cấp mã, mỗi mã và ĐVT một đề nghị dù nằm ở bao nhiêu dòng. |
| Đang chờ duyệt | Vẫn chặn trình duyệt. Không gửi được đề nghị thứ hai. |
| Khác ĐVT với danh mục, thiếu mã hoặc thiếu ĐVT | Sửa dòng hoặc thay mã. Hệ thống không tự liên kết. |

## Tìm, chọn, đổi và xóa mã

Thư viện công ty gồm danh mục nhập từ hệ thống cũ (chỉ đọc) và mã đã duyệt ở các dự án khác cùng công ty. Danh mục nhập từ hệ thống cũ không bị ghi.

- Tìm theo mã, tên, quy cách, hãng, xuất xứ; không cần dấu, các từ không cần đúng thứ tự. Không có mã khớp hết thì hiện mã gần giống và ghi rõ như vậy.
- Gõ ngay trong ô Mã hoặc Nội dung để có gợi ý. Chọn mã sẽ điền cả nội dung và ĐVT.
- Cửa sổ Thêm vật tư giữ mở sau mỗi lần bấm Thêm.
- Mỗi dòng có nút Đổi mã và Xóa. Dòng đã duyệt đổi mã qua Thay mã, có lý do.
- Mã đang chờ duyệt cấp không được tự đưa vào danh mục.

API: `GET /api/procurement/projects/{id}/material-options`, cần quyền lập định mức của dự án.

## Quy tắc mua hàng

- Hạn mức mua là KL BVTC được duyệt.
- Mã nằm ở nhiều dòng định mức thì phải chọn dòng trước khi trình đề xuất.
- Một dòng đề xuất gộp được nhiều dòng định mức cùng mã, ĐVT, quy cách, hãng và xuất xứ. Giao diện không tự gộp khi nội dung khác nhau.
- Vượt hạn mức theo dòng hoặc theo mã đều cần lý do và xác nhận khi trình ký, giống quy tắc vượt định mức đang có.
- Đề xuất cũ chưa ghi dòng định mức được trừ theo mã và hiện là "chưa phân bổ" nếu mã có nhiều dòng.
- Dòng đã có đề xuất không xóa và không đổi mã trực tiếp. Thay mã sẽ tách phần chưa đề xuất sang dòng mới, chứng từ đã phát sinh giữ nguyên.

## Nhập và xuất Excel

Nhập đọc sheet `DMVT` theo bốn bước: chọn tệp, đối soát, xem trước, xác nhận. Đối soát phân loại mã; xem trước giữ cây hạng mục và số hàng Excel, ô lỗi được tô đỏ. Chưa ghi gì trước bước xác nhận. Thay nội dung nháp đang có dòng phải đánh dấu đồng ý. Cả tệp được nhập trong một giao dịch. Nhập lại đúng tệp cũ phải xác nhận.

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
| F8, Shift + F8 | Dòng lỗi kế tiếp, trước đó |
| Esc | Thoát toàn màn hình |

## Migration

`20261230013634_ProcurementNormStructure` chỉ thêm bảng, cột và khóa cho dữ liệu cũ. Startup không tự chạy migration.

## Cần nghiệp vụ xác nhận

1. Bản đã duyệt có tiếp tục hiệu lực khi bản điều chỉnh đang chờ duyệt không.
2. Giảm KL BVTC xuống dưới mức đã đề xuất hoặc đã mua: hiện chưa chặn, dòng hiện là vượt hạn mức.
3. Khối lượng đã nhận tính theo cả dòng đề xuất vì phiếu nhận chưa lưu số lượng.
