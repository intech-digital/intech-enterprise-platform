# Phase 10 — controlled Staging và release

Tiếp tục baseline `78ea65116f4098132463536f6572a3634b0856e8`, giữ RC.1 và dữ liệu/config cũ. Authorization hiện hành cho phép Private RC mới, SSH/project provisioning và Staging synthetic; Production/Phase11 không được khởi động. [GAP](DEPLOYMENT-GAP-ANALYSIS.md) ghi rõ thay đổi so với template10.1.

## Gate đang thực hiện

| Hạng mục | Trạng thái và giới hạn |
|---|---|
| Repository baseline | PASS Private; main CI baseline PASS; source mới đang review, chưa release |
| SSH identity | PASS strict existing known_hosts, expected host/operator/amd64; thông tin chi tiết chỉ private |
| Server preflight | PASS đọc OS/resources/Docker/network;12 containers running,4 có healthcheck healthy,8 không có healthcheck; không suy đó là business health |
| Existing systems | Baseline filtered inspect/stats/routes lưu private; chưa có workload Enterprise Platform trên server |
| Resource approval | Người dùng duyệt Staging tối đa4vCPU/8GiB/40GiB; không phải hard disk quota |
| Provisioning | PASS project root riêng, dirs/config/CA/credential mới; không sửa shared infrastructure; Production chưa chạy |
| GHCR server | PASS manifest access cả4Private packages bằng DOCKER_CONFIG riêng; exact RC mới pull/digests còn chờ release |
| Local TLS rehearsal |7healthy,PG/Redis/RustFS TLS,HTTPS localhost xác minh CA; migration/seed/storage-smoke PASS; functional57 checks ở lượt đã có director password changed |
| Local recovery |Encrypted backup/restore40tables exact fingerprints,storage/key file bytes matched; certificate và restored key ring giải mã proof gốc PASS; workers không chạy trên restore targets; full API trên restoredtargets chưa kiểm |
| RC.2/CI | Chưa phát hành; phải đúng source SHA và actual test evidence, không tái sử dụng335count của RC.1 |
| Server Staging runtime | NOT RUN trước release gate; không gọi provision là deployPASS |
| Off-server/Domain/UAT | BLOCKED/PENDING approved destination,DNS/publicTLS/devices/businessowners; không ký UAT thay chủ nghiệp vụ |

## Thiết kế đã triển khai

`infrastructure/staging` giữ edge và data internal; ingress chỉ gateway, host binding chỉ loopback18081. Fixed proxy IP nằm ngoài IP range cấp động, tất cả subnet chọn từ Docker/host routes thực tế. Không kết nối network hệ thống khác. HTTPS localhost qua SSH tunnel và CA riêng, Secure cookies luôn bật; không hạ policy Production. PostgreSQL VerifyFull,Redis TLS,RustFS HTTPS; DP certificate bọc key ring Core và Notifications tách purpose.

App role không cóDDL; migration role riêng và backup read role. Schema `reporting` được provision/grant cùng tất cả mapped schemas; kiểm thử source-schema coverage ngăn lặp lỗi dashboard thiếugrant. Seed chỉ được dùng trong Staging synthetic có exact instance database receipt, không merge actual Migration. Existing passwords không bị reset.

CPU/memory/PID/log/restart/readonly/capability settings được validate trong Compose và actual inspect. Resource guard kiểm machine/project/engine/manifest,port/network/disk/inodes/availableRAM/CPU; không làm global cleanup. Budget gồm maintenance nhưng backup helper có cap riêng; resource evidence không chứng minh SLA hoặc hard storage quota. Shared layers và Docker Engine vẫn cần quan sát.

Recovery dùng encrypted archive +encrypt-then-HMAC,checksum,receipt; restore vào database/volumes mới,không downmigration hoặc overwrite. Backup cùng máy không phảiDR ngoài server. Retention chưa duyệt: không tựxóa backup/images; resourceguard có thể chặn tác vụ mới. Production template chỉ chuẩn bị, phải có secure origin/secrets/receipt riêng.

## Failures giữ lại

Rehearsal lượt đầu chặn subnet trùng; bổ sung route/pool selection. Fixed proxy từng xung đột dynamic allocation; tách ip_range. Internal-only gateway không publish host port trong Docker; thêm ingress chỉgateway và kiểm actualport+HTTPS200. App role thiếu schema reporting gây dashboard500; thêm grant+coverage. Session harness từng thao tác header khi opportunity drawer modal đang mở; sửa thứ tự rời modal rồi logout, giữ URL/outage assertions. Initial GPG trên Windows không khởi động agent; chuyển recovery mới sang OpenSSL PBKDF2-600000 +HMAC-SHA256,không bỏ encryption. Initial sourcebuild bịDemo giữDLL; buildoutputs riêng giữDemo hoạtđộng. Không xóa evidence thấtbại hoặc giảmcoverage.

Phase07 DEFERRED;08/08.1 PARTIAL,quarantine và10businesschecks giữnguyên; actualidentities inactive,attachments pending; QA05 scale/P3reviews mở; SMTP/push/AI/ERP/MQTT thật disabled; Phase11 NOT STARTED. Final aggregate/status được cập nhật sau actualCI/server acceptance.

PR Foundation run49993884777 giữ21/22Sales browser PASS và1FAIL ở mobile accessibility readiness: test đợi background h1 dù create route là modal drawer trên cả desktop/mobile. Khi drawer đã mount, MUI ẩn background khỏi accessibility tree; trước đó test có thể qua h1 sớm. Sửa readiness kiểm đúng dialog và heading create ở cả viewport, giữ axe/XSS/keyboard/overflow assertions; không thêm retry hoặc bỏ scan.
