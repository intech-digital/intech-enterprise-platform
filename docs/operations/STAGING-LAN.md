# Truy cập Staging trong LAN/VPN

Người dùng đã duyệt mở link chung cho đội test trong LAN/VPN công ty. Chế độ `LanTls` chỉ áp dụng Staging synthetic; không mở Internet hoặc Production. Loopback là mặc định nếu chưa có receipt riêng. Candidate chứa khả năng này là RC.3; RC.1/RC.2 giữ nguyên. Trạng thái triển khai thực tế và link cụ thể được bàn giao riêng sau kiểm chứng, không suy ra từ tài liệu khả năng cấu hình.

## Điều kiện

- IP IPv4 RFC1918 phải đang được gán cho host đã xác minh; không wildcard, public IP, link-local hoặc địa chỉ Tailscale làm bind address.
- Receipt `staging/lan-access.json` phải approved, đúng instance và machine hash; ghi rõ IP và các CIDR LAN/VPN được duyệt. Không suy ra approval từ biến môi trường.
- App yêu cầu `Deployment:AccessMode=LanTls`, `LanAccessApproved=true`, `LanAddress` trùng origin HTTPS port18081, `Synthetic=true`; `AllowedHosts` chỉ IP đó và localhost cho vận hành.
- Gateway chỉ publish đúng IP LAN và loopback port18081. PostgreSQL/Redis/S3/API/Worker không publish. Gateway giữ Host gốc trong allowlist, chặn host khác và nguồn ngoài CIDR, giữ CSRF/TLS/security headers.
- Client phải tin đúng project CA để HTTPS/PWA hoạt động đầy đủ. Phân phối **public CA certificate**, kiểm fingerprint qua kênh công ty. Không phân phối CA private key, credential server hoặc file seed cho cả nhóm.

## Triển khai

Sau khi RC.3 Private đã qua CI, dùng `upgrade.py` với manifest riêng trong project releases, expected source SHA và SHA256 của manifest. Operator xác minh cùng schema/migration IDs, bốn Private immutable refs, OCI source/version labels rồi pull theo digest; giữ env/manifest cũ để rollback cấu hình/binary nếu cần. Không chạy migration hoặc seed, giữ database/volumes/keys. Khi loopback RC.3 healthy, chạy operator bằng quyền đã duyệt:

```text
python3 scripts/staging/lan_access.py --address <IP-LAN-đã-gán> --source-network <CIDR-LAN> --source-network <CIDR-VPN>
```

Operator xác minh ownership, release, limits, preservation và port trước thay đổi. Giữ bản gốc config/gateway certificate trong `staging/access-history`; cấp lại leaf certificate có SAN localhost/IP bằng cùng gateway key và CA. Chỉ recreate API/Worker/gateway của dự án; không migrate, seed, reset password, sửa firewall/proxy/VPN dùng chung hoặc đổi traffic Production. Khi apply lỗi, khôi phục các file cũ và loopback của cùng stack; không restore database để rollback cấu hình.

Sau apply phải kiểm tra từ client LAN: CA/hostname, readiness, login/current password, CSRF denial, scoped business API, logout401, protected deep route, manifest/service worker; kiểm port bindings, non-root/limits/image IDs, nguồn/Host bị từ chối và existing-system baseline. Theo dõi các check riêng; không lấy PASS loopback cũ thay cho LAN proof. Truy cập VPN còn phụ thuộc route/ACL công ty; operator không tự sửa Tailscale hoặc router.

Backup mã hóa bao gồm receipt LAN và overlay port cùng config/release/keys. Restore chỉ tạo DB/volumes mới. Operator `restore_runtime.py begin` bị chặn khi LAN đang mở, trước khi stop/reroute API: không đưa bản restore thay ứng dụng mà đội test đang truy cập. Bằng chứng restored API qua gateway đã có trong giai đoạn loopback; proof mới cần maintenance window/đường thử cô lập được duyệt riêng.

## Phạm vi dữ liệu

Đây là môi trường dùng chung cho test bằng dữ liệu giả lập; thao tác của tester sẽ thay đổi Staging. Cấp tài khoản/role riêng khi cần truy vết từng người, tránh chia sẻ credential quản trị rộng rãi. Legacy, Migration thật và tài khoản nhân viên thật không được promote vào Staging này. UAT nghiệp vụ, SMTP/Web Push thật, Production và Phase11 giữ gate riêng.
