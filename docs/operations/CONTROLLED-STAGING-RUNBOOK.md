# Vận hành Staging có kiểm soát

> Trạng thái hiện hành: [RC.3 LAN acceptance](PHASE-10-LAN-ACCEPTANCE.md). Cấu hình mặc định loopback và các số RC.2 trong tài liệu này được giữ làm lịch sử; profile LAN theo [STAGING-LAN.md](STAGING-LAN.md).

Project root `/opt/intech-enterprise-platform`, Compose project `intech-staging`, gateway `https://localhost:18081` qua SSH tunnel. Budget được duyệt4CPU/8GiB/40GiB management. [Acceptance](PHASE-10-ACCEPTANCE.md) ghi actual runtime, digests và giới hạn bằng chứng. Production và Phase11 chưa chạy.

## Target, cấu hình và release

SSH dùng existing known_hosts và StrictHostKeyChecking=yes. Credential qua prompt/private injection, không command arguments/log. Mỗi thao tác xác minh đúng machine/engine/project/instance/synthetic receipt, immutable manifest, concurrency lock và preservation baseline. Không sửa baseline để bỏ qua thay đổi ngoài dự án.

`configure.py` chỉ tạo directory chưa tồn tại, cần approval receipt và subnet không trùng route/pool thực tế. CA/PG/Redis/S3/DP/seed được tạo riêng; certificate CA có critical keyUsage, chain/hostname được xác minh strict. Config/seed/keys nằm private, quyền theo UID; không đưa config.json/release.env vào báo cáo. Tách app/migration/backup roles, PG VerifyFull, Redis TLS/auth, S3 HTTPS và certificate-protected key rings.

Lưu exact release manifest và dependency image IDs đã scan. Registry dùng DOCKER_CONFIG riêng dưới Staging, không thay Docker config của hệ thống khác. Pull bốn app images theo digest, không floating latest. Actual container image IDs được đối chiếu sau start. RC.1/tags/digests cũ giữ nguyên.

```bash
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py preflight
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py config
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py resource-check
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py pull
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py dependencies
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py migrate
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py seed
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py storage-smoke
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py start
sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py status
```

Đây là trình tự có gate, không phải quyền tạo lại môi trường đang có writes. Migration tường minh, không startup migrate; sau apply revoke app writes vào history tables. Seed chỉ owned synthetic Staging, không reset credential hoặc import actual data. Trước migration khác schema, cần verified backup mới và review compatibility.

`restart --service intech-api`/`intech-worker`/`intech-storage` chỉ thao tác owned service, đợi health và so baseline. `stop` giữ volumes. Không down -v, down migration, global prune, restart ứng dụng khác hoặc đổi shared OS/Docker/Nginx/firewall/Tailscale/filesystem/cron.

## Truy cập và credential

```powershell
ssh -N -o StrictHostKeyChecking=yes -o ExitOnForwardFailure=yes -L 127.0.0.1:18081:127.0.0.1:18081 <operator>@<approved-server>
```

Mở `https://localhost:18081`. Operator nhận CA/fingerprint và account qua kênh private; password không ở Git. Bootstrap smoke đã đổi mật khẩu của các account ghi trong review-password-state.json; start/seed giữ credential hiện tại. Demo Local5183 có credential riêng.

Node/API requests xác minh project CA+hostname. Browser test pin exact leaf SPKI trong profile thử riêng; public HTTPS/desktop trust/physical device acceptance là gate khác. Hướng dẫn Windows cụ thể nằm `.local/phase10/ACCESS.md` trên máy bàn giao; không tự đổi Windows trust store hoặc cấu hình SSH dùng chung.

## Observation và giới hạn tài nguyên

```bash
sudo python3 /opt/intech-enterprise-platform/scripts/staging/observe.py final
```

Script quan sát host/container/PG metadata và ghi evidence private theo timestamp: CPU, available memory, swap activity, load, disk/inodes/I/O, cgroup memory/OOM/throttling/PID, PG connections/WAL, notification/report backlog và certificate expiry. Project receipt/config được đọc private để xác minh target. Stdout chỉ aggregate an toàn, không xuất env/secret value hoặc business payload. Cgroup throttling counters có thể reset sau restart; so sánh cùng instance/lần chạy.

Server resource guard yêu cầu free disk≥6GiB, disk usage<80%, available RAM≥12GiB, CPU<80%, IO wait<30%, inode headroom và managed storage dưới40GiB. Đây không phải hard filesystem quota hay bảo đảm SLA. Tạm dừng synthetic load khi có degradation, không chờ hết cửa sổ thử và không tự sửa hệ thống khác.

Bảy container cap3,7CPU/6,4375GiB; kể maintenance3,9CPU/6,9375GiB. Backup/restore host job cap0,1CPU/512MiB/PID128, swap0, deadline240s trong transient scope `intech-staging-maintenance-<uuid>.scope`. Helper container tuần tự cap0,2CPU/128MiB; tổng CPU/RAM ở trong budget. Không tạo persistent service/timer hoặc đổi cấu hình systemd dùng chung. Management accounting cộng directory/owned volumes và unique image sizes bảo thủ, có thể đếm lặp shared layers.

Local/CI rehearsal tạm riêng giữ ngưỡng6GiB free, chỉ ghi nhận phần trăm disk; ngoại lệ này không áp dụng cho server. Packaging run49998584094 đã từ chối đúng vì free5,62GiB. CI dùng run-owned BuildKit cache, nạp image rồi xóa đúng builder/cache; không global prune. BuildKit official Moby0.35.2/Apache2.0 pin digest, không cài lên server.

## Backup/restore vào target mới

```bash
sudo python3 /opt/intech-enterprise-platform/scripts/staging/run_recovery.py backup
sudo python3 /opt/intech-enterprise-platform/scripts/staging/run_recovery.py restore
```

`run_recovery.py` xác minh target và tạo scope riêng. `recovery.py` từ chối server job nếu actual cgroup không có đúng namespace/CPU/memory/PID limits; không dùng env flag để bỏ guard. Local rehearsal vẫn giữ target namespace riêng. Job bị quota có thể mất khoảng2phút với dataset synthetic hiện hành; client cần timeout phù hợp. Không hạ limits để ép kết quả.

Backup nhất quán tạm stop owned API/Worker/storage rồi resume, giữ source data. PostgreSQL dump, objects, configuration/release/dependency manifests, secrets và key ring được mã hóa AES256-CBC/PBKDF2-600000 + encrypt-then-HMAC-SHA256. MAC kiểm trước decrypt, checksum/private permissions. Chỉ hỗ trợ synthetic dataset nhỏ, DB<128MiB; không dùng như Production DR đã nghiệm thu.

Restore tạo DB/volumes mới, kiểm schema/count/fingerprint40tables, object/key bytes và recovered-key decrypt proof; không overwrite source DB, không start Worker trên restore target. Nếu command timeout/OOM/refused, kiểm scope/job đã kết thúc, ownership/evidence/resources/preservation trước khi resume owned Staging bằng manage.py. Không chạy chồng job hoặc xóa target/backup để ép PASS.

Backup cùng server ở `/opt/intech-enterprise-platform/backups/staging`; off-server destination/key escrow/retention/RPO/RTO cần approval. Hiện không automatic deletion hoặc off-server DR.

## API trên bản khôi phục

```bash
sudo python3 /opt/intech-enterprise-platform/scripts/staging/restore_runtime.py begin
# Trong cửa sổ này, kiểm login/scoped business/financial/inbox/admin denial/logout qua gateway.
sudo python3 /opt/intech-enterprise-platform/scripts/staging/restore_runtime.py end
```

Begin chỉ dùng verified restore receipt, clone vào DB mới có ownership comment, gán app grants, mount recovered key volume và dùng cùng immutable API image. Original API/Worker tạm stop để giữ budget; proof API chỉ vào edge/data của project, không publish port, Worker/Redis/storage transport disabled. End phải chạy cả khi browser probe thất bại: xác minh exact project/instance/image labels, xóa đúng proof container, giữ restored DB/volumes, kiểm source fingerprints và resume original stack. Nếu cleanup ownership không khớp, REFUSED và cần operator inspection, không thao tác resource không xác minh được.

Actual proof bàn giao so khớp canonical customer/opportunity/dashboard outputs và tài chính với trước backup; source DB giữ nguyên. Restored S3 HTTP runtime chưa thử; object archive bytes/checksums đã thử. Private API harness và expected synthetic payload không nằm trong Git.

## Rollback và Production

RC.1 không tương thích LoopbackTls/Synthetic configuration hiện hành; không ép chạy hoặc downgrade HTTPS. Same-schema rehearsal không chứng minh historic binary compatibility. Compatible previous-binary rollback target hiện BLOCKED. Deployment đầu có thể stop đúng owned Staging, giữ volumes/data và existing systems; chọn forward fix/candidate tương thích sau review. Không restore đè writes mới hoặc down migration.

Production chỉ common compose + production.overlay.yaml, production.variables.template và production.config.template.json: Approved:false, DB/instance/secrets riêng, gateway loopback18080, worker/transports/external disabled. Budget đồng thời/domain/DNS/TLS/credentials/receipt cần duyệt riêng. Chỉ static validation; không chạy manage.py cho Production hoặc tự bắt đầu Phase11.
