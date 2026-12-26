# Nhập Excel trong ERP

Các màn hình mua hàng dùng cùng luồng tải mẫu, chọn hoặc kéo thả tệp, xem trước, sửa lỗi và xác nhận. File mẫu được tạo bởi bộ ghi XLSX của Procurement. Sheet hướng dẫn nằm riêng và các cột mã dùng định dạng văn bản để giữ số 0 đầu.

| Nghiệp vụ | Mẫu và cấu trúc parser | Kiểm tra chính |
| --- | --- | --- |
| Định mức dự án | `Mau dinh muc.xlsx`. Sheet `BM01_ÁP GIÁ`, sheet tổng hợp `TH_ÁP GIÁ`. Cột Hạng mục, Mã hàng, Đơn vị, Duyệt mua và Đơn giá | Mã và đơn vị khớp danh mục công trình. Khối lượng dương. Đơn giá không âm và cần quyền áp giá. Tối đa 1.000 dòng và kiểm tra phiên bản mới nhất. |
| Đề xuất vật tư | `Mau de xuat.xlsx`. Sheet Lệnh đề xuất, tiêu đề Mã hàng, Đơn vị, Lần này và Ngày giao | Mã thuộc công trình. Khối lượng dương. Ngày giao tùy chọn. Tối đa 500 dòng. Kết quả là đề xuất nháp. |
| Thư viện mã | `Mau thu vien ma.xlsx`. Sheet Thư viện mã, các cột Mã hạng mục, Mã vật tư, Quy cách, Hãng sản xuất, Xuất xứ, Đơn vị và Tên | Quy ước mã hiệu lực tại công trình, mã trùng và người duyệt. Tối đa 500 dòng. Kết quả là lô mã trình ký. |
| So sánh nhà cung cấp | `Mau bang bao gia.xlsx`. Sheet Bảng duyệt giá, Mã hàng, Đơn vị, Lần này, VAT và cặp tiêu đề tên nhà cung cấp / Đơn giá | Thuộc phiên bản đề xuất mới nhất. Mã, đơn vị và số lượng khớp dòng đề xuất. Từ một đến ba nhà cung cấp, tối đa 500 dòng mỗi sheet. Kết quả là bảng giá nháp. |

API kiểm tra quyền ở bước tải mẫu, xem trước và nhập. Mỗi lần xem trước nhận một tệp `.xlsx` tối đa 4 MB. Bộ đọc giữ các giới hạn kiểm tra hiện hành và từ chối macro cùng các quan hệ liên kết ngoài. Lỗi cấu trúc hoặc nghiệp vụ được phát hiện trước khi ghi. Những lỗi xác định được ô có dòng và cột trong bản xem trước.

Trong form Lập đề xuất vật tư và Đề xuất định mức, nút Nhập Excel dùng cùng mẫu và API xem trước để nạp dòng vào bảng đang sửa. ERP yêu cầu xác nhận trước khi thay thế các dòng hiện có. Người dùng kiểm tra lại bảng rồi dùng nút lưu nháp hoặc xử lý định mức theo workflow của form. Khi lập đề xuất định mức bổ sung, để trống cột Đơn giá trong tệp.

Luồng chuyển dữ liệu khách hàng Sales dùng JSON và nằm ngoài bốn mẫu `.xlsx` trên. CLI nhập legacy phục vụ migration riêng.
