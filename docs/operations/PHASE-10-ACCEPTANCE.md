# Phase 10 — nghiệm thu có điều kiện

> Trạng thái hiện hành: [RC.3 LAN acceptance](PHASE-10-LAN-ACCEPTANCE.md). Cấu hình mặc định loopback và các số RC.2 trong tài liệu này được giữ làm lịch sử; profile LAN theo [STAGING-LAN.md](STAGING-LAN.md).

Staging synthetic đã triển khai và kiểm chứng trên server công ty. **Phase 10: PARTIAL; Staging trong phạm vi đã thử: PASS; Production: NOT RUN; Phase 11: NOT STARTED.** Các gate chủ nghiệp vụ/hạ tầng còn mở được ghi ở cuối tài liệu. Bằng chứng máy đọc đã lọc thông tin tại [phase10-acceptance.json](phase10-acceptance.json); inventory mạng/host, credential và packet vận hành đầy đủ nằm trong vùng private.

## Release và Git

- Repository [Private INTECH Enterprise Platform](https://github.com/intech-digital/intech-enterprise-platform).
- [Release v0.1.0-rc.2](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.2), source ứng dụng `b5ae1802798a694c9699daea1dbfecd8e4d0d62f`.
- [PR #5](https://github.com/intech-digital/intech-enterprise-platform/pull/5) đã merge sau matched-head checks; main/develop đã đồng bộ. RC.1, tags/digests và lịch sử cũ được giữ nguyên.
- [Foundation CI — 50003911645](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50003911645): PASS trên đúng source phát hành.
- [Packaging CI — 50003911610](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50003911610): PASS trên đúng source phát hành.
- [Private publication — 50005482937](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50005482937): PASS; bốn package kiểm tra Private và pull theo digest. GitHub branch protection hiện trả HTTP403 theo plan; không đổi visibility, force push hoặc dùng admin bypass. Gate CLI không thay thế branch protection của dịch vụ.

| Image | Immutable digest | Kiểm chứng |
|---|---|---|
| intech-api | `sha256:410535bb2d1f96060fe87b777ab5c8a2cd116ab00e14d41cd0afb8036ef45216` | Private; pull theo digest PASS |
| intech-web | `sha256:32fbb150474e089af4d47fe6f5adb704666757ddcbf409637ed853d49a160a4c` | Private; pull theo digest PASS |
| intech-worker | `sha256:481d9d1a38b7a3974870f156fc823cabcc23e6c4dde6d02eb1748956f88233f9` | Private; pull theo digest PASS |
| intech-maintenance | `sha256:c19731c2d40663e565368aa2a138f965dbb9ef59352069b05e54da652dd7861e` | Private; pull theo digest PASS |

Các ref đầy đủ, actual runtime image IDs và giới hạn từng container nằm trong JSON kèm theo. Gateway dùng cùng Web image; maintenance là CLI tạm, không phải container chạy lâu dài. Release có SBOM CycloneDX và báo cáo Trivy cho cả bốn image; dependency scans đối chiếu đúng ba image IDs đã chuyển lên server. Source operator được bàn giao riêng, không rebuild hoặc ghi đè image RC.2. PR #6 đã merge với source operator `564e360a2fa0e4b8ed59d1c915a59ffa9800ad75`; [Foundation CI 50019112229](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50019112229) và [Packaging CI 50019112192](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50019112192) PASS. Hash operator trong inventory là byte thực trên server. `recovery.py` dùng 134 dòng CRLF, còn Git blob dùng LF; kiểm tra trực tiếp xác nhận raw hash khớp receipt và cả bốn file sau chuẩn hóa CRLF→LF khớp Git blob. Không sửa file server để làm khớp hash.

## Kiểm thử

| Bộ kiểm tra | Kết quả |
|---|---|
| Regression ứng dụng duy nhất | 348 PASS, 0 FAIL, 0 SKIP |
| Backend unit / PostgreSQL integration | 176 / 114 PASS |
| Frontend unit / browser | 32 / 26 PASS; browser gồm shell2, Core2, Sales22 |
| Packaging và Staging TLS trong CI | 59 / 59 PASS |
| Server chức năng qua HTTPS/Nginx | 59 PASS, 0 FAIL |
| Server vai trò/Worker | 57 checks PASS, 5 vai trò |
| Operator Python | 16 PASS trên Windows và Linux cô lập, network none, không Docker socket/dữ liệu runtime |
| Demo CLI / release policy | 3 / 14 assertions PASS; tách khỏi tổng regression348 |

Server đã kiểm readiness PG/Redis, login và đổi mật khẩu bắt buộc, CSRF, company scope, viewer write denial, optimistic concurrency412, customers/opportunities/rounds/reporting, file upload/download/archive và checksum S3. PWA manifest/service worker đăng ký qua HTTPS, cache headers và security headers PASS. Session sống qua restart API/Worker/storage; khi API outage, nội dung bảo vệ được ẩn, URL giữ nguyên, retry kiểm phiên có thẩm quyền; logout/unauthorized bị từ chối.

Notification inbox/read/idempotency, fake push Accepted và report email Sent được Worker xử lý bằng **SyntheticFake**. Scan policy và cấu hình lịch thử đã tắt sau proof. Real SMTP, actual Web Push, OS notification và thiết bị vật lý: NOT RUN. PASS này không ký thay business UAT.

## Server và tài nguyên

Host/operator/machine ID/Docker engine/amd64 đã đối chiếu receipt và existing SSH known_hosts. Preflight xác minh Ubuntu24.04.4, Docker29.7.2, Compose5.5.0; thông tin nhận diện và network inventory chi tiết chỉ trong packet private. Root dự án `/opt/intech-enterprise-platform`, Compose project `intech-staging`; môi trường Staging/synthetic và immutable refs được kiểm trước thao tác.

| Container | Health | UID | CPU cap | RAM cap MiB | Cgroup RAM quan sát MiB | PID cap |
|---|---|---|---:|---:|---:|---:|
| intech-nginx | healthy | 101:101 | 0.15 | 64 | 3.50 | 128 |
| intech-worker | healthy | 1654:1654 | 0.25 | 512 | 56.09 | 128 |
| intech-web | healthy | 101:101 | 0.15 | 128 | 2.82 | 128 |
| intech-api | healthy | 1654:1654 | 1.00 | 1536 | 70.98 | 128 |
| intech-postgres | healthy | 70:70 | 1.00 | 2048 | 222.16 | 128 |
| intech-storage | healthy | 10001:10001 | 1.00 | 2048 | 22.40 | 256 |
| intech-redis | healthy | 999:1000 | 0.15 | 256 | 4.76 | 128 |

Giới hạn bảy container: **3.70 CPU / 6.4375 GiB**. Kể maintenance container: **3.90 CPU / 6.9375 GiB**. Host backup/restore chạy trong transient scope riêng, CPU0,1/RAM512MiB/PID128, swap0; wrapper đặt deadline240s. Tổng cap container + host job không vượt ngân sách4CPU/8GiB khi các helper tuần tự chạy theo giao thức. Scope được thu hồi khi job xong; không tạo service/timer thường trú hoặc đổi cấu hình OS/daemon dùng chung.

Mọi container chạy non-root, drop ALL capabilities, no-new-privileges và log rotation10MiB×3. Rootfs read-only, ngoại lệ RustFS cần writable rootfs; data vẫn ở volume riêng. Bind sources đã đối chiếu trong project root, không Docker socket/host namespace/privileged. Edge/data internal; ingress chỉ gateway. Binding duy nhất **127.0.0.1:18081 → gateway8443**. PG/Redis/S3/API/Web/Worker không publish host port. Các subnet được chọn theo route/pool thực tế; địa chỉ proxy cố định ngoài dải cấp phát động.

PostgreSQL/Redis/Object Storage/key rings dùng volume riêng theo project/instance; app, migration và backup role tách biệt. PG VerifyFull, Redis TLS/auth, S3 HTTPS và certificate bảo vệ Core/Notifications key ring đã được thử. DB schema apply tường minh; không startup migration. Actual Production containers: **0**. Production chỉ static template/overlay, Approved:false; chưa start hoặc đổi traffic.

| Snapshot | Host CPU % | RAM available GiB | Disk used % | Staging cgroup RAM MiB |
|---|---:|---:|---:|---:|
| pre-release | 0.575 | 51.94 | 6.82 | — |
| after-start | 2.524 | 51.63 | 6.87 | 270.91 |
| during-load | 4.304 | 50.64 | 6.01 | 429.46 |
| after-smoke | 1.374 | 50.63 | 6.01 | 424.70 |
| after-recovery | 1.723 | 50.74 | 6.01 | 318.46 |
| final | 1.624 | 51.38 | 6.02 | 382.71 |

Đây là các mẫu tại timestamp trong JSON, không phải peak/SLA dài hạn. Trong bounded load: IO wait0,025%, PG9 connections, WAL32MiB; backlog notification/report0 và OOM kills0 tại các mẫu. Host swap used khoảng0,51MiB sau smoke, swap-in/out0 trong cửa sổ1s được đo. Cgroup có CPU throttling counters khác0; số cụ thể được giữ trong inventory, không diễn giải là không throttling. Counters có thể reset khi container restart.

Directory + owned volumes khoảng0.373GiB; tổng kích thước unique image IDs tính bảo thủ khoảng0.515GiB, có thể đếm lặp shared layers. Ngân sách40GiB là management guard, **không phải hard disk quota**. Disk utilization thay đổi6,87%→6,01% trên shared host; không gán toàn bộ thay đổi cho dự án. Không global prune/xóa backup tự động hoặc sửa filesystem dùng chung.

Bounded probe: 20 request đọc tuần tự, concurrency1, nghỉ150ms; 0 lỗi, median56.17ms, p95139.16ms, max230.27ms qua SSH tunnel. Có observation trước/trong/sau. Không stress test hoặc chứng minh throughput/Production capacity.

## Bảo toàn hệ thống hiện hữu

12 container cũ giữ ID, image, state, health, restart count, startedAt, networks, mounts, host ports và limits theo baseline. Bốn healthcheck đã định nghĩa vẫn healthy; tám container không có healthcheck. Không chạy functional/business latency smoke của các ứng dụng khác; kết quả này không chứng minh tuyệt đối mọi chức năng/SLA không bị ảnh hưởng.

Docker có thể trả Mounts theo thứ tự khác: comparator mới canonicalize multiset, giữ tất cả thuộc tính và multiplicity. Unit tests chặn thay đổi Source/Destination/RW hoặc mất mount. Baseline không bị sửa để ép PASS. Một refusal ban đầu không lưu đủ nguyên nhân được giữ là limitation; lần tái hiện sau xác định được reorder-only.

385 file baseline còn đủ,33 migration/snapshot và4 fixture byte-identical;63 hash Legacy và Git status Legacy không đổi. Snapshot lúc 09:03:36 UTC ngày 17/12/2026 đối chiếu tám Local databases/356 tables khớp baseline. Kiểm tra cuối lúc 09:30:00 UTC ghi nhận bốn bảng Demo Local thay đổi: `audit.events`, `notifications.policies`, `reporting.alert_issues`, `sales.opportunity_drafts`; bảy database còn lại và tổng 352 bảng vẫn khớp. Baseline không quiescent, Demo API/Worker vẫn hoạt động. Truy vấn read-only lúc 09:34:07 UTC thấy hai sự kiện `draft_discarded` trong khoảng 09:29:16–09:29:31 UTC; chưa xác định caller hoặc nguyên nhân của mọi thay đổi. Không reset baseline, restore hoặc sửa dữ liệu Demo để ép PASS. Kết quả bảo toàn Demo hiện là **DEVIATION OBSERVED / cần review**, không phải toàn bộ Local databases không đổi. JSON giữ cả snapshot lịch sử và final observation. Private configs gốc giữ nguyên. Staging dùng cohort synthetic riêng; actual Migration/quarantine/employee identities/files không được đưa vào runtime mới.

## Recovery và rollback

Backup PostgreSQL custom dump, object files, configuration/release/dependency manifests, secrets và DP key ring được mã hóa AES256-CBC/PBKDF2-600000 + encrypt-then-HMAC-SHA256; checksum và private permissions. MAC kiểm trước decrypt. Backup ở `/opt/intech-enterprise-platform/backups/staging`; key escrow và đích độc lập còn chờ duyệt.

Restore tạo DB/volumes mới:40 bảng/fingerprints và object/key file bytes khớp; recovered certificate/key ring giải mã proof gốc PASS. API cùng candidate chạy trên DB clone mới bằng key ring khôi phục; login/session, scoped customers/opportunities/dashboard, số liệu tài chính, inbox, admin403 và logout401 PASS. Worker tắt trên target khôi phục; Redis/storage transport tắt trong API proof. Restored S3 HTTP runtime: NOT RUN, đã kiểm exact archive file bytes/checksums. Temporary API đã xóa theo exact ownership/image labels; source DB fingerprints không đổi trong proof và stack gốc đã resume.

Đợt bounded cuối ghi backup **124.305s**, restore **123.804s**. Prototype trước quota có số đo11,77/11,74s; hai chế độ không đồng nhất. Lần đầu quota0,1CPU vượt timeoutSSH120s; kiểm tra thấy job hoàn tất, scope đã thu hồi và7healthy. Client timeout tăng trong giới hạn, không hạ CPU/RAM cap. Đây là đo synthetic cùng máy, không phải Production RTO/RPO.

Compatible previous-binary rollback: **BLOCKED**. RC.1 thiếu guard/config LoopbackTls/Synthetic hiện hành; không downgrade TLS hoặc ép RC.1 chạy. Rehearsal rollback cùng schema trong CI không chứng minh tương thích lịch sử. Khi cần rollback deployment đầu: chỉ stop owned Staging, giữ volumes/data và existing systems; chọn forward fix/candidate tương thích sau review. Không down migration hoặc restore đè DB có writes mới.

## Security và gate còn mở

| Image | CRITICAL | HIGH | MEDIUM |
|---|---:|---:|---:|
| intech-api | 0 | 0 | 24 |
| intech-web | 0 | 0 | 0 |
| intech-worker | 0 | 0 | 24 |
| intech-maintenance | 0 | 0 | 24 |
| intech-postgres | 0 | 0 | 3 |
| intech-redis | 0 | 0 | 0 |
| intech-storage | 0 | 0 | 0 |

MEDIUM được giữ nguyên trong Trivy reports/SBOM của release và private dependency packet; các image .NET chia sẻ nền nên không cộng số occurrences thành unique CVEs. Không dùng audit fix --force/major upgrade hoặc che finding. Cần owner triage trước Production.

Các lỗi đã sửa có evidence giữ lại: mobile readiness đợi background h1 khi drawer modal đã ẩn accessibility tree; CI disk5,62GiB chặn đúng ngưỡng6GiB, chuyển run-owned builder cache và dọn đúng builder; CA thiếu critical keyUsage bị OpenSSL strict từ chối, thêm keyCertSign/cRLSign/pathlen0/SKI/AKI và hostname-negative test. CA server public certificate được sửa với cùng key/serial, giữ bản gốc; năm leaf chains strict PASS, private keys/credentials/leaf bytes không đổi.

| Gate | Trạng thái / chủ xử lý |
|---|---|
| Public domain/DNS/HTTPS, client CA trust | BLOCKED/PENDING hạ tầng; localhost TLS/tunnel đã thử |
| Off-server destination/key escrow/retention/RPO/RTO | BLOCKED/PENDING owner; backup cùng máy chưa phải DR |
| Business UAT/physical devices/real SMTP-Web Push | PENDING / NOT RUN |
| Storage hard quota/Production resource và cutover approval | BLOCKED/PENDING hạ tầng |
| QA05 scale, QA06/07 P3, MEDIUM triage, branch protection | OPEN/BLOCKED, tiếp tục owner review |
| Actual mapping/quarantine/employee activation/attachments | Giữ gate08/08.1; không tự promote |
| ERP | Phase07 DEFERRED |
| Phase11 | NOT STARTED; dừng tại acceptance gate Phase10 |

## Truy cập và thao tác lại

Mở `https://localhost:18081` qua tunnel riêng. Client project SSH config nằm private; ví dụ `ssh -F .local/phase10/ssh-staging.config -N intech-staging`. Lệnh trực tiếp với host/operator thật, CA fingerprint và hướng dẫn account có trong `.local/phase10/ACCESS.md`; không có password trong Git. CA trust trên desktop là thao tác do operator/chính sách quản lý, không đồng nghĩa public CA acceptance.

[Runbook](CONTROLLED-STAGING-RUNBOOK.md) mô tả interfaces `manage.py`, `observe.py`, `run_recovery.py`, `restore_runtime.py`. Bản full private packet có before/after inventory, cgroup counters, actual image IDs, manifests/checksums và operator file hashes. Dùng approved bootstrap account/current password riêng của Staging; Demo Local5183 có credential riêng; finding bảo toàn Demo cuối được ghi rõ ở trên.
