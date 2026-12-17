# Runbook server cho Phase 10.2

Chưa chạy server/SSH. operate.sh bắt buộc receipt private0600 khớp instance/project/machine-id, private variables file và company digest refs. Không có receipt approval=true trong source.

Project receipt dùng `intech-staging-<instance>` hoặc `intech-production-<instance>` viết thường; DOTNET environment vẫn là Staging/Production. Dùng runbook/scripts main hiện hành, không dùng script preflight lịch sử trong source tag RC. Parse/HTTPS syntax đã PASS, server execution vẫn NOT RUN.

1. Duyệt server Linux/Docker/DNS/TLS/firewall/capacity và managed/self-host topology. DBA cấp DB/roles, ownership comment intech-deployment:<instance>; CLI không tự nhận DB tùy ý.
2. Điền templates ngoài Git, cấp CA/PFX/TLS/vault với đúng UID. Không bật Deployment:Approved trước phê duyệt; deployed workers/integrations giữ Disabled.
3. Render HTTPS template chỉ thay PUBLIC_HOST, giữ biến Nginx; kiểm SAN/chain/renewal, trusted proxy/AllowedHosts/cookie/CSRF. Không trust-all hoặc bỏ VerifyFull.
4. Cấp GHCR read access; bash infrastructure/release/operate.sh preflight, config, pull; đối chiếu digest manifest.
5. Backup và restore riêng trước schema write, review backupVerified/migrationApproved receipt; chạy migrate maintenance explicit rồi start. Không seed employees/imported schedules.
6. health/smoke/UAT riêng; kiểm HTTPS/PWA/DP certificate recovery/private S3/capacity/restart/backup trên hạ tầng đó trước traffic thật.
7. stop giữ volumes; rollback chỉ sau schema-compatible review, không down migration. Chưa Production acceptance.

Quan sát: health/Worker heartbeat/SafeLog/correlation/rotation. Threshold đề xuất: ready lỗi3 lần/30 giây, heartbeat>30 giây, report/notification backlog>5 phút, lease>2 chu kỳ, backup>24 giờ, disk>80% cảnh báo/>90% dừng mở rộng. Cần đo thực tế, chưa SLA. Backlog qua API phân quyền/DBA read-only query, không public metrics/admin. Prometheus/Grafana tùy chọn theo capacity.

