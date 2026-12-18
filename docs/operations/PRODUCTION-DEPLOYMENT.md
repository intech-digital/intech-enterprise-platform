# Production nội bộ và điều kiện Go-live

Production dùng hostname `erp.intechservice.vn`, project `intech-production` và gateway HTTPS `127.0.0.1:18080`. Staging tiếp tục ở RC.4 qua LAN/VPN cổng 18081. Hai môi trường chạy đồng thời với mức duyệt tối đa 8 vCPU, 16 GiB RAM và 80 GiB dung lượng quản lý. Docker giới hạn CPU, RAM và PID cho từng service. Dung lượng quản lý là ngưỡng kiểm tra, chưa có hard quota ở filesystem.

## Khởi tạo và kiểm chứng

- `production.py provision` chỉ tạo `production/runtime` mới sau khi kiểm receipt ngân sách, storage, máy đích, manifest và image bất biến. Giữ nguyên ba template Production cũ trên máy chủ. Tạo CA và secrets riêng. Bản ghi baseline chứa metadata của cả Staging và các container hiện hữu. Chỉ chia sẻ báo cáo tổng hợp.
- `production.py initialize` khởi động PostgreSQL, Redis và RustFS trong mạng riêng. Xác thực marker database trước migration, kiểm toàn bộ migration ID, thu hồi quyền ghi migration history của app, khởi tạo bucket riêng và kiểm checksum và truy cập ẩn danh. Bài kiểm tra dùng một object định danh ngẫu nhiên rồi xác nhận đã dọn. Bản Production không nhận dữ liệu seed nghiệp vụ hoặc tài khoản nhân viên.
- `production.py status` xác thực CA và đúng SNI trên loopback, đếm container, so SHA image và kiểm snapshot storage. Web và API giao tiếp qua gateway. Database, Redis, object storage và maintenance không publish port. Worker chạy healthcheck, giữ tác vụ báo cáo, notification và mọi phát gửi ngoài ở trạng thái tắt. Các thao tác nghiệp vụ có ghi chạy trong rehearsal.
- Chỉ cài các tệp vận hành từ commit đã kiểm trong `scripts/production`. Pull các digest đã duyệt bằng credential đọc registry được cấp trước, qua đường dẫn private hiện hữu. Production dùng image đã đối chiếu và không nhận bản sao của credential Staging.

## DNS và TLS

Ba máy chủ DNS hiện trả bản ghi A cho IP LAN của máy chủ, TTL 3600. Bằng chứng private giữ giá trị rollback. Hai phép thử từ runner ngoài LAN tới TCP 443 của IP outbound đều timeout và không thấy SYN trên máy đích. Giữ DNS hiện tại cho tới khi có IP inbound với NAT/ACL đúng hoặc hostname tunnel doanh nghiệp đã kiểm chứng. Dùng TTL 300 giây khi được duyệt chuyển bản ghi. Nếu giảm TTL trước cutover, đợi ít nhất TTL cũ (một giờ) để các cache đã nhận bản ghi cũ hết hạn.

CA nội bộ dùng để kiểm loopback với SNI đúng. Có thể cấp chứng chỉ public bằng DNS-01 khi quản trị domain cấp quyền phù hợp. [ACME challenge của Let's Encrypt](https://letsencrypt.org/docs/challenge-types/)

Mẫu [virtual host](../../infrastructure/staging/production-edge.nginx.conf.template) bind cổng 443 trên địa chỉ LAN, riêng với listener Tailscale. Response public trước Go-live chỉ ở trạng thái bảo trì. Muốn thử nội bộ qua domain, lập bản duyệt riêng cho allowlist nguồn, chứng chỉ, Nginx reload và firewall. Trước khi áp dụng, sao lưu file/vị trí symlink đang hoạt động, chạy kiểm tra cấu hình trong phạm vi được duyệt, so lại toàn bộ vhost và lưu baseline. Rollback chỉ tháo cấu hình ERP vừa thêm, kiểm tra cú pháp và reload khi đã được duyệt. Kiểm chứng public cần một nguồn thật ngoài LAN/VPN.

## Backup, monitoring và rollback

- Chạy `run_recovery.py backup --production` hoặc `run_recovery.py restore --production` trong scope được giới hạn. Backup mã hóa dump, storage, key ring và cấu hình tại `backups/production`. Restore tạo database và volume mới và đối chiếu fingerprint, bytes và key. Bản triển khai nội bộ dùng bộ backup nhỏ có giới hạn kích thước. Cần thiết kế backup phù hợp khối lượng, đích ngoài server, escrow, retention và RPO/RTO trước Go-live.
- Kiểm tra `production.py status`, disk/inode, Docker health/restart và log JSON trước/sau thao tác. Đo latency và HTTP error của gateway từ log đã lọc. Theo dõi kết nối và kích thước PostgreSQL, Redis, storage và tuổi backup. Cảnh báo lịch tự động và bên nhận báo cáo phải được duyệt riêng.
- Nếu cần dừng lần triển khai đầu, `production.py park` chỉ dừng container có ownership Production. Volume và manifest được giữ để chẩn đoán hoặc phục hồi. RC.4 là phiên bản Staging, chưa qua kiểm Production loopback này. Chỉ đổi sang bản Production tương thích khi có manifest và migration gate. Giữ nguyên dữ liệu đang có.

## Điều kiện trước Go-live

| Gate | Điều kiện |
|---|---|
| Source, CI, release | Chứng minh exact SHA, CI, SBOM, digest, rehearsal và số bài kiểm thực tế |
| Runtime | Chứng minh 7 service, schema sạch, storage private và độc lập với Staging bằng receipt trên server |
| Hạ tầng public | BLOCKED cho tới khi có đích inbound được duyệt hoặc tunnel riêng và chứng chỉ tin cậy |
| Business UAT | PENDING. Một số điểm khác Legacy gồm ma trận sửa nhiều sale, cảnh báo cấp menu, báo cáo người nhận đầy đủ và chăm sóc nhân sự |
| Migration | PARTIAL. Giữ quarantine và đối soát mapping/file theo Phase 08.1 trước khi nhập |
| Nhân viên, phát gửi ngoài, cutover | Chờ phê duyệt riêng và kết quả nghiệm thu |
| Phục hồi ngoài server | BLOCKED cho tới khi có đích lưu và phương thức giữ khóa được duyệt |
