# Sao lưu và nhập lại dữ liệu kinh doanh cũ

## Mỗi lần cần cập nhật dữ liệu

1. Tạo snapshot mới bằng `--phase08 source-extract` với REST URL và token chỉ đọc qua stdin riêng. Dùng kho Migration ngoài Git. Mỗi lần chạy sinh một snapshot độc lập, giữ các bản cũ, kể cả khi nguồn đang được sử dụng. Kiểm tra `CompleteNamespace`, `MissingCollections`, hai lượt đọc và checksum trước khi lập kế hoạch.
2. Chạy `verify` và `compare-snapshots` để xác minh hai bản và đếm bản ghi thêm, thay đổi, biến mất theo từng nhóm. Nhóm không có ở một trong hai bản được đánh dấu không thể so sánh. Số lượng bản ghi biến mất chỉ phục vụ đối soát. Quy trình này không xóa dữ liệu đích.
3. Chạy `--phase081 analyze` và `--phase081 dry-run` với snapshot mới. Đối chiếu khách hàng, cơ hội, chủ sở hữu, công ty, tệp và bảng chỉ tiêu. Báo cáo thống kê không chứa nội dung Redis. Xem chi tiết trong kho private bằng lệnh `review` và lưu quyết định nghiệp vụ trong hồ sơ được cấp quyền.
4. `--phase08 stage` đưa tài liệu nghiệp vụ đã mã hóa vào PostgreSQL Migration riêng. `--phase081 import` chỉ dùng sau quyết định duyệt đúng snapshot, checksum kế hoạch và một PostgreSQL Migration Application riêng đã xác minh. Chạy lại cùng snapshot kiểm tra dấu vết và checkpoint. Xuất snapshot mới phải lập kế hoạch mới. Import hiện tại yêu cầu đích riêng còn trống cho một snapshot mới.
5. Đối chiếu trạng thái import, quan hệ và tổng tiền. Thử phục hồi bản sao sang một database riêng và kiểm tra lại. Tách đợt nghiệm thu dữ liệu khỏi đợt phát hành mã.

```powershell
dotnet Intech.DataMigration.dll --phase081 compare-snapshots `
  --root <private-migration-root> --previous <previous-snapshot-id> --snapshot <new-snapshot-id> `
  --output <new-private-comparison-report.json>
```

Xem cách truyền credential và cách chạy import tại [Migration CLI](MIGRATION-CLI.md). `compare-snapshots` chỉ đọc kho đã có, so sánh giá trị gốc theo khóa và xuất số lượng. `CompleteCoverage` mô tả phạm vi của hai bản quan sát được. `Transactional` cho biết snapshot có được tạo theo một mốc giao dịch hay không.

## Điều kiện dùng dữ liệu và tài khoản thật

- Bản sao đọc trực tiếp từ nguồn đang có người dùng ghi được kiểm tra hai lượt. Khi cần khớp đến một mốc bàn giao, cần snapshot nhất quán do nhà cung cấp xác nhận hoặc một cửa sổ chốt ghi đã được chủ hệ thống duyệt. Trong thời gian chờ, tiếp tục lưu snapshot định kỳ và đối soát chênh lệch.
- Giải quyết quan hệ thiếu hoặc khác công ty và quyền tài khoản trước khi đưa dữ liệu vào bảng nghiệp vụ. Phiên đăng nhập cũ và khóa ký phiên thuộc hệ thống cũ. Tài khoản tương thích mật khẩu cũ cần quyền đã duyệt, kiểm thử đăng nhập và kiểm thử giới hạn truy cập trước khi kích hoạt.
- Công cụ hiện tại lưu bản gốc và thông tin xác thực cũ trong kho mã hóa, nhập người dùng ở trạng thái vô hiệu hóa vào Migration Application, giữ lịch gửi và các tích hợp ở trạng thái tắt. Nhập vào database Staging hoặc Production đang phục vụ và kích hoạt tài khoản cần cơ chế áp dụng thay đổi có kiểm tra xung đột, bảo toàn ghi ở đích, nghiệm thu tệp, khôi phục và phê duyệt theo môi trường.

## Phát hành công cụ

Image maintenance chứa CLI. CI dùng fixture tổng hợp. Sau merge vào `develop`, workflow chạy toàn bộ bộ kiểm tra, phát hành image theo digest và gửi yêu cầu Staging. PR từ `develop` vào `main` vẫn có các kiểm tra PR thông thường. Sau merge, workflow Production xác minh đúng cây Git đã chạy Staging, workflow Staging đã thành công và các digest khớp hồ sơ. Server đối chiếu bản Staging đang chạy trước khi áp dụng cùng image vào Production.
