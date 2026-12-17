# Cấu hình và secrets

Templates: infrastructure/release/config.template.json và deployment.variables.template. Chỉ placeholders trong Git; copy ra private directory. API/Worker đọc INTECH_CONFIG_FILE dưới /run/secrets/. Không build args chứa secret, không lấy Legacy/Vercel/.env.local hoặc actual Migration config.

| Nhóm | Yêu cầu |
|---|---|
| Environment/domain | Packaging synthetic riêng; deployed Approved/Instance, PublicOrigin HTTPS, AllowedHosts domain duy nhất, TrustedProxy IP cụ thể |
| PostgreSQL | ConnectionStrings:Postgres; host/database khớp inventory, SSL Mode=VerifyFull, private CA |
| Redis | Enabled/Host/Port/User/Password/Tls; deployed TLS và auth bắt buộc khi bật |
| S3 | Enabled/RuntimeVerified/Endpoint/Bucket/AccessKey/SecretKey; deployed HTTPS/private bucket và acceptance riêng |
| Auth/DP | HttpOnly/Strict; SecureAlways ở Staging/Production; /var/intech/keys/core; PFX/password ngoài image |
| Reporting | Transport Disabled, WorkerEnabled=false ở deployed; fake chỉ synthetic |
| Notifications | Disabled, WorkerEnabled=false; key ring riêng; VAPID chưa cấp/bật |
| SMTP/WebPush | External flags false; sender/port/TLS/secret/VAPID approval pending, runtime gửi thật chưa hỗ trợ |
| AI/ERP/MQTT | Flags false; provider/model/retention/contracts/broker chờ phase tương ứng |
| Monitoring | SafeLog/correlation, không remote exporter mặc định; health và rotation |
| Backup | Private directory, libpq services/password file, company GPG recipient, retention/restore receipt |
| Capacity | Digest refs, RAM/subnet/proxy/TLS paths theo server review, chưa sizing Production |

PUBLIC_HOST của deployment variables cũng cấp INTECH_HEALTH_HOST cho health process loopback; Host header phải được AllowedHosts chấp nhận. Không thêm wildcard để health xanh. HTTPS template đã syntax-check với certificate synthetic dùng một ngày; Staging/Production Compose parse PASS, không runtime server/TLS acceptance. Certificate/key phải provision đúng UID101, PFX/config đúng UID1654; syntax test dùng root đọc private test key không thay thế kiểm quyền non-root trên server.

Initializer tạo secrets ngẫu nhiên mới dưới .local/release/<id>, không ghi đè pointer/credential cũ. Windows private DACL. Linux directory0700, file UID dịch vụ/group operator đọc/mode0440: Compose file secrets giữ host ownership nên cần ánh xạ explicit. Chỉ chown các file synthetic vừa tạo; thiếu quyền provisioning thì fail closed, không world-readable.

Packaging HTTP dùng SameAsRequest và plaintext DP keys trong UID-restricted volume để kiểm cơ chế Local. Production SecureAlways và PFX protection bắt buộc; thiếu certificate thì startup từ chối. Backup key ring cùng DB/object release; PFX/password ở vault riêng, giữ certificate cũ khi rotation. Local archive key content match; deployed certificate recovery NOT RUN. Không regenerate keys/reset nhân viên để che lỗi.

