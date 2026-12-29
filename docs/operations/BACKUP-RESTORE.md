# Sao lưu và khôi phục ERP

Dành cho người vận hành máy chủ ERP. Thao tác hằng ngày nằm ở **Quản trị ERP → Sao lưu & khôi phục** (`/admin/backups`), chỉ Giám đốc mở được.

## Một bản sao lưu gồm gì

- Toàn bộ cơ sở dữ liệu ERP (`pg_dump`, một thời điểm nhất quán) và mọi tệp đính kèm có trong cơ sở dữ liệu tại thời điểm đó.
- Manifest: phiên bản, migration, số bảng, số dòng, danh sách tệp kèm SHA-256.
- Một tệp `.intechbak` mã hóa AES-256-GCM. Không có khóa thì không đọc được.

Không gồm: khóa sao lưu, khóa Data Protection, chứng chỉ TLS, `config.json`. **Cất riêng các tệp này.** Mất khóa sao lưu là mất mọi bản đã tạo bằng khóa đó.

Trạng thái **Khôi phục được** chỉ xuất hiện khi bản đó đã được nạp thử vào cơ sở dữ liệu trống, đối chiếu đủ số dòng từng bảng và SHA-256 từng tệp.

## Bật trên máy chủ

Cần migration `20261229025206_ErpBackups` và ảnh Worker có PostgreSQL client 17.

1. Tạo thư mục private, chủ sở hữu `1654:1654`, quyền `700`, nằm trên ổ khác với dữ liệu PostgreSQL. Dung lượng trống nên gấp ba lần tổng cơ sở dữ liệu và tệp.
2. Tạo khóa 32 byte: `openssl rand -base64 32 > "$PRIVATE_DIR/backup.key"`. Chỉ tài khoản chạy container đọc được. Cất một bản ngoài máy chủ.
3. Trong `config.json`, đặt mục `Backup` theo [config.template.json](../../infrastructure/release/config.template.json).
4. Chạy Compose với hai file: `-f compose.deployment.yaml -f compose.backup.yaml`, thêm biến `BACKUP_DIRECTORY`. `operate.sh` hiện chỉ nạp file đầu, cần bổ sung file thứ hai khi được duyệt triển khai.
5. Mở `/admin/backups`, bấm **Sao lưu ngay**, chờ trạng thái **Khôi phục được**, rồi mới bật lịch tự động.

| Khóa cấu hình | Ý nghĩa |
| --- | --- |
| `Backup:Enabled` | Mặc định tắt. |
| `Backup:Directory` | Nơi lưu bản sao lưu. API và Worker dùng chung. |
| `Backup:KeyFile`, `Backup:PreviousKeyFiles` | Khóa hiện tại và các khóa cũ còn cần để đọc bản cũ. Không đặt trong thư mục sao lưu. |
| `Backup:OffsiteDirectory` | Thư mục đã mount sang máy khác. Để trống thì trang quản trị báo chưa có bản ngoài máy chủ. |
| `Backup:RestoreConnection` | PostgreSQL dùng để khôi phục thử, tài khoản có `CREATEDB`. Production bắt buộc khai báo và phải khác máy chủ đang chạy. |
| `Backup:MinFreeBytes`, `Backup:MaxImportBytes`, `Backup:TimeoutMinutes` | Mặc định 1 GB, 2 GB, 60 phút. |

Nginx đang giới hạn tải lên 4 MB. Tải bản lớn từ ngoài vào qua trang quản trị cần tăng `client_max_body_size` riêng cho `/api/core/backups/import`. Cách thay thế là chép tệp thẳng lên máy chủ và dùng lệnh khôi phục.

## Lịch và lưu giữ

Mặc định chạy 02:00 hằng ngày, giữ 14 bản ngày, 8 bản tuần, 12 bản tháng, bản thủ công 90 ngày, bản trước nâng cấp 30 ngày. Hệ thống không tự xóa bản **Khôi phục được** gần nhất. Lỗi tạm thời được thử lại tối đa ba lần. Hai Worker không chạy trùng một lịch.

## Trước khi nâng cấp cơ sở dữ liệu

```bash
dotnet Intech.Worker.dll --backup-now
```

Mã thoát `0` và `restore_test=passed` là đủ điều kiện nâng cấp. Mã `2` là có cảnh báo, mã `1` là thất bại, không nâng cấp. Lần triển khai đầu tiên chưa có bảng sao lưu nên dùng `infrastructure/release/backup.sh` như trước.

## Khôi phục thật

Lệnh luôn nạp vào cơ sở dữ liệu trống và bucket trống. Nơi đích có dữ liệu thì lệnh từ chối. Không khôi phục đè lên hệ thống đang chạy.

1. Chọn bản **Khôi phục được**. Tạo thêm bản sao lưu của trạng thái hiện tại nếu ERP còn chạy.
2. Dừng API và Worker. Giữ nguyên cơ sở dữ liệu và kho tệp cũ.
3. Tạo cơ sở dữ liệu trống, bucket trống và tệp đích `target.json` quyền `600`:

   ```json
   {
     "ConnectionStrings": { "Postgres": "<kết nối tới cơ sở dữ liệu trống>" },
     "Storage": { "Endpoint": "<S3>", "Bucket": "<bucket trống>", "AccessKey": "<...>", "SecretKey": "<...>" }
   }
   ```

4. Chạy trong container Worker có mount tệp sao lưu, khóa và `target.json`:

   ```bash
   dotnet Intech.Worker.dll --backup-restore /var/intech/backups/<tệp>.intechbak /run/secrets/target.json
   ```

   Kết quả đạt có dạng `restore_verified tables=n/n rows=… files=n/n users=…`.
5. Trỏ một ERP tách biệt vào nơi mới. Đăng nhập thử từng nhóm người dùng, mở đề xuất, cơ hội và một tệp đính kèm.
6. Cập nhật cấu hình ERP sang nơi mới và khởi động lại. Xóa `target.json`.

**Quay lại:** trỏ cấu hình về cơ sở dữ liệu và kho tệp cũ. Chỉ xóa nơi cũ khi đã xác nhận hoạt động ổn định. Dữ liệu nhập sau thời điểm sao lưu không có trong bản khôi phục, cần đối chiếu từ nơi cũ.

## Mã lỗi thường gặp

| Mã | Xử lý |
| --- | --- |
| `worker_offline` | Worker dừng hoặc mất kết nối cơ sở dữ liệu. |
| `directory_missing`, `offsite_missing` | Thư mục chưa mount hoặc sai quyền. |
| `key_missing`, `key_invalid`, `key_unknown` | Kiểm tra tệp khóa. `key_unknown` là bản cũ cần khóa trong `PreviousKeyFiles`. |
| `tool_missing` | Ảnh Worker chưa có `pg_dump` và `pg_restore`. |
| `restore_target_missing` | Production chưa khai báo `Backup:RestoreConnection`. |
| `target_not_empty` | Tạo cơ sở dữ liệu và bucket trống khác. |

## Demo Local

`node tools/demo.cjs start` tự bật sao lưu. Bản sao lưu nằm ở `.local/demo/backups`, khóa ở `.local/demo/backup.key`. Cả hai nằm ngoài Git. Worker dùng `pg_dump` trong container PostgreSQL của Demo.

## Đã kiểm chứng (Local, dữ liệu giả lập, 29/12/2026)

- Demo đang dùng: sao lưu thủ công 1,1 MB, khôi phục thử 111/111 bảng và 145/145 tệp, tải tệp về, từ chối tài khoản không phải Giám đốc (403), lịch 01:00 hằng ngày đã đặt: **PASS**. Lần chạy theo lịch trên Demo: **NOT RUN**, tới giờ mới chạy. Bộ lập lịch **PASS** trong `BackupTests`.

- Khôi phục vào cơ sở dữ liệu và bucket mới: **PASS**, 111/111 bảng, 12.728 dòng, 145/145 tệp, 6,4–8,9 giây. ERP chạy trên bản khôi phục đăng nhập được ba nhóm người dùng và tải được tệp chữ ký.
- Sao lưu và khôi phục thử bằng nội dung ảnh Worker Linux, hệ tệp chỉ đọc, bỏ mọi capability: **PASS**.
- Tệp hỏng, sai checksum, sai môi trường, thiếu dung lượng, kho tệp lỗi, Worker khởi động lại, không chạy trùng: **PASS** trong `BackupTests`.
- Staging, Production, thư mục ngoài máy chủ thật, dung lượng dữ liệu thật: **NOT RUN**.
