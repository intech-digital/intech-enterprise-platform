# Ký duyệt theo nhà cung cấp và phiếu PDF

Cập nhật 31/12/2026. Đã kiểm thử tại Local bằng dữ liệu synthetic và đã phát hành Staging (`40f69b0`). Chưa phát hành Production.

## Nhận biết hồ sơ theo nhà cung cấp

- Hộp thư ký duyệt hiện NCC được chọn dưới mã hồ sơ. Bảng duyệt giá chưa chọn NCC ghi "Chưa chọn NCC".
- Tìm được theo tên NCC và tên bảng giá, không cần dấu. Có bộ lọc và cách sắp xếp theo NCC.
- Đề nghị thanh toán hiện mọi NCC trong phiếu.
- Tên NCC hiện cho người đã xem được hồ sơ. Giá trị vẫn theo quyền xem giá.

## Phiếu PDF

Nút "Tải phiếu PDF" có ở chi tiết hồ sơ ký duyệt và Timeline trình ký, cho bảng duyệt giá (kể cả hồ sơ Legacy) và đề xuất mua hàng. Đề nghị thanh toán in từ màn hình Thanh toán.

- Phiếu duyệt giá gồm NCC được chọn, đơn giá của mọi NCC, tổng tiền, điều khoản, chi phí đi kèm, ý kiến và khối chữ ký.
- Quá bốn NCC thì phần còn lại nằm ở bảng tiếp theo; NCC được chọn luôn ở bảng đầu.
- Ảnh chữ ký chỉ có khi người tải có quyền xem chữ ký và chữ ký là tệp ảnh. Tên, vai trò và thời gian luôn có.
- Hồ sơ chưa duyệt đủ có dấu chìm "CHƯA DUYỆT XONG", "TỪ CHỐI" hoặc "ĐÃ THU HỒI" ở mọi trang.
- Giá người tải không được xem hiện là "—".

## Bảng so sánh giá một trang

Màn hình So sánh NCC có ba nút: In bảng so sánh, Xuất PDF, Xuất Excel.

- Bản in và PDF có đủ mọi NCC trong một bảng, trên đúng một trang: đơn giá, VAT, thành tiền, giá thấp nhất, giá vượt định mức, tổng tiền, điều khoản và chi phí đi kèm. NCC được chọn tô vàng.
- Hệ thống tự chọn cỡ chữ và chiều giấy A4. Bảng quá dài khiến chữ dưới 6 pt thì chuyển sang A3 và báo cho người dùng.
- Excel có sheet đầu "So sánh giá" gồm mọi NCC, đặt sẵn in vừa một trang A4 ngang. Xuất Excel cần quyền xuất báo cáo.

PDF được tạo trên trình duyệt; không gửi dữ liệu ra dịch vụ ngoài và máy chủ không lưu bản sao. Đây là bản kết xuất, không phải chữ ký số.
